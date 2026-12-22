using System.Net;
using Genesis.Contracts.Bookings;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Bookings;

/// <summary>
/// SRS-SPA-07 (D-17, TH-11): <c>GET /rooms/{id}/occupancy</c> answers what occupies a room in a teaching week, with the faculty
/// and kind of each commitment and the secretariat's own bookings told apart; a faculty secretariat sees no title on the
/// commitments of other faculties. <c>GET /semesters/{id}/occupancy-heatmap</c> answers the share of active rooms in use by
/// weekday and slot. Week 6 of the scenario's semester starts on Monday 5 April 2027; Bucharest is on UTC+3 that week.
/// </summary>
public sealed class SRS_SPA_07_OccupancyTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Scenario Sc => _data.Scenario!;

    private static DateTime Utc(int day, int hour, int minute) => new(2027, 4, day, hour, minute, 0, DateTimeKind.Utc);

    public async ValueTask InitializeAsync() =>
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_SPA_07_OccupancyTests), withScenario: true);

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    // Tuesday 6 April, 10:00-11:20 local: a session of F1; Wednesday 11:00-12:20: a session of F2; Thursday 9:00-10:00: a booking of
    // the general secretariat; Friday 9:00-10:00: a cancelled one and an expired hold, which occupy nothing.
    private async Task SeedWeekAsync()
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);

        var one = await Sc.NewOccurrenceAsync(s, Sc.Series1, 6, Utc(6, 7, 0), Utc(6, 8, 20), Sc.Room1);
        await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, Utc(6, 7, 0), Utc(6, 8, 20), occurrence: one, faculty: Sc.F1, title: "Statistică F1");

        var two = await Sc.NewOccurrenceAsync(s, Sc.Series2, 6, Utc(7, 8, 0), Utc(7, 9, 20), Sc.Room1, Sc.F2, Sc.VersionF2);
        await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, Utc(7, 8, 0), Utc(7, 9, 20), occurrence: two, faculty: Sc.F2, title: "Contabilitate F2");

        await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, Utc(8, 6, 0), Utc(8, 7, 0), generalSecretariat: true, bookingSource: "event", title: "Ședință SG");

        await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, Utc(9, 6, 0), Utc(9, 7, 0), status: "cancelled", generalSecretariat: true, booking: Sc.ExamBooking, bookingSource: "exam", title: "Anulat");
        var expired = await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, Utc(9, 6, 0), Utc(9, 7, 0), status: "held", generalSecretariat: true, booking: Sc.ExamBooking, bookingSource: "hold", title: "Expirat");
        await s.ExecAsync("UPDATE commitment SET expires_at = now() - interval '1 hour' WHERE id = $1", expired);
        await s.CommitAsync();
    }

    private HttpClient SecretariatOf(params Guid[] faculties)
    {
        var client = _data.Client("faculty_secretariat");
        client.DefaultRequestHeaders.Add(HeaderSnapshotReader.FacultiesHeader, string.Join(',', faculties));
        return client;
    }

    private static async Task<RoomOccupancyDto> OccupancyAsync(HttpClient client, Guid room, string query = "semester=current&week=6")
    {
        using var response = await client.GetAsync($"/api/v1/rooms/{room}/occupancy?{query}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<RoomOccupancyDto>(Ct))!;
    }

    private static async Task<OccupancyHeatmapDto> HeatmapAsync(HttpClient client, string query = "week=6", string semester = "current")
    {
        using var response = await client.GetAsync($"/api/v1/semesters/{semester}/occupancy-heatmap?{query}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<OccupancyHeatmapDto>(Ct))!;
    }

    private async Task<Guid> AddPartAsync(Guid whole)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        var part = await Sc.NewRoomAsync(s);
        await s.ExecAsync("INSERT INTO room_composition (whole_room_id, part_room_id) VALUES ($1, $2)", whole, part);
        await s.CommitAsync();
        return part;
    }

    [Fact]
    public async Task SRS_SPA_07_the_week_lists_the_live_commitments_with_faculty_and_kind_and_the_secretariat_booking_apart()
    {
        await SeedWeekAsync();

        var week = await OccupancyAsync(_data.AsSg(), Sc.Room1);

        week.Week.Should().Be(6);
        week.From.Should().Be(new DateOnly(2027, 4, 5));
        week.To.Should().Be(new DateOnly(2027, 4, 11));
        week.Entries.Select(e => (e.FacultyId, e.SourceKind, e.IsSgBooking, e.Status)).Should().Equal(
            (Sc.F1, "occurrence", false, "confirmed"),
            (Sc.F2, "occurrence", false, "confirmed"),
            ((Guid?)null, "event", true, "confirmed"));
        week.Entries[0].StartsAt.Should().Be(new DateTimeOffset(2027, 4, 6, 10, 0, 0, TimeSpan.FromHours(3)));
        week.Entries[0].EndsAt.Should().Be(new DateTimeOffset(2027, 4, 6, 11, 20, 0, TimeSpan.FromHours(3)));
        week.Entries.Select(e => e.Title).Should().Equal("Statistică F1", "Contabilitate F2", "Ședință SG");
    }

    [Fact]
    public async Task SRS_SPA_07_the_adjacent_weeks_do_not_show_the_commitments_of_this_one()
    {
        await SeedWeekAsync();

        (await OccupancyAsync(_data.AsSg(), Sc.Room1, "semester=current&week=5")).Entries.Should().BeEmpty();
        (await OccupancyAsync(_data.AsSg(), Sc.Room1, "semester=current&week=7")).Entries.Should().BeEmpty();
        (await OccupancyAsync(_data.AsSg(), Sc.Room2)).Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_SPA_07_a_faculty_secretariat_sees_no_title_on_the_commitments_of_other_faculties_nor_on_the_secretariat_bookings()
    {
        await SeedWeekAsync();

        var asF1 = await OccupancyAsync(SecretariatOf(Sc.F1), Sc.Room1);
        var asF2 = await OccupancyAsync(SecretariatOf(Sc.F2), Sc.Room1);
        var asSg = await OccupancyAsync(_data.AsSg(), Sc.Room1);

        asF1.Entries.Select(e => e.Title).Should().Equal("Statistică F1", null, null);
        asF2.Entries.Select(e => e.Title).Should().Equal(null, "Contabilitate F2", null);
        asSg.Entries.Select(e => e.Title).Should().Equal("Statistică F1", "Contabilitate F2", "Ședință SG");
        asF1.Entries.Select(e => e.FacultyId).Should().Equal(Sc.F1, Sc.F2, null);
    }

    [Fact]
    public async Task SRS_SPA_07_the_tag_follows_what_the_caller_may_see_and_a_matching_tag_answers_304()
    {
        await SeedWeekAsync();
        var url = $"/api/v1/rooms/{Sc.Room1}/occupancy?semester=current&week=6";

        using var sg = await _data.AsSg().GetAsync(url, Ct);
        using var sf = await SecretariatOf(Sc.F1).GetAsync(url, Ct);
        sg.Headers.ETag!.Tag.Should().NotBe(sf.Headers.ETag!.Tag, because: "the titles a caller sees are part of the answer");

        using var again = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, url, ifNoneMatch: sg.Headers.ETag.Tag);
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_SPA_07_a_use_of_a_divisible_room_appears_on_the_whole_and_on_the_part_once()
    {
        var part = await AddPartAsync(Sc.Room2);
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(Sc.OpenSemester);

            // The ledger writes a use of the whole on the whole and on each part; a use of the part alone only on the part.
            await Sc.InsertCommitmentAsync(s, "room", Sc.Room2, Utc(8, 6, 0), Utc(8, 7, 0), generalSecretariat: true, title: "Întreg");
            await Sc.InsertCommitmentAsync(s, "room", part, Utc(8, 6, 0), Utc(8, 7, 0), generalSecretariat: true, title: "Întreg");
            await Sc.InsertCommitmentAsync(s, "room", part, Utc(8, 9, 0), Utc(8, 10, 0), generalSecretariat: true, title: "Parte");
            await s.CommitAsync();
        }

        (await OccupancyAsync(_data.AsSg(), Sc.Room2)).Entries.Select(e => e.Title).Should().Equal("Întreg", "Parte");
        (await OccupancyAsync(_data.AsSg(), part)).Entries.Select(e => e.Title).Should().Equal("Întreg", "Parte");
    }

    [Fact]
    public async Task SRS_SPA_07_a_week_the_semester_does_not_have_or_a_missing_parameter_is_422_on_that_field()
    {
        foreach (var (query, field) in new[]
        {
            ("semester=current&week=15", "week"),
            ("semester=current&week=0", "week"),
            ("semester=current", "week"),
            ("week=6", "semester"),
            ("semester=banana&week=6", "semester"),
        })
        {
            using var response = await _data.AsSg().GetAsync($"/api/v1/rooms/{Sc.Room1}/occupancy?{query}", Ct);
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, because: query);
            (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Errors.Should().ContainKey(field, because: query);
        }
    }

    [Fact]
    public async Task SRS_SPA_07_a_room_or_semester_that_does_not_exist_is_404()
    {
        using var room = await _data.AsSg().GetAsync($"/api/v1/rooms/{Guid.NewGuid()}/occupancy?semester=current&week=6", Ct);
        using var semester = await _data.AsSg().GetAsync($"/api/v1/rooms/{Sc.Room1}/occupancy?semester={Guid.NewGuid()}&week=6", Ct);

        room.StatusCode.Should().Be(HttpStatusCode.NotFound);
        semester.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_SPA_07_teachers_students_and_the_dean_office_do_not_read_the_occupancy()
    {
        foreach (var client in new[] { _data.AsTeacher(), _data.AsStudent(), _data.Client("dean_office") })
        {
            using var room = await client.GetAsync($"/api/v1/rooms/{Sc.Room1}/occupancy?semester=current&week=6", Ct);
            using var heatmap = await client.GetAsync("/api/v1/semesters/current/occupancy-heatmap?week=6", Ct);
            room.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            heatmap.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task SRS_SPA_07_the_heatmap_gives_the_share_of_active_rooms_taken_in_each_slot()
    {
        await SeedWeekAsync();

        var map = await HeatmapAsync(_data.AsSg());

        map.Week.Should().Be(6);
        map.ActiveRooms.Should().Be(2);
        var tuesday = map.Cells.Single(c => c.Day == 2 && c.Start == new TimeOnly(10, 0));
        tuesday.End.Should().Be(new TimeOnly(11, 20));
        (tuesday.BusyRooms, tuesday.Percent).Should().Be((1, 50.0m));
        map.Cells.Single(c => c.Day == 2 && c.Start == new TimeOnly(8, 30)).BusyRooms.Should().Be(0);
        map.Cells.Single(c => c.Day == 2 && c.Start == new TimeOnly(11, 30)).BusyRooms.Should().Be(0, because: "the session ends at 11:20");
        map.Cells.Single(c => c.Day == 3 && c.Start == new TimeOnly(11, 30)).BusyRooms.Should().Be(1, because: "F2 holds 11:00-12:20 on Wednesday");
        map.Cells.Where(c => c.Day == 5).Should().OnlyContain(c => c.BusyRooms == 0, because: "a cancelled commitment and an expired hold occupy nothing");
        map.Cells.Should().BeInAscendingOrder(c => c.Day).And.OnlyContain(c => c.Percent >= 0 && c.Percent <= 100);
    }

    [Fact]
    public async Task SRS_SPA_07_the_heatmap_filters_by_room_type_and_building_and_leaves_virtual_rooms_out()
    {
        await SeedWeekAsync();
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "INSERT INTO room (id, building_id, number, floor, capacity, room_type) VALUES ($1, $2, 'V1', 0, NULL, 'virtual')",
                Guid.CreateVersion7(), Sc.Building);
            await s.CommitAsync();
        }

        var all = await HeatmapAsync(_data.AsSg());
        var lectures = await HeatmapAsync(_data.AsSg(), "week=6&roomType=lecture_room");
        var seminars = await HeatmapAsync(_data.AsSg(), "week=6&roomType=seminar&building=B1");

        all.ActiveRooms.Should().Be(2);
        lectures.ActiveRooms.Should().Be(1);
        lectures.Cells.Single(c => c.Day == 2 && c.Start == new TimeOnly(10, 0)).Percent.Should().Be(100.0m);
        seminars.ActiveRooms.Should().Be(1);
        seminars.Cells.Should().OnlyContain(c => c.BusyRooms == 0);
    }

    [Fact]
    public async Task SRS_SPA_07_a_room_counts_as_taken_when_its_whole_or_one_of_its_parts_is()
    {
        var part = await AddPartAsync(Sc.Room2);
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(Sc.OpenSemester);
            await Sc.InsertCommitmentAsync(s, "room", part, Utc(6, 7, 0), Utc(6, 8, 20), generalSecretariat: true);
            await s.CommitAsync();
        }

        var map = await HeatmapAsync(_data.AsSg());

        map.ActiveRooms.Should().Be(3);
        var cell = map.Cells.Single(c => c.Day == 2 && c.Start == new TimeOnly(10, 0));
        cell.BusyRooms.Should().Be(2, because: "the part is taken and so is the whole it belongs to");
        cell.Percent.Should().Be(66.7m);
    }

    [Fact]
    public async Task SRS_SPA_07_the_heatmap_takes_the_alias_or_an_identifier_defaults_to_the_current_week_and_answers_304()
    {
        var byAlias = await HeatmapAsync(_data.AsSg(), string.Empty);
        var byId = await HeatmapAsync(_data.AsSg(), string.Empty, Sc.OpenSemester.ToString());

        byAlias.Week.Should().Be(1, because: "the test clock reads 1 March 2027");
        byId.Should().BeEquivalentTo(byAlias);

        using var first = await _data.AsSg().GetAsync("/api/v1/semesters/current/occupancy-heatmap?week=6", Ct);
        using var second = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, "/api/v1/semesters/current/occupancy-heatmap?week=6", ifNoneMatch: first.Headers.ETag!.Tag);
        second.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_SPA_07_the_heatmap_refuses_a_missing_week_a_malformed_semester_and_an_unknown_one()
    {
        using var week = await _data.AsSg().GetAsync("/api/v1/semesters/current/occupancy-heatmap?week=99", Ct);
        using var malformed = await _data.AsSg().GetAsync("/api/v1/semesters/banana/occupancy-heatmap?week=6", Ct);
        using var unknown = await _data.AsSg().GetAsync($"/api/v1/semesters/{Guid.NewGuid()}/occupancy-heatmap?week=6", Ct);
        using var unknownType = await _data.AsSg().GetAsync("/api/v1/semesters/current/occupancy-heatmap?week=6&roomType=nonexistent_kind", Ct);

        week.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        malformed.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        ((int)unknownType.StatusCode).Should().BeInRange(200, 499);
    }
}
