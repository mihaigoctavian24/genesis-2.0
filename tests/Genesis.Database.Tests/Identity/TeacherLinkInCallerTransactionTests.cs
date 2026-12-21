using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// The teacher link runs on the caller's scope: it is written, audited and rolled back with the provisioning transaction, and
/// it only links a free teacher record to the matching e-mail address.
/// </summary>
public sealed class TeacherLinkInCallerTransactionTests(PostgresFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Guid> SeedTeacherAsync(ScratchClone clone, string email, Guid? userId = null)
    {
        var id = Guid.CreateVersion7();
        await ExecAsync(clone, "INSERT INTO genesis.teacher (id, user_id, full_name, email, primary_faculty_id, employment) VALUES ($1, $2, 'Test Teacher', $3, $4, 'tenured')", id, userId, email, clone.Data.F1);
        return id;
    }

    private static async Task<Guid> SeedUserAsync(ScratchClone clone, string email)
    {
        var id = Guid.CreateVersion7();
        await ExecAsync(clone, "INSERT INTO genesis.app_user (id, email, display_name) VALUES ($1, $2, 'Test User')", id, email);
        return id;
    }

    private static async Task ExecAsync(ScratchClone clone, string sql, params object?[] args)
    {
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        }

        await command.ExecuteNonQueryAsync(Ct);
    }

    private static async Task<T?> ScalarAsync<T>(ScratchClone clone, string sql, params object?[] args)
    {
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg });
        }

        var value = await command.ExecuteScalarAsync(Ct);
        return value is null or DBNull ? default : (T)value;
    }

    private static (UnitOfWork Uow, IUserProvisioningParticipant Participant, ServiceProvider Provider) Build(NpgsqlDataSource dataSource)
    {
        var services = new ServiceCollection();
        services.AddAuditModule();
        services.AddAvailabilityModule();
        var provider = services.BuildServiceProvider();
        return (new UnitOfWork(dataSource, provider.GetServices<IUnitOfWorkInterceptorFactory>()), provider.GetRequiredService<IUserProvisioningParticipant>(), provider);
    }

    private static RlsContext SystemContext() =>
        RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system", ContextRef = Guid.CreateVersion7() };

    [Fact]
    public async Task The_link_is_written_in_the_scope_and_rolled_back_with_it()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(The_link_is_written_in_the_scope_and_rolled_back_with_it));
        var teacher = await SeedTeacherAsync(clone, "prof@ura.example");
        var user = await SeedUserAsync(clone, "prof@ura.example");
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var (uow, participant, provider) = Build(dataSource);
        await using var _ = provider;

        await using (var scope = await uow.BeginAsync(SystemContext(), ct: Ct))
        {
            await participant.OnUserProvisionedAsync(scope, new ProvisionedUser(user, "prof@ura.example", IsStudent: false), Ct);
            await using var command = new NpgsqlCommand("SELECT user_id FROM genesis.teacher WHERE id = $1", scope.Connection, scope.Transaction);
            command.Parameters.Add(new NpgsqlParameter { Value = teacher });
            (await command.ExecuteScalarAsync(Ct)).Should().Be(user, because: "the scope sees its own write");
        }

        (await ScalarAsync<Guid?>(clone, "SELECT user_id FROM genesis.teacher WHERE id = $1", teacher)).Should().BeNull("the rolled-back scope took the link with it");
    }

    [Fact]
    public async Task The_link_commits_with_the_scope_and_leaves_an_audit_event_of_the_same_transaction()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(The_link_commits_with_the_scope_and_leaves_an_audit_event_of_the_same_transaction));
        var teacher = await SeedTeacherAsync(clone, "Prof.Case@ura.example");
        var user = await SeedUserAsync(clone, "prof.case@ura.example");
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var (uow, participant, provider) = Build(dataSource);
        await using var _ = provider;

        await using (var scope = await uow.BeginAsync(SystemContext(), ct: Ct))
        {
            await participant.OnUserProvisionedAsync(scope, new ProvisionedUser(user, "prof.case@ura.example", IsStudent: false), Ct);
            await scope.CommitAsync(Ct);
        }

        (await ScalarAsync<Guid?>(clone, "SELECT user_id FROM genesis.teacher WHERE id = $1", teacher)).Should().Be(user);
        (await ScalarAsync<long>(clone, "SELECT count(*) FROM genesis.audit_event WHERE entity = 'teacher' AND entity_id = $1 AND action = 'update'", teacher)).Should().Be(1);
        (await ScalarAsync<string>(clone, "SELECT diff::text FROM genesis.audit_event WHERE entity = 'teacher' AND entity_id = $1", teacher))
            .Should().NotContain("ura.example", because: "e-mail addresses stay out of the audit diff");
    }

    [Fact]
    public async Task A_teacher_that_is_already_linked_is_not_overwritten()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(A_teacher_that_is_already_linked_is_not_overwritten));
        var first = await SeedUserAsync(clone, "first@ura.example");
        var second = await SeedUserAsync(clone, "second@ura.example");
        var teacher = await SeedTeacherAsync(clone, "shared@ura.example", first);
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var (uow, participant, provider) = Build(dataSource);
        await using var _ = provider;

        await using (var scope = await uow.BeginAsync(SystemContext(), ct: Ct))
        {
            await participant.OnUserProvisionedAsync(scope, new ProvisionedUser(second, "shared@ura.example", IsStudent: false), Ct);
            await scope.CommitAsync(Ct);
        }

        (await ScalarAsync<Guid?>(clone, "SELECT user_id FROM genesis.teacher WHERE id = $1", teacher)).Should().Be(first);
    }

    [Fact]
    public async Task A_student_is_ignored()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(A_student_is_ignored));
        var teacher = await SeedTeacherAsync(clone, "dual@ura.example");
        var user = await SeedUserAsync(clone, "dual@ura.example");
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var (uow, participant, provider) = Build(dataSource);
        await using var _ = provider;

        await using (var scope = await uow.BeginAsync(SystemContext(), ct: Ct))
        {
            await participant.OnUserProvisionedAsync(scope, new ProvisionedUser(user, "dual@ura.example", IsStudent: true), Ct);
            await scope.CommitAsync(Ct);
        }

        (await ScalarAsync<Guid?>(clone, "SELECT user_id FROM genesis.teacher WHERE id = $1", teacher)).Should().BeNull();
    }
}
