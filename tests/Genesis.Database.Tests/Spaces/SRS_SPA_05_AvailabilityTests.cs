using System.Globalization;
using System.Net;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// SRS-SPA-05 through the API (D-10): <c>GET /rooms/availability</c>, hosted by Bookings, lists the active rooms that have no
/// commitment overlapping the interval, smallest sufficient first. A cancelled commitment does not count, an adjacent one does
/// not overlap, an expired hold no longer counts, and a divisible room is busy when the room, any of its parts or its whole is,
/// whether or not the ledger mirrored the use (P08 section 3.1).
/// </summary>
public sealed class SRS_SPA_05_AvailabilityTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;
    private BuildingDto _building = null!;
    private RoomDto _small = null!;
    private RoomDto _mid = null!;
    private RoomDto _big = null!;
    private RoomDto _online = null!;
    private RoomDto _whole = null!;
    private RoomDto _partOne = null!;
    private RoomDto _partTwo = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // 2027-04-06 is a Tuesday, in teaching week 6 (the week of Monday 2027-04-05); Bucharest is on UTC+3 that day.
    private static DateTime Utc(int month, int day, int hour, int minute) => new(2027, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static string Iso(DateTime value) => value.ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public async ValueTask InitializeAsync()
    {
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_SPA_05_AvailabilityTests), withScenario: true);
        _building = await _data.CreateBuildingAsync();
        _small = (await _data.CreateRoomAsync(_building.Id, "S1", "seminar", 30, """{"projector":true}""")).Room;
        _mid = (await _data.CreateRoomAsync(_building.Id, "M1", "lecture_room", 60, """{"projector":true}""")).Room;
        _big = (await _data.CreateRoomAsync(_building.Id, "L1", "lecture_room", 120)).Room;
        _online = (await _data.CreateRoomAsync(_building.Id, "V1", "virtual")).Room;
        _partOne = (await _data.CreateRoomAsync(_building.Id, "P1", "seminar", 40)).Room;
        _partTwo = (await _data.CreateRoomAsync(_building.Id, "P2", "seminar", 40)).Room;
        var whole = await _data.CreateRoomAsync(_building.Id, "W1", "lecture_room", 90);
        using var composed = await SpacesTestData.SendAsync(
            _data.AsSg(), HttpMethod.Put, $"/api/v1/rooms/{whole.Room.Id}/composition", new RoomCompositionUpdate([_partOne.Id, _partTwo.Id]), whole.ETag);
        composed.StatusCode.Should().Be(HttpStatusCode.OK, because: await composed.Content.ReadAsStringAsync(Ct));
        _whole = (await composed.Content.ReadFromJsonAsync<RoomDto>(Ct))!;

        // An events-only room and an inactive room are never offered by default.
        using var gala = await SpacesTestData.SendAsync(
            _data.AsSg(), HttpMethod.Post, "/api/v1/rooms", new RoomCreate(_building.Id, "G1", "lecture_room", 0, 500, EventsOnly: true));
        gala.StatusCode.Should().Be(HttpStatusCode.Created);
        var retired = await _data.CreateRoomAsync(_building.Id, "X1", "seminar", 35);
        using var deactivated = await SpacesTestData.SendAsync(
            _data.AsSg(), HttpMethod.Patch, $"/api/v1/rooms/{retired.Room.Id}", new RoomPatch(IsActive: false), retired.ETag);
        deactivated.StatusCode.Should().Be(HttpStatusCode.OK, because: await deactivated.Content.ReadAsStringAsync(Ct));
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private async Task CommitAsync(Guid room, DateTime from, DateTime to, string status = "confirmed")
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.LockAsync(_data.Scenario!.OpenSemester);
        await _data.Scenario.InsertCommitmentAsync(s, "room", room, from, to, status);
        await s.CommitAsync();
    }

    private async Task<RoomAvailabilityDto[]> FreeAsync(string query, HttpClient? client = null)
    {
        using var response = await (client ?? _data.AsSg()).GetAsync($"/api/v1/rooms/availability?building={_building.Code}&" + query, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<RoomAvailabilityDto[]>(Ct))!;
    }

    private static string Window(DateTime from, DateTime to) => $"from={Iso(from)}&to={Iso(to)}";

    private static string[] Numbers(RoomAvailabilityDto[] rooms) => [.. rooms.Select(r => r.Number)];

    [Fact]
    public async Task SRS_SPA_05_every_active_physical_room_is_free_when_nothing_is_committed()
    {
        var free = await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)));

        Numbers(free).Should().Equal("S1", "P1", "P2", "M1", "W1", "L1");
        free.Select(r => r.CapacityFit).Should().Equal(1, 2, 3, 4, 5, 6);
        Numbers(free).Should().NotContain(["G1", "X1", "V1"]);
    }

    [Fact]
    public async Task SRS_SPA_05_a_commitment_that_overlaps_the_interval_makes_the_room_busy()
    {
        await CommitAsync(_mid.Id, Utc(4, 6, 10, 0), Utc(4, 6, 11, 0));

        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 30), Utc(4, 6, 11, 30)))).Should().NotContain("M1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 9, 0), Utc(4, 6, 10, 30)))).Should().NotContain("M1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 9, 0), Utc(4, 6, 12, 0)))).Should().NotContain("M1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 15), Utc(4, 6, 10, 45)))).Should().NotContain("M1");
    }

    [Fact]
    public async Task SRS_SPA_05_an_interval_that_only_touches_a_commitment_leaves_the_room_free()
    {
        await CommitAsync(_mid.Id, Utc(4, 6, 10, 0), Utc(4, 6, 11, 0));

        Numbers(await FreeAsync(Window(Utc(4, 6, 9, 0), Utc(4, 6, 10, 0)))).Should().Contain("M1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 11, 0), Utc(4, 6, 12, 0)))).Should().Contain("M1");
    }

    [Fact]
    public async Task SRS_SPA_05_a_cancelled_commitment_does_not_occupy_the_room()
    {
        await CommitAsync(_mid.Id, Utc(4, 6, 10, 0), Utc(4, 6, 11, 0), status: "cancelled");

        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)))).Should().Contain("M1");
    }

    [Fact]
    public async Task SRS_SPA_05_a_held_commitment_occupies_the_room_like_a_confirmed_one()
    {
        await CommitAsync(_small.Id, Utc(4, 6, 10, 0), Utc(4, 6, 11, 0), status: "held");

        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)))).Should().NotContain("S1");
    }

    [Fact]
    public async Task SRS_SPA_05_a_use_mirrored_on_the_whole_and_its_parts_as_the_P08_ledger_writes_it_makes_all_busy()
    {
        // The ledger writes a use of the whole on the whole and on each part (P08 section 3.1).
        foreach (var room in new[] { _whole.Id, _partOne.Id, _partTwo.Id })
        {
            await CommitAsync(room, Utc(4, 6, 10, 0), Utc(4, 6, 11, 0));
        }

        var busy = await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)));

        Numbers(busy).Should().Equal("S1", "M1", "L1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 11, 0), Utc(4, 6, 12, 0)))).Should().Contain(["W1", "P1", "P2"]);
    }

    [Fact]
    public async Task SRS_SPA_05_a_commitment_only_on_a_part_makes_the_whole_busy_and_leaves_the_other_part_free()
    {
        await CommitAsync(_partOne.Id, Utc(4, 7, 10, 0), Utc(4, 7, 11, 0));

        var free = Numbers(await FreeAsync(Window(Utc(4, 7, 10, 0), Utc(4, 7, 11, 0))));

        free.Should().NotContain(["P1", "W1"]).And.Contain("P2");
    }

    [Fact]
    public async Task SRS_SPA_05_a_commitment_only_on_the_whole_makes_every_part_busy()
    {
        await CommitAsync(_whole.Id, Utc(4, 8, 10, 0), Utc(4, 8, 11, 0));

        Numbers(await FreeAsync(Window(Utc(4, 8, 10, 0), Utc(4, 8, 11, 0)))).Should().NotContain(["W1", "P1", "P2"]);
    }

    [Fact]
    public async Task SRS_SPA_05_a_hold_that_expired_no_longer_occupies_the_room()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(_data.Scenario!.OpenSemester);
            var hold = await _data.Scenario.InsertCommitmentAsync(s, "room", _big.Id, Utc(4, 9, 10, 0), Utc(4, 9, 11, 0), "held");
            await s.ExecAsync("UPDATE commitment SET expires_at = now() - interval '1 minute' WHERE id = $1", hold);
            await s.CommitAsync();
        }

        Numbers(await FreeAsync(Window(Utc(4, 9, 10, 0), Utc(4, 9, 11, 0)))).Should().Contain("L1");
    }

    [Fact]
    public async Task SRS_SPA_05_the_filters_of_the_room_search_apply_and_the_smallest_sufficient_room_comes_first()
    {
        var free = await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)) + "&minCapacity=50");
        Numbers(free).Should().Equal("M1", "W1", "L1");
        free.Select(r => r.CapacityFit).Should().Equal(1, 2, 3);

        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)) + "&feature=projector")).Should().Equal("S1", "M1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)) + "&type=lecture_room&type=seminar&minCapacity=100")).Should().Equal("L1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)) + "&minCapacity=100&includeVirtual=true")).Should().Equal("L1", "V1");
        Numbers(await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)) + "&purpose=events")).Should().Equal("G1");
    }

    [Fact]
    public async Task SRS_SPA_05_a_week_day_and_time_in_the_institution_time_zone_equal_the_same_interval_in_instants()
    {
        await CommitAsync(_mid.Id, Utc(4, 6, 10, 0), Utc(4, 6, 11, 0));
        var semester = _data.Scenario!.OpenSemester;

        // 13:00 to 14:00 in Bucharest on the Tuesday of week 6 is 10:00 to 11:00 UTC.
        var byWeek = await FreeAsync($"semester={semester}&week=6&day=2&start=13:00&end=14:00");
        var byInstants = await FreeAsync(Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0)));

        Numbers(byWeek).Should().Equal(Numbers(byInstants)).And.NotContain("M1");
    }

    [Fact]
    public async Task SRS_SPA_05_the_week_form_follows_the_clock_change_of_the_week()
    {
        // The clocks go forward on Sunday 2027-03-28 (week 4, day 7): 10:00 to 12:00 there is 07:00 to 09:00 UTC, not 08:00 to 10:00.
        await CommitAsync(_mid.Id, Utc(3, 28, 9, 0), Utc(3, 28, 10, 0));
        await CommitAsync(_small.Id, Utc(3, 28, 8, 30), Utc(3, 28, 9, 0));
        var semester = _data.Scenario!.OpenSemester;

        var free = Numbers(await FreeAsync($"semester={semester}&week=4&day=7&start=10:00&end=12:00"));

        free.Should().Contain("M1", "its commitment starts when the interval ends").And.NotContain("S1");
    }

    [Fact]
    public async Task SRS_SPA_05_a_local_time_that_does_not_exist_is_refused()
    {
        var semester = _data.Scenario!.OpenSemester;

        using var response = await _data.AsSg().GetAsync($"/api/v1/rooms/availability?semester={semester}&week=4&day=7&start=03:30&end=05:00", Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Theory]
    [InlineData("")]
    [InlineData("from=2027-04-06T10:00:00Z")]
    [InlineData("from=2027-04-06T11:00:00Z&to=2027-04-06T10:00:00Z")]
    [InlineData("from=2027-04-06T10:00:00Z&to=2027-04-06T10:00:00Z")]
    [InlineData("from=2027-04-06T10:00:00Z&to=2027-05-10T10:00:00Z")]
    [InlineData("from=yesterday&to=tomorrow")]
    [InlineData("from=2027-04-06T10:00:00Z&to=2027-04-06T11:00:00Z&week=6")]
    [InlineData("week=6&day=2&start=13:00&end=14:00")]
    [InlineData("semester=SEM&week=0&day=2&start=13:00&end=14:00")]
    [InlineData("semester=SEM&week=6&day=8&start=13:00&end=14:00")]
    [InlineData("semester=SEM&week=6&day=2&start=13:07&end=14:00")]
    [InlineData("semester=SEM&week=6&day=2&start=14:00&end=13:00")]
    [InlineData("semester=SEM&week=99&day=2&start=13:00&end=14:00")]
    [InlineData("from=2027-04-06T10:00:00Z&to=2027-04-06T11:00:00Z&minCapacity=0")]
    public async Task SRS_SPA_05_an_interval_that_is_not_valid_is_a_malformed_request(string query)
    {
        var url = "/api/v1/rooms/availability?" + query.Replace("SEM", _data.Scenario!.OpenSemester.ToString(), StringComparison.Ordinal);

        using var response = await _data.AsSg().GetAsync(url, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.BadRequest, "request.malformed", Ct);
    }

    [Fact]
    public async Task SRS_SPA_05_an_unknown_feature_is_400_and_an_unknown_semester_404()
    {
        using var unknownFeature = await _data.AsSg().GetAsync($"/api/v1/rooms/availability?{Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0))}&feature=nonexistent", Ct);
        await CalendarApiCalls.ExpectProblemAsync(unknownFeature, HttpStatusCode.BadRequest, "spaces.room.unknown_feature", Ct);

        using var unknownSemester = await _data.AsSg().GetAsync($"/api/v1/rooms/availability?semester={Guid.NewGuid()}&week=1&day=1&start=08:00&end=09:00", Ct);
        await CalendarApiCalls.ExpectProblemAsync(unknownSemester, HttpStatusCode.NotFound, "resource.not_found", Ct);
    }

    [Fact]
    public async Task SRS_SPA_05_the_general_and_the_faculty_secretariat_ask_and_a_teacher_or_the_dean_office_do_not()
    {
        var window = Window(Utc(4, 6, 10, 0), Utc(4, 6, 11, 0));

        (await FreeAsync(window, _data.AsSf())).Should().NotBeEmpty();
        (await FreeAsync(window, _data.AsAdmin())).Should().NotBeEmpty();
        foreach (var role in new[] { "teacher", "dean_office", "student" })
        {
            using var response = await _data.Client(role).GetAsync("/api/v1/rooms/availability?" + window, Ct);
            await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        }

        using var anonymous = await _data.Anonymous().GetAsync("/api/v1/rooms/availability?" + window, Ct);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
