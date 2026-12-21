using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>The nodes of the group tree <see cref="OfferingTestData.NewTreeAsync"/> writes: Y1 → SA → (GA1 → S11, S12; GA2).</summary>
public sealed record TreeIds(Guid Year, Guid Series, Guid GroupA1, Guid GroupA2, Guid SubA11, Guid SubA12);

/// <summary>
/// What the offering tests add to the Academic data set: the FULL delivery period the scenario's semester lacks, a group tree of 54
/// students, courses with chosen weekly hours, and readers for what the generation wrote.
/// </summary>
public sealed class OfferingTestData
{
    public OfferingTestData(AcademicTestData academic) => Academic = academic;

    public AcademicTestData Academic { get; }

    public Guid Semester => Academic.Scenario.OpenSemester;

    /// <summary>The 14-week FULL period of the scenario's semester (the scenario has only M1).</summary>
    public async Task<Guid> AddFullPeriodAsync()
    {
        var id = Guid.CreateVersion7();
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO delivery_period (id, semester_id, code, label, first_week, last_week, week_mask, is_default) VALUES ($1, $2, 'FULL', 'Full semester', 1, 14, 16383, true)",
            id,
            Semester);
        await s.CommitAsync();
        return id;
    }

    /// <summary>Writes Y1 → SA → (GA1 → S11 15, S12 15; GA2 24) for the program in the scenario's academic year; the inner nodes carry no size.</summary>
    public async Task<TreeIds> NewTreeAsync(Guid program, int studyYear = 1)
    {
        var ids = new TreeIds(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        async Task Node(Guid id, Guid? parent, string kind, string code, int? size) =>
            await s.ExecAsync(
                "INSERT INTO student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label, size) VALUES ($1, $2, $3, $4, $5, $6, $7, $7, $8)",
                id,
                program,
                Academic.AcademicYear,
                parent,
                kind,
                (short)studyYear,
                code,
                size);
        await Node(ids.Year, null, "year", "Y1", null);
        await Node(ids.Series, ids.Year, "series", "SA", null);
        await Node(ids.GroupA1, ids.Series, "group", "GA1", null);
        await Node(ids.GroupA2, ids.Series, "group", "GA2", 24);
        await Node(ids.SubA11, ids.GroupA1, "subgroup", "S11", 15);
        await Node(ids.SubA12, ids.GroupA1, "subgroup", "S12", 15);
        await s.CommitAsync();
        return ids;
    }

    /// <summary>A course of the program in the second semester (the scenario's semester is number 2) with the given weekly hours.</summary>
    public async Task<CourseDto> NewCourseAsync(Guid program, string code, IReadOnlyDictionary<string, decimal> hours, int studyYear = 1, int semesterNo = 2)
    {
        var faculty = await Academic.FacultyOfProgramAsync(program);
        using var response = await AcademicTestData.SendAsync(
            Academic.Sf(faculty),
            HttpMethod.Post,
            "/api/v1/courses",
            new CourseCreate(program, code, "Disciplină " + code, studyYear, semesterNo, 5, hours));
        return await AcademicTestData.ReadAsync<CourseDto>(response);
    }

    public static Dictionary<string, decimal> Hours(decimal lecture = 0, decimal seminar = 0, decimal lab = 0, decimal project = 0) =>
        new() { ["lecture"] = lecture, ["seminar"] = seminar, ["lab"] = lab, ["project"] = project };

    public static OfferingGenerationRequest Request(Guid semester, IEnumerable<Guid> programs, params int[] years) =>
        new(semester, [.. programs], [.. years]);

    public static Task<HttpResponseMessage> PostGenerateAsync(HttpClient client, OfferingGenerationRequest request, string? idempotencyKey = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/offerings/generate") { Content = JsonContent.Create(request) };
        if (idempotencyKey is not null)
        {
            message.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        }

        return client.SendAsync(message, TestContext.Current.CancellationToken);
    }

    public static async Task<OfferingGenerationResultDto> GenerateAsync(HttpClient client, OfferingGenerationRequest request)
    {
        using var response = await PostGenerateAsync(client, request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<OfferingGenerationResultDto>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>The number of rows in the offering tables, to prove a request wrote nothing or wrote once.</summary>
    public async Task<(long Offerings, long Components, long Sections, long Series, long Audiences)> CountsAsync()
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        return (
            await s.ScalarAsync<long>("SELECT count(*) FROM course_offering"),
            await s.ScalarAsync<long>("SELECT count(*) FROM offering_component"),
            await s.ScalarAsync<long>("SELECT count(*) FROM component_section"),
            await s.ScalarAsync<long>("SELECT count(*) FROM meeting_series"),
            await s.ScalarAsync<long>("SELECT count(*) FROM offering_audience"));
    }

    public async Task<Guid> OfferingOfAsync(Guid course)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<Guid>("SELECT id FROM course_offering WHERE course_id = $1 AND semester_id = $2", course, Semester);
    }
}
