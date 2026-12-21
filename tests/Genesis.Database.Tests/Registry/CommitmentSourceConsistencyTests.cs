using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Registry;

/// <summary>
/// A commitment's semester and faculty follow from its source (N-04, ADR-0014, ADR-0006): a writer cannot label a row
/// with another semester to take a different lock, nor with its own faculty to pass row-level security on a source
/// that belongs to another faculty or to the general secretariat.
/// </summary>
public sealed class CommitmentSourceConsistencyTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private Scenario Sc => fixture.Data;

    private static DateTime T(int hour, int minute) => SqlHelpers.At(24, hour, minute);

    private async Task<Guid> SecondSemesterAsync(Session s)
    {
        var id = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO semester (id, academic_year_id, number, start_date, end_date, status) " +
            "SELECT $1, academic_year_id, 1, '2026-10-01', '2027-02-15', 'teaching' FROM semester WHERE id = $2",
            id, Sc.OpenSemester);
        return id;
    }

    private static async Task<Guid> BookingAsync(Session s, Guid semester, Guid room, Guid user, Guid? requestingFaculty)
    {
        var id = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, status, requested_by, requesting_faculty_id) " +
            "VALUES ($1, $2, $3, 'event', 'Consistency', 'single', '2027-03-24T10:00:00Z', '2027-03-24T12:00:00Z', 'confirmed', $4, $5)",
            id, semester, room, user, requestingFaculty);
        return id;
    }

    [Fact]
    public async Task A_booking_commitment_labelled_with_another_semester_is_refused_even_with_that_semesters_lock()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        var second = await SecondSemesterAsync(s);
        await s.LockAsync(second);
        await s.ExpectErrorAsync(
            "GN001", "commitment_semester_consistent",
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id, faculty_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, $7)",
            Guid.CreateVersion7(), room, T(8, 0), T(9, 20), Sc.EventBooking, second, Sc.F1);
    }

    [Fact]
    public async Task An_occurrence_commitment_labelled_with_another_semester_is_refused()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        var series = await Sc.NewSeriesAsync(s);
        var occurrence = await Sc.NewOccurrenceAsync(s, series, 4, T(10, 0), T(11, 20), room);
        var second = await SecondSemesterAsync(s);
        await s.LockAsync(second);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20), occurrence: occurrence, semester: second),
            "GN001", "commitment_semester_consistent");
    }

    [Fact]
    public async Task A_proposal_commitment_labelled_with_another_semester_is_refused()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        var thread = await Sc.NewThreadAsync(s);
        var proposal = await Sc.NewProposalAsync(s, thread);
        var second = await SecondSemesterAsync(s);
        await s.LockAsync(second);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(12, 0), T(13, 20), status: "held", proposal: proposal, semester: second),
            "GN001", "commitment_semester_consistent");
    }

    [Fact]
    public async Task An_occurrence_commitment_carries_exactly_the_occurrences_faculty()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        var series = await Sc.NewSeriesAsync(s);
        var occurrence = await Sc.NewOccurrenceAsync(s, series, 5, T(14, 0), T(15, 20), room);
        await s.LockAsync(Sc.OpenSemester);

        const string insert =
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, occurrence_id, semester_id, faculty_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'occurrence', $5, $6, $7)";
        await s.ExpectErrorAsync("23514", "commitment_faculty_consistent", insert, Guid.CreateVersion7(), room, T(14, 0), T(15, 20), occurrence, Sc.OpenSemester, Sc.F2);
        await s.ExpectErrorAsync("23514", "commitment_faculty_consistent", insert, Guid.CreateVersion7(), room, T(14, 0), T(15, 20), occurrence, Sc.OpenSemester, null);

        var id = Guid.CreateVersion7();
        (await s.ExecAsync(insert, id, room, T(14, 0), T(15, 20), occurrence, Sc.OpenSemester, Sc.F1)).Should().Be(1);
        await s.ExpectErrorAsync("23514", "commitment_faculty_consistent", "UPDATE commitment SET faculty_id = $2 WHERE id = $1", id, Sc.F2);
    }

    [Fact]
    public async Task A_booking_commitment_carries_no_faculty_or_the_requesting_faculty()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        var room = await Sc.NewRoomAsync(s);
        var general = await BookingAsync(s, Sc.OpenSemester, room, Sc.User1, requestingFaculty: null);
        await s.LockAsync(Sc.OpenSemester);

        const string insert =
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id, faculty_id) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, $7)";
        await s.ExpectErrorAsync("23514", "commitment_faculty_consistent", insert, Guid.CreateVersion7(), room, T(8, 0), T(9, 0), general, Sc.OpenSemester, Sc.F1);
        (await s.ExecAsync(insert, Guid.CreateVersion7(), room, T(8, 0), T(9, 0), general, Sc.OpenSemester, null)).Should().Be(1);

        // The seed bookings are requested by F1.
        await s.ExpectErrorAsync("23514", "commitment_faculty_consistent", insert, Guid.CreateVersion7(), room, T(10, 0), T(11, 0), Sc.EventBooking, Sc.OpenSemester, Sc.F2);
        (await s.ExecAsync(insert, Guid.CreateVersion7(), room, T(10, 0), T(11, 0), Sc.EventBooking, Sc.OpenSemester, Sc.F1)).Should().Be(1);
    }

    [Fact]
    public async Task A_faculty_context_cannot_occupy_a_general_secretariat_booking_in_its_own_name()
    {
        Guid general;
        Guid room;
        await using (var setup = await fixture.BeginAsync(DatabaseRoles.Migrator))
        {
            room = await Sc.NewRoomAsync(setup);
            general = await BookingAsync(setup, Sc.OpenSemester, room, Sc.User1, requestingFaculty: null);
            await setup.CommitAsync();
        }

        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1]);
        await s.LockAsync(Sc.OpenSemester);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(16, 0), T(17, 0), booking: general, faculty: Sc.F1),
            "23514", "commitment_faculty_consistent");
    }
}
