using System.Net;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// TC-102 (a) and (b): a planning semester enters teaching only through the date-driven command, at local midnight of the
/// institution's time zone, and the API only opens a semester for planning and moves its dates (D-20, D-25, F-16).
/// </summary>
public sealed class TC102_SemesterLifecycleTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly SemesterOneStart = new(2026, 9, 28);

    private CalendarTestData _data = null!;
    private SemesterDto _first = null!;
    private SemesterDto _second = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(TC102_SemesterLifecycleTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        var semesters = await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct);
        _first = semesters![0];
        _second = semesters[1];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task TC_102_a_a_planning_semester_does_not_advance_one_second_before_its_local_start()
    {
        await OpenForPlanningAsync(_second);

        var at = new DateTimeOffset(2027, 2, 21, 21, 59, 59, TimeSpan.Zero);
        (await AdvanceAsync(at)).Should().Be(0);
        (await StatusAsync(_second)).Should().Be("planning");
    }

    [Fact]
    public async Task TC_102_a_it_advances_at_local_midnight_and_a_second_run_changes_nothing()
    {
        await OpenForPlanningAsync(_second);

        var at = new DateTimeOffset(2027, 2, 21, 22, 0, 0, TimeSpan.Zero);
        (await AdvanceAsync(at)).Should().Be(1);
        (await StatusAsync(_second)).Should().Be("teaching");
        (await AdvanceAsync(at)).Should().Be(0, because: "a semester already in teaching is not advanced again");
    }

    [Fact]
    public async Task TC_102_a_summer_time_moves_the_boundary_to_21_00_utc()
    {
        var year = await CalendarApiCalls.CreateYearAsync(
            _data.AsSg(),
            "2027-2028",
            new DateOnly(2027, 10, 4),
            new DateOnly(2028, 9, 30),
            [new SemesterCreateItem(1, new DateOnly(2027, 10, 4), new DateOnly(2028, 1, 23), [])],
            Ct);
        var semester = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={year.Id}", Ct))![0];
        await OpenForPlanningAsync(semester);

        var at = new DateTimeOffset(2027, 10, 3, 20, 59, 59, TimeSpan.Zero);
        (await AdvanceAsync(at)).Should().Be(0);

        at = new DateTimeOffset(2027, 10, 3, 21, 0, 0, TimeSpan.Zero);
        (await AdvanceAsync(at)).Should().Be(1);
        (await StatusAsync(semester)).Should().Be("teaching");
    }

    [Fact]
    public async Task TC_102_a_setup_and_archived_semesters_never_advance()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("UPDATE semester SET status = 'archived', archived_at = now() WHERE id = $1", _first.Id);
            await s.CommitAsync();
        }

        var at = new DateTimeOffset(2028, 1, 1, 0, 0, 0, TimeSpan.Zero);
        (await AdvanceAsync(at)).Should().Be(0);
        (await StatusAsync(_first)).Should().Be("archived");
        (await StatusAsync(_second)).Should().Be("setup");
    }

    [Fact]
    public async Task TC_102_a_the_transition_is_audited_with_a_system_actor_and_the_semester()
    {
        await OpenForPlanningAsync(_second);
        var at = new DateTimeOffset(2027, 2, 22, 12, 0, 0, TimeSpan.Zero);
        await AdvanceAsync(at);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync(
            "SELECT actor_kind, actor_id, context, semester_id, diff::text FROM audit_event WHERE entity = 'semester' AND entity_id = $1 AND actor_kind = 'system'",
            _second.Id);
        rows.Should().ContainSingle();
        rows[0][1].Should().BeNull();
        rows[0][2].Should().Be("system_job");
        rows[0][3].Should().Be(_second.Id);
        ((string)rows[0][4]!).Should().Contain("teaching");
    }

    [Fact]
    public async Task TC_102_b_teaching_cannot_be_requested_from_planning()
    {
        await OpenForPlanningAsync(_second);

        var response = await PatchAsync(_second, new { status = "teaching" });

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.invalid_transition", Ct);
        (await StatusAsync(_second)).Should().Be("planning");
    }

    [Fact]
    public async Task TC_102_b_setup_to_planning_is_accepted_and_returns_a_new_etag()
    {
        var before = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _second.Id, Ct);

        var response = await PatchAsync(_second, new { status = "planning" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<SemesterDto>(Ct))!.Status.Should().Be("planning");
        response.Headers.ETag!.Tag.Should().NotBe(before);
        response.Headers.ETag.Tag.Should().Be(await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _second.Id, Ct));
    }

    [Theory]
    [InlineData("setup")]
    [InlineData("archived")]
    public async Task TC_102_b_planning_cannot_go_back_to_setup_or_on_to_archived(string target)
    {
        await OpenForPlanningAsync(_second);

        var response = await PatchAsync(_second, new { status = target });

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.invalid_transition", Ct);
    }

    [Fact]
    public async Task TC_102_b_a_status_that_is_not_a_status_is_422()
    {
        var response = await PatchAsync(_second, new { status = "draft" });

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task TC_102_b_an_archived_semester_refuses_any_change()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("UPDATE semester SET status = 'archived', archived_at = now() WHERE id = $1", _first.Id);
            await s.CommitAsync();
        }

        var response = await PatchAsync(_first, new { endDate = "2027-01-22" });

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester_archived", Ct);
    }

    [Fact]
    public async Task TC_102_b_without_if_match_the_patch_is_428()
    {
        using var response = await CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), _second.Id, new { status = "planning" }, null, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        (await StatusAsync(_second)).Should().Be("setup");
    }

    [Fact]
    public async Task TC_102_b_the_tag_of_a_sibling_semester_created_in_the_same_transaction_does_not_match()
    {
        var sg = _data.AsSg();
        var firstTag = await CalendarApiCalls.SemesterETagAsync(sg, _first.Id, Ct);
        firstTag.Should().NotBe(await CalendarApiCalls.SemesterETagAsync(sg, _second.Id, Ct));
        (await CalendarApiCalls.WeeksETagAsync(sg, _first.Id, Ct)).Should().NotBe(await CalendarApiCalls.WeeksETagAsync(sg, _second.Id, Ct));

        using var response = await CalendarApiCalls.PatchSemesterAsync(sg, _second.Id, new { status = "planning" }, firstTag, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
    }

    [Fact]
    public async Task TC_102_b_an_unparseable_if_match_is_400_not_428()
    {
        using var response = await CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), _second.Id, new { status = "planning" }, "42", Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
        (await StatusAsync(_second)).Should().Be("setup");
    }

    [Fact]
    public async Task TC_102_b_if_match_star_matches_the_existing_semester()
    {
        using var response = await CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), _second.Id, new { status = "planning" }, "*", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await StatusAsync(_second)).Should().Be("planning");
    }

    [Fact]
    public async Task TC_102_b_a_stale_if_match_is_412_and_carries_the_current_etag()
    {
        var stale = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _second.Id, Ct);
        (await PatchAsync(_second, new { status = "planning" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var current = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _second.Id, Ct);

        using var response = await CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), _second.Id, new { endDate = "2027-06-05" }, stale, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.PreconditionFailed, "concurrency.precondition_failed", Ct);
        response.Headers.ETag!.Tag.Should().Be(current);
    }

    [Theory]
    [InlineData("endDate", "2027-01-24")]
    [InlineData("endDate", "2027-01-18")]
    [InlineData("startDate", "2026-10-04")]
    [InlineData("startDate", "2026-09-29")]
    public async Task TC_102_b_a_date_change_is_accepted_while_every_week_still_touches_the_semester(string member, string value)
    {
        var before = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _first.Id, Ct);

        var response = await PatchAsync(_first, new Dictionary<string, string> { [member] = value });

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        var dto = (await response.Content.ReadFromJsonAsync<SemesterDto>(Ct))!;
        (member == "endDate" ? dto.EndDate : dto.StartDate).Should().Be(DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
        response.Headers.ETag!.Tag.Should().NotBe(before);
    }

    [Fact]
    public async Task TC_102_b_an_end_date_before_the_last_week_starts_is_422_naming_week_14()
    {
        var response = await PatchAsync(_first, new { endDate = "2027-01-17" });

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!["endDate"].Should().ContainSingle().Which.Should().Contain("week 14");
    }

    [Fact]
    public async Task TC_102_b_a_start_date_after_the_first_week_ends_is_422()
    {
        var response = await PatchAsync(_first, new { startDate = "2026-10-05" });

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!["startDate"].Should().ContainSingle().Which.Should().Contain("week 1");
    }

    [Fact]
    public async Task TC_102_b_dates_outside_the_academic_year_or_reversed_are_422()
    {
        var outside = await PatchAsync(_first, new { endDate = "2027-10-01" });
        var reversed = await PatchAsync(_first, new { startDate = "2027-02-01" });

        await CalendarApiCalls.ExpectProblemAsync(outside, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        await CalendarApiCalls.ExpectProblemAsync(reversed, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task TC_102_b_a_user_without_roles_is_403_on_planning_and_on_setup_semesters()
    {
        await OpenForPlanningAsync(_second);
        var etag = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _second.Id, Ct);

        using var onPlanning = await CalendarApiCalls.PatchSemesterAsync(_data.AsUserWithoutRoles(), _second.Id, new { endDate = "2027-06-05" }, etag, Ct);
        using var onSetup = await CalendarApiCalls.PatchSemesterAsync(_data.AsUserWithoutRoles(), _first.Id, new { endDate = "2027-01-22" }, "\"1\"", Ct);

        onPlanning.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        onSetup.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: "the calendar.write policy is evaluated before the visibility of a setup semester");
    }

    [Fact]
    public async Task TC_102_b_an_unknown_semester_is_404()
    {
        using var response = await CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), Guid.CreateVersion7(), new { status = "planning" }, "\"1\"", Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.NotFound, "resource.not_found", Ct);
    }

    [Fact]
    public void TC_102_a_the_module_has_no_background_service()
    {
        typeof(SemesterLifecycle).Assembly.GetTypes()
            .Where(t => t.Namespace?.StartsWith("Genesis.Api.Modules.Calendar", StringComparison.Ordinal) == true)
            .Should().NotContain(t => typeof(Microsoft.Extensions.Hosting.IHostedService).IsAssignableFrom(t));
    }

    private async Task<int> AdvanceAsync(DateTimeOffset at)
    {
        await using var scope = _data.Factory.Services.CreateAsyncScope();
        var run = await scope.ServiceProvider.GetRequiredService<SemesterLifecycle>().AdvanceDueSemesters(new FakeTimeProvider(at), Ct);
        run.Busy.Should().BeEmpty(because: "no other transaction holds a semester lock here");
        return run.Advanced;
    }

    private async Task OpenForPlanningAsync(SemesterDto semester)
    {
        var response = await PatchAsync(semester, new { status = "planning" });
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<HttpResponseMessage> PatchAsync(SemesterDto semester, object body)
    {
        var client = _data.AsSg();
        var etag = await CalendarApiCalls.SemesterETagAsync(client, semester.Id, Ct);
        return await CalendarApiCalls.PatchSemesterAsync(client, semester.Id, body, etag, Ct);
    }

    private async Task<string> StatusAsync(SemesterDto semester) =>
        (await _data.AsSg().GetFromJsonAsync<SemesterDto>($"/api/v1/semesters/{semester.Id}", Ct))!.Status;
}
