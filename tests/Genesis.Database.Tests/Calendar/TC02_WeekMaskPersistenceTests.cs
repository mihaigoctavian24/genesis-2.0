using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Application;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// TC-02, database part (D-04, PT-18): a week mask written through <c>delivery_period.week_mask</c> reads back identical,
/// including week 63 (bit 62), and the calendar context maps the seven calendar tables and their unique keys (D-29).
/// </summary>
public sealed class TC02_WeekMaskPersistenceTests(PostgresFixture fixture)
{
    private static readonly AuditWriter Writer = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static UnitOfWork Uow(NpgsqlDataSource dataSource) => new(dataSource, [new AuditInterceptorFactory(Writer)]);

    private static async Task SaveAsync(NpgsqlDataSource dataSource, Guid actor, Func<CalendarDbContext, Task> change)
    {
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(actor), ct: Ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();
        await change(db);
        await db.SaveChangesAsync(Ct);
        await scope.CommitAsync(Ct);
    }

    private static async Task<T> ReadAsync<T>(NpgsqlDataSource dataSource, Guid actor, Func<CalendarDbContext, Task<T>> read)
    {
        await using var scope = await Uow(dataSource).BeginAsync(TestRlsContextProvider.Admin(actor), ct: Ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();
        return await read(db);
    }

    [Fact]
    public async Task TC_02_week_mask_round_trips_through_delivery_period()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(TC_02_week_mask_round_trips_through_delivery_period));
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var sc = clone.Data;
        var mask = WeekMask.FromWeek(63) | WeekMask.Range(1, 14);
        var period = new DeliveryPeriod(sc.OpenSemester, "WIDE", "Wide period", mask);

        await SaveAsync(dataSource, sc.User1, async db => await db.DeliveryPeriods.AddAsync(period, Ct));

        var read = await ReadAsync(dataSource, sc.User1, db => db.DeliveryPeriods.AsNoTracking().SingleAsync(p => p.Id == period.Id, Ct));
        read.WeekMask.Should().Be(mask);
        read.WeekMask.Contains(63).Should().BeTrue();
        read.FirstWeek.Should().Be(1);
        read.LastWeek.Should().Be(63);

        await using var connection = await clone.Database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand("SELECT week_mask FROM genesis.delivery_period WHERE id = $1", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = period.Id });
        ((long)(await command.ExecuteScalarAsync(Ct))!).Should().Be(4611686018427404287L, because: "bit 62 and bits 0-13 are 0x4000000000003FFF");
    }

    [Fact]
    public async Task The_parity_column_agrees_with_the_domain_after_inserting_weeks_7_and_8()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(The_parity_column_agrees_with_the_domain_after_inserting_weeks_7_and_8));
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        var sc = clone.Data;
        var year = new AcademicYear("2031-2032", new DateOnly(2031, 10, 1), new DateOnly(2032, 9, 30));
        var semester = new Semester(year.Id, 1, new DateOnly(2031, 10, 6), new DateOnly(2032, 1, 31));
        var monday = new DateOnly(2031, 10, 6);

        await SaveAsync(dataSource, sc.User1, async db =>
        {
            await db.AcademicYears.AddAsync(year, Ct);
            await db.Semesters.AddAsync(semester, Ct);
            await db.TeachingWeeks.AddRangeAsync([new TeachingWeek(semester.Id, 7, monday.AddDays(42)), new TeachingWeek(semester.Id, 8, monday.AddDays(49))], Ct);
        });

        var weeks = await ReadAsync(dataSource, sc.User1, db =>
            db.TeachingWeeks.AsNoTracking().Where(w => w.SemesterId == semester.Id).OrderBy(w => w.WeekNo).ToListAsync(Ct));
        weeks.Select(w => (w.WeekNo, w.Parity)).Should().Equal((7, "odd"), (8, "even"));
        var stored = await ReadAsync(dataSource, sc.User1, db => db.Semesters.AsNoTracking().SingleAsync(s => s.Id == semester.Id, Ct));
        stored.Status.Should().Be(SemesterStatus.Setup);
    }

    [Fact]
    public async Task The_model_maps_exactly_the_seven_calendar_tables_with_their_unique_keys()
    {
        await using var clone = await ScratchClone.CreateAsync(fixture, nameof(The_model_maps_exactly_the_seven_calendar_tables_with_their_unique_keys));
        await using var dataSource = NpgsqlDataSource.Create(clone.Database.ConnectionString(DatabaseRoles.Api));
        await using var scope = await Uow(dataSource).BeginAsync(RlsContext.Empty, ct: Ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        db.Model.GetEntityTypes().Select(e => e.GetTableName()).Should().BeEquivalentTo(
            "academic_year", "semester", "teaching_week", "delivery_period", "calendar_exception", "planning_phase", "time_grid");

        var indexes = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetIndexes())
            .ToDictionary(i => i.GetDatabaseName()!, i => (i.IsUnique, Columns: string.Join(',', i.Properties.Select(p => p.Name))));
        indexes.Should().BeEquivalentTo(new Dictionary<string, (bool, string)>
        {
            ["academic_year_label_uk"] = (true, "Label"),
            ["semester_year_number_uk"] = (true, "AcademicYearId,Number"),
            ["teaching_week_monday_uk"] = (true, "SemesterId,Monday"),
            ["delivery_period_id_semester_uk"] = (true, "Id,SemesterId"),
            ["delivery_period_code_uk"] = (true, "SemesterId,Code"),
            ["calendar_exception_day_uk"] = (true, "SemesterId,Day,FacultyId"),
            ["time_grid_name_uk"] = (true, "Name"),
        });
    }
}
