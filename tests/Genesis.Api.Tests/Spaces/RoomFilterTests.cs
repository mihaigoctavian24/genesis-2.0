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

    private static string[] Numbers(SpacesResult<RoomSearchPage> result) =>
        [.. result.Value.Items.Select(i => i.Room.BuildingCode + "-" + i.Room.Number)];

    private static SpacesResult<RoomSearchPage> Run(RoomSearchCriteria criteria) => RoomFilter.Search(Rooms(), criteria);

    [Fact]
    public void ByDefaultRoomsAreByBuildingAndNumberWithoutVirtualOrEventsOnlyRooms()
    {
        var result = Run(new RoomSearchCriteria());

        Numbers(result).Should().Equal("A-101", "A-102", "A-201", "B-AMF", "B-B10", "B-B2");
        result.Value.HasMore.Should().BeFalse();
        result.Value.NextCursor.Should().BeNull();
    }

    [Fact]
    public void RepeatedTypesAreAlternatives()
    {
        var result = Run(new RoomSearchCriteria { Types = ["amphitheatre", "lecture_room"] });

        Numbers(result).Should().Equal("A-101", "B-AMF");
    }

    [Fact]
    public void ASmallestSufficientRoomComesBeforeALargerOneUnderCapacityFit()
    {
        var result = Run(new RoomSearchCriteria { MinCapacity = 32, Sort = RoomSort.CapacityFit });

        Numbers(result).Should().Equal("A-102", "B-B10", "B-B2", "A-101", "B-AMF");
    }

    [Fact]
    public void VirtualRoomsAppearOnlyWhenAskedForAndThenLast()
    {
        Numbers(Run(new RoomSearchCriteria { IncludeVirtual = true, Sort = RoomSort.CapacityFit })).Should().EndWith("B-ONLINE");
        Numbers(Run(new RoomSearchCriteria { Types = ["virtual"], MinCapacity = 1000 })).Should().Equal("B-ONLINE");
        Numbers(Run(new RoomSearchCriteria { Types = ["seminar"], IncludeVirtual = true, Sort = RoomSort.CapacityFit })).Should().Equal("A-102", "B-B10", "B-B2", "B-ONLINE");
    }

    [Fact]
    public void ARoomUsedOnlyForEventsIsLeftOutOfPlanningAndFoundForEvents()
    {
        Numbers(Run(new RoomSearchCriteria { Types = ["amphitheatre"] })).Should().Equal("B-AMF");
        Numbers(Run(new RoomSearchCriteria { Types = ["amphitheatre"], Purpose = RoomPurpose.Events })).Should().Equal("B-GALA");
        Numbers(Run(new RoomSearchCriteria { Types = ["amphitheatre"], Purpose = RoomPurpose.All, Sort = RoomSort.CapacityFit })).Should().Equal("B-AMF", "B-GALA");
    }

    [Fact]
    public void ActiveFloorBuildingAndTextNarrowTheResult()
    {
        Numbers(Run(new RoomSearchCriteria { Active = false })).Should().Equal("B-B2");
        Numbers(Run(new RoomSearchCriteria { Floor = 2 })).Should().Equal("A-201");
        Numbers(Run(new RoomSearchCriteria { BuildingCodes = ["B"], Floor = 1 })).Should().Equal("B-B10", "B-B2");
        Numbers(Run(new RoomSearchCriteria { BuildingIds = [BuildingA], Floor = 1 })).Should().Equal("A-101", "A-102");
        Numbers(Run(new RoomSearchCriteria { Text = "LABOR" })).Should().Equal("A-201");
        Numbers(Run(new RoomSearchCriteria { Text = "10" })).Should().Equal("A-101", "A-102", "B-B10");
    }

    [Fact]
    public void FeatureClausesAreAllRequiredAndRoomsWithoutTheFeatureDoNotMatch()
    {
        var clauses = FeatureFilter.Parse(["projector", "pcs>=24", "os:linux"], Catalog).Clauses;

        Numbers(Run(new RoomSearchCriteria { Features = clauses })).Should().Equal("A-201");
        Numbers(Run(new RoomSearchCriteria { Features = FeatureFilter.Parse(["projector"], Catalog).Clauses })).Should().Equal("A-101", "A-201", "B-AMF");
        Numbers(Run(new RoomSearchCriteria { Features = FeatureFilter.Parse(["pcs<=23"], Catalog).Clauses })).Should().BeEmpty();
        Numbers(Run(new RoomSearchCriteria { Features = FeatureFilter.Parse(["pcs=24"], Catalog).Clauses })).Should().Equal("A-201");
        Numbers(Run(new RoomSearchCriteria { Features = FeatureFilter.Parse(["os:windows"], Catalog).Clauses })).Should().BeEmpty();
    }

    [Fact]
    public void PagesFollowTheKeysetAndCoverEveryRoomOnce()
    {
        var all = Numbers(Run(new RoomSearchCriteria { Sort = RoomSort.CapacityFit, IncludeVirtual = true, Purpose = RoomPurpose.All }));
        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = Run(new RoomSearchCriteria { Sort = RoomSort.CapacityFit, IncludeVirtual = true, Purpose = RoomPurpose.All, Limit = 3, Cursor = cursor });
            seen.AddRange(Numbers(page));
            cursor = page.Value.NextCursor;
            pages++;
            page.Value.HasMore.Should().Be(cursor is not null);
        }
        while (cursor is not null);

        seen.Should().Equal(all);
        pages.Should().Be(3);
    }

    [Fact]
    public void ANameSortPutsRoomsWithoutANameLastAndPagesThroughThem()
    {
        var first = Run(new RoomSearchCriteria { Sort = RoomSort.Name, Limit = 3 });
        var second = Run(new RoomSearchCriteria { Sort = RoomSort.Name, Limit = 3, Cursor = first.Value.NextCursor });

        Numbers(first).Should().Equal("B-AMF", "A-201", "A-101");
        Numbers(second).Should().Equal("A-102", "B-B10", "B-B2");
    }

    [Fact]
    public void ACursorOfAnotherSortIsRefused()
    {
        var byNumber = Run(new RoomSearchCriteria { Sort = RoomSort.Number, Limit = 1 });

        var result = Run(new RoomSearchCriteria { Sort = RoomSort.CapacityFit, Cursor = byNumber.Value.NextCursor });

        result.IsSuccess.Should().BeFalse();
        result.Failure.Status.Should().Be(400);
        result.Failure.Code.Should().Be(ErrorCodes.MalformedRequest);
        Run(new RoomSearchCriteria { Cursor = "garbage" }).IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void ALimitOfNoneReturnsEveryMatch()
    {
        var result = Run(new RoomSearchCriteria { Limit = null });

        result.Value.Items.Should().HaveCount(6);
        result.Value.NextCursor.Should().BeNull();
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
