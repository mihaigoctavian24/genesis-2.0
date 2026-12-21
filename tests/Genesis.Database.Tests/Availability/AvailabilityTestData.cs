using System.Globalization;
using System.Net;
using Genesis.Contracts.Availability;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Availability;

/// <summary>
/// The Academic test host with the helpers the teacher and availability tests share: teachers created through the API,
/// teachers linked to an account of their own, clients that act as such an account, and reads of the audit trail.
/// </summary>
public sealed partial class AvailabilityTestData : IAsyncDisposable
{
    private int _counter;

    private AvailabilityTestData(AcademicTestData academic) => Academic = academic;

    public AcademicTestData Academic { get; }

    public Guid F1 => Academic.F1;

    public Guid F2 => Academic.F2;

    /// <summary>The scenario's open semester, with fourteen teaching weeks.</summary>
    public Guid Semester => Academic.Scenario.OpenSemester;

    /// <summary>The scenario's archived semester.</summary>
    public Guid ArchivedSemester => Academic.Scenario.ArchivedSemester;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<AvailabilityTestData> CreateAsync(PostgresFixture fixture, string name) =>
        new(await AcademicTestData.CreateAsync(fixture, name));

    public HttpClient Sf(params Guid[] faculties) => Academic.Sf(faculties);

    public HttpClient Sg() => Academic.Data.AsSg();

    public HttpClient Admin() => Academic.Data.AsAdmin();

    public string NextEmail() => string.Create(CultureInfo.InvariantCulture, $"prof{Interlocked.Increment(ref _counter)}.{Guid.CreateVersion7().ToString("N")[^8..]}@ura.example");

    /// <summary>A client that acts as the account <paramref name="user"/> with the given role.</summary>
    public HttpClient ClientOf(Guid user, string role)
    {
        var client = Academic.Data.Client(role);
        client.DefaultRequestHeaders.Remove(TestAuthHandler.UserHeader);
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, user.ToString());
        return client;
    }

    public Task<Guid> NewUserAsync() => CalendarTestData.SeedActorAsync(Academic.Data.Database);

    /// <summary>Creates a teacher through the API as the secretariat of <paramref name="faculty"/>.</summary>
    public async Task<(TeacherDto Teacher, string ETag)> CreateTeacherAsync(Guid faculty, string? email = null, string employment = "tenured", string? name = null)
    {
        using var response = await AcademicTestData.SendAsync(
            Sf(faculty),
            HttpMethod.Post,
            "/api/v1/teachers",
            new TeacherCreate(email ?? NextEmail(), name ?? "Profesor de probă", employment, "Conf. dr."));
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        return (await AcademicTestData.ReadAsync<TeacherDto>(response), AcademicTestData.TagOf(response));
    }

    /// <summary>Links the teacher to a new account, as the first sign-in of the teacher does, and returns the account.</summary>
    public async Task<Guid> LinkAccountAsync(Guid teacher)
    {
        var user = await NewUserAsync();
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync("UPDATE teacher SET user_id = $1 WHERE id = $2", user, teacher);
        await s.CommitAsync();
        return user;
    }

    public async Task<string> TeacherTagAsync(Guid teacher, HttpClient? client = null)
    {
        using var response = await AcademicTestData.SendAsync(client ?? Sg(), HttpMethod.Get, $"/api/v1/teachers/{teacher}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return AcademicTestData.TagOf(response);
    }

    public async Task<int> CountTeachersAsync(string email)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        return (int)await s.ScalarAsync<long>("SELECT count(*) FROM teacher WHERE lower(email) = lower($1)", email);
    }

    /// <summary>The audit events of an entity, oldest first: action, actor, on-behalf-of, faculty and the diff as text.</summary>
    public async Task<List<AuditRow>> AuditAsync(string entity, Guid entityId)
    {
        await using var s = await Session.BeginAsync(Academic.Data.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync(
            "SELECT action, actor_id, on_behalf_of, faculty_id, diff::text FROM audit_event WHERE entity = $1 AND entity_id = $2 ORDER BY at, id",
            entity,
            entityId);
        return [.. rows.Select(r => new AuditRow((string)r[0]!, (Guid?)r[1], (Guid?)r[2], (Guid?)r[3], (string?)r[4]))];
    }

    public async ValueTask DisposeAsync() => await Academic.DisposeAsync();

    public sealed record AuditRow(string Action, Guid? Actor, Guid? OnBehalfOf, Guid? Faculty, string? Diff);
}
