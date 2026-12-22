using System.Net;
using Genesis.Contracts;
using Genesis.Contracts.Bookings;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;

namespace Genesis.Database.Tests.Bookings;

/// <summary>
/// UC-SG-04 (SRS-SPA-07, D-18): the general secretariat books rooms once, on the weeks of a mask, or provisionally. Every
/// commitment is written through the ledger under the semester's lock; an interval already taken is
/// <c>bookings.booking.slot_taken</c>, a lapsed hold stops blocking, and a booking is confirmed or cancelled once. Week 6 of the
/// scenario's semester starts on Monday 5 April 2027, Bucharest is on UTC+3 that week; room 1 is "B1 101".
/// </summary>
public sealed class UC_SG_04_BookingTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Scenario Sc => _data.Scenario!;

    // The host's clock is fixed in March 2027; holds are given in its time.
    private DateTimeOffset Now => _data.Factory.Clock.GetUtcNow();

    public async ValueTask InitializeAsync() =>
        _data = await SpacesTestData.CreateAsync(fixture, nameof(UC_SG_04_BookingTests), withScenario: true);

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static DateTime Utc(int day, int hour, int minute) => new(2027, 4, day, hour, minute, 0, DateTimeKind.Utc);

    private BookingCreate Single(Guid? room = null, int day = 6, string start = "10:00", string end = "12:00", string kind = "event", string title = "Ședință") =>
        new(Sc.OpenSemester, room ?? Sc.Room1, kind, "single", TimeOnly.Parse(start, null), TimeOnly.Parse(end, null), title, Date: new DateOnly(2027, 4, day));

    private BookingCreate Weekly(int[] weeks, Guid? room = null, int weekday = 2) =>
        new(Sc.OpenSemester, room ?? Sc.Room1, "event", "weekly", new TimeOnly(10, 0), new TimeOnly(12, 0), "Curs recurent", Weekday: weekday, Weeks: weeks);

    private BookingCreate Hold(DateTimeOffset expires, int day = 6, Guid? room = null) =>
        Single(room, day) with { Kind = "hold", Hold = true, ExpiresAt = expires, Title = "Provizoriu" };

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string uri, object? body = null, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request, Ct);
    }

    private async Task<BookingDto> CreateAsync(BookingCreate body, HttpClient? client = null)
    {
        using var response = await PostAsync(client ?? _data.AsSg(), "/api/v1/bookings", body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<BookingDto>(Ct))!;
    }

    private static async Task<GenesisProblem> ProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.Should().Be(status, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!;
    }

    private async Task<BookingDto> GetAsync(Guid id)
    {
        using var response = await _data.AsSg().GetAsync($"/api/v1/bookings/{id}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<BookingDto>(Ct))!;
    }

    private async Task<long> CountAsync(string sql, params object?[] args)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<long>(sql, args);
    }

    // A commitment of a faculty on room 1, as the published timetable would leave it.
    private async Task SeedFacultySessionAsync(int day, int startHour, int endHour)
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.LockAsync(Sc.OpenSemester);
        var occurrence = await Sc.NewOccurrenceAsync(s, Sc.Series1, 6, Utc(day, startHour, 0), Utc(day, endHour, 0), Sc.Room1);
        await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, Utc(day, startHour, 0), Utc(day, endHour, 0), occurrence: occurrence, faculty: Sc.F1, title: "Curs F1");
        await s.CommitAsync();
    }

    [Fact]
    public async Task UC_SG_04_a_single_booking_is_confirmed_and_writes_one_event_commitment_in_its_name()
    {
        using var response = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single());

        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync(Ct));
        var booking = (await response.Content.ReadFromJsonAsync<BookingDto>(Ct))!;
        response.Headers.Location!.ToString().Should().EndWith($"/api/v1/bookings/{booking.Id}");
        booking.Status.Should().Be("confirmed");
        booking.Date.Should().Be(new DateOnly(2027, 4, 6));
        booking.Occurrences.Should().ContainSingle().Which.Should().BeEquivalentTo(new BookingOccurrenceDto(
            6,
            new DateTimeOffset(2027, 4, 6, 10, 0, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2027, 4, 6, 12, 0, 0, TimeSpan.FromHours(3)),
            "confirmed"));
        (await CountAsync(
            "SELECT count(*) FROM commitment WHERE booking_id = $1 AND source_kind = 'event' AND source_id = $1 AND status = 'confirmed' AND faculty_id IS NULL AND room_id = $2",
            booking.Id,
            Sc.Room1)).Should().Be(1);
        (await GetAsync(booking.Id)).Should().BeEquivalentTo(booking);
    }

    [Fact]
    public async Task UC_SG_04_a_weekly_booking_writes_one_commitment_for_each_week_of_the_mask_and_keeps_the_mask_as_hex()
    {
        var booking = await CreateAsync(Weekly([6, 8, 9]));

        booking.WeekMaskHex.Should().Be("0x1A0");
        booking.Weeks.Should().Equal(6, 8, 9);
        booking.Weekday.Should().Be(2);
        booking.Occurrences.Select(o => (o.Week, o.StartsAt.Date)).Should().Equal(
            (6, new DateTime(2027, 4, 6)),
            (8, new DateTime(2027, 4, 20)),
            (9, new DateTime(2027, 4, 27)));
        (await CountAsync("SELECT count(*) FROM commitment WHERE booking_id = $1 AND status = 'confirmed'", booking.Id)).Should().Be(3);
        (await CountAsync("SELECT week_mask FROM booking WHERE id = $1", booking.Id)).Should().Be(0x1A0);

        var byHex = await CreateAsync(Weekly([]) with { Weeks = null, WeekMaskHex = "0x3", Weekday = 3, Title = "Prin mască" });
        byHex.Weeks.Should().Equal(1, 2);
    }

    [Fact]
    public async Task UC_SG_04_a_mask_without_weeks_or_with_weeks_the_semester_does_not_have_is_outside_the_semester()
    {
        var before = await CountAsync("SELECT count(*) FROM booking");

        foreach (var body in new[] { Weekly([20]), Weekly([]) with { Weeks = null, WeekMaskHex = "0x0" }, Weekly([5, 15]) })
        {
            using var response = await PostAsync(_data.AsSg(), "/api/v1/bookings", body);
            var problem = await ProblemAsync(response, HttpStatusCode.UnprocessableEntity);
            problem.Code.Should().Be("bookings.booking.outside_semester");
        }

        (await CountAsync("SELECT count(*) FROM booking")).Should().Be(before);
    }

    [Fact]
    public async Task UC_SG_04_a_hold_needs_the_instant_it_lapses_and_is_written_as_held_with_that_expiry()
    {
        using var missing = await PostAsync(_data.AsSg(), "/api/v1/bookings", Hold(Now.AddHours(2)) with { ExpiresAt = null });
        (await ProblemAsync(missing, HttpStatusCode.UnprocessableEntity)).Errors.Should().ContainKey("expiresAt");

        using var past = await PostAsync(_data.AsSg(), "/api/v1/bookings", Hold(Now.AddHours(-1)));
        (await ProblemAsync(past, HttpStatusCode.UnprocessableEntity)).Errors.Should().ContainKey("expiresAt");

        var expires = Now.AddHours(3);
        var hold = await CreateAsync(Hold(expires));
        hold.Status.Should().Be("held");
        hold.ExpiresAt.Should().BeCloseTo(expires, TimeSpan.FromSeconds(1));
        (await CountAsync(
            "SELECT count(*) FROM commitment WHERE booking_id = $1 AND status = 'held' AND source_kind = 'hold' AND expires_at IS NOT NULL",
            hold.Id)).Should().Be(1);
    }

    [Fact]
    public async Task UC_SG_04_an_interval_taken_by_a_faculty_is_slot_taken_with_the_room_and_the_interval_and_nothing_is_written()
    {
        await SeedFacultySessionAsync(day: 20, startHour: 8, endHour: 10);
        var before = await CountAsync("SELECT count(*) FROM booking");
        var commitments = await CountAsync("SELECT count(*) FROM commitment");

        // Tuesdays of weeks 6 and 8 are 6 and 20 April; 10:00-12:00 local on the 20th overlaps the session at 08:00-10:00 UTC, the 6th is free.
        using var response = await PostAsync(_data.AsSg(), "/api/v1/bookings", Weekly([6, 8]) with { Title = "Cu coliziune" });
        var problem = await ProblemAsync(response, HttpStatusCode.Conflict);

        problem.Code.Should().Be("bookings.booking.slot_taken");
        problem.Params.Should().Contain("room", "B1 101");
        problem.Params!["interval"].Should().Be("2027-04-20T10:00:00+03:00/2027-04-20T12:00:00+03:00");
        (await CountAsync("SELECT count(*) FROM booking")).Should().Be(before);
        (await CountAsync("SELECT count(*) FROM commitment")).Should().Be(commitments);
    }

    [Fact]
    public async Task UC_SG_04_an_interval_taken_by_another_booking_is_slot_taken_and_a_neighbouring_interval_is_free()
    {
        await CreateAsync(Single());

        using var overlapping = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(start: "11:00", end: "13:00"));
        (await ProblemAsync(overlapping, HttpStatusCode.Conflict)).Code.Should().Be("bookings.booking.slot_taken");

        (await CreateAsync(Single(start: "12:00", end: "13:00"))).Status.Should().Be("confirmed");
        (await CreateAsync(Single(Sc.Room2))).Status.Should().Be("confirmed");
    }

    [Fact]
    public async Task UC_SG_04_a_hold_past_its_expiry_no_longer_blocks_the_room_and_is_marked_expired_with_its_commitments_cancelled()
    {
        var hold = await CreateAsync(Hold(Now.AddHours(2)));
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(Sc.OpenSemester);
            await s.ExecAsync("UPDATE booking SET expires_at = now() - interval '1 minute' WHERE id = $1", hold.Id);
            await s.ExecAsync("UPDATE commitment SET expires_at = now() - interval '1 minute' WHERE booking_id = $1", hold.Id);
            await s.CommitAsync();
        }

        (await GetAsync(hold.Id)).Status.Should().Be("expired", because: "a lapsed hold reads as expired before the cleanup has swept it");

        var replacement = await CreateAsync(Single());
        replacement.Status.Should().Be("confirmed");
        (await CountAsync("SELECT count(*) FROM booking WHERE id = $1 AND status = 'expired'", hold.Id)).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM commitment WHERE booking_id = $1 AND status = 'cancelled'", hold.Id)).Should().Be(1);
    }

    [Fact]
    public async Task UC_SG_04_confirming_a_hold_makes_it_permanent_and_a_second_confirmation_is_not_held()
    {
        var hold = await CreateAsync(Hold(Now.AddHours(2)));

        using var confirmed = await PostAsync(_data.AsSg(), $"/api/v1/bookings/{hold.Id}/confirm");
        confirmed.StatusCode.Should().Be(HttpStatusCode.OK, because: await confirmed.Content.ReadAsStringAsync(Ct));
        var booking = (await confirmed.Content.ReadFromJsonAsync<BookingDto>(Ct))!;
        booking.Status.Should().Be("confirmed");
        booking.ExpiresAt.Should().BeNull();
        booking.Occurrences.Should().OnlyContain(o => o.Status == "confirmed");
        (await CountAsync("SELECT count(*) FROM commitment WHERE booking_id = $1 AND status = 'confirmed' AND expires_at IS NULL", hold.Id)).Should().Be(1);

        using var again = await PostAsync(_data.AsSg(), $"/api/v1/bookings/{hold.Id}/confirm");
        (await ProblemAsync(again, HttpStatusCode.Conflict)).Code.Should().Be("bookings.booking.not_held");
    }

    [Fact]
    public async Task UC_SG_04_confirming_a_lapsed_hold_is_hold_expired_and_the_lapse_is_made_permanent()
    {
        var hold = await CreateAsync(Hold(Now.AddHours(2)));
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(Sc.OpenSemester);
            await s.ExecAsync("UPDATE booking SET expires_at = now() - interval '1 minute' WHERE id = $1", hold.Id);
            await s.ExecAsync("UPDATE commitment SET expires_at = now() - interval '1 minute' WHERE booking_id = $1", hold.Id);
            await s.CommitAsync();
        }

        using var response = await PostAsync(_data.AsSg(), $"/api/v1/bookings/{hold.Id}/confirm");

        (await ProblemAsync(response, HttpStatusCode.Conflict)).Code.Should().Be("bookings.booking.hold_expired");
        (await CountAsync("SELECT count(*) FROM booking WHERE id = $1 AND status = 'expired'", hold.Id)).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM commitment WHERE booking_id = $1 AND status = 'cancelled'", hold.Id)).Should().Be(1);
    }

    [Fact]
    public async Task UC_SG_04_cancelling_frees_the_room_and_a_second_cancellation_answers_200_unchanged()
    {
        var booking = await CreateAsync(Weekly([6, 7]));

        using var cancelled = await PostAsync(_data.AsSg(), $"/api/v1/bookings/{booking.Id}/cancel");
        cancelled.StatusCode.Should().Be(HttpStatusCode.OK, because: await cancelled.Content.ReadAsStringAsync(Ct));
        var result = (await cancelled.Content.ReadFromJsonAsync<BookingDto>(Ct))!;
        result.Status.Should().Be("cancelled");
        result.Occurrences.Should().OnlyContain(o => o.Status == "cancelled");
        (await CountAsync("SELECT count(*) FROM commitment WHERE booking_id = $1 AND status = 'cancelled' AND cancelled_at IS NOT NULL", booking.Id)).Should().Be(2);

        using var again = await PostAsync(_data.AsSg(), $"/api/v1/bookings/{booking.Id}/cancel");
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<BookingDto>(Ct))!.Status.Should().Be("cancelled");

        (await CreateAsync(Weekly([6, 7]) with { Title = "Reluat" })).Status.Should().Be("confirmed");
    }

    [Fact]
    public async Task UC_SG_04_the_same_idempotency_key_replays_the_first_answer_and_another_body_with_it_is_refused()
    {
        var key = "key-" + Guid.CreateVersion7().ToString("N");

        using var first = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(), key);
        first.StatusCode.Should().Be(HttpStatusCode.Created, because: await first.Content.ReadAsStringAsync(Ct));
        var created = (await first.Content.ReadFromJsonAsync<BookingDto>(Ct))!;

        using var replay = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(), key);
        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        (await replay.Content.ReadFromJsonAsync<BookingDto>(Ct))!.Id.Should().Be(created.Id);
        (await CountAsync("SELECT count(*) FROM booking WHERE title = 'Ședință'")).Should().Be(1);

        using var other = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(day: 7), key);
        (await ProblemAsync(other, HttpStatusCode.UnprocessableEntity)).Code.Should().Be("idempotency.key_reused");
    }

    [Fact]
    public async Task UC_SG_04_the_list_filters_by_room_kind_and_status_with_a_lapsed_hold_reading_as_expired_and_pages_by_cursor()
    {
        var event1 = await CreateAsync(Single(title: "Primul"));
        var exam = await CreateAsync(Single(Sc.Room2, kind: "exam", title: "Examen"));
        var hold = await CreateAsync(Hold(Now.AddHours(2), day: 8));
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(Sc.OpenSemester);
            await s.ExecAsync("UPDATE booking SET expires_at = now() - interval '1 minute' WHERE id = $1", hold.Id);
            await s.ExecAsync("UPDATE commitment SET expires_at = now() - interval '1 minute' WHERE booking_id = $1", hold.Id);
            await s.CommitAsync();
        }

        async Task<Page<BookingDto>> ListAsync(string query)
        {
            using var response = await _data.AsSg().GetAsync($"/api/v1/bookings?semester={Sc.OpenSemester}&{query}", Ct);
            response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<Page<BookingDto>>(Ct))!;
        }

        var exams = await ListAsync("kind=exam");
        exams.Items.Should().OnlyContain(b => b.Kind == "exam").And.Contain(b => b.Id == exam.Id);
        (await ListAsync($"room={Sc.Room1}&status=confirmed")).Items.Select(b => b.Id).Should().Contain(event1.Id).And.NotContain(exam.Id);
        (await ListAsync("status=expired")).Items.Select(b => b.Id).Should().Equal(hold.Id);

        var first = await ListAsync("limit=2");
        first.Items.Should().HaveCount(2);
        first.HasMore.Should().BeTrue();
        var second = await ListAsync($"limit=2&cursor={first.NextCursor}");
        second.Items.Select(b => b.Id).Should().NotIntersectWith(first.Items.Select(b => b.Id));
        (await ListAsync("limit=50")).Items.Select(b => b.Id).Should().Contain([event1.Id, exam.Id, hold.Id]);
    }

    [Fact]
    public async Task UC_SG_04_booking_a_whole_room_takes_its_parts_and_a_part_blocks_the_whole()
    {
        Guid part;
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            part = await Sc.NewRoomAsync(s);
            await s.ExecAsync("INSERT INTO room_composition (whole_room_id, part_room_id) VALUES ($1, $2)", Sc.Room1, part);
            await s.CommitAsync();
        }

        var whole = await CreateAsync(Single());
        (await CountAsync("SELECT count(*) FROM commitment WHERE booking_id = $1 AND resource_id = $2", whole.Id, part)).Should().Be(1);

        using var blocked = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(part));
        (await ProblemAsync(blocked, HttpStatusCode.Conflict)).Code.Should().Be("bookings.booking.slot_taken");

        (await CreateAsync(Single(part, day: 7))).Status.Should().Be("confirmed");
        (await CountAsync("SELECT count(*) FROM commitment WHERE resource_id = $1 AND during && tstzrange($2, $3, '[)')", Sc.Room1, Utc(7, 7, 0), Utc(7, 9, 0))).Should().Be(1);
    }

    [Fact]
    public async Task UC_SG_04_an_administrator_books_in_the_name_of_the_general_secretariat()
    {
        var booking = await CreateAsync(Single(), _data.AsAdmin());

        booking.Status.Should().Be("confirmed");
        (await CountAsync("SELECT count(*) FROM commitment WHERE booking_id = $1 AND faculty_id IS NULL", booking.Id)).Should().Be(1);
    }

    [Fact]
    public async Task UC_SG_04_malformed_requests_unknown_rooms_and_archived_semesters_are_refused_before_anything_is_written()
    {
        var before = await CountAsync("SELECT count(*) FROM booking");

        using var badKind = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(kind: "party"));
        (await ProblemAsync(badKind, HttpStatusCode.UnprocessableEntity)).Errors.Should().ContainKey("kind");

        using var backwards = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(start: "12:00", end: "10:00"));
        (await ProblemAsync(backwards, HttpStatusCode.UnprocessableEntity)).Errors.Should().ContainKey("end");

        using var noRoom = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single(Guid.CreateVersion7()));
        (await ProblemAsync(noRoom, HttpStatusCode.NotFound)).Code.Should().Be("resource.not_found");

        using var archived = await PostAsync(_data.AsSg(), "/api/v1/bookings", Single() with { SemesterId = Sc.ArchivedSemester });
        (await ProblemAsync(archived, HttpStatusCode.Conflict)).Code.Should().Be("calendar.semester_archived");

        using var unknown = await _data.AsSg().GetAsync($"/api/v1/bookings/{Guid.CreateVersion7()}", Ct);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await CountAsync("SELECT count(*) FROM booking")).Should().Be(before);
    }

    [Fact]
    public async Task UC_SG_04_a_faculty_secretariat_has_no_access_to_the_bookings()
    {
        using var create = await PostAsync(_data.AsSf(), "/api/v1/bookings", Single());
        create.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var read = await _data.AsSf().GetAsync($"/api/v1/bookings?semester={Sc.OpenSemester}", Ct);
        read.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
