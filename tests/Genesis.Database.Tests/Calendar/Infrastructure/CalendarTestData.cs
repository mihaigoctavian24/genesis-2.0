using System.Globalization;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar.Infrastructure;

/// <summary>
/// One database clone with the API hosted on it, an audit actor, role-scoped clients and owner-connection helpers for data
/// the Calendar API cannot write yet (offerings, published timetable versions). Dispose per test class.
/// </summary>
public sealed class CalendarTestData : IAsyncDisposable
{
    private readonly List<HttpClient> _clients = [];

    private CalendarTestData(TestDatabase database, CalendarApiFactory factory, Guid actor)
    {
        Database = database;
        Factory = factory;
        Actor = actor;
    }

    public TestDatabase Database { get; }

    public CalendarApiFactory Factory { get; }

    /// <summary>An <c>app_user</c> row usable as audit actor; the clients act as this user unless told otherwise.</summary>
    public Guid Actor { get; }

    /// <summary>Clones the template, seeds the actor and starts the API on the clone.</summary>
    public static async Task<CalendarTestData> CreateAsync(PostgresFixture fixture, string name, string lockTimeout = "")
    {
        var database = await NewDatabaseAsync(fixture, name);
        var actor = await SeedActorAsync(database);
        return new CalendarTestData(database, new CalendarApiFactory(database, lockTimeout), actor);
    }

    /// <summary>A fresh clone of the migrated template; one per test class.</summary>
    public static Task<TestDatabase> NewDatabaseAsync(PostgresFixture fixture, string name) => fixture.CloneAsync(name);

    /// <summary>Inserts an <c>app_user</c> and returns its id.</summary>
    public static async Task<Guid> SeedActorAsync(TestDatabase database, string? displayName = null)
    {
        var id = Guid.CreateVersion7();
        await using var s = await Session.BeginAsync(database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO app_user (id, email, display_name) VALUES ($1, $2, $3)",
            id, $"actor.{Suffix(id)}@example.test", displayName ?? "Test Actor " + Suffix(id));
        await s.CommitAsync();
        return id;
    }

    public HttpClient AsSg(Guid? user = null) => Client(user ?? Actor, "general_secretariat");

    public HttpClient AsAdmin(Guid? user = null) => Client(user ?? Actor, "admin");

    public HttpClient AsUserWithoutRoles(Guid? user = null) => Client(user ?? Actor, roles: null);

    public HttpClient Anonymous()
    {
        var client = Factory.CreateClient();
        _clients.Add(client);
        return client;
    }

    /// <summary>A client acting as <paramref name="user"/> with the given comma-separated roles.</summary>
    public HttpClient Client(Guid user, string? roles)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user.ToString());
        if (roles is not null)
        {
            client.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, roles);
        }

        _clients.Add(client);
        return client;
    }

    /// <summary>Inserts a faculty through the owner connection and returns its id.</summary>
    public async Task<Guid> SeedFacultyAsync()
    {
        var suffix = Suffix(Guid.CreateVersion7());
        var faculty = Guid.CreateVersion7();
        await using var s = await Session.BeginAsync(Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, $3, '#778899')",
            faculty, "F" + suffix[..6].ToUpperInvariant(), "Faculty " + suffix);
        await s.CommitAsync();
        return faculty;
    }

    /// <summary>
    /// Inserts a course offering in the semester of <paramref name="periodId"/> (a delivery period) with its own faculty,
    /// program and course, through the owner connection, and returns the offering id.
    /// </summary>
    public async Task<Guid> SeedOfferingAsync(Guid periodId)
    {
        var suffix = Suffix(Guid.CreateVersion7());
        var faculty = Guid.CreateVersion7();
        var program = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        var offering = Guid.CreateVersion7();

        await using var s = await Session.BeginAsync(Database, DatabaseRoles.Migrator);
        var semester = await s.ScalarAsync<Guid>("SELECT semester_id FROM delivery_period WHERE id = $1", periodId);
        await s.ExecAsync(
            "INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, $3, '#112233')",
            faculty, "F" + suffix[..6].ToUpperInvariant(), "Faculty " + suffix);
        await s.ExecAsync(
            "INSERT INTO program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, $3, $4, 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM time_grid ORDER BY name LIMIT 1), 3",
            program, faculty, "P" + suffix, "Program " + suffix);
        await s.ExecAsync(
            "INSERT INTO course (id, owner_program_id, code, name, study_year, semester_no, ects, nominal_weekly_hours) VALUES ($1, $2, $3, $4, 1, 2, 5, '{}')",
            course, program, "C" + suffix, "Course " + suffix);
        await s.ExecAsync(
            "INSERT INTO course_offering (id, course_id, semester_id, initiating_faculty_id, delivery_period_id) VALUES ($1, $2, $3, $4, $5)",
            offering, course, semester, faculty, periodId);
        await s.CommitAsync();
        return offering;
    }

    /// <summary>
    /// Inserts a timetable (own faculty) and one version with <paramref name="status"/> for the semester through the owner
    /// connection; a published version is also recorded as the timetable's published version. Returns the version id.
    /// </summary>
    public async Task<Guid> PublishTimetableVersionAsync(Guid semesterId, string status = "published")
    {
        var suffix = Suffix(Guid.CreateVersion7());
        var faculty = Guid.CreateVersion7();
        var timetable = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        var published = status is "published" or "superseded";

        await using var s = await Session.BeginAsync(Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, $3, '#445566')",
            faculty, "F" + suffix[..6].ToUpperInvariant(), "Faculty " + suffix);
        await s.ExecAsync("INSERT INTO timetable (id, faculty_id, semester_id) VALUES ($1, $2, $3)", timetable, faculty, semesterId);
        if (status == "published")
        {
            await s.ExecAsync("UPDATE timetable SET published_version_id = $2 WHERE id = $1", timetable, version);
        }

        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, published_at) VALUES ($1, $2, $3, 1, $4, CASE WHEN $5 THEN now() END)",
            version, timetable, faculty, status, published);
        await s.CommitAsync();
        return version;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        await Factory.DisposeAsync();
        await Database.DisposeAsync();
    }

    private static string Suffix(Guid id) => id.ToString("N")[^10..].ToString(CultureInfo.InvariantCulture);
}
