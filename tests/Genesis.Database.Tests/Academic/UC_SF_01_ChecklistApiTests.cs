using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Contracts.Availability;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Rules;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// UC-SF-01, SRS-ACA-05 and SRS-RUL-06: the onboarding checklist of a faculty counts the six steps through the public ports of the
/// modules that own the data, shows hard contradictions to every faculty they involve, and is for the secretariat of that faculty
/// and the general level only.
/// </summary>
public sealed class UC_SF_01_ChecklistApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private RuleTestData _rules = null!;
    private OfferingTestData _offerings = null!;

    public async ValueTask InitializeAsync()
    {
        _rules = await RuleTestData.CreateAsync(fixture, nameof(UC_SF_01_ChecklistApiTests));
        _offerings = new OfferingTestData(_rules.Academic);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _rules.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AcademicTestData Academic => _rules.Academic;

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid faculty, string query) =>
        client.GetAsync($"/api/v1/faculties/{faculty}/checklist{query}", Ct);

    private async Task<OnboardingChecklistDto> ChecklistAsync(HttpClient client, Guid faculty)
    {
        using var response = await GetAsync(client, faculty, $"?semester={_rules.Semester}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<OnboardingChecklistDto>(Ct))!;
    }

    private static OnboardingStepDto Step(OnboardingChecklistDto checklist, string key) => checklist.Steps.Single(s => s.Key == key);

    private static (string Status, int Done, int Total, int Issues) Of(OnboardingStepDto step) => (step.Status, step.Done, step.Total, step.Issues);

    [Fact]
    public async Task UC_SF_01_a_faculty_with_nothing_has_six_missing_steps_with_zero_counts()
    {
        var (faculty, _) = await Academic.CreateFacultyAsync();

        var checklist = await ChecklistAsync(_rules.Sg(), faculty.Id);

        checklist.Should().Match<OnboardingChecklistDto>(c => c.FacultyId == faculty.Id && c.SemesterId == _rules.Semester);
        checklist.Steps.Select(s => s.Key).Should().Equal("programs", "groups", "plans", "teachers", "availability", "rules");
        checklist.Steps.Should().OnlyContain(s => s.Status == "missing" && s.Done == 0 && s.Total == 0 && s.Issues == 0);
    }

    [Fact]
    public async Task UC_SF_01_programmes_and_groups_are_done_while_plans_are_still_missing_and_an_ambiguous_pattern_makes_them_incomplete()
    {
        var (faculty, _) = await Academic.CreateFacultyAsync();
        var (program, _) = await Academic.CreateProgramAsync(faculty.Id);
        await Academic.CreateGroupAsync(program.Id, "year", size: 30);
        var (bare, _) = await Academic.CreateProgramAsync(faculty.Id);

        var started = await ChecklistAsync(Academic.Sf(faculty.Id), faculty.Id);
        Of(Step(started, "programs")).Should().Be(("done", 2, 2, 0));
        Of(Step(started, "groups")).Should().Be(("incomplete", 1, 2, 0), because: "one of the two programmes has no groups yet");
        Of(Step(started, "plans")).Should().Be(("missing", 0, 0, 0));

        await Academic.CreateGroupAsync(bare.Id, "year", size: 20);
        Of(Step(await ChecklistAsync(Academic.Sf(faculty.Id), faculty.Id), "groups")).Should().Be(("done", 2, 2, 0));

        var before = Step(await ChecklistAsync(Academic.Sf(Academic.F1), Academic.F1), "plans");
        var offered = await _offerings.OfferLectureAsync("CHK1", 1);
        var settled = Step(await ChecklistAsync(Academic.Sf(Academic.F1), Academic.F1), "plans");
        (settled.Status, settled.Total - before.Total, settled.Issues).Should().Be(("done", 1, 0));

        await OfferingTestData.UpdateAsync(Academic.Sf(Academic.F1), offered.Offering, offered.Lecture.Id, new ComponentUpdate(TotalSessions: 10), offered.ETag);
        var ambiguous = Step(await ChecklistAsync(Academic.Sf(Academic.F1), Academic.F1), "plans");
        (ambiguous.Status, ambiguous.Issues, ambiguous.Done, ambiguous.Total).Should().Be(("incomplete", 1, ambiguous.Total - 1, ambiguous.Total));
    }

    [Fact]
    public async Task UC_SF_01_three_teachers_with_one_availability_are_done_and_incomplete_one_of_three()
    {
        var (faculty, _) = await Academic.CreateFacultyAsync();
        var teachers = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            teachers.Add((await _rules.Availability.CreateTeacherAsync(faculty.Id)).Teacher.Id);
        }

        using var put = await _rules.Availability.PutAvailabilityAsync(
            Academic.Sf(faculty.Id), teachers[0], [new AvailabilityIntervalDto(1, "10:00", "12:00", "unavailable")]);
        put.StatusCode.Should().Be(HttpStatusCode.OK, because: await put.Content.ReadAsStringAsync(Ct));

        var checklist = await ChecklistAsync(Academic.Sf(faculty.Id), faculty.Id);

        Of(Step(checklist, "teachers")).Should().Be(("done", 3, 3, 0));
        Of(Step(checklist, "availability")).Should().Be(("incomplete", 1, 3, 0));
    }

    [Fact]
    public async Task UC_SF_01_a_hard_contradiction_makes_the_rules_step_incomplete_for_both_faculties_it_involves()
    {
        var teacher = await _rules.TeacherOfAsync(_rules.F1, _rules.F2);
        var other = await ChecklistAsync(Academic.Sf(_rules.F2), _rules.F2);
        Of(Step(other, "rules")).Should().Be(("missing", 0, 0, 0));

        await RuleTestData.AddAsync(Academic.Sf(_rules.F1), _rules.Body("teacher", teacher, "fixed_day", """{"days":[1]}"""));
        Of(Step(await ChecklistAsync(Academic.Sf(_rules.F1), _rules.F1), "rules")).Should().Be(("done", 1, 1, 0));

        await RuleTestData.AddAsync(Academic.Sf(_rules.F2), _rules.Body("teacher", teacher, "day_off", """{"day":1}"""));

        Of(Step(await ChecklistAsync(Academic.Sf(_rules.F1), _rules.F1), "rules")).Should().Be(("incomplete", 1, 1, 1));
        Of(Step(await ChecklistAsync(Academic.Sf(_rules.F2), _rules.F2), "rules")).Should().Be(("incomplete", 1, 1, 1));
    }

    [Fact]
    public async Task UC_SF_01_the_secretariat_of_another_faculty_and_the_dean_office_are_refused_and_the_general_secretariat_reads()
    {
        var path = $"?semester={_rules.Semester}";

        (await GetAsync(Academic.Sf(_rules.F2), _rules.F1, path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync(Academic.Dean(_rules.F1), _rules.F1, path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync(Academic.Data.AsTeacher(), _rules.F1, path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync(Academic.Data.Anonymous(), _rules.F1, path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await GetAsync(Academic.Sf(_rules.F1), _rules.F1, path)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetAsync(_rules.Sg(), _rules.F1, path)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetAsync(Academic.Data.AsAdmin(), _rules.F1, path)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UC_SF_01_the_semester_is_required_and_must_exist_and_an_unknown_faculty_is_not_found()
    {
        (await GetAsync(_rules.Sg(), _rules.F1, string.Empty)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await GetAsync(_rules.Sg(), _rules.F1, $"?semester={Guid.CreateVersion7()}")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await GetAsync(_rules.Sg(), Guid.CreateVersion7(), $"?semester={_rules.Semester}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UC_SF_01_the_checklist_answers_304_to_its_own_tag_until_something_changes()
    {
        var client = Academic.Sf(_rules.F1);
        using var first = await GetAsync(client, _rules.F1, $"?semester={_rules.Semester}");
        var tag = first.Headers.ETag!.Tag;

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/faculties/{_rules.F1}/checklist?semester={_rules.Semester}");
        request.Headers.TryAddWithoutValidation("If-None-Match", tag);
        using var again = await client.SendAsync(request, Ct);
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);

        await _rules.Availability.CreateTeacherAsync(_rules.F1);
        using var changed = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/faculties/{_rules.F1}/checklist?semester={_rules.Semester}");
        changed.Headers.TryAddWithoutValidation("If-None-Match", tag);
        using var fresh = await client.SendAsync(changed, Ct);
        fresh.StatusCode.Should().Be(HttpStatusCode.OK);
        fresh.Headers.ETag!.Tag.Should().NotBe(tag);
    }
}
