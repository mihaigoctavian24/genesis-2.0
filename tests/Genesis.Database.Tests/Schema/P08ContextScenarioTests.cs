using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// The context predicates and tables added after the design's first DDL run (ctx_override_id, ctx_writable_proposal,
/// ctx_receives_series, ctx_allows_commitment, conflict_thread_watcher, push_subscription), exercised as genesis_api.
/// </summary>
public sealed class P08ContextScenarioTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private Scenario Sc => fixture.Data;

    private static DateTime T(int hour, int minute) => SqlHelpers.At(20, hour, minute);

    private const string Touch = "UPDATE commitment SET title = 'touched' WHERE id = $1";

    private Task<Session> Owner() => fixture.BeginAsync(DatabaseRoles.Migrator);

    private async Task<Session> ApiAsync(string context, Guid? proposal = null, Guid? overrideId = null, Guid? user = null, bool locked = false)
    {
        var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(user ?? Sc.User1, facultyIds: [], context: context, proposalId: proposal, overrideId: overrideId);
        if (locked)
        {
            await s.LockAsync(Sc.OpenSemester);
        }

        return s;
    }

    /// <summary>A proposal of the given status that covers one series, and a force-majeure request that targets it.</summary>
    private async Task<(Guid Thread, Guid Proposal, Guid Series, Guid Override)> ProposalAndOverrideAsync(string proposalStatus, Guid? booking = null)
    {
        await using var s = await Owner();
        var series = await Sc.NewSeriesAsync(s);
        var thread = await Sc.NewThreadAsync(s, booking: booking);
        var proposal = await Sc.NewProposalAsync(s, thread, proposalStatus, [series]);
        var group = await Sc.NewLeafGroupAsync(s);
        var overrideId = await Sc.NewGroupOverrideAsync(s, series, Sc.Series2, 4, group, "requested", thread, proposal);
        await s.CommitAsync();
        return (thread, proposal, series, overrideId);
    }

    // The faculty is the source's (commitment_faculty_consistent). The API contexts of this class hold no faculty, so every
    // commitment written here belongs to a faculty other than the context's.
    private async Task<Guid> CommittedCommitmentAsync(Guid faculty, Guid? proposal = null, Guid? occurrence = null, Guid? booking = null, string status = "confirmed")
    {
        await using var s = await Owner();
        await s.LockAsync(Sc.OpenSemester);
        var room = await Sc.NewRoomAsync(s);
        var id = await Sc.InsertCommitmentAsync(s, "room", room, T(10, 0), T(11, 20), status: status, proposal: proposal, occurrence: occurrence, booking: booking, faculty: faculty);
        await s.CommitAsync();
        return id;
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("invalid")]
    public async Task ctx_override_id_makes_the_held_row_of_the_targeted_proposal_writable_whatever_its_status(string proposalStatus)
    {
        var (_, proposal, _, overrideId) = await ProposalAndOverrideAsync(proposalStatus);
        var held = await CommittedCommitmentAsync(Sc.F1, proposal: proposal, status: "held");

        await using var s = await ApiAsync("override", proposal: null, overrideId: overrideId, locked: true);
        (await s.ScalarAsync<Guid>("SELECT ctx_override_id()")).Should().Be(overrideId);
        (await s.ScalarAsync<Guid>("SELECT ctx_writable_proposal()")).Should().Be(proposal);
        (await s.ExecAsync(Touch, held)).Should().Be(1);
    }

    [Fact]
    public async Task ctx_override_id_makes_an_occurrence_of_a_series_of_the_proposal_writable()
    {
        var (_, _, series, overrideId) = await ProposalAndOverrideAsync("valid");
        Guid occurrence;
        await using (var setup = await Owner())
        {
            var room = await Sc.NewRoomAsync(setup);
            occurrence = await Sc.NewOccurrenceAsync(setup, series, 5, T(10, 0), T(11, 20), room);
            await setup.CommitAsync();
        }

        var commitment = await CommittedCommitmentAsync(Sc.F1, occurrence: occurrence);
        await using var s = await ApiAsync("override", overrideId: overrideId, locked: true);
        (await s.ExecAsync(Touch, commitment)).Should().Be(1);
    }

    [Fact]
    public async Task ctx_override_id_makes_the_booking_of_the_proposals_booking_thread_writable()
    {
        Guid booking;
        await using (var setup = await Owner())
        {
            booking = Guid.CreateVersion7();
            await setup.ExecAsync(
                "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, status, requested_by, requesting_faculty_id) " +
                "VALUES ($1, $2, $3, 'event', 'Booked', 'single', '2027-03-22T10:00:00Z', '2027-03-22T12:00:00Z', 'confirmed', $4, $5)",
                booking, Sc.OpenSemester, Sc.Room2, Sc.User1, Sc.F2);
            await setup.CommitAsync();
        }

        var (_, _, _, overrideId) = await ProposalAndOverrideAsync("valid", booking);
        var commitment = await CommittedCommitmentAsync(Sc.F2, booking: booking);
        await using var s = await ApiAsync("override", overrideId: overrideId, locked: true);
        (await s.ExecAsync(Touch, commitment)).Should().Be(1);
    }

    [Fact]
    public async Task ctx_override_id_does_not_open_an_unrelated_commitment_of_another_faculty()
    {
        var (_, _, _, overrideId) = await ProposalAndOverrideAsync("valid");
        var unrelated = await CommittedCommitmentAsync(Sc.F1);
        await using var s = await ApiAsync("override", overrideId: overrideId, locked: true);
        (await s.ExecAsync(Touch, unrelated)).Should().Be(0);
    }

    [Fact]
    public async Task apply_proposal_with_an_unaccepted_proposal_opens_nothing_and_with_an_accepted_one_opens_its_held_row()
    {
        var (_, valid, _, _) = await ProposalAndOverrideAsync("valid");
        var (_, accepted, _, _) = await ProposalAndOverrideAsync("accepted");
        var heldOfValid = await CommittedCommitmentAsync(Sc.F1, proposal: valid, status: "held");
        var heldOfAccepted = await CommittedCommitmentAsync(Sc.F1, proposal: accepted, status: "held");

        await using (var unaccepted = await ApiAsync("apply_proposal", proposal: valid, locked: true))
        {
            (await unaccepted.ScalarAsync<Guid?>("SELECT ctx_writable_proposal()")).Should().BeNull();
            (await unaccepted.ExecAsync(Touch, heldOfValid)).Should().Be(0);
        }

        await using var open = await ApiAsync("apply_proposal", proposal: accepted, locked: true);
        (await open.ScalarAsync<Guid>("SELECT ctx_writable_proposal()")).Should().Be(accepted);
        (await open.ExecAsync(Touch, heldOfAccepted)).Should().Be(1);
    }

    [Fact]
    public async Task ctx_writable_proposal_is_null_in_a_user_context_and_for_an_override_context_without_an_override()
    {
        var (_, accepted, _, _) = await ProposalAndOverrideAsync("accepted");
        await using var user = await ApiAsync("user", proposal: accepted);
        (await user.ScalarAsync<Guid?>("SELECT ctx_writable_proposal()")).Should().BeNull();
        await using var noOverride = await ApiAsync("override", proposal: accepted);
        (await noOverride.ScalarAsync<Guid?>("SELECT ctx_writable_proposal()")).Should().BeNull();
    }

    [Fact]
    public async Task ctx_receives_series_is_true_for_a_participant_of_the_coupling_thread_of_a_pending_series_only()
    {
        Guid series;
        Guid occurrence;
        await using (var setup = await Owner())
        {
            series = await Sc.NewSeriesAsync(setup);
            var room = await Sc.NewRoomAsync(setup);
            occurrence = await Sc.NewOccurrenceAsync(setup, series, 6, T(10, 0), T(11, 20), room);
            await setup.ExecAsync("UPDATE meeting_series SET anchor_status = 'pending_confirmation' WHERE id = $1", series);
            var thread = await Sc.NewThreadAsync(setup, "coupling_anchor");
            await setup.ExecAsync("INSERT INTO conflict_item (id, thread_id, role, meeting_series_id) VALUES ($1, $2, 'mover', $3)", Guid.CreateVersion7(), thread, series);
            await setup.ExecAsync(
                "INSERT INTO conflict_participant (thread_id, user_id, role, must_accept) VALUES ($1, $2, 'owner', true)", thread, Sc.User1);
            await setup.CommitAsync();
        }

        await using (var receiver = await ApiAsync("user", user: Sc.User1))
        {
            (await receiver.ScalarAsync<bool>("SELECT ctx_receives_series($1)", series)).Should().BeTrue();
            (await receiver.ExecAsync("UPDATE session_occurrence SET needs_review = true WHERE id = $1", occurrence)).Should().Be(1);
        }

        await using var stranger = await ApiAsync("user", user: Sc.User2);
        (await stranger.ScalarAsync<bool>("SELECT ctx_receives_series($1)", series)).Should().BeFalse();
        (await stranger.ExecAsync("UPDATE session_occurrence SET needs_review = false WHERE id = $1", occurrence)).Should().Be(0);
    }

    [Fact]
    public async Task ctx_allows_commitment_follows_faculty_secretariat_role_and_writable_proposal()
    {
        var (_, proposal, _, overrideId) = await ProposalAndOverrideAsync("valid");

        await using (var faculty = await fixture.BeginAsync(DatabaseRoles.Api))
        {
            await faculty.SetContextAsync(Sc.User1, [Sc.F1]);
            (await faculty.ScalarAsync<bool>("SELECT ctx_allows_commitment($1, NULL, NULL, NULL)", Sc.F1)).Should().BeTrue();
            (await faculty.ScalarAsync<bool>("SELECT ctx_allows_commitment($1, NULL, NULL, NULL)", Sc.F2)).Should().BeFalse();
            (await faculty.ScalarAsync<bool>("SELECT ctx_allows_commitment(NULL::uuid, NULL, NULL, NULL)")).Should().BeFalse();
        }

        await using (var secretariat = await fixture.BeginAsync(DatabaseRoles.Api))
        {
            await secretariat.SetContextAsync(Sc.User1, [], ["general_secretariat"]);
            (await secretariat.ScalarAsync<bool>("SELECT ctx_allows_commitment(NULL::uuid, NULL, NULL, NULL)")).Should().BeTrue();
        }

        await using var system = await ApiAsync("override", overrideId: overrideId);
        (await system.ScalarAsync<bool>("SELECT ctx_allows_commitment($1, NULL, $2, NULL)", Sc.F2, proposal)).Should().BeTrue();
        (await system.ScalarAsync<bool>("SELECT ctx_allows_commitment($1, NULL, $2, NULL)", Sc.F2, Guid.CreateVersion7())).Should().BeFalse();
    }

    [Fact]
    public async Task conflict_thread_watcher_insert_is_idempotent_through_the_primary_key_and_visible_through_api_all()
    {
        Guid thread;
        await using (var setup = await Owner())
        {
            thread = await Sc.NewThreadAsync(setup);
            await setup.CommitAsync();
        }

        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.ExecAsync("INSERT INTO conflict_thread_watcher (thread_id, user_id) VALUES ($1, $2)", thread, Sc.User1);
        await s.ExpectErrorAsync("23505", "conflict_thread_watcher_pkey", "INSERT INTO conflict_thread_watcher (thread_id, user_id) VALUES ($1, $2)", thread, Sc.User1);
        (await s.ExecAsync("INSERT INTO conflict_thread_watcher (thread_id, user_id) VALUES ($1, $2) ON CONFLICT DO NOTHING", thread, Sc.User1)).Should().Be(0);
        (await s.ScalarAsync<long>("SELECT count(*) FROM conflict_thread_watcher WHERE thread_id = $1", thread)).Should().Be(1);
        (await s.ExecAsync("DELETE FROM conflict_thread_watcher WHERE thread_id = $1 AND user_id = $2", thread, Sc.User1)).Should().Be(1);
    }

    [Fact]
    public async Task push_subscription_can_be_inserted_read_and_deleted_by_the_api_and_is_refused_for_anon()
    {
        var id = Guid.CreateVersion7();
        await using (var s = await fixture.BeginAsync(DatabaseRoles.Api))
        {
            await s.ExecAsync(
                "INSERT INTO push_subscription (id, user_id, endpoint, p256dh, auth) VALUES ($1, $2, $3, 'key', 'secret')",
                id, Sc.User1, "https://push.example.test/" + id);
            (await s.ScalarAsync<long>("SELECT count(*) FROM push_subscription WHERE id = $1", id)).Should().Be(1);
            (await s.ExecAsync("DELETE FROM push_subscription WHERE id = $1", id)).Should().Be(1);
        }

        foreach (var role in new[] { DatabaseRoles.Anon, DatabaseRoles.Authenticated })
        {
            await using var connection = new Npgsql.NpgsqlConnection(fixture.Postgres.SuperuserConnectionString(fixture.Database.Name));
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using (var setRole = new Npgsql.NpgsqlCommand($"SET ROLE {role}", connection))
            {
                await setRole.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }

            await SqlHelpers.ExpectSqlStateAsync(
                async () =>
                {
                    await using var command = new Npgsql.NpgsqlCommand("SELECT count(*) FROM genesis.push_subscription", connection);
                    await command.ExecuteScalarAsync();
                },
                "42501");
        }
    }
}
