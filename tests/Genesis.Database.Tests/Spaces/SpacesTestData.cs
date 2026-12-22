using System.Globalization;
using System.Net;
using System.Text.Json;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Registry.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// One database clone with the API hosted on it, an audit actor and role-scoped clients, for the Spaces tests. The clone holds
/// the seeded room-feature catalog and nothing else of Spaces. Dispose per test class.
/// </summary>
public sealed class SpacesTestData : IAsyncDisposable
{
    private readonly List<HttpClient> _clients = [];
    private int _counter;

    private SpacesTestData(TestDatabase database, RegistryApiFactory factory, Guid actor)
    {
        Database = database;
        Factory = factory;
        Actor = actor;
    }

    public TestDatabase Database { get; }

    public RegistryApiFactory Factory { get; }

    public Guid Actor { get; }

    public static async Task<SpacesTestData> CreateAsync(PostgresFixture fixture, string name, bool withScenario = false)
    {
        var database = await fixture.CloneAsync(name);
        var actor = await CalendarTestData.SeedActorAsync(database);
        var data = new SpacesTestData(database, new RegistryApiFactory(database), actor);
        if (withScenario)
        {
            data.Scenario = await ScenarioBuilder.BuildAsync(database);
        }

        return data;
    }

    /// <summary>The validation chapter's data set, when the clone was created with it.</summary>
    public Scenario? Scenario { get; private set; }

    public HttpClient AsSg() => Client("general_secretariat");

    public HttpClient AsAdmin() => Client("admin");

    public HttpClient AsSf() => Client("faculty_secretariat");

    public HttpClient AsTeacher() => Client("teacher");

    public HttpClient AsStudent() => Client("student");

    public HttpClient AsUserWithoutRoles() => Client(null);

    public HttpClient Anonymous()
    {
        var client = Factory.CreateClient();
        _clients.Add(client);
        return client;
    }

    /// <summary>A client acting as the actor with the given roles in a session of the given assurance level.</summary>
    public HttpClient Client(string? roles, string aal = "aal2")
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, Actor.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.AalHeader, aal);
        if (roles is not null)
        {
            client.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, roles);
        }

        _clients.Add(client);
        return client;
    }

    /// <summary>A code that no other call of this instance returned.</summary>
    public string NextCode() => string.Create(CultureInfo.InvariantCulture, $"T{Interlocked.Increment(ref _counter)}-{Guid.CreateVersion7().ToString("N")[^6..].ToUpperInvariant()}");

    public static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (ifNoneMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<BuildingDto> CreateBuildingAsync(string? code = null)
    {
        using var response = await SendAsync(AsSg(), HttpMethod.Post, "/api/v1/buildings", new BuildingCreate(code ?? NextCode(), "Clădire de probă"));
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<BuildingDto>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Creates a room through the API and returns it with its entity tag.</summary>
    public async Task<(RoomDto Room, string ETag)> CreateRoomAsync(
        Guid buildingId,
        string number,
        string roomType = "seminar",
        int? capacity = 30,
        string? features = null)
    {
        var body = new RoomCreate(
            buildingId,
            number,
            roomType,
            1,
            roomType == "virtual" ? null : capacity,
            Features: features is null ? null : JsonElement.Parse(features));
        using var response = await SendAsync(AsSg(), HttpMethod.Post, "/api/v1/rooms", body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return ((await response.Content.ReadFromJsonAsync<RoomDto>(TestContext.Current.CancellationToken))!, response.Headers.ETag!.Tag);
    }

    /// <summary>Reads a room and its entity tag.</summary>
    public async Task<(RoomDto Room, string ETag)> ReadRoomAsync(Guid id)
    {
        using var response = await SendAsync(AsSg(), HttpMethod.Get, $"/api/v1/rooms/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return ((await response.Content.ReadFromJsonAsync<RoomDto>(TestContext.Current.CancellationToken))!, response.Headers.ETag!.Tag);
    }

    public async Task<Guid> SeedFacultyAsync()
    {
        var suffix = Guid.CreateVersion7().ToString("N")[^8..];
        var faculty = Guid.CreateVersion7();
        await using var s = await Session.BeginAsync(Database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, $3, '#778899')",
            faculty, "F" + suffix[..6].ToUpperInvariant(), "Faculty " + suffix);
        await s.CommitAsync();
        return faculty;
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
}
