using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>The nodes of the group tree <see cref="OfferingTestData.NewTreeAsync"/> writes: Y1 → SA → (GA1 → S11, S12; GA2).</summary>
public sealed record TreeIds(Guid Year, Guid Series, Guid GroupA1, Guid GroupA2, Guid SubA11, Guid SubA12);

/// <summary>An offering with one lecture component as the components endpoint reads it.</summary>
/// <param name="Offering">The offering.</param>
/// <param name="Lecture">The lecture component with its sections and series.</param>
/// <param name="ETag">The entity tag of the offering's component collection.</param>
public sealed record OfferedLecture(Guid Offering, ComponentDto Lecture, string ETag);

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

    /// <summary>Offers a new course with the given weekly lecture hours in a new program of faculty 1 and reads its lecture back.</summary>
    public async Task<OfferedLecture> OfferLectureAsync(string code, int weeklyHours, string calendarMode = "standard")
    {
        var (program, _) = await Academic.CreateProgramAsync(calendarMode: calendarMode);
        await NewTreeAsync(program.Id);
        var course = await NewCourseAsync(program.Id, code, Hours(lecture: weeklyHours));
        var sf = Academic.Sf(Academic.F1);
        var result = await GenerateAsync(sf, Request(Semester, [program.Id], 1));
        result.Created.Should().Be(1, because: string.Join(',', result.Skipped.Select(s => s.Reason)));
        var offering = await OfferingOfAsync(course.Id);
        var (components, tag) = await ComponentsAsync(sf, offering);
        return new OfferedLecture(offering, components.Single(c => c.ActivityType == "lecture"), tag);
    }

    /// <summary>The components of an offering and the entity tag of the collection.</summary>
    public static async Task<(ComponentDto[] Components, string ETag)> ComponentsAsync(HttpClient client, Guid offering)
    {
        using var response = await AcademicTestData.SendAsync(client, HttpMethod.Get, $"/api/v1/offerings/{offering}/components");
        return (await AcademicTestData.ReadAsync<ComponentDto[]>(response), AcademicTestData.TagOf(response));
    }

    public static Task<HttpResponseMessage> PutComponentAsync(HttpClient client, Guid offering, Guid component, object body, string? ifMatch) =>
        AcademicTestData.SendAsync(client, HttpMethod.Put, $"/api/v1/offerings/{offering}/components/{component}", body, ifMatch);

    /// <summary>The updated component of a 200 answer to <see cref="PutComponentAsync"/>.</summary>
    public static async Task<ComponentUpdateResultDto> UpdateAsync(HttpClient client, Guid offering, Guid component, object body, string ifMatch)
    {
        using var response = await PutComponentAsync(client, offering, component, body, ifMatch);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<ComponentUpdateResultDto>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Places the series in the scenario's draft version of faculty 1, on Monday at 08:00, for the given weeks.</summary>
    public async Task PlaceAsync(Guid series, long weekMask)
    {
        var scenario = Academic.Scenario;
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO placement (version_id, meeting_series_id, faculty_id, day_of_week, start_time, duration_minutes, room_id, week_mask, placed_by) " +
            "VALUES ($1, $2, $3, 1, '08:00'::time, 80, $4, $5, 'manual')",
            scenario.Version1,
            series,
            scenario.F1,
            scenario.Room1,
            weekMask);
        await s.CommitAsync();
    }

    /// <summary>The ordinals and ids of the series of a component's sections, as stored.</summary>
    public async Task<List<(int Ordinal, Guid Id)>> StoredSeriesAsync(Guid component)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync(
            "SELECT m.ordinal, m.id FROM meeting_series m JOIN component_section c ON c.id = m.section_id WHERE c.component_id = $1 ORDER BY m.ordinal",
            component);
        return [.. rows.Select(r => ((int)(short)r[0]!, (Guid)r[1]!))];
    }

    public async Task<long> PlacementCountAsync(Guid series)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>("SELECT count(*) FROM placement WHERE meeting_series_id = $1", series);
    }
}
