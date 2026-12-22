using System.Net;
using Genesis.Contracts;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// SRS-SPA-06 and SRS-SPA-10 through the API: the room list is searched with the smallest sufficient room first, virtual and
/// events-only rooms stay out unless asked for, the answer is conditional, the unfiltered list is served from the reference
/// cache until a write drops it, and a parameter that is not valid is 400.
/// </summary>
public sealed class SRS_SPA_06_RoomSearchApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;
    private BuildingDto _building = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_SPA_06_RoomSearchApiTests));
        _building = await _data.CreateBuildingAsync();
        await _data.CreateRoomAsync(_building.Id, "A300", "amphitheatre", 300);
        await _data.CreateRoomAsync(_building.Id, "B32", "seminar", 32);
        await _data.CreateRoomAsync(_building.Id, "C60", "lecture_room", 60);
        await _data.CreateRoomAsync(_building.Id, "V1", "virtual");
        using var gala = await SpacesTestData.SendAsync(
            _data.AsSg(), HttpMethod.Post, "/api/v1/rooms", new RoomCreate(_building.Id, "G500", "lecture_room", 0, 500, EventsOnly: true));
        gala.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private async Task<Page<RoomDto>> SearchAsync(string query, HttpClient? client = null)
    {
        using var response = await (client ?? _data.AsSg()).GetAsync($"/api/v1/rooms?building={_building.Code}&{query}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<Page<RoomDto>>(Ct))!;
    }

    private static string[] Numbers(Page<RoomDto> page) => [.. page.Items.Select(r => r.Number)];

    [Fact]
    public async Task SRS_SPA_06_repeated_types_are_alternatives_and_the_smallest_sufficient_room_comes_first()
    {
        Numbers(await SearchAsync("type=amphitheatre&type=lecture_room")).Should().Equal("A300", "C60");
        Numbers(await SearchAsync("minCapacity=32")).Should().Equal("B32", "C60", "A300");
        Numbers(await SearchAsync("minCapacity=33")).Should().Equal("C60", "A300");
        Numbers(await SearchAsync("minCapacity=32&sort=number")).Should().Equal("A300", "B32", "C60");
    }

    [Fact]
    public async Task SRS_SPA_10_a_virtual_room_is_listed_only_when_asked_for_and_then_last()
    {
        Numbers(await SearchAsync("minCapacity=1")).Should().NotContain("V1");
        Numbers(await SearchAsync("type=virtual")).Should().Equal("V1");
        Numbers(await SearchAsync("minCapacity=1000&includeVirtual=true")).Should().Equal("V1");
        Numbers(await SearchAsync("minCapacity=32&includeVirtual=true")).Should().Equal("B32", "C60", "A300", "V1");
    }

    [Fact]
    public async Task SRS_SPA_06_a_room_used_only_for_events_is_left_out_of_planning()
    {
        Numbers(await SearchAsync("type=lecture_room")).Should().Equal("C60");
        Numbers(await SearchAsync("type=lecture_room&purpose=events")).Should().Equal("G500");
        Numbers(await SearchAsync("type=lecture_room&purpose=all&sort=capacityFit")).Should().Equal("C60", "G500");
    }

    [Fact]
    public async Task SRS_SPA_06_pages_follow_the_cursor_without_repeating_or_skipping_a_room()
    {
        var first = await SearchAsync("limit=2&sort=capacityFit&purpose=all&includeVirtual=true");
        var second = await SearchAsync($"limit=2&sort=capacityFit&purpose=all&includeVirtual=true&cursor={Uri.EscapeDataString(first.NextCursor!)}");
        var third = await SearchAsync($"limit=2&sort=capacityFit&purpose=all&includeVirtual=true&cursor={Uri.EscapeDataString(second.NextCursor!)}");

        Numbers(first).Should().Equal("B32", "C60");
        Numbers(second).Should().Equal("A300", "G500");
        Numbers(third).Should().Equal("V1");
        first.HasMore.Should().BeTrue();
        third.HasMore.Should().BeFalse();
        third.NextCursor.Should().BeNull();
    }

    [Fact]
    public async Task SRS_SPA_06_the_answer_is_conditional_and_a_change_of_a_room_changes_the_tag()
    {
        var url = $"/api/v1/rooms?building={_building.Code}&type=seminar";
        using var first = await _data.AsSg().GetAsync(url, Ct);
        var tag = first.Headers.ETag!.Tag;

        using var unchanged = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, url, ifNoneMatch: tag);
        unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);

        var (room, roomTag) = await _data.CreateRoomAsync(_building.Id, "D40", "seminar", 40);
        using var added = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, url, ifNoneMatch: tag);
        added.StatusCode.Should().Be(HttpStatusCode.OK);
        var addedTag = added.Headers.ETag!.Tag;
        addedTag.Should().NotBe(tag);

        using var patched = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room.Id}", new RoomPatch(Capacity: 45), roomTag);
        patched.StatusCode.Should().Be(HttpStatusCode.OK);
        using var changed = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, url, ifNoneMatch: addedTag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        changed.Headers.ETag!.Tag.Should().NotBe(addedTag);
    }

    [Fact]
    public async Task SRS_SPA_06_the_unfiltered_list_is_cached_until_a_write_drops_it()
    {
        // The host runs on a clock that stands still, and the cache treats an entry made at the very instant of the last
        // invalidation as dropped; moving the clock on lets the first read be kept.
        _data.Factory.Clock.Advance(TimeSpan.FromSeconds(1));
        Numbers(await SearchAsync("type=seminar")).Should().Equal("B32");

        // A change behind the API's back is not seen while the cached list stands...
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("UPDATE room SET room_type = 'lab' WHERE number = 'B32'");
            await s.CommitAsync();
        }

        Numbers(await SearchAsync("type=seminar")).Should().Equal("B32");

        // ...and is, once the cache is dropped.
        await _data.Factory.InvalidateReferenceDataAsync("ref:spaces");
        Numbers(await SearchAsync("type=seminar")).Should().BeEmpty();
        Numbers(await SearchAsync("type=lab")).Should().Equal("B32");
    }

    [Fact]
    public async Task SRS_SPA_06_a_write_through_the_api_is_seen_by_the_next_search()
    {
        var (room, tag) = await _data.CreateRoomAsync(_building.Id, "E35", "seminar", 35);
        Numbers(await SearchAsync("minCapacity=34&maxNothing=1")).Should().Contain("E35");

        using var patched = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{room.Id}", new RoomPatch(Capacity: 31), tag);
        patched.StatusCode.Should().Be(HttpStatusCode.OK);

        Numbers(await SearchAsync("minCapacity=34")).Should().NotContain("E35");
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=201")]
    [InlineData("minCapacity=0")]
    [InlineData("floor=500")]
    [InlineData("type=nonsense")]
    [InlineData("sort=-capacity")]
    [InlineData("purpose=everything")]
    [InlineData("cursor=garbage")]
    [InlineData("building=lower;case")]
    [InlineData("feature=pcs%3E%3E2")]
    public async Task SRS_SPA_06_a_parameter_that_is_not_valid_is_400(string query)
    {
        using var response = await _data.AsSg().GetAsync("/api/v1/rooms?" + query, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Fact]
    public async Task SRS_SPA_06_a_cursor_of_another_sort_is_400()
    {
        var byNumber = await SearchAsync("limit=1&sort=number");

        using var response = await _data.AsSg().GetAsync($"/api/v1/rooms?building={_building.Code}&sort=capacityFit&cursor={Uri.EscapeDataString(byNumber.NextCursor!)}", Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Fact]
    public async Task SRS_SPA_06_a_value_that_is_not_a_number_is_refused_before_the_search()
    {
        using var response = await _data.AsSg().GetAsync("/api/v1/rooms?floor=high", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("general_secretariat", HttpStatusCode.OK)]
    [InlineData("faculty_secretariat", HttpStatusCode.OK)]
    [InlineData("dean_office", HttpStatusCode.OK)]
    [InlineData("teacher", HttpStatusCode.OK)]
    [InlineData("student", HttpStatusCode.Forbidden)]
    public async Task SRS_SPA_06_staff_and_teachers_search_and_students_do_not(string role, HttpStatusCode expected)
    {
        using var response = await _data.Client(role).GetAsync("/api/v1/rooms", Ct);

        response.StatusCode.Should().Be(expected);
    }
}
