using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>What the section tests add to the offering data set: teachers and their affiliations, audiences of other faculties, rooms, and the sections endpoints.</summary>
public sealed class SectionTestData(OfferingTestData offerings)
{
    public OfferingTestData Offerings { get; } = offerings;

    public AcademicTestData Academic => Offerings.Academic;

    /// <summary>A teacher whose primary faculty is <paramref name="faculty"/>; their e-mail address is distinct and fictitious.</summary>
    public async Task<Guid> AddTeacherAsync(Guid faculty, bool active = true)
    {
        var id = Guid.CreateVersion7();
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO teacher (id, full_name, email, primary_faculty_id, employment, is_active) VALUES ($1, $2, $3, $4, 'tenured', $5)",
            id,
            "Profesor " + id.ToString("N")[^6..],
            $"t{id:N}@ura.example",
            faculty,
            active);
        await s.CommitAsync();
        return id;
    }

    public async Task AffiliateAsync(Guid teacher, Guid faculty)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync("INSERT INTO teacher_faculty_assignment (teacher_id, faculty_id, role) VALUES ($1, $2, 'associate')", teacher, faculty);
        await s.CommitAsync();
    }

    /// <summary>Adds a group of another faculty's program to the audience of the offering, as an accepted cross-faculty joint offering.</summary>
    public async Task<Guid> AddAudienceOfFacultyAsync(Guid offering, Guid faculty, string status = "accepted")
    {
        var (program, _) = await Academic.CreateProgramAsync(faculty);
        var (group, _) = await Academic.CreateGroupAsync(program.Id, "year", size: 30);
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO offering_audience (offering_id, student_group_id, is_primary, joint_type, status, decided_at) VALUES ($1, $2, false, 'cross_faculty', $3, CASE WHEN $3 = 'proposed' THEN NULL ELSE now() END)",
            offering,
            group.Id,
            status);
        await s.CommitAsync();
        return group.Id;
    }

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid offering, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, HttpMethod.Get, $"/api/v1/offerings/{offering}/sections", ifNoneMatch: ifNoneMatch);

    public static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid offering, IEnumerable<SectionInput> body, string? ifMatch) =>
        AcademicTestData.SendAsync(client, HttpMethod.Put, $"/api/v1/offerings/{offering}/sections", body, ifMatch);

    /// <summary>The sections and the tag of a 200 answer to <see cref="GetAsync"/>.</summary>
    public static async Task<(SectionDto[] Sections, string ETag)> ReadAsync(HttpClient client, Guid offering)
    {
        using var response = await GetAsync(client, offering);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await AcademicTestData.ReadAsync<SectionDto[]>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>The sections and the new tag of a 200 answer to <see cref="PutAsync"/>.</summary>
    public static async Task<(SectionDto[] Sections, string ETag)> ReplaceAsync(HttpClient client, Guid offering, IEnumerable<SectionInput> body, string ifMatch)
    {
        using var response = await PutAsync(client, offering, body, ifMatch);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await AcademicTestData.ReadAsync<SectionDto[]>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>The section as a request describes it, with the given teachers.</summary>
    public static SectionInput Input(SectionDto section, Guid? schedulingFaculty = null, params SectionTeacherInput[] teachers) =>
        new(section.ComponentId, section.Label, section.ExpectedSize, schedulingFaculty, section.GroupIds, teachers);

    public static SectionTeacherInput AsMain(Guid teacher) => new(teacher, "main");

    public static SectionTeacherInput AsAssistant(Guid teacher) => new(teacher, "assistant");

    public async Task<long> SectionCountAsync(Guid component)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM component_section WHERE component_id = $1", component);
    }

    public async Task<long> AuditCountAsync(string entity, Guid entityId)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM audit_event WHERE entity = $1 AND entity_id = $2", entity, entityId);
    }
}
