using System.Net;
using System.Text.Json;
using Genesis.Contracts.Rules;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Availability;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Rules;

/// <summary>
/// The Availability test host with the helpers the rule tests share: teachers affiliated with several faculties, rules created
/// through the API, the list of rules as a client reads it, and sections of a biweekly component for <c>alternate_with</c>.
/// </summary>
public sealed class RuleTestData : IAsyncDisposable
{
    private bool _fullPeriodAdded;

    private RuleTestData(AvailabilityTestData availability) => Availability = availability;

    public AvailabilityTestData Availability { get; }

    public AcademicTestData Academic => Availability.Academic;

    public Guid F1 => Availability.F1;

    public Guid F2 => Availability.F2;

    /// <summary>The scenario's open semester.</summary>
    public Guid Semester => Availability.Semester;

    public Guid ArchivedSemester => Availability.ArchivedSemester;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<RuleTestData> CreateAsync(PostgresFixture fixture, string name) =>
        new(await AvailabilityTestData.CreateAsync(fixture, name));

    public HttpClient Sf(params Guid[] faculties) => Availability.Sf(faculties);

    public HttpClient Sg() => Availability.Sg();

    public static JsonElement P(string json) => JsonElement.Parse(json);

    /// <summary>A body of <c>POST /rules</c> for the open semester.</summary>
    public RuleCreate Body(string kind, Guid target, string type, string parameters, Guid? owner = null, string? strength = null, int? weight = null, Guid? semester = null) =>
        new(semester ?? Semester, kind, target, type, P(parameters), owner, strength, weight);

    /// <summary>A teacher whose primary faculty is the first one and who is affiliated with the others.</summary>
    public async Task<Guid> TeacherOfAsync(params Guid[] faculties)
    {
        var (teacher, _) = await Availability.CreateTeacherAsync(faculties[0]);
        foreach (var faculty in faculties.Skip(1))
        {
            await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
            await s.ExecAsync("INSERT INTO teacher_faculty_assignment (teacher_id, faculty_id, role) VALUES ($1, $2, 'associate')", teacher.Id, faculty);
            await s.CommitAsync();
        }

        return teacher.Id;
    }

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, RuleCreate body) =>
        AcademicTestData.SendAsync(client, HttpMethod.Post, "/api/v1/rules", body);

    /// <summary>Creates a rule and returns the 201 answer with the tag of the row.</summary>
    public static async Task<(RuleWriteResultDto Result, string ETag)> AddAsync(HttpClient client, RuleCreate body)
    {
        using var response = await PostAsync(client, body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        return (await AcademicTestData.ReadAsync<RuleWriteResultDto>(response), AcademicTestData.TagOf(response));
    }

    public static Task<HttpResponseMessage> PatchAsync(HttpClient client, Guid id, RulePatch body, string? ifMatch) =>
        AcademicTestData.SendAsync(client, HttpMethod.Patch, $"/api/v1/rules/{id}", body, ifMatch);

    public static Task<HttpResponseMessage> DeleteAsync(HttpClient client, Guid id, string? ifMatch) =>
        AcademicTestData.SendAsync(client, HttpMethod.Delete, $"/api/v1/rules/{id}", ifMatch: ifMatch);

    public static async Task<(RuleListDto List, string ETag)> ListAsync(HttpClient client, Guid semester, string extra = "")
    {
        using var response = await AcademicTestData.SendAsync(client, HttpMethod.Get, $"/api/v1/rules?semester={semester}{extra}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await AcademicTestData.ReadAsync<RuleListDto>(response), AcademicTestData.TagOf(response));
    }

    public static async Task<(RuleDto Rule, string ETag)> GetAsync(HttpClient client, Guid id)
    {
        using var response = await AcademicTestData.SendAsync(client, HttpMethod.Get, $"/api/v1/rules/{id}");
        return (await AcademicTestData.ReadAsync<RuleDto>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>Offers a lecture in a new programme of faculty 1 and adds two more sections to it; the policy of the component is as given.</summary>
    public async Task<(Guid Component, Guid[] Sections)> BiweeklySectionsAsync(string code, string policy = "biweekly")
    {
        var offerings = new OfferingTestData(Academic);
        if (!_fullPeriodAdded)
        {
            await offerings.AddFullPeriodAsync();
            _fullPeriodAdded = true;
        }

        var lecture = await offerings.OfferLectureAsync(code, 2);
        var component = lecture.Lecture.Id;
        var sections = new List<Guid>();
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        foreach (var label in new[] { "Alt-A", "Alt-B" })
        {
            var id = Guid.CreateVersion7();
            await s.ExecAsync(
                "INSERT INTO component_section (id, component_id, scheduling_faculty_id, label, expected_size) VALUES ($1, $2, $3, $4, 10)",
                id,
                component,
                F1,
                label);
            sections.Add(id);
        }

        if (policy != "derived")
        {
            await s.ExecAsync("UPDATE offering_component SET recurrence_policy = $2 WHERE id = $1", component, policy);
        }

        await s.CommitAsync();
        return (component, [.. sections]);
    }

    public async Task<long> RuleCountAsync()
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM scheduling_rule");
    }

    public async ValueTask DisposeAsync() => await Availability.DisposeAsync();
}
