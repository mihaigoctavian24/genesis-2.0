using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// Every write route of the Calendar module leaves audit events in the same transaction, naming the caller, the entity
/// category, the semester (none for academic years and time grids) and the request's correlation id (D-28, N-05). A refused
/// write leaves none.
/// </summary>
public sealed class CalendarAuditTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string CorrelationHeader = "X-Correlation-Id";

    private static readonly string[] WithoutSemester = ["academic_year", "time_grid"];

    private static readonly Guid Licence = Guid.Parse("019b3c00-0000-7000-8000-000000000201");

    private CalendarTestData _data = null!;
    private AcademicYearDto _year = null!;
    private SemesterDto _semester = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The ten write routes of the module; the audit theory has one row for each.</summary>
    public static TheoryData<string, string> WriteRoutes => new()
    {
        { "POST academic-years", "academic_year" },
        { "POST semesters", "semester" },
        { "PATCH semester", "semester" },
        { "PUT weeks", "teaching_week" },
        { "PUT delivery-periods", "delivery_period" },
        { "POST exception", "calendar_exception" },
        { "DELETE exception", "calendar_exception" },
        { "PUT phases", "planning_phase" },
        { "POST time-grid", "time_grid" },
        { "PATCH time-grid", "time_grid" },
    };

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(CalendarAuditTests));
        var template = SRS_CAL_02_SemesterCreationTests.Year202627();
        _year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", template.StartDate, template.EndDate, template.Semesters, Ct);
        _semester = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={_year.Id}", Ct))![0];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public void D_28_the_theory_has_one_row_for_each_of_the_ten_write_routes() => WriteRoutes.Should().HaveCount(10);

    [Theory]
    [MemberData(nameof(WriteRoutes))]
    public async Task D_28_N_05_a_write_leaves_audit_events_for_the_caller_with_the_entity_the_semester_and_the_correlation_id(string route, string entity)
    {
        using var response = await SendAsync(route);

        response.IsSuccessStatusCode.Should().BeTrue(because: $"{route}: {await response.Content.ReadAsStringAsync(Ct)}");
        var correlation = Guid.ParseExact(response.Headers.GetValues(CorrelationHeader).Single(), "N");

        var events = await EventsAsync(correlation);
        events.Should().NotBeEmpty(because: route);
        events.Should().OnlyContain(e => e.Actor == _data.Actor, because: "the caller is the audit actor");
        events.Select(e => e.Entity).Should().Contain(entity);
        foreach (var e in events)
        {
            (e.SemesterId is null).Should().Be(WithoutSemester.Contains(e.Entity, StringComparer.Ordinal), because: $"{route}: semester of a {e.Entity} event");
            e.Diff.Should().NotBeNullOrWhiteSpace().And.NotBe("{}", because: $"{route}: a {e.Action} event records what changed");
        }
    }

    [Fact]
    public async Task D_28_a_write_refused_with_422_leaves_no_audit_event()
    {
        var before = await TotalEventsAsync();
        var outOfOrder = new[]
        {
            new PlanningPhaseInput(0, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)),
            new PlanningPhaseInput(1, new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31)),
            new PlanningPhaseInput(2, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 14)),
            new PlanningPhaseInput(3, new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 27)),
            new PlanningPhaseInput(4, new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 5)),
            new PlanningPhaseInput(5, new DateOnly(2026, 10, 6), new DateOnly(2027, 2, 1)),
        };

        using var response = await CalendarApiCalls.PutPhasesAsync(
            _data.AsSg(), _semester.Id, outOfOrder, await CalendarApiCalls.PhasesETagAsync(_data.AsSg(), _semester.Id, Ct), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await TotalEventsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task D_28_a_write_refused_with_412_or_409_leaves_no_audit_event()
    {
        var before = await TotalEventsAsync();

        using var stale = await CalendarApiCalls.PatchTimeGridAsync(_data.AsSg(), Licence, new TimeGridPatch("Alt nume", null, null, null), "\"1\"", Ct);
        var duplicateYear = template("2026-2027");
        using var conflict = await _data.AsSg().PostAsJsonAsync("/api/v1/academic-years", duplicateYear, Ct);

        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await TotalEventsAsync()).Should().Be(before);

        static AcademicYearCreate template(string label)
        {
            var year = SRS_CAL_02_SemesterCreationTests.Year202627(label);
            return year with { Semesters = null };
        }
    }

    [Fact]
    public async Task D_28_a_week_mask_is_recorded_as_the_stored_bigint_not_as_the_clr_object()
    {
        var sg = _data.AsSg();
        using var response = await CalendarApiCalls.PutPeriodsAsync(
            sg,
            _semester.Id,
            [new DeliveryPeriodInput("M1", "Modulul 1", [1, 2, 3, 4, 5, 6]), new DeliveryPeriodInput("INT", "Intensiv", [1, 2, 3])],
            await CalendarApiCalls.PeriodsETagAsync(sg, _semester.Id, Ct),
            Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var correlation = Guid.ParseExact(response.Headers.GetValues(CorrelationHeader).Single(), "N");

        var masks = (await EventsAsync(correlation))
            .Where(e => e.Entity == "delivery_period")
            .Select(e => (e.Action, Mask: System.Text.Json.JsonElement.Parse(e.Diff!).GetProperty("week_mask")))
            .ToList();

        masks.Should().HaveCount(3, because: "M1 shrinks, INT is created and M2 is deleted");
        var update = masks.Single(m => m.Action == "update").Mask;
        update.GetProperty("old").GetInt64().Should().Be(0x7F);
        update.GetProperty("new").GetInt64().Should().Be(0x3F);
        masks.Single(m => m.Action == "create").Mask.GetProperty("new").GetInt64().Should().Be(0x7);
        masks.Single(m => m.Action == "delete").Mask.GetProperty("old").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Number);
    }

    private async Task<HttpResponseMessage> SendAsync(string route)
    {
        var sg = _data.AsSg();
        switch (route)
        {
            case "POST academic-years":
                {
                    var year = SRS_CAL_02_SemesterCreationTests.Year202627("2027-2028");
                    return await sg.PostAsJsonAsync("/api/v1/academic-years", year with { StartDate = new DateOnly(2027, 9, 28), EndDate = new DateOnly(2028, 9, 30), Semesters = year.Semesters!.Select(Shift).ToList() }, Ct);
                }

            case "POST semesters":
                {
                    var bare = await CalendarApiCalls.CreateYearAsync(sg, "2028-2029", new DateOnly(2028, 9, 28), new DateOnly(2029, 9, 30), null, Ct);
                    return await sg.PostAsJsonAsync("/api/v1/semesters", new SemesterCreate(bare.Id, 1, new DateOnly(2028, 9, 28), new DateOnly(2029, 1, 23), []), Ct);
                }

            case "PATCH semester":
                return await CalendarApiCalls.PatchSemesterAsync(sg, _semester.Id, new SemesterPatch("planning", null, null), await CalendarApiCalls.SemesterETagAsync(sg, _semester.Id, Ct), Ct);

            case "PUT weeks":
                {
                    var weeks = (await sg.GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{_semester.Id}/weeks", Ct))!;
                    return await CalendarApiCalls.PutWeeksAsync(sg, _semester.Id, weeks.Take(weeks.Length - 1).Select(w => w.Monday), await CalendarApiCalls.WeeksETagAsync(sg, _semester.Id, Ct), Ct);
                }

            case "PUT delivery-periods":
                return await CalendarApiCalls.PutPeriodsAsync(sg, _semester.Id, [new DeliveryPeriodInput("INT", "Intensiv", [1, 2, 3])], await CalendarApiCalls.PeriodsETagAsync(sg, _semester.Id, Ct), Ct);

            case "POST exception":
                return await PostExceptionAsync(sg);

            case "DELETE exception":
                {
                    var created = await PostExceptionAsync(sg);
                    created.StatusCode.Should().Be(HttpStatusCode.Created);
                    var id = (await created.Content.ReadFromJsonAsync<CalendarExceptionDto>(Ct))!.Id;
                    return await sg.DeleteAsync($"/api/v1/semesters/{_semester.Id}/exceptions/{id}", Ct);
                }

            case "PUT phases":
                return await CalendarApiCalls.PutPhasesAsync(sg, _semester.Id, Phases(), await CalendarApiCalls.PhasesETagAsync(sg, _semester.Id, Ct), Ct);

            case "POST time-grid":
                return await sg.PostAsJsonAsync(
                    "/api/v1/time-grids",
                    new TimeGridCreate("Grila de audit", 10, new Dictionary<string, DayWindowDto> { ["1"] = new("08:30", "19:20") }, ["08:30", "10:00"]),
                    Ct);

            case "PATCH time-grid":
                return await CalendarApiCalls.PatchTimeGridAsync(sg, Licence, new TimeGridPatch(null, null, null, ["08:30", "10:00"]), await CalendarApiCalls.TimeGridETagAsync(sg, Licence, Ct), Ct);

            default:
                throw new ArgumentOutOfRangeException(nameof(route), route, "Unknown write route.");
        }
    }

    private static SemesterCreateItem Shift(SemesterCreateItem item) =>
        item with
        {
            StartDate = item.StartDate.AddYears(1),
            EndDate = item.EndDate.AddYears(1),
            Vacations = [.. item.Vacations.Select(v => new DateRangeDto(v.First.AddYears(1), v.Last.AddYears(1)))],
        };

    private Task<HttpResponseMessage> PostExceptionAsync(HttpClient sg) =>
        sg.PostAsJsonAsync($"/api/v1/semesters/{_semester.Id}/exceptions", new CalendarExceptionCreate(new DateOnly(2026, 12, 1), "holiday", null, "Ziua Națională"), Ct);

    private static PlanningPhaseInput[] Phases() =>
    [
        new(0, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)),
        new(1, new DateOnly(2026, 7, 1), new DateOnly(2026, 8, 31)),
        new(2, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 14)),
        new(3, new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 27)),
        new(4, new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 5)),
        new(5, new DateOnly(2026, 10, 6), new DateOnly(2027, 2, 1)),
    ];

    private async Task<long> TotalEventsAsync()
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM audit_event");
    }

    private async Task<List<AuditRow>> EventsAsync(Guid correlation)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync(
            "SELECT entity, action, actor_id, semester_id, diff::text FROM audit_event WHERE correlation_id = $1 ORDER BY at, id", correlation);
        return [.. rows.Select(r => new AuditRow((string)r[0]!, (string)r[1]!, (Guid?)r[2], (Guid?)r[3], (string?)r[4]))];
    }

    private sealed record AuditRow(string Entity, string Action, Guid? Actor, Guid? SemesterId, string? Diff);
}
