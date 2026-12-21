using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Registry;

namespace Genesis.Database.Tests.Schema;

/// <summary>
/// Group A of the design's validation table: data and constraint behaviour (CHECK, foreign keys, exclusion, guards,
/// run bookkeeping), re-run against the complete 63-table schema with direct SQL.
/// </summary>
public sealed class P08ScenarioTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private Scenario Sc => fixture.Data;

    private static DateTime T(int day, int hour, int minute) => SqlHelpers.At(day, hour, minute);

    private Task<Session> Owner() => fixture.BeginAsync(DatabaseRoles.Migrator);

    // ---- commitments -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Two_overlapping_room_commitments_are_refused_by_commitment_no_overlap()
    {
        await using var s = await Owner();
        await s.LockAsync(Sc.OpenSemester);
        var room = await Sc.NewRoomAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 10, 0), T(10, 11, 20));
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "room", room, T(10, 11, 0), T(10, 12, 20)), "23P01", "commitment_no_overlap");
    }

    [Fact]
    public async Task Adjacent_intervals_and_an_overlapping_cancelled_row_are_accepted()
    {
        await using var s = await Owner();
        await s.LockAsync(Sc.OpenSemester);
        var room = await Sc.NewRoomAsync(s);
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 10, 0), T(10, 11, 20));
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 11, 20), T(10, 12, 40));
        await Sc.InsertCommitmentAsync(s, "room", room, T(10, 10, 30), T(10, 11, 0), status: "cancelled");
    }

    [Fact]
    public async Task Weekly_booking_without_start_and_end_time_is_refused()
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync(
            "23514", "booking_weekly_ck",
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, day_of_week, week_mask, requested_by) " +
            "VALUES ($1, $2, $3, 'event', 't', 'weekly', 2, 3, $4)",
            Guid.CreateVersion7(), Sc.OpenSemester, Sc.Room1, Sc.User1);
    }

    [Fact]
    public async Task Single_booking_without_ends_at_or_with_a_start_time_is_refused()
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync(
            "23514", "booking_single_ck",
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, requested_by) VALUES ($1, $2, $3, 'event', 't', 'single', now(), $4)",
            Guid.CreateVersion7(), Sc.OpenSemester, Sc.Room1, Sc.User1);
        await s.ExpectErrorAsync(
            "23514", "booking_single_ck",
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, start_time, requested_by) " +
            "VALUES ($1, $2, $3, 'event', 't', 'single', now(), now() + interval '1 hour', '10:00', $4)",
            Guid.CreateVersion7(), Sc.OpenSemester, Sc.Room1, Sc.User1);
    }

    public static TheoryData<string, string> MalformedOverrideSubjects() => new()
    {
        { """{"kind":"group_overlap","weeks_mask":4,"leaf_groups":["x"]}""", "constraint_override_subject_ck" },
        { """{"kind":"group_overlap","series":["a","b"],"leaf_groups":["x"]}""", "constraint_override_subject_ck" },
        { """{"kind":"group_overlap","series":["a","b"],"weeks_mask":4}""", "constraint_override_subject_ck" },
        { """{"series":["a","b"],"weeks_mask":4,"leaf_groups":["x"]}""", "constraint_override_subject_kind_ck" },
        { """{"kind":"group_overlap","series":"a","weeks_mask":4,"leaf_groups":["x"]}""", "constraint_override_subject_ck" },
        { """{"kind":"group_overlap","series":["a","b"],"weeks_mask":"4","leaf_groups":["x"]}""", "constraint_override_subject_ck" },
        { """{"kind":"group_overlap","series":["a","b"],"weeks_mask":4.5,"leaf_groups":["x"]}""", "constraint_override_subject_ck" },
        { """{"kind":"group_overlap","series":["a","b"],"weeks_mask":9223372036854775808,"leaf_groups":["x"]}""", "constraint_override_subject_ck" },
    };

    [Theory]
    [MemberData(nameof(MalformedOverrideSubjects))]
    public async Task Malformed_override_subjects_are_refused_as_check_violations(string subject, string constraint)
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync(
            "23514", constraint,
            "INSERT INTO constraint_override (id, semester_id, override_type, subject, reason, requested_by, requesting_faculty_id) " +
            "VALUES ($1, $2, 'group_overlap', $3::jsonb, 'long enough reason', $4, $5)",
            Guid.CreateVersion7(), Sc.OpenSemester, subject, Sc.User1, Sc.F1);
    }

    [Fact]
    public async Task Approved_force_majeure_covering_the_pair_of_series_commits()
    {
        await using var s = await OverrideCoverageScenarios.StageAsync(fixture, OverrideVariant.ApprovedExactPair);
        await s.CommitAsync();
    }

    [Fact]
    public async Task Group_commitment_from_an_exam_booking_over_the_covered_pair_is_refused_at_commit()
    {
        await using var s = await OverrideCoverageScenarios.StageAsync(fixture, OverrideVariant.ExamBookingOverlapsCoveredPair);
        await SqlHelpers.ExpectSqlStateAsync(() => s.CommitAsync(), "23P01", "commitment_override_coverage");
    }

    [Fact]
    public async Task Requested_force_majeure_is_refused_at_commit()
    {
        await using var s = await OverrideCoverageScenarios.StageAsync(fixture, OverrideVariant.RequestedNotApproved);
        await SqlHelpers.ExpectSqlStateAsync(() => s.CommitAsync(), "23P01", "commitment_override_coverage");
    }

    [Fact]
    public async Task Commitment_on_a_group_that_is_not_a_leaf_is_refused()
    {
        await using var s = await Owner();
        await s.LockAsync(Sc.OpenSemester);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "group", Sc.YearGroup, T(10, 10, 0), T(10, 11, 20)), "23514", "commitment_leaf_group");
    }

    [Fact]
    public async Task Commitment_on_a_missing_group_is_refused_fail_closed()
    {
        await using var s = await Owner();
        await s.LockAsync(Sc.OpenSemester);
        await SqlHelpers.ExpectSqlStateAsync(
            () => Sc.InsertCommitmentAsync(s, "group", Guid.CreateVersion7(), T(10, 10, 0), T(10, 11, 20)), "23514", "commitment_leaf_group");
    }

    [Fact]
    public async Task Confirmed_commitment_with_expires_at_is_refused_and_held_becomes_confirmed_with_a_null_expiry()
    {
        await using var s = await Owner();
        await s.LockAsync(Sc.OpenSemester);
        var room = await Sc.NewRoomAsync(s);
        await s.ExpectErrorAsync(
            "23514", "commitment_expiry_ck",
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, semester_id, expires_at) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'confirmed', 'event', $5, $6, now() + interval '1 day')",
            Guid.CreateVersion7(), room, T(10, 10, 0), T(10, 11, 20), Sc.EventBooking, Sc.OpenSemester);

        var held = await Sc.InsertCommitmentAsync(s, "room", room, T(10, 10, 0), T(10, 11, 20), status: "held");
        await s.ExpectErrorAsync("23514", "commitment_expiry_ck", "UPDATE commitment SET status = 'confirmed' WHERE id = $1", held);
        (await s.ExecAsync("UPDATE commitment SET status = 'confirmed', expires_at = NULL WHERE id = $1", held)).Should().Be(1);
    }

    [Fact]
    public async Task Proposal_source_rules_hold_for_commitments()
    {
        await using var s = await Owner();
        await s.LockAsync(Sc.OpenSemester);
        var room = await Sc.NewRoomAsync(s);
        var thread = await Sc.NewThreadAsync(s);
        var proposal = await Sc.NewProposalAsync(s, thread);

        const string insert =
            "INSERT INTO commitment (id, resource_kind, room_id, during, status, source_kind, booking_id, proposal_id, semester_id, expires_at) " +
            "VALUES ($1, 'room', $2, tstzrange($3, $4, '[)'), 'held', 'proposal', $5, $6, $7, now() + interval '1 day')";
        await s.ExpectErrorAsync("23514", "commitment_source_ck", insert,
            Guid.CreateVersion7(), room, T(10, 10, 0), T(10, 11, 20), null, null, Sc.OpenSemester);
        await s.ExpectErrorAsync("23514", "commitment_source_ck", insert,
            Guid.CreateVersion7(), room, T(10, 10, 0), T(10, 11, 20), Sc.EventBooking, proposal, Sc.OpenSemester);

        var held = await Sc.InsertCommitmentAsync(s, "room", room, T(10, 10, 0), T(10, 11, 20), status: "held", proposal: proposal);
        await s.ExpectErrorAsync("23514", "commitment_proposal_held_ck",
            "UPDATE commitment SET status = 'confirmed', expires_at = NULL WHERE id = $1", held);

        var series = await Sc.NewSeriesAsync(s);
        var occurrence = await Sc.NewOccurrenceAsync(s, series, 2, T(10, 10, 0), T(10, 11, 20), room);
        (await s.ExecAsync(
            "UPDATE commitment SET status = 'confirmed', expires_at = NULL, source_kind = 'occurrence', occurrence_id = $2, proposal_id = NULL WHERE id = $1",
            held, occurrence)).Should().Be(1);
    }

    [Fact]
    public async Task Batch_insert_through_unnest_by_the_api_accepts_three_refuses_an_overlap_and_a_foreign_faculty()
    {
        Guid room;
        Guid occurrence;
        await using (var setup = await Owner())
        {
            room = await Sc.NewRoomAsync(setup);
            var series = await Sc.NewSeriesAsync(setup);
            occurrence = await Sc.NewOccurrenceAsync(setup, series, 4, T(10, 10, 0), T(10, 11, 20), room);
            await setup.CommitAsync();
        }

        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [Sc.F1]);
        await s.LockAsync(Sc.OpenSemester);

        const string batch =
            """
            INSERT INTO commitment (id, resource_kind, room_id, teacher_id, group_id, during, status, source_kind, occurrence_id, semester_id, faculty_id)
            SELECT i.id, i.kind, i.room, i.teacher, i.grp, i.during::tstzrange, 'confirmed', 'occurrence', i.occurrence, $7, $8
              FROM unnest($1::uuid[], $2::text[], $3::uuid[], $4::uuid[], $5::uuid[], $6::text[], $9::uuid[])
                   AS i(id, kind, room, teacher, grp, during, occurrence)
            """;

        object?[] Args(Guid faculty, DateTime from)
        {
            var span = FormattableString.Invariant($"[{from:yyyy-MM-dd HH:mm}+00,{from.AddMinutes(80):yyyy-MM-dd HH:mm}+00)");
            return
            [
                new[] { Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7() },
                new[] { "room", "teacher", "group" },
                new Guid?[] { room, null, null },
                new Guid?[] { null, Sc.Teacher2, null },
                new Guid?[] { null, null, Sc.LeafGroup },
                new[] { span, span, span },
                Sc.OpenSemester, faculty,
                new[] { occurrence, occurrence, occurrence },
            ];
        }

        (await s.ExecAsync(batch, Args(Sc.F1, T(10, 10, 0)))).Should().Be(3);
        await s.ExpectErrorAsync("23P01", "commitment_no_overlap", batch, Args(Sc.F1, T(10, 10, 30)));
        // A row labelled with a faculty other than its occurrence's is refused before row-level security sees it.
        await s.ExpectErrorAsync("23514", "commitment_faculty_consistent", batch, Args(Sc.F2, T(10, 14, 0)));
    }

    // ---- placements --------------------------------------------------------------------------------------------

    private const string InsertPlacement =
        "INSERT INTO placement (version_id, meeting_series_id, faculty_id, day_of_week, start_time, duration_minutes, room_id, week_mask, placed_by) " +
        "VALUES ($1, $2, $3, 1, $4::time, 80, $5, $6, 'manual')";

    [Fact]
    public async Task Placement_with_a_mask_outside_the_delivery_period_is_refused_and_inside_it_accepted()
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync("23514", "placement_mask_in_period", InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, "08:00", Sc.Room1, 1L << 10);
        (await s.ExecAsync(InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, "08:00", Sc.Room1, 5L)).Should().Be(1);
    }

    [Fact]
    public async Task Placement_starting_at_a_minute_off_the_grid_is_refused_by_placement_tick_ck()
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync("23514", "placement_tick_ck", InsertPlacement, Sc.Version1, Sc.Series1, Sc.F1, "08:03", Sc.Room1, 5L);
    }

    [Fact]
    public async Task Placement_in_a_missing_version_is_refused_fail_closed()
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync("23514", "placement_version_editable", InsertPlacement, Guid.CreateVersion7(), Sc.Series1, Sc.F1, "08:00", Sc.Room1, 5L);
    }

    [Fact]
    public async Task Placement_in_a_published_version_is_refused()
    {
        await using var s = await Owner();
        var version = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, published_at) VALUES ($1, $2, $3, 2, 'published', now())",
            version, Sc.Timetable1, Sc.F1);
        await s.ExpectErrorAsync("23514", "placement_version_editable", InsertPlacement, version, Sc.Series1, Sc.F1, "08:00", Sc.Room1, 5L);
    }

    [Fact]
    public async Task A_placement_cannot_be_moved_out_of_a_published_version()
    {
        // A-WR-06: the guard checked only the target version, so a published row could be moved into a draft.
        await using var s = await Owner();
        var published = Guid.CreateVersion7();
        var draft = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status) VALUES ($1, $3, $4, 7, 'draft'), ($2, $3, $4, 8, 'draft')",
            published, draft, Sc.Timetable1, Sc.F1);
        (await s.ExecAsync(InsertPlacement, published, Sc.Series1, Sc.F1, "08:00", Sc.Room1, 5L)).Should().Be(1);
        await s.ExecAsync("UPDATE timetable_version SET status = 'published', published_at = now() WHERE id = $1", published);

        await s.ExpectErrorAsync(
            "23514", "placement_version_editable", "UPDATE placement SET version_id = $2 WHERE version_id = $1", published, draft);
        await s.ExpectErrorAsync(
            "23514", "placement_version_editable", "UPDATE placement SET start_time = '09:00' WHERE version_id = $1", published);
    }

    // ---- runs and the outbox ----------------------------------------------------------------------------------

    [Fact]
    public async Task A_second_active_run_on_the_same_timetable_is_refused()
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync(
            "23505", "generation_run_one_active",
            "INSERT INTO generation_run (id, timetable_id, faculty_id, ga_config, seed, requested_by) VALUES ($1, $2, $3, '{}', 3, $4)",
            Guid.CreateVersion7(), Sc.Timetable1, Sc.F1, Sc.User1);
    }

    [Fact]
    public async Task The_outbox_allows_one_pending_row_per_run_and_a_processed_row_needs_a_job_id()
    {
        await using var s = await Owner();
        await s.ExecAsync("INSERT INTO job_outbox (id, run_id) VALUES ($1, $2)", Guid.CreateVersion7(), Sc.Run1);
        await s.ExpectErrorAsync("23505", "job_outbox_run_pending_uk", "INSERT INTO job_outbox (id, run_id) VALUES ($1, $2)", Guid.CreateVersion7(), Sc.Run1);
        await s.ExpectErrorAsync(
            "23514", "job_outbox_processed_ck",
            "INSERT INTO job_outbox (id, run_id, processed_at) VALUES ($1, $2, now())", Guid.CreateVersion7(), Sc.Run1);
    }

    private const string ReconcileInterrupt =
        "UPDATE generation_run SET status = 'interrupted' WHERE status = 'running' AND heartbeat_at < now() - interval '5 minutes'";

    private const string ReconcileResume =
        """
        WITH resumed AS (
            UPDATE generation_run
               SET status = CASE WHEN attempt < 4 THEN 'queued' ELSE 'failed' END,
                   hangfire_job_id = NULL,
                   error = CASE WHEN attempt < 4 THEN NULL
                                ELSE jsonb_build_object('code', 'too_many_interruptions', 'message', 'interrupted after three resumptions') END,
                   finished_at = CASE WHEN attempt < 4 THEN NULL ELSE now() END
             WHERE status = 'interrupted'
            RETURNING id, status)
        INSERT INTO job_outbox (id, run_id)
        SELECT gen_random_uuid(), r.id FROM resumed r
         WHERE r.status = 'queued'
           AND NOT EXISTS (SELECT 1 FROM job_outbox o WHERE o.run_id = r.id AND o.processed_at IS NULL)
        """;

    private const string ReconcileOrphans =
        """
        INSERT INTO job_outbox (id, run_id)
        SELECT gen_random_uuid(), r.id FROM generation_run r
         WHERE r.status = 'queued' AND r.hangfire_job_id IS NULL
           AND r.queued_at < now() - interval '1 minute'
           AND NOT EXISTS (SELECT 1 FROM job_outbox o WHERE o.run_id = r.id AND o.processed_at IS NULL)
        """;

    [Fact]
    public async Task Reconciliation_requeues_a_silent_run_with_a_fresh_outbox_row()
    {
        await using var s = await Owner();
        await s.ExecAsync(
            "UPDATE generation_run SET status = 'running', attempt = 1, started_at = now(), heartbeat_at = now() - interval '10 minutes' WHERE id = $1", Sc.Run1);
        await s.ExecAsync(ReconcileInterrupt);
        (await s.ScalarAsync<string>("SELECT status FROM generation_run WHERE id = $1", Sc.Run1)).Should().Be("interrupted");
        await s.ExecAsync(ReconcileResume);
        (await s.ScalarAsync<string>("SELECT status FROM generation_run WHERE id = $1", Sc.Run1)).Should().Be("queued");
        (await s.ScalarAsync<long>("SELECT count(*) FROM job_outbox WHERE run_id = $1 AND processed_at IS NULL", Sc.Run1)).Should().Be(1);
    }

    [Fact]
    public async Task Reconciliation_fails_a_run_interrupted_after_the_fourth_attempt_and_a_new_run_is_then_accepted()
    {
        await using var s = await Owner();
        await s.ExecAsync(
            "UPDATE generation_run SET status = 'running', attempt = 4, started_at = now(), heartbeat_at = now() - interval '10 minutes' WHERE id = $1", Sc.Run1);
        await s.ExecAsync(ReconcileInterrupt);
        await s.ExecAsync(ReconcileResume);
        (await s.ScalarAsync<string>("SELECT status FROM generation_run WHERE id = $1", Sc.Run1)).Should().Be("failed");
        (await s.ScalarAsync<string>("SELECT error ->> 'code' FROM generation_run WHERE id = $1", Sc.Run1)).Should().Be("too_many_interruptions");
        (await s.ExecAsync(
            "INSERT INTO generation_run (id, timetable_id, faculty_id, ga_config, seed, requested_by) VALUES ($1, $2, $3, '{}', 3, $4)",
            Guid.CreateVersion7(), Sc.Timetable1, Sc.F1, Sc.User1)).Should().Be(1);
    }

    [Fact]
    public async Task Reconciliation_gives_a_queued_run_without_a_job_an_outbox_row()
    {
        await using var s = await Owner();
        await s.ExecAsync("UPDATE generation_run SET queued_at = now() - interval '5 minutes' WHERE id = $1", Sc.Run2);
        (await s.ExecAsync(ReconcileOrphans)).Should().BeGreaterThanOrEqualTo(1);
        (await s.ScalarAsync<long>("SELECT count(*) FROM job_outbox WHERE run_id = $1 AND processed_at IS NULL", Sc.Run2)).Should().Be(1);
    }

    // ---- versions, keys, archive -------------------------------------------------------------------------------

    [Fact]
    public async Task A_second_published_version_before_the_old_one_is_superseded_is_refused()
    {
        await using var s = await Owner();
        const string insert =
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, published_at) VALUES ($1, $2, $3, $4, 'published', now())";
        await s.ExecAsync(insert, Guid.CreateVersion7(), Sc.Timetable1, Sc.F1, 2);
        await s.ExpectErrorAsync("23505", "timetable_version_one_published", insert, Guid.CreateVersion7(), Sc.Timetable1, Sc.F1, 3);
    }

    [Fact]
    public async Task Superseding_the_old_version_first_allows_the_new_one_to_be_published()
    {
        await using var s = await Owner();
        var old = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, published_at) VALUES ($1, $2, $3, 2, 'published', now())",
            old, Sc.Timetable1, Sc.F1);
        await s.ExecAsync("UPDATE timetable_version SET status = 'superseded' WHERE id = $1", old);
        (await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, published_at) VALUES ($1, $2, $3, 3, 'published', now())",
            Guid.CreateVersion7(), Sc.Timetable1, Sc.F1)).Should().Be(1);
    }

    [Fact]
    public async Task The_published_version_key_is_deferred_so_it_can_be_written_before_the_version()
    {
        var faculty = Guid.CreateVersion7();
        var timetable = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        await using var s = await Owner();
        await s.ExecAsync("INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, 'Faculty Three', '#778899')", faculty, "F" + faculty.ToString("N")[^6..].ToUpperInvariant());
        await s.ExecAsync("INSERT INTO timetable (id, faculty_id, semester_id) VALUES ($1, $2, $3)", timetable, faculty, Sc.OpenSemester);
        await s.ExecAsync("UPDATE timetable SET published_version_id = $2 WHERE id = $1", timetable, version);
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status, published_at) VALUES ($1, $2, $3, 1, 'published', now())",
            version, timetable, faculty);
        await s.CommitAsync();
    }

    [Fact]
    public async Task A_published_version_key_without_the_version_is_refused_at_commit()
    {
        var faculty = Guid.CreateVersion7();
        var timetable = Guid.CreateVersion7();
        await using var s = await Owner();
        await s.ExecAsync("INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, 'Faculty Four', '#778899')", faculty, "F" + faculty.ToString("N")[^6..].ToUpperInvariant());
        await s.ExecAsync("INSERT INTO timetable (id, faculty_id, semester_id) VALUES ($1, $2, $3)", timetable, faculty, Sc.OpenSemester);
        await s.ExecAsync("UPDATE timetable SET published_version_id = $2 WHERE id = $1", timetable, Guid.CreateVersion7());
        await SqlHelpers.ExpectSqlStateAsync(() => s.CommitAsync(), "23503", "timetable_published_version_fk");
    }

    [Fact]
    public async Task Writing_into_an_archived_semester_is_refused()
    {
        await using var s = await Owner();
        await s.ExpectErrorAsync(
            "23514", "semester_archived",
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, requested_by) " +
            "VALUES ($1, $2, $3, 'event', 't', 'single', now(), now() + interval '1 hour', $4)",
            Guid.CreateVersion7(), Sc.ArchivedSemester, Sc.Room1, Sc.User1);
        await s.ExpectErrorAsync(
            "23514", "semester_archived",
            "INSERT INTO scheduling_rule (id, semester_id, owner_faculty_id, target_kind, target_id, rule_type, strength, weight) " +
            "VALUES ($1, $2, $3, 'faculty', $3, 'avoid_window', 'soft', 10)",
            Guid.CreateVersion7(), Sc.ArchivedSemester, Sc.F1);
    }

    private async Task<Guid> ArchivedBookingAsync()
    {
        // Only the migrator in the retention context may write into an archived semester.
        await using var s = await Owner();
        await s.SetContextAsync(context: "retention");
        var id = Guid.CreateVersion7();
        await s.ExecAsync(
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, requested_by) " +
            "VALUES ($1, $2, $3, 'event', 'archived', 'single', '2026-04-01T10:00:00Z', '2026-04-01T11:00:00Z', $4)",
            id, Sc.ArchivedSemester, Sc.Room1, Sc.User1);
        await s.CommitAsync();
        return id;
    }

    [Fact]
    public async Task A_row_cannot_be_moved_out_of_an_archived_semester()
    {
        // A-WR-07: on UPDATE the guard checks the old semester as well as the new one.
        var booking = await ArchivedBookingAsync();
        await using var s = await Owner();
        await s.ExpectErrorAsync(
            "23514", "semester_archived", "UPDATE booking SET semester_id = $2, title = 'moved' WHERE id = $1", booking, Sc.OpenSemester);
    }

    [Fact]
    public async Task The_retention_context_exempts_only_the_migrator_role()
    {
        // A-WR-08: genesis_api holds UPDATE and DELETE on the guarded tables, so the self-set context alone must not open them.
        var booking = await ArchivedBookingAsync();
        await using (var api = await fixture.BeginAsync(DatabaseRoles.Api))
        {
            await api.SetContextAsync(Sc.User1, [Sc.F1], ["general_secretariat"], context: "retention");
            await api.ExpectErrorAsync("23514", "semester_archived", "UPDATE booking SET title = 'rewritten' WHERE id = $1", booking);
            await api.ExpectErrorAsync("23514", "semester_archived", "DELETE FROM booking WHERE id = $1", booking);
            (await api.ScalarAsync<bool>("SELECT ctx_retention_exempt()")).Should().BeFalse();
        }

        await using var owner = await Owner();
        await owner.SetContextAsync(context: "retention");
        (await owner.ScalarAsync<bool>("SELECT ctx_retention_exempt()")).Should().BeTrue();
        (await owner.ExecAsync("DELETE FROM booking WHERE id = $1", booking)).Should().Be(1);
    }

    // ---- reference rows ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Departments_reject_duplicate_and_lowercase_codes_and_dangling_references()
    {
        await using var s = await Owner();
        var department = Guid.CreateVersion7();
        await s.ExecAsync("INSERT INTO department (id, code, name) VALUES ($1, 'INFO', 'Informatics')", department);
        await s.ExpectErrorAsync("23505", "department_code_uk", "INSERT INTO department (id, code, name) VALUES ($1, 'INFO', 'Again')", Guid.CreateVersion7());
        await s.ExpectErrorAsync("23514", "department_code_ck", "INSERT INTO department (id, code, name) VALUES ($1, 'info2', 'Lowercase')", Guid.CreateVersion7());
        await s.ExpectErrorAsync(
            "23503", "teacher_department_fk",
            "INSERT INTO teacher (id, full_name, email, primary_faculty_id, department_id, employment) VALUES ($1, 'T', 'dangling@example.test', $2, $3, 'tenured')",
            Guid.CreateVersion7(), Sc.F1, Guid.CreateVersion7());
        await s.ExecAsync(
            "INSERT INTO teacher (id, full_name, email, primary_faculty_id, department_id, employment) VALUES ($1, 'T', 'linked@example.test', $2, $3, 'tenured')",
            Guid.CreateVersion7(), Sc.F1, department);
        await s.ExpectErrorAsync("23503", "teacher_department_fk", "DELETE FROM department WHERE id = $1", department);
    }

    [Fact]
    public async Task Lecture_rooms_and_hard_and_soft_rules_are_accepted_with_their_weights()
    {
        await using var s = await Owner();
        await s.ExecAsync(
            "INSERT INTO room (id, building_id, number, floor, capacity, room_type) VALUES ($1, $2, 'L1', 0, 80, 'lecture_room')",
            Guid.CreateVersion7(), Sc.Building);
        const string rule =
            "INSERT INTO scheduling_rule (id, semester_id, owner_faculty_id, target_kind, target_id, rule_type, params, strength, weight) " +
            "VALUES ($1, $2, $3, 'teacher', $4, $5, $6::jsonb, $7, $8)";
        await s.ExecAsync(rule, Guid.CreateVersion7(), Sc.OpenSemester, Sc.F1, Sc.Teacher1, "blocked_window", """{"day":1}""", "hard", null);
        await s.ExecAsync(rule, Guid.CreateVersion7(), Sc.OpenSemester, Sc.F1, Sc.Teacher1, "online_weeks", """{"weeks":[1]}""", "hard", null);
        await s.ExecAsync(rule, Guid.CreateVersion7(), Sc.OpenSemester, Sc.F1, Sc.Teacher1, "avoid_window", """{"day":2}""", "soft", 20);
        await s.ExpectErrorAsync("23514", "scheduling_rule_weight_ck", rule, Guid.CreateVersion7(), Sc.OpenSemester, Sc.F1, Sc.Teacher1, "avoid_window", "{}", "hard", 20);
    }

    [Fact]
    public async Task Overrides_with_a_system_decision_reason_need_a_rejected_status_without_an_approver()
    {
        await using var s = await Owner();
        var group = await Sc.NewLeafGroupAsync(s);
        const string insert =
            "INSERT INTO constraint_override (id, semester_id, override_type, subject, reason, status, requested_by, requesting_faculty_id, approved_by, decided_at, decision_reason) " +
            "VALUES ($1, $2, 'group_overlap', $3::jsonb, 'long enough reason', $4, $5, $6, $7, now(), $8)";
        var subject = $$"""{"kind":"group_overlap","series":["{{Sc.Series1}}","{{Sc.Series2}}"],"weeks_mask":4,"leaf_groups":["{{group}}"]}""";
        await s.ExpectErrorAsync("23514", "constraint_override_system_ck", insert,
            Guid.CreateVersion7(), Sc.OpenSemester, subject, "rejected", Sc.User1, Sc.F1, Sc.User2, "revalidation_failed");
        await s.ExpectErrorAsync("23514", "constraint_override_system_ck", insert,
            Guid.CreateVersion7(), Sc.OpenSemester, subject, "approved", Sc.User1, Sc.F1, Sc.User2, "revalidation_failed");
        (await s.ExecAsync(insert,
            Guid.CreateVersion7(), Sc.OpenSemester, subject, "rejected", Sc.User1, Sc.F1, null, "revalidation_failed")).Should().Be(1);
    }
}
