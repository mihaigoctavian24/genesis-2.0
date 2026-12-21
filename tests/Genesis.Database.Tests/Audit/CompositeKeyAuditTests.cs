using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.Persistence.Auditing;
using Genesis.Api.Modules.Audit.Application;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Database.Tests.Audit;

/// <summary>
/// Audit of calendar row shapes (D-28, SRS-CAL-03): a composite key led by the semester id is audited under the
/// semester, and the semester row stamps its own id. The entities live in a probe context declared here; the model drift
/// test only scans the API assembly.
/// </summary>
public sealed class CompositeKeyAuditTests(PostgresFixture fixture)
{
    private static readonly AuditWriter Writer = new();

    private static readonly DateOnly Monday = new(2030, 1, 7);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static UnitOfWork Uow(NpgsqlDataSource dataSource) => new(dataSource, [new AuditInterceptorFactory(Writer)]);

    private static async Task<List<(string Action, Guid EntityId, Guid? SemesterId, JsonDocument? Diff)>> EventsAsync(ScratchClone clone, string entity)
    {
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand(
            "SELECT action, entity_id, semester_id, diff::text FROM genesis.audit_event WHERE entity = $1 ORDER BY at, id", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = entity });
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var events = new List<(string, Guid, Guid?, JsonDocument?)>();
        while (await reader.ReadAsync(Ct))
        {
            events.Add((
                reader.GetString(0),
                reader.GetGuid(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.IsDBNull(3) ? null : JsonDocument.Parse(reader.GetString(3))));
        }

        return events;
    }

    private static async Task SaveAsync(NpgsqlDataSource dataSource, Guid actor, Func<CalendarProbeContext, Task> change)
    {
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(actor), ct: Ct);
        await using var db = scope.CreateDbContext<CalendarProbeContext>();
        await change(db);
        await db.SaveChangesAsync(Ct);
        await scope.CommitAsync(Ct);
    }

    private async Task<(ScratchClone Clone, NpgsqlDataSource DataSource)> StartAsync(string name)
    {
        var clone = await ScratchClone.CreateAsync(fixture, name);
        return (clone, NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api)));
    }

    [Fact]
    public async Task Inserting_a_teaching_week_writes_one_event_under_the_semester()
    {
        var (clone, dataSource) = await StartAsync(nameof(Inserting_a_teaching_week_writes_one_event_under_the_semester));
        await using var cloneScope = clone;
        await using var sourceScope = dataSource;
        var sc = clone.Data;

        await SaveAsync(dataSource, sc.User1, async db => await db.Weeks.AddAsync(new ProbeWeek { SemesterId = sc.OpenSemester, WeekNo = 60, Monday = Monday }, Ct));

        var audit = (await EventsAsync(clone, "teaching_week")).Should().ContainSingle().Subject;
        audit.Action.Should().Be("create");
        audit.EntityId.Should().Be(sc.OpenSemester);
        audit.SemesterId.Should().Be(sc.OpenSemester);
        var diff = audit.Diff!.RootElement;
        diff.GetProperty("week_no").GetProperty("new").GetInt16().Should().Be(60);
        diff.GetProperty("monday").GetProperty("new").GetString().Should().Be("2030-01-07");
        diff.TryGetProperty("semester_id", out _).Should().BeFalse("the semester is the event's entity id, not a diff field");
    }

    [Fact]
    public async Task Updating_a_teaching_week_records_the_old_and_new_monday_and_the_week_number()
    {
        var (clone, dataSource) = await StartAsync(nameof(Updating_a_teaching_week_records_the_old_and_new_monday_and_the_week_number));
        await using var cloneScope = clone;
        await using var sourceScope = dataSource;
        var sc = clone.Data;
        await SaveAsync(dataSource, sc.User1, async db => await db.Weeks.AddAsync(new ProbeWeek { SemesterId = sc.OpenSemester, WeekNo = 60, Monday = Monday }, Ct));

        await SaveAsync(dataSource, sc.User1, async db =>
            (await db.Weeks.SingleAsync(w => w.SemesterId == sc.OpenSemester && w.WeekNo == 60, Ct)).Monday = Monday.AddDays(7));

        var events = await EventsAsync(clone, "teaching_week");
        events.Should().HaveCount(2);
        var update = events[1];
        update.Action.Should().Be("update");
        update.EntityId.Should().Be(sc.OpenSemester);
        update.SemesterId.Should().Be(sc.OpenSemester);
        var diff = update.Diff!.RootElement;
        diff.GetProperty("monday").GetProperty("old").GetString().Should().Be("2030-01-07");
        diff.GetProperty("monday").GetProperty("new").GetString().Should().Be("2030-01-14");
        diff.GetProperty("week_no").GetProperty("new").GetInt16().Should().Be(60);
    }

    [Fact]
    public async Task An_update_that_changes_nothing_writes_no_event()
    {
        var (clone, dataSource) = await StartAsync(nameof(An_update_that_changes_nothing_writes_no_event));
        await using var cloneScope = clone;
        await using var sourceScope = dataSource;
        var sc = clone.Data;
        await SaveAsync(dataSource, sc.User1, async db => await db.Weeks.AddAsync(new ProbeWeek { SemesterId = sc.OpenSemester, WeekNo = 60, Monday = Monday }, Ct));

        await SaveAsync(dataSource, sc.User1, async db =>
            (await db.Weeks.SingleAsync(w => w.SemesterId == sc.OpenSemester && w.WeekNo == 60, Ct)).Monday = Monday);

        (await EventsAsync(clone, "teaching_week")).Should().ContainSingle();
    }

    [Fact]
    public async Task Deleting_a_teaching_week_writes_one_event()
    {
        var (clone, dataSource) = await StartAsync(nameof(Deleting_a_teaching_week_writes_one_event));
        await using var cloneScope = clone;
        await using var sourceScope = dataSource;
        var sc = clone.Data;
        await SaveAsync(dataSource, sc.User1, async db => await db.Weeks.AddAsync(new ProbeWeek { SemesterId = sc.OpenSemester, WeekNo = 60, Monday = Monday }, Ct));

        await SaveAsync(dataSource, sc.User1, async db =>
            db.Weeks.Remove(await db.Weeks.SingleAsync(w => w.SemesterId == sc.OpenSemester && w.WeekNo == 60, Ct)));

        var events = await EventsAsync(clone, "teaching_week");
        events.Should().HaveCount(2);
        events[1].Action.Should().Be("delete");
        events[1].Diff!.RootElement.GetProperty("week_no").GetProperty("old").GetInt16().Should().Be(60);
    }

    [Fact]
    public async Task Updating_a_semester_stamps_its_own_id_as_the_event_semester()
    {
        var (clone, dataSource) = await StartAsync(nameof(Updating_a_semester_stamps_its_own_id_as_the_event_semester));
        await using var cloneScope = clone;
        await using var sourceScope = dataSource;
        var sc = clone.Data;

        await SaveAsync(dataSource, sc.User1, async db =>
        {
            var semester = await db.Semesters.SingleAsync(s => s.Id == sc.OpenSemester, Ct);
            semester.EndDate = semester.EndDate.AddDays(1);
        });

        var audit = (await EventsAsync(clone, "semester")).Should().ContainSingle().Subject;
        audit.Action.Should().Be("update");
        audit.EntityId.Should().Be(sc.OpenSemester);
        audit.SemesterId.Should().Be(sc.OpenSemester);
        audit.Diff!.RootElement.GetProperty("end_date").GetProperty("new").GetString().Should().NotBeNull();
    }

    [Fact]
    public async Task A_composite_key_that_does_not_start_with_the_semester_id_is_refused_and_nothing_is_saved()
    {
        var (clone, dataSource) = await StartAsync(nameof(A_composite_key_that_does_not_start_with_the_semester_id_is_refused_and_nothing_is_saved));
        await using var cloneScope = clone;
        await using var sourceScope = dataSource;
        var sc = clone.Data;

        // A key whose first part is the week number, not the semester id, has no entity id to record: the save fails
        // closed instead of writing the row without its audit event.
        await using (var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(sc.User1), ct: Ct))
        {
            await using var db = scope.CreateDbContext<ReversedKeyProbeContext>();
            await db.Weeks.AddAsync(new ReversedKeyWeek { SemesterId = sc.OpenSemester, WeekNo = 61, Monday = Monday.AddDays(7) }, Ct);
            var save = async () => await db.SaveChangesAsync(Ct);
            (await save.Should().ThrowAsync<NotSupportedException>()).Which.Message.Should().Contain(nameof(ReversedKeyWeek));
        }

        (await EventsAsync(clone, "teaching_week")).Should().BeEmpty();
        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM genesis.teaching_week WHERE semester_id = $1 AND week_no = 61", connection);
        count.Parameters.Add(new NpgsqlParameter { Value = sc.OpenSemester });
        (await count.ExecuteScalarAsync(Ct)).Should().Be(0L);
    }
}

[Audited("teaching_week")]
public sealed class ProbeWeek
{
    public Guid SemesterId { get; set; }

    public short WeekNo { get; set; }

    public DateOnly Monday { get; set; }
}

[Audited("semester", SemesterKey = "Id")]
public sealed class ProbeSemester
{
    public Guid Id { get; set; }

    public DateOnly EndDate { get; set; }
}

[Audited("teaching_week")]
public sealed class ReversedKeyWeek
{
    public Guid SemesterId { get; set; }

    public short WeekNo { get; set; }

    public DateOnly Monday { get; set; }
}

public sealed class CalendarProbeContext(DbContextOptions<CalendarProbeContext> options) : DbContext(options)
{
    public DbSet<ProbeWeek> Weeks => Set<ProbeWeek>();

    public DbSet<ProbeSemester> Semesters => Set<ProbeSemester>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProbeWeek>(entity =>
        {
            entity.ToTable("teaching_week", "genesis");
            entity.HasKey(x => new { x.SemesterId, x.WeekNo });
            entity.Property(x => x.SemesterId).HasColumnName("semester_id");
            entity.Property(x => x.WeekNo).HasColumnName("week_no");
            entity.Property(x => x.Monday).HasColumnName("monday");
        });
        modelBuilder.Entity<ProbeSemester>(entity =>
        {
            entity.ToTable("semester", "genesis");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.EndDate).HasColumnName("end_date");
        });
    }
}

public sealed class ReversedKeyProbeContext(DbContextOptions<ReversedKeyProbeContext> options) : DbContext(options)
{
    public DbSet<ReversedKeyWeek> Weeks => Set<ReversedKeyWeek>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<ReversedKeyWeek>(entity =>
        {
            entity.ToTable("teaching_week", "genesis");
            entity.HasKey(x => new { x.WeekNo, x.SemesterId });
            entity.Property(x => x.SemesterId).HasColumnName("semester_id");
            entity.Property(x => x.WeekNo).HasColumnName("week_no");
            entity.Property(x => x.Monday).HasColumnName("monday");
        });
}
