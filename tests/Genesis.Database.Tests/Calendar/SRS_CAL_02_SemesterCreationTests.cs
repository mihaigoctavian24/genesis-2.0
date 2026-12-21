using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// UC-SG-01 / E8 at the service level (SRS-CAL-01, -02, -04, D-17, D-18, D-21): the year 2026-2027 with both semesters is
/// created in one transaction with its proposed weeks, the no-teaching days of partial vacation weeks and the default periods.
/// </summary>
public sealed class SRS_CAL_02_SemesterCreationTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarServiceHarness _harness = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _harness = await CalendarServiceHarness.CreateAsync(fixture, nameof(SRS_CAL_02_SemesterCreationTests));

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    internal static AcademicYearCreate Year202627(string label = "2026–2027", Guid? copyFrom = null) => new(
        label,
        new DateOnly(2026, 9, 28),
        new DateOnly(2027, 9, 30),
        copyFrom,
        [
            new SemesterCreateItem(1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23), [new DateRangeDto(new DateOnly(2026, 12, 21), new DateOnly(2027, 1, 10))]),
            new SemesterCreateItem(2, new DateOnly(2027, 2, 22), new DateOnly(2027, 6, 6), [new DateRangeDto(new DateOnly(2027, 4, 26), new DateOnly(2027, 5, 4))]),
        ]);

    [Fact]
    public async Task SRS_CAL_02_the_year_2026_2027_is_created_with_both_semesters_weeks_exceptions_and_default_periods()
    {
        var created = await _harness.Years.CreateAsync(Year202627(), Ct);

        created.IsSuccess.Should().BeTrue(created.IsSuccess ? string.Empty : created.Failure.Detail);
        created.Value.Label.Should().Be("2026-2027", because: "the en dash is normalised to the ASCII hyphen (F-10)");

        await using var s = await Session.BeginAsync(_harness.Database, DatabaseRoles.Migrator);
        var semesters = await s.RowsAsync(
            "SELECT id, number, status FROM semester WHERE academic_year_id = $1 ORDER BY number", created.Value.Id);
        semesters.Should().HaveCount(2);
        semesters.Select(row => (string)row[2]!).Should().OnlyContain(status => status == "setup");

        var first = (Guid)semesters[0][0]!;
        var second = (Guid)semesters[1][0]!;
        (await s.ScalarAsync<long>("SELECT count(*) FROM teaching_week WHERE semester_id = $1", first)).Should().Be(14);
        (await s.ScalarAsync<long>("SELECT count(*) FROM teaching_week WHERE semester_id = $1", second)).Should().Be(14);
        (await s.ScalarAsync<DateTime>("SELECT monday::timestamp FROM teaching_week WHERE semester_id = $1 AND week_no = 7", first)).Should().Be(new DateTime(2026, 11, 9));
        (await s.ScalarAsync<DateTime>("SELECT monday::timestamp FROM teaching_week WHERE semester_id = $1 AND week_no = 12", first)).Should().Be(new DateTime(2026, 12, 14));
        (await s.ScalarAsync<DateTime>("SELECT monday::timestamp FROM teaching_week WHERE semester_id = $1 AND week_no = 13", first)).Should().Be(new DateTime(2027, 1, 11));
        (await s.ScalarAsync<DateTime>("SELECT monday::timestamp FROM teaching_week WHERE semester_id = $1 AND week_no = 10", second)).Should().Be(new DateTime(2027, 5, 3));

        var exceptions = await s.RowsAsync(
            "SELECT day::timestamp, kind, faculty_id FROM calendar_exception WHERE semester_id = ANY($1) ORDER BY day", new[] { first, second });
        exceptions.Select(row => (DateTime)row[0]!).Should().Equal(new DateTime(2027, 5, 3), new DateTime(2027, 5, 4));
        exceptions.Should().OnlyContain(row => (string)row[1]! == "no_teaching" && row[2] == null);

        foreach (var semester in new[] { first, second })
        {
            var periods = await s.RowsAsync(
                "SELECT code, label, week_mask, is_default FROM delivery_period WHERE semester_id = $1 ORDER BY code", semester);
            periods.Select(row => ((string)row[0]!, (string)row[1]!, (long)row[2]!, (bool)row[3]!)).Should().Equal(
                ("FULL", "Semestru întreg", 0x3FFFL, true),
                ("M1", "Modulul 1", 0x007FL, true),
                ("M2", "Modulul 2", 0x3F80L, true));
        }
    }

    [Fact]
    public async Task SRS_CAL_01_a_second_year_with_the_same_label_written_with_an_en_dash_is_refused_as_label_taken()
    {
        (await _harness.Years.CreateAsync(Year202627("2031-2032") with { Semesters = null }, Ct)).IsSuccess.Should().BeTrue();

        var again = await _harness.Years.CreateAsync(Year202627("2031–2032") with { Semesters = null }, Ct);

        again.IsSuccess.Should().BeFalse();
        again.Failure.Status.Should().Be(409);
        again.Failure.Code.Should().Be("calendar.academic_year.label_taken");
    }

    [Theory]
    [InlineData("2026/27")]
    [InlineData("26-27")]
    [InlineData("2026-2027x")]
    [InlineData("")]
    public async Task SRS_CAL_01_a_label_that_is_not_yyyy_yyyy_is_refused_with_a_field_error(string label)
    {
        var result = await _harness.Years.CreateAsync(Year202627(label) with { Semesters = null }, Ct);

        result.IsSuccess.Should().BeFalse();
        result.Failure.Status.Should().Be(422);
        result.Failure.Code.Should().Be("validation.failed");
        result.Failure.Errors.Should().ContainKey("label");
    }

    [Fact]
    public async Task SRS_CAL_01_an_invalid_second_semester_writes_nothing_not_even_the_year()
    {
        var request = Year202627("2032-2033");
        request = request with
        {
            Semesters = [request.Semesters![0], request.Semesters[1] with { EndDate = new DateOnly(2027, 2, 1) }],
        };

        var result = await _harness.Years.CreateAsync(request, Ct);

        result.IsSuccess.Should().BeFalse();
        result.Failure.Code.Should().Be("validation.failed");
        await AssertNoYearAsync("2032-2033");
    }

    [Fact]
    public async Task SRS_CAL_01_a_database_refusal_after_the_year_row_was_written_rolls_the_year_back()
    {
        var request = Year202627("2033-2034");
        request = request with { Semesters = [request.Semesters![0], request.Semesters[1] with { Number = 1 }] };

        var result = await _harness.Years.CreateAsync(request, Ct);

        result.IsSuccess.Should().BeFalse();
        result.Failure.Status.Should().Be(409);
        result.Failure.Code.Should().Be("calendar.semester.already_exists");
        await AssertNoYearAsync("2033-2034");
    }

    [Fact]
    public async Task SRS_CAL_02_a_semester_outside_its_year_is_refused()
    {
        var request = Year202627("2034-2035");
        request = request with { Semesters = [request.Semesters![0] with { StartDate = new DateOnly(2026, 8, 1) }] };

        var result = await _harness.Years.CreateAsync(request, Ct);

        result.IsSuccess.Should().BeFalse();
        result.Failure.Code.Should().Be("validation.failed");
        result.Failure.Errors.Should().ContainKey("semesters[0].startDate");
    }

    [Fact]
    public async Task SRS_CAL_02_a_second_semester_with_the_same_number_is_refused_as_already_exists()
    {
        var year = await _harness.Years.CreateAsync(Year202627("2035-2036") with { Semesters = null }, Ct);
        var request = new SemesterCreate(year.Value.Id, 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23), []);
        (await _harness.Semesters.CreateAsync(request, Ct)).IsSuccess.Should().BeTrue();

        var again = await _harness.Semesters.CreateAsync(request, Ct);

        again.IsSuccess.Should().BeFalse();
        again.Failure.Status.Should().Be(409);
        again.Failure.Code.Should().Be("calendar.semester.already_exists");
    }

    [Fact]
    public async Task SRS_CAL_02_a_semester_for_an_unknown_year_is_refused_with_a_field_error()
    {
        var result = await _harness.Semesters.CreateAsync(new SemesterCreate(Guid.NewGuid(), 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 23), []), Ct);

        result.Failure.Status.Should().Be(422);
        result.Failure.Errors.Should().ContainKey("academicYearId");
    }

    [Fact]
    public async Task D_17_copy_from_copies_only_the_extra_periods_that_fit_the_new_weeks()
    {
        var previous = await _harness.Years.CreateAsync(
            new AcademicYearCreate(
                "2025-2026",
                new DateOnly(2025, 9, 29),
                new DateOnly(2026, 9, 27),
                null,
                [new SemesterCreateItem(1, new DateOnly(2025, 9, 29), new DateOnly(2026, 2, 22), [])]),
            Ct);
        previous.IsSuccess.Should().BeTrue();

        await using (var s = await Session.BeginAsync(_harness.Database, DatabaseRoles.Migrator))
        {
            var oldSemester = await s.ScalarAsync<Guid>("SELECT id FROM semester WHERE academic_year_id = $1", previous.Value.Id);
            (await s.ScalarAsync<long>("SELECT count(*) FROM teaching_week WHERE semester_id = $1", oldSemester)).Should().Be(21);
            await s.ExecAsync(
                "INSERT INTO delivery_period (id, semester_id, code, label, first_week, last_week, week_mask) VALUES ($1, $2, 'P10', 'Primele zece', 1, 10, 1023), ($3, $2, 'P20', 'Primele douăzeci', 1, 20, 1048575)",
                Guid.CreateVersion7(), oldSemester, Guid.CreateVersion7());
            await s.CommitAsync();
        }

        var copied = await _harness.Years.CreateAsync(Year202627("2026-2027", previous.Value.Id), Ct);

        copied.IsSuccess.Should().BeTrue(copied.IsSuccess ? string.Empty : copied.Failure.Detail);
        await using var read = await Session.BeginAsync(_harness.Database, DatabaseRoles.Migrator);
        var periods = await read.RowsAsync(
            "SELECT p.code, p.week_mask, p.is_default FROM delivery_period p JOIN semester s ON s.id = p.semester_id WHERE s.academic_year_id = $1 AND s.number = 1 ORDER BY p.code",
            copied.Value.Id);
        periods.Select(row => (string)row[0]!).Should().Equal("FULL", "M1", "M2", "P10");
        periods.Single(row => (string)row[0]! == "P10")[1].Should().Be(0x03FFL);
        periods.Single(row => (string)row[0]! == "P10")[2].Should().Be(false);
        (await read.ScalarAsync<long>(
            "SELECT count(*) FROM delivery_period p JOIN semester s ON s.id = p.semester_id WHERE s.academic_year_id = $1 AND s.number = 2 AND NOT p.is_default",
            copied.Value.Id)).Should().Be(0);
    }

    [Fact]
    public async Task D_17_copy_from_an_unknown_year_or_without_semesters_is_refused()
    {
        var unknown = await _harness.Years.CreateAsync(Year202627("2036-2037", Guid.NewGuid()), Ct);
        unknown.Failure.Errors.Should().ContainKey("copyFrom");

        var noSemesters = await _harness.Years.CreateAsync(Year202627("2037-2038", Guid.NewGuid()) with { Semesters = null }, Ct);
        noSemesters.Failure.Errors.Should().ContainKey("copyFrom");
    }

    [Fact]
    public async Task D_19_a_vacation_that_leaves_no_teaching_week_is_refused()
    {
        var request = Year202627("2038-2039");
        request = request with
        {
            Semesters = [request.Semesters![0] with { Vacations = [new DateRangeDto(new DateOnly(2026, 9, 1), new DateOnly(2027, 2, 1))] }],
        };

        var result = await _harness.Years.CreateAsync(request, Ct);

        result.Failure.Code.Should().Be("validation.failed");
        result.Failure.Errors.Should().ContainKey("semesters[0].vacations");
        await AssertNoYearAsync("2038-2039");
    }

    private async Task AssertNoYearAsync(string label)
    {
        await using var s = await Session.BeginAsync(_harness.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<long>("SELECT count(*) FROM academic_year WHERE label = $1", label)).Should().Be(0);
    }
}
