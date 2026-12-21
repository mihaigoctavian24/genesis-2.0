using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Spaces.Application;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static Genesis.Database.Tests.Registry.Infrastructure.RegistryScenario;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// TC-79, the filtering of rooms (R-02, SRS-SPA-06): on 300 deterministic rooms the answers of <c>GET /rooms</c> (the cached
/// list) and of the SQL search equal a reference filter written here in plain C#, in the same order, page by page; a feature that
/// is not in the catalog is 400; and the search answers within 200 ms at the 95th percentile. The free-room criterion of the test
/// case is covered by <c>GET /rooms/availability</c> (SRS_SPA_05).
/// </summary>
public sealed class TC79_RoomFilterTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const int PageSize = 40;
    private const double BudgetMilliseconds = 200;

    private SpacesTestData _data = null!;
    private IReadOnlyList<SeededRoom> _rooms = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(TC79_RoomFilterTests));
        _rooms = await SeedRoomsAsync(_data.Database);
        await _data.Factory.InvalidateReferenceDataAsync("ref:spaces");
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    // One case of the table: the parameters, the reference condition and the sort the answer must follow.
    private sealed record Case(string Name, RoomSearchQuery Query, Func<SeededRoom, bool> Reference, string Sort = "number");

    private static bool Has(SeededRoom room, string key) => room.Features.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;

    private static int? Count(SeededRoom room, string key) => room.Features.TryGetProperty(key, out var value) && value.TryGetInt32(out var n) ? n : null;

    private static string? Text(SeededRoom room, string key) => room.Features.TryGetProperty(key, out var value) ? value.GetString() : null;

    // Planning rooms: events-only rooms and, unless asked for, virtual rooms are not offered.
    private static bool Planning(SeededRoom room) => !room.EventsOnly && room.RoomType != "virtual";

    private static readonly Case[] Cases =
    [
        new(
            "capacity and type",
            new RoomSearchQuery(MinCapacity: 32, Type: ["amphitheatre", "lecture_room"]),
            r => Planning(r) && r.Capacity >= 32 && r.RoomType is "amphitheatre" or "lecture_room",
            "capacityFit"),
        new(
            "a boolean feature",
            new RoomSearchQuery(Feature: ["smartboard"], Active: true),
            r => Planning(r) && r.IsActive && Has(r, "smartboard")),
        new(
            "a counted feature at least n",
            new RoomSearchQuery(Feature: ["pcs>=25"]),
            r => Planning(r) && Count(r, "pcs") >= 25),
        new(
            "a counted feature at most n",
            new RoomSearchQuery(Feature: ["pcs<=25"]),
            r => Planning(r) && Count(r, "pcs") <= 25),
        new(
            "a counted feature equal to n",
            new RoomSearchQuery(Feature: ["pcs=30"]),
            r => Planning(r) && Count(r, "pcs") == 30),
        new(
            "an enum feature and a boolean one",
            new RoomSearchQuery(Feature: ["os:linux", "projector"]),
            r => Planning(r) && Text(r, "os") == "linux" && Has(r, "projector")),
        new(
            "floor and building",
            new RoomSearchQuery(Floor: 3, Building: ["B", "C"]),
            r => Planning(r) && r.Floor == 3 && r.BuildingCode is "B" or "C"),
        new(
            "text in the name",
            new RoomSearchQuery(Q: "laborator"),
            r => Planning(r) && r.Name is not null && r.Name.Contains("laborator", StringComparison.OrdinalIgnoreCase)),
        new(
            "virtual rooms by type",
            new RoomSearchQuery(Type: ["virtual"]),
            r => r.RoomType == "virtual"),
        new(
            "virtual rooms included, last under capacityFit",
            new RoomSearchQuery(MinCapacity: 100, IncludeVirtual: true),
            r => !r.EventsOnly && (r.RoomType == "virtual" || r.Capacity >= 100),
            "capacityFit"),
        new(
            "rooms for events",
            new RoomSearchQuery(Purpose: "events"),
            r => r.EventsOnly && r.RoomType != "virtual"),
        new(
            "every purpose",
            new RoomSearchQuery(Purpose: "all", Type: ["amphitheatre"]),
            r => r.RoomType == "amphitheatre"),
        new(
            "inactive seminar rooms with an accessible feature",
            new RoomSearchQuery(Type: ["seminar"], Feature: ["accessible"], Active: false),
            r => Planning(r) && r.RoomType == "seminar" && !r.IsActive && Has(r, "accessible")),
        new(
            "sorted by name",
            new RoomSearchQuery(Feature: ["video_conf"], Sort: "name"),
            r => Planning(r) && Has(r, "video_conf"),
            "name"),
        new(
            "the combination of the test case",
            new RoomSearchQuery(MinCapacity: 20, Floor: 4, Feature: ["projector", "pcs>=24"]),
            r => Planning(r) && r.Capacity >= 20 && r.Floor == 4 && Has(r, "projector") && Count(r, "pcs") >= 24,
            "capacityFit"),
    ];

    public static TheoryData<string> CaseNames => [.. Cases.Select(c => c.Name)];

    private static IEnumerable<SeededRoom> Ordered(IEnumerable<SeededRoom> rooms, string sort) => sort switch
    {
        "capacityFit" => rooms.OrderBy(r => r.Capacity is null).ThenBy(r => r.Capacity).ThenBy(r => r.BuildingCode, StringComparer.Ordinal).ThenBy(r => r.Number, StringComparer.Ordinal),
        "name" => rooms.OrderBy(r => r.Name is null).ThenBy(r => r.Name, StringComparer.Ordinal).ThenBy(r => r.BuildingCode, StringComparer.Ordinal).ThenBy(r => r.Number, StringComparer.Ordinal),
        _ => rooms.OrderBy(r => r.BuildingCode, StringComparer.Ordinal).ThenBy(r => r.Number, StringComparer.Ordinal),
    };

    // The measured values go to the diagnostics and, when GENESIS_TEST_TIMINGS names a file, to that file.
    private static void Record(string line)
    {
        TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("GENESIS_TEST_TIMINGS") is { Length: > 0 } path)
        {
            File.AppendAllText(path, line + Environment.NewLine);
        }
    }

    private static string Url(RoomSearchQuery query, string? cursor)
    {
        var parts = new List<string> { "limit=" + PageSize.ToString(CultureInfo.InvariantCulture) };
        void Add(string name, object? value)
        {
            if (value is not null)
            {
                var text = value is bool flag ? (flag ? "true" : "false") : Convert.ToString(value, CultureInfo.InvariantCulture)!;
                parts.Add(name + "=" + Uri.EscapeDataString(text));
            }
        }

        foreach (var building in query.Building ?? [])
        {
            Add("building", building);
        }

        Add("floor", query.Floor);
        Add("minCapacity", query.MinCapacity);
        foreach (var type in query.Type ?? [])
        {
            Add("type", type);
        }

        foreach (var feature in query.Feature ?? [])
        {
            Add("feature", feature);
        }

        Add("q", query.Q);
        Add("active", query.Active);
        Add("purpose", query.Purpose);
        Add("includeVirtual", query.IncludeVirtual);
        Add("sort", query.Sort);
        Add("cursor", cursor);
        return "/api/v1/rooms?" + string.Join('&', parts);
    }

    private async Task<List<Guid>> ApiAnswerAsync(RoomSearchQuery query)
    {
        var ids = new List<Guid>();
        string? cursor = null;
        var client = _data.AsSg();
        do
        {
            using var response = await client.GetAsync(Url(query, cursor), Ct);
            response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
            var page = (await response.Content.ReadFromJsonAsync<Page<RoomDto>>(Ct))!;
            ids.AddRange(page.Items.Select(r => r.Id));
            page.HasMore.Should().Be(page.NextCursor is not null);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return ids;
    }

    // The SQL search is a port for callers that already hold a transaction, so the test calls it directly; the parameters are
    // checked against the catalog the API serves.
    private async Task<RoomSearchCriteria> CriteriaAsync(RoomSearchQuery query)
    {
        var features = (await _data.AsSg().GetFromJsonAsync<RoomFeatureDto[]>("/api/v1/room-features", Ct))!;
        var catalog = features.ToDictionary(f => f.Key, f => new FeatureDefinition(f.Key, f.ValueType, f.Options ?? [], f.IsFilterable), StringComparer.Ordinal);
        var parsed = RoomSearchParser.Parse(query with { Limit = PageSize }, catalog);
        parsed.IsSuccess.Should().BeTrue();
        return parsed.Value;
    }

    private async Task<List<Guid>> SqlAnswerAsync(RoomSearchQuery query)
    {
        using var services = _data.Factory.Services.CreateScope();
        var rooms = services.ServiceProvider.GetRequiredService<IRoomService>();
        var criteria = await CriteriaAsync(query);

        var ids = new List<Guid>();
        string? cursor = null;
        do
        {
            var unitOfWork = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await using var scope = await unitOfWork.BeginAsync(new RlsContext(_data.Actor, [], ["general_secretariat"], "api"), Ct);
            var result = await rooms.SearchAsync(scope, criteria with { Cursor = cursor }, Ct);
            result.IsSuccess.Should().BeTrue();
            ids.AddRange(result.Value.Items.Select(i => i.Room.Id));
            cursor = result.Value.NextCursor;
        }
        while (cursor is not null);

        return ids;
    }

    [Fact]
    public void TC79_the_scenario_has_the_rooms_the_cases_need()
    {
        _rooms.Should().HaveCount(300);
        _rooms.Select(r => r.Id).Should().OnlyHaveUniqueItems();
        _rooms.Should().Contain(r => r.Capacity == 32).And.Contain(r => r.Capacity == 300);
        _rooms.Should().Contain(r => r.RoomType == "virtual").And.Contain(r => r.EventsOnly).And.Contain(r => !r.IsActive);
        Cases.Count(c => Ordered(_rooms.Where(c.Reference), c.Sort).Any()).Should().BeGreaterThanOrEqualTo(10, "most cases must select something");
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task TC79_the_api_and_the_sql_search_equal_the_reference_filter_in_order(string name)
    {
        var testCase = Cases.Single(c => c.Name == name);
        var expected = Ordered(_rooms.Where(testCase.Reference), testCase.Sort).Select(r => r.Id).ToList();

        var viaApi = await ApiAnswerAsync(testCase.Query);
        var viaSql = await SqlAnswerAsync(testCase.Query);

        viaApi.Should().Equal(expected, because: "the cached list is filtered the way the reference says");
        viaSql.Should().Equal(expected, because: "the SQL search is filtered the way the reference says");
    }

    [Fact]
    public async Task TC79_a_feature_that_is_not_in_the_catalog_is_400()
    {
        using var response = await _data.AsSg().GetAsync("/api/v1/rooms?feature=nonexistent", Ct);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "spaces.room.unknown_feature", Ct);
        problem.Errors.Should().ContainKey("feature");
    }

    [Theory]
    [InlineData("pcs%3E%3E2")]
    [InlineData("projector%3E%3D2")]
    [InlineData("Projector")]
    [InlineData("a%3Bdrop")]
    public async Task TC79_a_feature_expression_that_is_not_valid_is_400(string expression)
    {
        using var response = await _data.AsSg().GetAsync("/api/v1/rooms?feature=" + expression, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Fact]
    public async Task TC79_the_search_answers_within_the_budget_at_the_95th_percentile()
    {
        var query = new RoomSearchQuery(MinCapacity: 20, Type: ["seminar", "lab", "computer_lab"], Feature: ["projector", "accessible"]);
        var client = _data.AsSg();

        async Task<double> TimeAsync()
        {
            var watch = Stopwatch.StartNew();
            using var response = await client.GetAsync(Url(query, null), Ct);
            watch.Stop();
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            _ = await response.Content.ReadAsStringAsync(Ct);
            return watch.Elapsed.TotalMilliseconds;
        }

        async Task<(double P95, double Median)> MeasureAsync()
        {
            // The first requests build the host and the cached list; they are not measured.
            for (var i = 0; i < 3; i++)
            {
                await TimeAsync();
            }

            var samples = new List<double>();
            for (var i = 0; i < 20; i++)
            {
                samples.Add(await TimeAsync());
            }

            samples.Sort();
            return (samples[18], samples[10]);
        }

        // The host's clock stands still, and the cache drops an entry made at the instant of the last invalidation, so this
        // first series reads the rooms from the database on every request: the slowest the search can be.
        var uncached = await MeasureAsync();
        Record(string.Create(CultureInfo.InvariantCulture, $"TC-79 GET /rooms without the cache: p95 = {uncached.P95:F1} ms, median = {uncached.Median:F1} ms (budget {BudgetMilliseconds} ms)"));
        uncached.P95.Should().BeLessThanOrEqualTo(BudgetMilliseconds);

        _data.Factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var cached = await MeasureAsync();
        Record(string.Create(CultureInfo.InvariantCulture, $"TC-79 GET /rooms from the cached list: p95 = {cached.P95:F1} ms, median = {cached.Median:F1} ms (budget {BudgetMilliseconds} ms)"));
        cached.P95.Should().BeLessThanOrEqualTo(BudgetMilliseconds);
    }

    [Fact]
    public async Task TC79_the_sql_search_answers_within_the_budget_at_the_95th_percentile()
    {
        var query = new RoomSearchQuery(MinCapacity: 20, Type: ["seminar", "lab", "computer_lab"], Feature: ["projector", "accessible"], Limit: PageSize);
        using var services = _data.Factory.Services.CreateScope();
        var rooms = services.ServiceProvider.GetRequiredService<IRoomService>();
        var unitOfWork = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var criteria = await CriteriaAsync(query);

        async Task<double> TimeAsync()
        {
            await using var scope = await unitOfWork.BeginAsync(new RlsContext(_data.Actor, [], ["general_secretariat"], "api"), Ct);
            var watch = Stopwatch.StartNew();
            var result = await rooms.SearchAsync(scope, criteria, Ct);
            watch.Stop();
            result.IsSuccess.Should().BeTrue();
            return watch.Elapsed.TotalMilliseconds;
        }

        for (var i = 0; i < 3; i++)
        {
            await TimeAsync();
        }

        var samples = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            samples.Add(await TimeAsync());
        }

        samples.Sort();
        Record(string.Create(CultureInfo.InvariantCulture, $"TC-79 SQL search p95 = {samples[18]:F1} ms, median = {samples[10]:F1} ms (budget {BudgetMilliseconds} ms)"));
        samples[18].Should().BeLessThanOrEqualTo(BudgetMilliseconds);
    }
}
