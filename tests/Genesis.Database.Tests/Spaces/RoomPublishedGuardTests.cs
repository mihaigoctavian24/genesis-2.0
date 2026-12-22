using System.Net;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Spaces;

/// <summary>
/// D-11 through the API: a room that a published timetable still uses from today on cannot be deactivated, shrunk or retyped
/// (409 <c>spaces.room.has_published_occurrences</c>), while harmless changes go through; the guard is the SQL function, so Spaces
/// reads no timetable table.
/// </summary>
public sealed class RoomPublishedGuardTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await SpacesTestData.CreateAsync(fixture, nameof(RoomPublishedGuardTests), withScenario: true);

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private async Task<(Guid Room, string Tag)> RoomInUseAsync(DateTime day, bool published = true)
    {
        var sc = _data.Scenario!;
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(sc.OpenSemester);
            var room = await sc.NewRoomAsync(s);
            var series = await sc.NewSeriesAsync(s);
            await sc.NewOccurrenceAsync(s, series, 3, day, day.AddMinutes(80), room);
            if (published)
            {
                await s.ExecAsync("UPDATE timetable_version SET status = 'published', published_at = now() WHERE id = $1", sc.Version1);
            }

            await s.CommitAsync();
            await _data.Factory.InvalidateReferenceDataAsync("ref:spaces");
            return (room, (await _data.ReadRoomAsync(room)).ETag);
        }
    }

    private static Task<HttpResponseMessage> PatchAsync(HttpClient client, Guid room, RoomPatch patch, string tag) =>
        SpacesTestData.SendAsync(client, HttpMethod.Patch, $"/api/v1/rooms/{room}", patch, tag);

    [Fact]
    public async Task RoomPublishedGuard_deactivating_lowering_the_capacity_or_changing_the_type_is_409()
    {
        var (room, tag) = await RoomInUseAsync(DateTime.UtcNow.Date.AddDays(30));

        foreach (var patch in new[] { new RoomPatch(IsActive: false), new RoomPatch(Capacity: 10), new RoomPatch(RoomType: "lab"), new RoomPatch(RoomType: "virtual") })
        {
            await CalendarApiCalls.ExpectProblemAsync(
                await PatchAsync(_data.AsSg(), room, patch, tag), HttpStatusCode.Conflict, "spaces.room.has_published_occurrences", Ct);
        }

        (await _data.ReadRoomAsync(room)).Room.Should().Match<RoomDto>(r => r.IsActive && r.Capacity == 40 && r.RoomType == "seminar");
    }

    [Fact]
    public async Task RoomPublishedGuard_raising_the_capacity_renaming_or_restating_the_type_is_200()
    {
        var (room, tag) = await RoomInUseAsync(DateTime.UtcNow.Date.AddDays(30));

        var raised = await PatchAsync(_data.AsSg(), room, new RoomPatch(Capacity: 60, Name: "Sala mărită", RoomType: "seminar", Floor: 2, EventsOnly: false), tag);

        raised.StatusCode.Should().Be(HttpStatusCode.OK, because: await raised.Content.ReadAsStringAsync(Ct));
        (await raised.Content.ReadFromJsonAsync<RoomDto>(Ct))!.Capacity.Should().Be(60);
    }

    [Fact]
    public async Task RoomPublishedGuard_a_room_used_only_by_a_draft_or_only_in_the_past_may_be_deactivated()
    {
        var (draftRoom, draftTag) = await RoomInUseAsync(DateTime.UtcNow.Date.AddDays(30), published: false);
        (await PatchAsync(_data.AsSg(), draftRoom, new RoomPatch(IsActive: false), draftTag)).StatusCode.Should().Be(HttpStatusCode.OK);

        var (pastRoom, pastTag) = await RoomInUseAsync(DateTime.UtcNow.Date.AddDays(-40));
        (await PatchAsync(_data.AsSg(), pastRoom, new RoomPatch(IsActive: false), pastTag)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RoomPublishedGuard_an_unused_room_may_be_deactivated_and_reactivated()
    {
        var building = await _data.CreateBuildingAsync();
        var (room, tag) = await _data.CreateRoomAsync(building.Id, "FREE");

        var off = await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(IsActive: false), tag);
        off.StatusCode.Should().Be(HttpStatusCode.OK);
        (await PatchAsync(_data.AsSg(), room.Id, new RoomPatch(IsActive: true), off.Headers.ETag!.Tag)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RoomPublishedGuard_deactivating_a_room_already_inactive_is_not_a_change_the_guard_refuses()
    {
        var (room, tag) = await RoomInUseAsync(DateTime.UtcNow.Date.AddDays(30), published: false);
        var off = await PatchAsync(_data.AsSg(), room, new RoomPatch(IsActive: false), tag);
        off.StatusCode.Should().Be(HttpStatusCode.OK);

        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("UPDATE timetable_version SET status = 'published', published_at = now() WHERE id = $1", _data.Scenario!.Version1);
            await s.CommitAsync();
        }

        (await PatchAsync(_data.AsSg(), room, new RoomPatch(IsActive: false), off.Headers.ETag!.Tag)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RoomPublishedGuard_keeping_a_room_in_use_for_events_only_is_409()
    {
        var (room, tag) = await RoomInUseAsync(DateTime.UtcNow.Date.AddDays(30));

        await CalendarApiCalls.ExpectProblemAsync(
            await PatchAsync(_data.AsSg(), room, new RoomPatch(EventsOnly: true), tag), HttpStatusCode.Conflict, "spaces.room.has_published_occurrences", Ct);

        (await _data.ReadRoomAsync(room)).Room.EventsOnly.Should().BeFalse();
    }

    // A room with one commitment of an event booking over [from, to), and its tag.
    private async Task<(Guid Room, string Tag)> RoomBookedAsync(DateTime from, DateTime to, string status = "confirmed", string source = "event", bool expired = false)
    {
        var sc = _data.Scenario!;
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.LockAsync(sc.OpenSemester);
        var room = await sc.NewRoomAsync(s);
        var commitment = await sc.InsertCommitmentAsync(s, "room", room, from, to, status, bookingSource: source);
        if (expired)
        {
            await s.ExecAsync("UPDATE commitment SET expires_at = now() - interval '1 minute' WHERE id = $1", commitment);
        }

        await s.CommitAsync();
        await _data.Factory.InvalidateReferenceDataAsync("ref:spaces");
        return (room, (await _data.ReadRoomAsync(room)).ETag);
    }

    [Theory]
    [InlineData("confirmed", "event")]
    [InlineData("confirmed", "exam")]
    [InlineData("held", "event")]
    public async Task RoomPublishedGuard_a_future_event_booking_keeps_the_room_like_a_published_timetable(string status, string source)
    {
        var from = DateTime.UtcNow.Date.AddDays(20).AddHours(9);
        var (room, tag) = await RoomBookedAsync(from, from.AddHours(2), status, source);

        await CalendarApiCalls.ExpectProblemAsync(
            await PatchAsync(_data.AsSg(), room, new RoomPatch(IsActive: false), tag), HttpStatusCode.Conflict, "spaces.room.has_published_occurrences", Ct);
    }

    [Fact]
    public async Task RoomPublishedGuard_a_past_cancelled_expired_or_maintenance_booking_does_not_keep_the_room()
    {
        var future = DateTime.UtcNow.Date.AddDays(20).AddHours(9);
        var past = DateTime.UtcNow.Date.AddDays(-20).AddHours(9);
        foreach (var (from, status, source, expired) in new[]
                 {
                     (past, "confirmed", "event", false),
                     (future, "cancelled", "event", false),
                     (future, "held", "event", true),
                     (future, "confirmed", "maintenance", false),
                 })
        {
            var (room, tag) = await RoomBookedAsync(from, from.AddHours(2), status, source, expired);
            (await PatchAsync(_data.AsSg(), room, new RoomPatch(IsActive: false), tag)).StatusCode.Should().Be(HttpStatusCode.OK, because: $"{status} {source} booking, expired: {expired}");
        }
    }

    [Fact]
    public async Task RoomPublishedGuard_today_is_the_institutions_date_not_the_sessions()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("UPDATE institution SET time_zone = 'Etc/GMT+12'");
            await s.CommitAsync();
        }

        try
        {
            // Twelve hours behind UTC, the institution's today may still be the session's yesterday: an occurrence on it is current.
            var today = DateTime.UtcNow.AddHours(-12).Date;
            var (current, currentTag) = await RoomInUseAsync(today.AddHours(23));
            await CalendarApiCalls.ExpectProblemAsync(
                await PatchAsync(_data.AsSg(), current, new RoomPatch(IsActive: false), currentTag), HttpStatusCode.Conflict, "spaces.room.has_published_occurrences", Ct);

            await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
            {
                await s.ExecAsync("UPDATE institution SET time_zone = 'Etc/GMT-14'");
                await s.CommitAsync();
            }

            // Fourteen hours ahead, the institution's yesterday may still be the session's today: an occurrence on it is past.
            var yesterday = DateTime.UtcNow.AddHours(14).Date.AddDays(-1);
            var (past, pastTag) = await RoomInUseAsync(yesterday.AddHours(1));
            (await PatchAsync(_data.AsSg(), past, new RoomPatch(IsActive: false), pastTag)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
            await s.ExecAsync("UPDATE institution SET time_zone = 'Europe/Bucharest'");
            await s.CommitAsync();
        }
    }
}
