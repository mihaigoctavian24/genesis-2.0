using System.Globalization;
using System.Net;
using System.Text.Json;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// One database clone with the API hosted on it and the validation chapter's data set (faculties F1 and F2, a program and a
/// group tree in F1), for the Academic tests. Clients act as the faculty secretariat of the faculties they are given.
/// </summary>
public sealed class AcademicTestData : IAsyncDisposable
{
    private int _counter;

    private AcademicTestData(SpacesTestData data, Guid timeGrid, Guid academicYear)
    {
        Data = data;
        TimeGrid = timeGrid;
        AcademicYear = academicYear;
    }

    public SpacesTestData Data { get; }

    public Scenario Scenario => Data.Scenario!;

    public Guid F1 => Scenario.F1;

    public Guid F2 => Scenario.F2;

    public Guid TimeGrid { get; }

    /// <summary>The academic year of the scenario's group tree.</summary>
    public Guid AcademicYear { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<AcademicTestData> CreateAsync(PostgresFixture fixture, string name)
    {
        var data = await SpacesTestData.CreateAsync(fixture, name, withScenario: true);
        await using var s = await Session.BeginAsync(data.Database, DatabaseRoles.Migrator);
        var timeGrid = await s.ScalarAsync<Guid>("SELECT id FROM time_grid ORDER BY name LIMIT 1");
        var year = await s.ScalarAsync<Guid>("SELECT academic_year_id FROM student_group WHERE id = $1", data.Scenario!.YearGroup);
        return new AcademicTestData(data, timeGrid, year);
    }

    /// <summary>A client acting as the faculty secretariat of the given faculties.</summary>
    public HttpClient Sf(params Guid[] faculties)
    {
        var client = Data.Client("faculty_secretariat");
        client.DefaultRequestHeaders.Add(HeaderSnapshotReader.FacultiesHeader, string.Join(',', faculties));
        return client;
    }

    /// <summary>A client acting as the dean office of the given faculties.</summary>
    public HttpClient Dean(params Guid[] faculties)
    {
        var client = Data.Client("dean_office");
        client.DefaultRequestHeaders.Add(HeaderSnapshotReader.FacultiesHeader, string.Join(',', faculties));
        return client;
    }

    /// <summary>A code no other call of this instance returned, valid for faculties and departments.</summary>
    public string NextUpperCode() => string.Create(CultureInfo.InvariantCulture, $"T{Interlocked.Increment(ref _counter)}X{Guid.CreateVersion7().ToString("N")[^6..].ToUpperInvariant()}");

    public static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null) =>
        SpacesTestData.SendAsync(client, method, uri, body, ifMatch, ifNoneMatch);

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.StatusCode.Should().BeOneOf([HttpStatusCode.OK, HttpStatusCode.Created], because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>The entity tag of the response.</summary>
    public static string TagOf(HttpResponseMessage response) => response.Headers.ETag!.Tag;

    public async Task<(FacultyDto Faculty, string ETag)> CreateFacultyAsync()
    {
        using var response = await SendAsync(Data.AsAdmin(), HttpMethod.Post, "/api/v1/faculties", new FacultyCreate(NextUpperCode(), "Facultate de probă", "#336699"));
        return (await ReadAsync<FacultyDto>(response), TagOf(response));
    }

    public async Task<(ProgramDto Program, string ETag)> CreateProgramAsync(Guid? faculty = null, string? code = null, string calendarMode = "standard")
    {
        var owner = faculty ?? F1;
        using var response = await SendAsync(
            Sf(owner),
            HttpMethod.Post,
            "/api/v1/programs",
            new ProgramCreate(owner, code ?? NextUpperCode(), "Program de probă", "bachelor", "ro", "full_time", calendarMode, TimeGrid, 3));
        return (await ReadAsync<ProgramDto>(response), TagOf(response));
    }

    public async Task<(GroupDto Group, string ETag)> CreateGroupAsync(Guid program, string kind, string? code = null, Guid? parent = null, int? size = 20, int studyYear = 1)
    {
        var owner = await FacultyOfProgramAsync(program);
        var body = parent is null
            ? new GroupCreate(kind, code ?? NextUpperCode(), ProgramId: program, AcademicYearId: AcademicYear, StudyYear: studyYear, Size: size)
            : new GroupCreate(kind, code ?? NextUpperCode(), ParentId: parent, Size: size);
        using var response = await SendAsync(Sf(owner), HttpMethod.Post, "/api/v1/groups", body);
        return (await ReadAsync<GroupDto>(response), TagOf(response));
    }

    public async Task<(CourseDto Course, string ETag)> CreateCourseAsync(Guid program, string? code = null, int studyYear = 1, int semesterNo = 1, string? name = null)
    {
        var owner = await FacultyOfProgramAsync(program);
        using var response = await SendAsync(
            Sf(owner),
            HttpMethod.Post,
            "/api/v1/courses",
            new CourseCreate(program, code ?? NextUpperCode(), name ?? "Disciplină de probă", studyYear, semesterNo, 5, new Dictionary<string, decimal> { ["lecture"] = 2, ["seminar"] = 1 }));
        return (await ReadAsync<CourseDto>(response), TagOf(response));
    }

    public async Task<Guid> FacultyOfProgramAsync(Guid program)
    {
        await using var s = await Session.BeginAsync(Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<Guid>("SELECT faculty_id FROM program WHERE id = $1", program);
    }

    public async Task<string> TagOfGroupAsync(Guid program, Guid id)
    {
        using var response = await SendAsync(Data.AsUserWithoutRoles(), HttpMethod.Get, $"/api/v1/groups?program={program}&academicYear={AcademicYear}");
        var tag = TagOf(response);
        (await ReadAsync<GroupDto[]>(response)).Should().Contain(g => g.Id == id);
        return tag;
    }

    /// <summary>Advances the host's frozen clock so the cache accepts entries created after the last invalidation.</summary>
    public void AdvanceClock() => Data.Factory.Clock.Advance(TimeSpan.FromSeconds(1));

    public static JsonElement Json(string json) => JsonElement.Parse(json);

    public async ValueTask DisposeAsync() => await Data.DisposeAsync();
}
