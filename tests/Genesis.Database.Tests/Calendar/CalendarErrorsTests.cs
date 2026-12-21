using Genesis.Api.Modules.Calendar.Application;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Database.Tests.Calendar;

/// <summary>The translation of database refusals of Calendar writes to problem codes (T-03-40).</summary>
public sealed class CalendarErrorsTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarServiceHarness _harness = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _harness = await CalendarServiceHarness.CreateAsync(fixture, nameof(CalendarErrorsTests));

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    [Theory]
    [InlineData("23505", "academic_year_label_uk", 409, "calendar.academic_year.label_taken")]
    [InlineData("23505", "semester_year_number_uk", 409, "calendar.semester.already_exists")]
    [InlineData("23505", "time_grid_name_uk", 409, "calendar.time_grid.name_taken")]
    [InlineData("23505", "calendar_exception_day_uk", 409, "calendar.exception.already_exists")]
    [InlineData("23505", "delivery_period_code_uk", 422, "validation.failed")]
    [InlineData("23505", "teaching_week_monday_uk", 422, "validation.failed")]
    [InlineData("23P01", "semester_no_overlap", 409, "calendar.semester.overlaps")]
    [InlineData("23514", "semester_within_year", 422, "validation.failed")]
    [InlineData("23514", "semester_archived", 409, "calendar.semester_archived")]
    [InlineData("23514", "delivery_period_in_use", 409, "calendar.delivery_period.in_use")]
    [InlineData("23514", "delivery_period_mask_ck", 422, "validation.failed")]
    [InlineData("23514", "academic_year_dates_ck", 422, "validation.failed")]
    [InlineData("23503", "course_offering_period_fk", 409, "calendar.delivery_period.in_use")]
    [InlineData("23503", "semester_year_fk", 422, "validation.failed")]
    [InlineData("55P03", null, 409, "calendar.semester_busy")]
    [InlineData("40P01", null, 409, "calendar.semester_busy")]
    public void SRS_CAL_02_each_refusal_maps_to_its_code(string sqlState, string? constraint, int status, string code)
    {
        var result = CalendarErrors.Translate<int>(Refusal(sqlState, constraint));

        result.Should().NotBeNull();
        result!.Value.IsSuccess.Should().BeFalse();
        result.Value.Failure.Status.Should().Be(status);
        result.Value.Failure.Code.Should().Be(code);
        result.Value.Failure.Detail.Should().NotContain(constraint ?? "-", because: "constraint names do not leave the process");
    }

    [Theory]
    [InlineData("23505", "app_user_email_uk")]
    [InlineData("23514", "commitment_window_ck")]
    [InlineData("23P01", "commitment_no_overlap")]
    [InlineData("42501", null)]
    [InlineData("XX000", null)]
    public void SRS_CAL_02_other_database_errors_stay_unexpected(string sqlState, string? constraint) =>
        CalendarErrors.Translate<int>(Refusal(sqlState, constraint)).Should().BeNull();

    [Fact]
    public void SRS_CAL_02_an_exception_that_is_not_from_the_database_stays_unexpected() =>
        CalendarErrors.Translate<int>(new InvalidOperationException("boom")).Should().BeNull();

    [Theory]
    [InlineData("semester_year_fk", "semester", 422, "validation.failed")]
    [InlineData("calendar_exception_faculty_fk", "calendar_exception", 422, "validation.failed")]
    [InlineData("occurrence_week_fk", "occurrence", 409, "calendar.still_referenced")]
    public void SRS_CAL_02_a_foreign_key_from_outside_the_calendar_is_409_still_referenced(string constraint, string table, int status, string code)
    {
        var failure = CalendarErrors.Translate<int>(Refusal("23503", constraint, table))!.Value.Failure;

        failure.Status.Should().Be(status);
        failure.Code.Should().Be(code);
    }

    [Fact]
    public void SRS_CAL_02_a_row_version_conflict_is_412_precondition_failed()
    {
        var result = CalendarErrors.Translate<int>(new DbUpdateConcurrencyException("0 rows affected"));

        result!.Value.Failure.Status.Should().Be(412);
        result.Value.Failure.Code.Should().Be("concurrency.precondition_failed");
    }

    [Fact]
    public void SRS_CAL_02_a_wrapped_database_error_is_found()
    {
        var wrapped = new DbUpdateException("save failed", Refusal("23505", "academic_year_label_uk"));

        CalendarErrors.Translate<int>(wrapped)!.Value.Failure.Code.Should().Be("calendar.academic_year.label_taken");
    }

    [Fact]
    public async Task SRS_CAL_02_two_weeks_on_one_monday_are_refused_as_validation_failed()
    {
        var year = new AcademicYear("2041-2042", new DateOnly(2041, 10, 1), new DateOnly(2042, 9, 30));
        var semester = new Semester(year.Id, 1, new DateOnly(2041, 10, 7), new DateOnly(2042, 1, 31));
        var monday = new DateOnly(2041, 10, 7);

        await using var scope = await _harness.UnitOfWork.BeginAsync(TestRlsContextProvider.Admin(_harness.Actor), ct: Ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();
        db.AcademicYears.Add(year);
        await db.SaveChangesAsync(Ct);
        db.Semesters.Add(semester);
        await db.SaveChangesAsync(Ct);
        db.TeachingWeeks.AddRange(new TeachingWeek(semester.Id, 1, monday), new TeachingWeek(semester.Id, 2, monday));

        var failure = await Record.ExceptionAsync(() => db.SaveChangesAsync(Ct));

        failure.Should().NotBeNull();
        var translated = CalendarErrors.Translate<int>(failure!);
        translated.Should().NotBeNull();
        translated!.Value.Failure.Status.Should().Be(422);
        translated.Value.Failure.Code.Should().Be("validation.failed");
    }

    [Fact]
    public async Task SRS_CAL_02_an_end_date_before_the_start_date_is_refused_as_validation_failed_by_the_database()
    {
        var year = new AcademicYear("2043-2044", new DateOnly(2044, 10, 1), new DateOnly(2043, 9, 30));

        await using var scope = await _harness.UnitOfWork.BeginAsync(TestRlsContextProvider.Admin(_harness.Actor), ct: Ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();
        db.AcademicYears.Add(year);

        var failure = await Record.ExceptionAsync(() => db.SaveChangesAsync(Ct));

        CalendarErrors.Translate<int>(failure!)!.Value.Failure.Code.Should().Be("validation.failed");
    }

    private static PostgresException Refusal(string sqlState, string? constraint, string? table = null) =>
        new("refused", "ERROR", "ERROR", sqlState, constraintName: constraint, tableName: table);
}
