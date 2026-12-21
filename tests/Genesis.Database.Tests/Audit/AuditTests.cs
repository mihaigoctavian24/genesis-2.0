using System.Diagnostics;
using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Application;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Identity.Domain;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Database.Tests.Audit;

/// <summary>
/// TC-77 at the mechanism level (D-16, D-17, D-18, D-19, SRS-AUD-01, SRS-AUD-02, SRS-AUD-03, SRS-NFR-SEC-11, N-05): changes of audited
/// entities and explicit semantic events become audit_event rows in the same transaction with the real actor and the
/// correlation id; personal data stays out of the diff; no role can change or delete the log, the owner included.
/// </summary>
public sealed class AuditTests(PostgresFixture fixture)
{
    private const string EventColumns =
        "id, at, actor_id, actor_kind, on_behalf_of, context, context_ref, channel, entity, entity_id, action, diff::text AS diff, faculty_id, correlation_id";

    private static readonly AuditWriter Writer = new();

    private static UnitOfWork Uow(NpgsqlDataSource dataSource) => new(dataSource, [new AuditInterceptorFactory(Writer)]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<List<StoredEvent>> EventsAsync(ScratchClone clone, string entity, Guid entityId)
    {
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand($"SELECT {EventColumns} FROM genesis.audit_event WHERE entity = $1 AND entity_id = $2 ORDER BY at, id", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = entity });
        command.Parameters.Add(new NpgsqlParameter { Value = entityId });
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var events = new List<StoredEvent>();
        while (await reader.ReadAsync(Ct))
        {
            events.Add(new StoredEvent(
                reader.GetDateTime(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetGuid(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetGuid(6),
                reader.GetString(7),
                reader.GetString(8),
                reader.GetGuid(9),
                reader.GetString(10),
                reader.IsDBNull(11) ? null : JsonDocument.Parse(reader.GetString(11)),
                reader.IsDBNull(12) ? null : reader.GetGuid(12),
                reader.IsDBNull(13) ? null : reader.GetGuid(13)));
        }

        return events;
    }

    private static async Task<long> CountAsync(ScratchClone clone, string sql)
    {
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    // A field whose change is recorded without its values: exactly {"changed": true}.
    private static bool Redacted(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object
        && value.EnumerateObject().Select(p => p.Name).SequenceEqual(["changed"])
        && value.GetProperty("changed").GetBoolean();

    private static Guid ToGuid(ActivityTraceId traceId) => Guid.ParseExact(traceId.ToHexString(), "N");

    [Fact]
    public async Task TC77_role_assignment_change()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_role_assignment_change));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var assignment = new RoleAssignment(sc.User2, "faculty_secretariat", sc.F1, grantedBy: sc.User1);

        using var activity = new Activity("tc77").Start();
        var traceId = activity.TraceId;
        DateTimeOffset before;
        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            db.RoleAssignments.Add(assignment);
            await db.SaveChangesAsync(Ct);
            before = DateTimeOffset.UtcNow;
            await scope.CommitAsync(Ct);
        }

        var events = await EventsAsync(clone, "role_assignment", assignment.Id);
        var audit = events.Should().ContainSingle().Subject;
        audit.ActorId.Should().Be(sc.User1);
        audit.ActorKind.Should().Be("user");
        audit.Action.Should().Be("create");
        audit.Context.Should().Be("user");
        audit.Channel.Should().Be("app");
        audit.FacultyId.Should().Be(sc.F1);
        audit.CorrelationId.Should().Be(ToGuid(traceId));
        audit.At.Should().BeBefore(before.UtcDateTime.AddMinutes(1)).And.BeAfter(before.UtcDateTime.AddMinutes(-5));
        audit.Diff!.RootElement.GetProperty("role").GetProperty("new").GetString().Should().Be("faculty_secretariat");
    }

    [Fact]
    public async Task TC77_institution_setting_change()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_institution_setting_change));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));

        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            var institution = await db.Institutions.SingleAsync(Ct);
            institution.Name = "Universitatea Exemplu";
            await db.SaveChangesAsync(Ct);
            await scope.CommitAsync(Ct);
        }

        var events = await EventsAsync(clone, "institution", Institution.SingleId);
        var diff = events.Should().ContainSingle().Subject.Diff!.RootElement;
        diff.GetProperty("name").GetProperty("new").GetString().Should().Be("Universitatea Exemplu");
        diff.GetProperty("name").GetProperty("old").GetString().Should().NotBe("Universitatea Exemplu");
        diff.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["name"]);
    }

    [Fact]
    public async Task TC77_personal_data_not_in_diff()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_personal_data_not_in_diff));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        const string NewEmail = "changed.address@example.test";
        const string NewName = "Changed Display Name";

        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            var user = await db.AppUsers.SingleAsync(x => x.Id == sc.User2, Ct);
            user.Email = NewEmail;
            user.DisplayName = NewName;
            user.Language = "en";
            await db.SaveChangesAsync(Ct);
            await scope.CommitAsync(Ct);
        }

        var events = await EventsAsync(clone, "app_user", sc.User2);
        var diff = events.Should().ContainSingle().Subject.Diff!;
        diff.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["display_name", "email", "language"]);
        diff.RootElement.GetProperty("language").GetProperty("new").GetString().Should().Be("en");
        Redacted(diff.RootElement.GetProperty("email")).Should().BeTrue();
        Redacted(diff.RootElement.GetProperty("display_name")).Should().BeTrue();
        diff.RootElement.GetRawText().Should().NotContain(NewEmail).And.NotContain(NewName).And.NotContain("@");
    }

    [Fact]
    public async Task TC77_a_change_of_personal_data_alone_is_audited_without_its_values()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_a_change_of_personal_data_alone_is_audited_without_its_values));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        const string NewEmail = "only.the.address@example.test";
        string oldEmail;

        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            var user = await db.AppUsers.SingleAsync(x => x.Id == sc.User2, Ct);
            oldEmail = user.Email;
            user.Email = NewEmail;
            await db.SaveChangesAsync(Ct);
            await scope.CommitAsync(Ct);
        }

        var audit = (await EventsAsync(clone, "app_user", sc.User2)).Should().ContainSingle().Subject;
        audit.Action.Should().Be("update");
        audit.ActorId.Should().Be(sc.User1);
        audit.Diff!.RootElement.EnumerateObject().Select(p => p.Name).Should().Equal("email");
        Redacted(audit.Diff.RootElement.GetProperty("email")).Should().BeTrue();
        audit.Diff.RootElement.GetRawText().Should().NotContain(NewEmail).And.NotContain(oldEmail);
    }

    [Fact]
    public async Task TC77_rollback_leaves_no_event()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_rollback_leaves_no_event));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var assignment = new RoleAssignment(sc.User2, "faculty_secretariat", sc.F1, grantedBy: sc.User1);

        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            db.RoleAssignments.Add(assignment);
            await db.SaveChangesAsync(Ct);
        }

        (await CountAsync(clone, $"SELECT count(*) FROM genesis.role_assignment WHERE id = '{assignment.Id}'")).Should().Be(0);
        (await EventsAsync(clone, "role_assignment", assignment.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task TC77_a_failed_audit_write_leaves_the_change_uncommittable()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_a_failed_audit_write_leaves_the_change_uncommittable));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var assignment = new RoleAssignment(sc.User2, "faculty_secretariat", sc.F1, grantedBy: sc.User1);

        // An actor with no app_user row: the entity row is accepted, the audit insert fails on audit_event.actor_id and
        // EF rolls back only to the savepoint around the audit context, leaving the transaction healthy.
        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(Guid.CreateVersion7()), ct: Ct))
        {
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            db.RoleAssignments.Add(assignment);
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));

            scope.IsFailed.Should().BeTrue();
            await Assert.ThrowsAsync<InvalidOperationException>(() => scope.CommitAsync(Ct));
        }

        (await CountAsync(clone, $"SELECT count(*) FROM genesis.role_assignment WHERE id = '{assignment.Id}'")).Should().Be(0);
        (await EventsAsync(clone, "role_assignment", assignment.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task TC77_bulk_and_raw_writes_to_audited_tables_are_refused_before_they_reach_the_server()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_bulk_and_raw_writes_to_audited_tables_are_refused_before_they_reach_the_server));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var before = await CountAsync(clone, "SELECT count(*) FROM genesis.role_assignment");

        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await using var db = scope.CreateDbContext<IdentityDbContext>();
            await Assert.ThrowsAsync<NotSupportedException>(() => db.RoleAssignments.Where(x => x.UserId == sc.User2).ExecuteDeleteAsync(Ct));
            await Assert.ThrowsAsync<NotSupportedException>(() => db.AppUsers.Where(x => x.Id == sc.User2).ExecuteUpdateAsync(u => u.SetProperty(x => x.Language, "en"), Ct));
            await Assert.ThrowsAsync<NotSupportedException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM genesis.role_assignment", Ct));
            await Assert.ThrowsAsync<NotSupportedException>(() => db.Database.ExecuteSqlRawAsync("UPDATE \"genesis\".\"institution\" SET name = 'x'", Ct));

            // Reads are untouched, and nothing reached the server, so the scope still commits.
            (await db.RoleAssignments.CountAsync(Ct)).Should().Be((int)before);
            await scope.CommitAsync(Ct);
        }

        (await CountAsync(clone, "SELECT count(*) FROM genesis.role_assignment")).Should().Be(before);
    }

    [Fact]
    public async Task TC77_system_context()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_system_context));
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var context = new SystemRlsContextProvider().Current;

        await using (var scope = await Uow(dataSource).BeginAsync(context, ct: Ct))
        {
            await Writer.WriteAsync(scope, new AuditEntry("expire", "institution", Institution.SingleId), Ct);
            await scope.CommitAsync(Ct);
        }

        var audit = (await EventsAsync(clone, "institution", Institution.SingleId)).Should().ContainSingle().Subject;
        audit.ActorId.Should().BeNull();
        audit.ActorKind.Should().Be("system");
        audit.Channel.Should().Be("system");
        audit.Context.Should().Be("system_job");
        audit.ContextRef.Should().Be(context.ContextRef).And.NotBeNull();
        audit.CorrelationId.Should().BeNull();
    }

    [Fact]
    public async Task TC77_semantic_event_via_writer()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_semantic_event_via_writer));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var context = TestRlsContextProvider.ForFaculties(sc.User1, sc.F1) with { OnBehalfOf = sc.User2 };

        await using (var scope = await Uow(dataSource).BeginLedgerAsync(sc.OpenSemester, context, Ct))
        {
            await Writer.WriteAsync(scope, new AuditEntry("publish", "timetable_version", sc.Version1, sc.F1, Reason: "weekly publication"), Ct);
            await scope.CommitAsync(Ct);
        }

        var audit = (await EventsAsync(clone, "timetable_version", sc.Version1)).Should().ContainSingle().Subject;
        audit.Action.Should().Be("publish");
        audit.ActorId.Should().Be(sc.User1);
        audit.OnBehalfOf.Should().Be(sc.User2);
        audit.FacultyId.Should().Be(sc.F1);
        audit.Diff!.RootElement.GetProperty("reason").GetString().Should().Be("weekly publication");
    }

    [Theory]
    [InlineData("worker_job", "system")]
    [InlineData("system_job", "cron")]
    public async Task TC77_an_unknown_context_kind_or_channel_is_refused_not_recorded_as_a_user_action(string kind, string channel)
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, "tc77_unknown_kind");
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var context = TestRlsContextProvider.System with { Kind = kind, Channel = channel };

        await using (var scope = await Uow(dataSource).BeginAsync(context, ct: Ct))
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Writer.WriteAsync(scope, new AuditEntry("expire", "institution", Institution.SingleId), Ct));
            scope.IsFailed.Should().BeTrue();
        }

        (await EventsAsync(clone, "institution", Institution.SingleId)).Should().BeEmpty();
    }

    [Fact]
    public async Task TC77_an_event_carries_its_semester_for_retention()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_an_event_carries_its_semester_for_retention));
        var sc = clone.Data;
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));

        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await Writer.WriteAsync(scope, new AuditEntry("archive", "semester", sc.ArchivedSemester, SemesterId: sc.ArchivedSemester), Ct);
            await Writer.WriteAsync(scope, new AuditEntry("update", "institution", Institution.SingleId), Ct);
            await scope.CommitAsync(Ct);
        }

        (await CountAsync(clone, $"SELECT count(*) FROM genesis.audit_event WHERE action = 'archive' AND semester_id = '{sc.ArchivedSemester}'")).Should().Be(1);
        (await CountAsync(clone, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'institution' AND semester_id IS NULL")).Should().Be(1);
    }

    [Theory]
    [InlineData(DatabaseRoles.Api, "UPDATE genesis.audit_event SET action = 'x'")]
    [InlineData(DatabaseRoles.Api, "DELETE FROM genesis.audit_event")]
    [InlineData(DatabaseRoles.Worker, "UPDATE genesis.audit_event SET action = 'x'")]
    [InlineData(DatabaseRoles.Worker, "DELETE FROM genesis.audit_event")]
    public async Task TC77_api_cannot_modify(string role, string sql)
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, "tc77_api_cannot_modify");
        await using var connection = await clone.Database.OpenAsync(role);
        await using var command = new NpgsqlCommand(sql, connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        error.SqlState.Should().Be("42501");
    }

    [Theory]
    [InlineData("UPDATE genesis.audit_event SET action = 'x'")]
    [InlineData("DELETE FROM genesis.audit_event")]
    [InlineData("TRUNCATE genesis.audit_event")]
    public async Task TC77_owner_refused_by_trigger(string sql)
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, "tc77_owner_refused");
        await SeedEventAsync(clone);
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        error.SqlState.Should().Be("GN002");
        error.ConstraintName.Should().Be("audit_event_append_only");
    }

    [Fact]
    public async Task TC77_retention_context_allows_owner_delete()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_retention_context_allows_owner_delete));
        await SeedEventAsync(clone);
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var transaction = await connection.BeginTransactionAsync(Ct);

        await using (var set = new NpgsqlCommand("SELECT set_config('genesis.context', 'retention', true)", connection, transaction))
        {
            await set.ExecuteNonQueryAsync(Ct);
        }

        await using var delete = new NpgsqlCommand("DELETE FROM genesis.audit_event", connection, transaction);
        (await delete.ExecuteNonQueryAsync(Ct)).Should().Be(1);
        await transaction.CommitAsync(Ct);
    }

    [Fact]
    public async Task TC77_no_generic_audit_triggers()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC77_no_generic_audit_triggers));

        // Only the append-only guards are attached to audit_event; no function body anywhere inserts into it.
        (await CountAsync(clone, "SELECT count(*) FROM pg_trigger t WHERE NOT t.tgisinternal AND t.tgrelid = 'genesis.audit_event'::regclass AND t.tgname NOT IN ('audit_event_append_only', 'audit_event_no_truncate')"))
            .Should().Be(0);
        (await CountAsync(clone, "SELECT count(*) FROM pg_trigger t JOIN pg_proc p ON p.oid = t.tgfoid WHERE NOT t.tgisinternal AND p.prosrc ILIKE '%INSERT INTO genesis.audit_event%'"))
            .Should().Be(0);
    }

    private static async Task SeedEventAsync(ScratchClone clone)
    {
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(clone.Data.User1), ct: Ct);
        await Writer.WriteAsync(scope, new AuditEntry("update", "institution", Institution.SingleId), Ct);
        await scope.CommitAsync(Ct);
    }

    private sealed record StoredEvent(
        DateTime At,
        Guid? ActorId,
        string ActorKind,
        Guid? OnBehalfOf,
        string Context,
        Guid? ContextRef,
        string Channel,
        string Entity,
        Guid EntityId,
        string Action,
        JsonDocument? Diff,
        Guid? FacultyId,
        Guid? CorrelationId);
}
