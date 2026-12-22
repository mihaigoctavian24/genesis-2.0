using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Spaces.Application;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;

namespace Genesis.Api.Tests.Spaces;

public sealed class RoomFilterTests
{
    private static readonly Guid BuildingA = Guid.Parse("00000000-0000-7000-8000-00000000000a");
    private static readonly Guid BuildingB = Guid.Parse("00000000-0000-7000-8000-00000000000b");

    private static readonly IReadOnlyDictionary<string, FeatureDefinition> Catalog = new FeatureDefinition[]
    {
        new("projector", FeatureTypes.Boolean, []),
        new("pcs", FeatureTypes.Integer, []),
        new("os", FeatureTypes.Enum, ["windows", "linux"]),
    }.ToDictionary(d => d.Key, StringComparer.Ordinal);

    private static int _sequence;

    private static RoomInfo Room(
        string building,
        string number,
        string type = "seminar",
        int? capacity = 30,
        int floor = 1,
        string features = "{}",
        string? name = null,
        bool active = true,
        bool eventsOnly = false)
    {
        var id = Guid.Parse($"00000000-0000-7000-8000-{Interlocked.Increment(ref _sequence):x12}");
        var dto = new RoomDto(
            id, building == "A" ? BuildingA : BuildingB, building, number, name, floor, type == "virtual" ? null : capacity, type,
            JsonElement.Parse(features), null, "open", active, eventsOnly, [], []);
        return new RoomInfo(dto, $"\"{id:N}\"");
    }

    private static readonly RoomInfo[] AllRooms =
    [
        Room("A", "101", "lecture_room", 60, 1, """{"projector":true}""", "Sala 101"),
        Room("A", "102", "seminar", 32, 1),
        Room("A", "201", "computer_lab", 24, 2, """{"projector":true,"pcs":24,"os":"linux"}""", "Laborator"),
        Room("B", "AMF", "amphitheatre", 300, 0, """{"projector":true}""", "Amfiteatru"),
        Room("B", "B10", "seminar", 32, 1),
        Room("B", "B2", "seminar", 32, 1, active: false),
        Room("B", "ONLINE", "virtual", null, 0, name: "Online"),
        Room("B", "GALA", "amphitheatre", 500, 0, eventsOnly: true),
    ];

    private static RoomInfo[] Rooms() => AllRooms;

    // The SQL search (D-08) filters and orders the rooms, which TC-79 and SRS_SPA_06 check against the database; what is left in
    // memory is cutting the page and issuing the cursor of the next one.
    [Fact]
    public void APageHoldsTheLimitAndItsCursorIsTheKeysOfItsLastRoom()
    {
        var page = RoomFilter.Page(Rooms(), new RoomSearchCriteria { Sort = RoomSort.CapacityFit, Limit = 3 });

        page.Items.Should().Equal(Rooms()[..3]);
        page.HasMore.Should().BeTrue();
        page.NextCursor.Should().Be(RoomOrder.CursorAfter(Rooms()[2].Room, RoomSort.CapacityFit));
        PageCursor.TryDecodeKeys(page.NextCursor!, out var keys).Should().BeTrue();
        RoomOrder.IsCursorOf(RoomSort.CapacityFit, keys).Should().BeTrue();
    }

    [Fact]
    public void TheLastPageAndAPageWithoutALimitHaveNoCursor()
    {
        var last = RoomFilter.Page(Rooms()[..3], new RoomSearchCriteria { Limit = 3 });
        var all = RoomFilter.Page(Rooms(), new RoomSearchCriteria { Limit = null });

        last.Should().Match<RoomSearchPage>(p => p.Items.Count == 3 && !p.HasMore && p.NextCursor == null);
        all.Should().Match<RoomSearchPage>(p => p.Items.Count == Rooms().Length && !p.HasMore && p.NextCursor == null);
    }

    [Fact]
    public void TheKeysAreWhatTheCursorCarries()
    {
        var room = Rooms()[1].Room;

        RoomOrder.KeysOf(room, RoomSort.CapacityFit).Select(k => k.Kind).Should()
            .Equal(CursorKind.Number, CursorKind.Text, CursorKind.Text, CursorKind.Id);
        PageCursor.TryDecodeKeys(RoomOrder.CursorAfter(room, RoomSort.Name), out var keys).Should().BeTrue();
        RoomOrder.IsCursorOf(RoomSort.Name, keys).Should().BeTrue();
        RoomOrder.IsCursorOf(RoomSort.Number, keys).Should().BeFalse();
    }

    [Fact]
    public void ParsingAnEmptyQueryGivesTheDefaultsAndAMinimumCapacitySortsByFit()
    {
        var plain = RoomSearchParser.Parse(new RoomSearchQuery(), Catalog).Value;
        var fit = RoomSearchParser.Parse(new RoomSearchQuery(MinCapacity: 40), Catalog).Value;

        plain.Sort.Should().Be(RoomSort.Number);
        plain.Limit.Should().Be(50);
        plain.Purpose.Should().Be(RoomPurpose.Planning);
        fit.Sort.Should().Be(RoomSort.CapacityFit);
    }

    [Theory]
    [InlineData("minCapacity", 0)]
    [InlineData("floor", 101)]
    [InlineData("limit", 201)]
    [InlineData("limit", 0)]
    public void ARangeOutsideItsBoundsIsAMalformedRequest(string field, int value)
    {
        var query = field switch
        {
            "minCapacity" => new RoomSearchQuery(MinCapacity: value),
            "floor" => new RoomSearchQuery(Floor: value),
            _ => new RoomSearchQuery(Limit: value),
        };

        var result = RoomSearchParser.Parse(query, Catalog);

        result.Failure.Code.Should().Be(ErrorCodes.MalformedRequest);
        result.Failure.Errors!.Keys.Should().Contain(field);
    }

    [Theory]
    [InlineData("type", "nonsense")]
    [InlineData("sort", "-capacity")]
    [InlineData("purpose", "everything")]
    [InlineData("building", "lower;case")]
    [InlineData("q", "bad\u0007text")]
    public void AnUnknownTypeSortPurposeBuildingOrTextIsAMalformedRequest(string field, string value)
    {
        var query = field switch
        {
            "type" => new RoomSearchQuery(Type: [value]),
            "sort" => new RoomSearchQuery(Sort: value),
            "purpose" => new RoomSearchQuery(Purpose: value),
            "building" => new RoomSearchQuery(Building: [value]),
            _ => new RoomSearchQuery(Q: value),
        };

        var result = RoomSearchParser.Parse(query, Catalog);

        result.Failure.Code.Should().Be(ErrorCodes.MalformedRequest);
        result.Failure.Errors!.Keys.Should().Contain(field);
    }

    [Fact]
    public void ABuildingIsAnIdentifierOrACode()
    {
        var result = RoomSearchParser.Parse(new RoomSearchQuery(Building: [BuildingA.ToString(), "B-2"]), Catalog).Value;

        result.BuildingIds.Should().Equal(BuildingA);
        result.BuildingCodes.Should().Equal("B-2");
    }

    [Fact]
    public void AnUnknownFeatureIsReportedWithItsOwnCode()
    {
        var result = RoomSearchParser.Parse(new RoomSearchQuery(Feature: ["nonexistent"]), Catalog);

        result.Failure.Status.Should().Be(400);
        result.Failure.Code.Should().Be(ErrorCodes.SpacesRoomUnknownFeature);
    }
}
