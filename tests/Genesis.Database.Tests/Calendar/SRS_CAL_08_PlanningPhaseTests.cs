using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// SRS-CAL-08: the general secretariat sets the dates of the planning phases 0 to 5 of a semester in chronological order;
/// the phases never block an operation, so they stay editable after publication, and the current phase is answered through
/// <c>ISemesterCalendar</c> (D-24, UC-SG-01 6a).
/// </summary>
public sealed class SRS_CAL_08_PlanningPhaseTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private Guid _semesterId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(SRS_CAL_08_PlanningPhaseTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        _semesterId = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))![0].Id;
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task SRS_CAL_08_six_ordered_phases_are_saved_with_their_canonical_names_and_read_back()
    {
        var response = await PutAsync(Ordered(), await ETagAsync());

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var saved = (await response.Content.ReadFromJsonAsync<PlanningPhaseDto[]>(Ct))!;
        saved.Select(p => p.PhaseNo).Should().Equal(0, 1, 2, 3, 4, 5);
        saved.Select(p => p.Name).Should().Equal("Calendar & săli", "Date", "Cuplaje și ancore", "Generare", "Publicare", "Exploatare");
        saved[2].StartsOn.Should().Be(new DateOnly(2026, 9, 1));
        response.Headers.ETag.Should().NotBeNull();

        var read = (await _data.AsSg().GetFromJsonAsync<PlanningPhaseDto[]>($"/api/v1/semesters/{_semesterId}/phases", Ct))!;
        read.Should().BeEquivalentTo(saved, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task SRS_CAL_08_a_semester_without_phases_lists_an_empty_collection_with_an_entity_tag()
    {
        using var response = await _data.AsSg().GetAsync($"/api/v1/semesters/{_semesterId}/phases", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<PlanningPhaseDto[]>(Ct)).Should().BeEmpty();
        response.Headers.ETag.Should().NotBeNull();
    }

    [Fact]
    public async Task SRS_CAL_08_a_phase_that_starts_before_the_previous_one_is_422_naming_that_phase_and_nothing_is_saved()
    {
        var phases = Ordered().ToList();
        phases[3] = new PlanningPhaseInput(3, new DateOnly(2026, 8, 20), new DateOnly(2026, 9, 27));

        var response = await PutAsync(phases, await ETagAsync());

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Equal("phases[3]");
        problem.Errors["phases[3]"].Should().ContainSingle().Which.Should().Contain("Phase 3");
        (await _data.AsSg().GetFromJsonAsync<PlanningPhaseDto[]>($"/api/v1/semesters/{_semesterId}/phases", Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_CAL_08_a_phase_that_ends_before_the_previous_one_ends_is_422()
    {
        var phases = Ordered().ToList();
        phases[3] = new PlanningPhaseInput(3, new DateOnly(2026, 9, 15), new DateOnly(2026, 10, 10));

        var response = await PutAsync(phases, await ETagAsync());

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("phases[4]").And.NotContain("phases[3]");
    }

    [Fact]
    public async Task SRS_CAL_08_phases_may_touch_and_overlap_when_the_order_does_not_go_backwards()
    {
        var phases = Ordered().Select(p => p with { StartsOn = new DateOnly(2026, 9, 1), EndsOn = new DateOnly(2027, 2, 1) }).ToList();

        var response = await PutAsync(phases, await ETagAsync());

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task SRS_CAL_08_a_phase_that_ends_before_it_starts_is_422_naming_its_entry()
    {
        var phases = Ordered().ToList();
        phases[1] = new PlanningPhaseInput(1, new DateOnly(2026, 8, 31), new DateOnly(2026, 7, 1));

        var response = await PutAsync(phases, await ETagAsync());

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain("phases[1]");
    }

    [Fact]
    public async Task SRS_CAL_08_five_phases_a_duplicate_number_and_a_number_outside_0_to_5_are_422()
    {
        var etag = await ETagAsync();
        var five = Ordered().Take(5);
        var duplicate = Ordered().Take(5).Append(Ordered()[4]).ToList();
        var outside = Ordered().Take(5).Append(new PlanningPhaseInput(6, new DateOnly(2027, 2, 2), new DateOnly(2027, 2, 3))).ToList();

        (await CalendarApiCalls.ExpectProblemAsync(await PutAsync(five, etag), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct))
            .Errors!.Keys.Should().Contain("phases");
        (await CalendarApiCalls.ExpectProblemAsync(await PutAsync(duplicate, etag), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct))
            .Errors!.Keys.Should().Contain("phases[5].phaseNo");
        (await CalendarApiCalls.ExpectProblemAsync(await PutAsync(outside, etag), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct))
            .Errors!.Keys.Should().Contain("phases[5].phaseNo");
    }

    [Fact]
    public async Task SRS_CAL_08_six_phases_without_dates_are_400_request_malformed_and_nothing_is_saved()
    {
        // Every member is required: the dates are never defaulted to 0001-01-01.
        const string json = """[{"phaseNo":0},{"phaseNo":1},{"phaseNo":2},{"phaseNo":3},{"phaseNo":4},{"phaseNo":5}]""";
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/semesters/{_semesterId}/phases")
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("If-Match", await ETagAsync());

        using var response = await _data.AsSg().SendAsync(request, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
        (await _data.AsSg().GetFromJsonAsync<PlanningPhaseDto[]>($"/api/v1/semesters/{_semesterId}/phases", Ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_CAL_08_a_phase_dated_outside_the_calendar_bounds_is_422_naming_its_entry()
    {
        var phases = Ordered().ToList();
        phases[0] = new PlanningPhaseInput(0, DateOnly.MinValue, DateOnly.MinValue);
        phases[1] = new PlanningPhaseInput(1, DateOnly.MinValue, new DateOnly(2026, 8, 31));

        var response = await PutAsync(phases, await ETagAsync());

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain(["phases[0]", "phases[1]"]);
    }

    [Fact]
    public async Task SRS_CAL_08_the_phases_stay_editable_after_a_timetable_is_published()
    {
        await _data.PublishTimetableVersionAsync(_semesterId);
        (await PutAsync(Ordered(), await ETagAsync())).StatusCode.Should().Be(HttpStatusCode.OK);

        var moved = Ordered().Select(p => p.PhaseNo == 5 ? p with { EndsOn = new DateOnly(2027, 2, 15) } : p).ToList();
        var response = await PutAsync(moved, await ETagAsync());

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<PlanningPhaseDto[]>(Ct))![5].EndsOn.Should().Be(new DateOnly(2027, 2, 15));
    }

    [Fact]
    public async Task SRS_CAL_08_CurrentPhase_answers_the_phase_containing_the_date_through_ISemesterCalendar()
    {
        (await PutAsync(Ordered(), await ETagAsync())).StatusCode.Should().Be(HttpStatusCode.OK);

        var unitOfWork = _data.Factory.Services.GetRequiredService<IUnitOfWork>();
        var caller = new FixedCaller(_data.Actor, "general_secretariat");
        var view = (await new SemesterCalendar(new CalendarReadScope(unitOfWork, caller), new SemesterCalendarReader(new CalendarAccess(caller))).GetAsync(_semesterId, Ct))!;

        view.CurrentPhase(new DateOnly(2026, 9, 10)).Should().Be(2);
        view.CurrentPhase(new DateOnly(2026, 6, 1)).Should().Be(0);
        view.CurrentPhase(new DateOnly(2026, 11, 3)).Should().Be(5);
        view.CurrentPhase(new DateOnly(2026, 5, 31)).Should().BeNull(because: "before phase 0");
    }

    [Fact]
    public async Task SRS_CAL_08_CurrentPhase_answers_the_highest_phase_on_a_day_where_windows_overlap()
    {
        var phases = Ordered();
        phases[3] = new PlanningPhaseInput(3, new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 27));
        (await PutAsync(phases, await ETagAsync())).StatusCode.Should().Be(HttpStatusCode.OK);

        var unitOfWork = _data.Factory.Services.GetRequiredService<IUnitOfWork>();
        var caller = new FixedCaller(_data.Actor, "general_secretariat");
        var view = (await new SemesterCalendar(new CalendarReadScope(unitOfWork, caller), new SemesterCalendarReader(new CalendarAccess(caller))).GetAsync(_semesterId, Ct))!;

        view.CurrentPhase(new DateOnly(2026, 9, 12)).Should().Be(3, because: "phase 3 has opened while phase 2 is still running");
        view.CurrentPhase(new DateOnly(2026, 9, 9)).Should().Be(2);
    }

    [Fact]
    public async Task SRS_CAL_08_a_missing_If_Match_is_428_and_a_stale_one_is_412_with_the_current_tag()
    {
        var missing = await PutAsync(Ordered(), null);
        await CalendarApiCalls.ExpectProblemAsync(missing, HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);

        var stale = await PutAsync(Ordered(), await ETagAsync());
        stale.StatusCode.Should().Be(HttpStatusCode.OK);
        var again = await PutAsync(Ordered(), "\"stale\"");
        await CalendarApiCalls.ExpectProblemAsync(again, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        again.Headers.ETag!.Tag.Should().Be(await ETagAsync());
    }

    [Fact]
    public async Task SRS_CAL_08_a_user_without_roles_is_403_on_put_and_404_on_reading_a_setup_semester()
    {
        var plain = _data.AsUserWithoutRoles();
        var put = await CalendarApiCalls.PutPhasesAsync(plain, _semesterId, Ordered(), "\"x\"", Ct);
        using var read = await plain.GetAsync($"/api/v1/semesters/{_semesterId}/phases", Ct);

        put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_CAL_08_an_unknown_semester_is_404()
    {
        using var response = await _data.AsSg().GetAsync($"/api/v1/semesters/{Guid.NewGuid()}/phases", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_CAL_08_the_first_save_audits_six_creates_and_an_unchanged_save_audits_nothing()
    {
        (await PutAsync(Ordered(), await ETagAsync())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync("create")).Should().Be(6);

        (await PutAsync(Ordered(), await ETagAsync())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync("update")).Should().Be(0);

        var moved = Ordered().Select(p => p.PhaseNo == 5 ? p with { EndsOn = new DateOnly(2027, 2, 15) } : p).ToList();
        (await PutAsync(moved, await ETagAsync())).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditCountAsync("update")).Should().Be(1);
    }

    private static List<PlanningPhaseInput> Ordered() =>
    [
        new(0, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)),
        new(1, new DateOnly(2026, 7, 1), new DateOnly(2026, 8, 31)),
        new(2, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 14)),
        new(3, new DateOnly(2026, 9, 15), new DateOnly(2026, 9, 27)),
        new(4, new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 5)),
        new(5, new DateOnly(2026, 10, 6), new DateOnly(2027, 2, 1)),
    ];

    private Task<string> ETagAsync() => CalendarApiCalls.PhasesETagAsync(_data.AsSg(), _semesterId, Ct);

    private Task<HttpResponseMessage> PutAsync(IEnumerable<PlanningPhaseInput> phases, string? ifMatch) =>
        CalendarApiCalls.PutPhasesAsync(_data.AsSg(), _semesterId, phases, ifMatch, Ct);

    private async Task<long> AuditCountAsync(string action)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM audit_event WHERE entity = 'planning_phase' AND semester_id = $1 AND action = $2", _semesterId, action);
    }
}
