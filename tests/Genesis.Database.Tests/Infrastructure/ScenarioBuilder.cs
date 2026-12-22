namespace Genesis.Database.Tests.Infrastructure;

/// <summary>
/// The data set of the database design's validation chapter: two faculties, one open and one archived semester,
/// two series in delivery period M1, a leaf group, two runs on different timetables, and two bookings requested by
/// faculty F1 (so their commitments may carry F1 or no faculty). All names are fictitious.
/// </summary>
public sealed class Scenario
{
    public required Guid F1 { get; init; }
    public required Guid F2 { get; init; }
    public required Guid OpenSemester { get; init; }
    public required Guid ArchivedSemester { get; init; }
    public required Guid Building { get; init; }
    public required Guid Room1 { get; init; }
    public required Guid Room2 { get; init; }
    public required Guid Teacher1 { get; init; }
    public required Guid Teacher2 { get; init; }
    public required Guid User1 { get; init; }
    public required Guid User2 { get; init; }
    public required Guid Program1 { get; init; }
    public required Guid YearGroup { get; init; }
    public required Guid LeafGroup { get; init; }
    public required Guid DeliveryM1 { get; init; }
    public required Guid Offering { get; init; }
    public required Guid Component { get; init; }
    public required Guid Section { get; init; }
    public required Guid Series1 { get; init; }
    public required Guid Series2 { get; init; }
    public required Guid Timetable1 { get; init; }
    public required Guid Timetable2 { get; init; }
    public required Guid Run1 { get; init; }
    public required Guid Run2 { get; init; }
    public required Guid Version1 { get; init; }
    public required Guid VersionF2 { get; init; }
    public required Guid EventBooking { get; init; }
    public required Guid ExamBooking { get; init; }

    private static Guid NewId() => Guid.CreateVersion7();

    private static string Suffix(Guid id) => id.ToString("N")[^10..];

    public async Task<Guid> NewRoomAsync(Session s)
    {
        var id = NewId();
        await s.ExecAsync(
            "INSERT INTO room (id, building_id, number, floor, capacity, room_type) VALUES ($1, $2, $3, 1, 40, 'seminar')",
            id, Building, "R" + Suffix(id));
        return id;
    }

    public async Task<Guid> NewTeacherAsync(Session s)
    {
        var id = NewId();
        await s.ExecAsync(
            "INSERT INTO teacher (id, full_name, email, primary_faculty_id, employment) VALUES ($1, $2, $3, $4, 'tenured')",
            id, "Teacher " + Suffix(id), $"t{Suffix(id)}@example.test", F1);
        return id;
    }

    public async Task<Guid> NewLeafGroupAsync(Session s)
    {
        var id = NewId();
        await s.ExecAsync(
            "INSERT INTO student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) " +
            "SELECT $1, $2, academic_year_id, $3, 'group', 1, $4, $4 FROM student_group WHERE id = $3",
            id, Program1, YearGroup, "G" + Suffix(id));
        return id;
    }

    /// <summary>A new section with one meeting series in the open semester (ordinal 1).</summary>
    public async Task<Guid> NewSeriesAsync(Session s)
    {
        var section = NewId();
        var series = NewId();
        await s.ExecAsync(
            "INSERT INTO component_section (id, component_id, scheduling_faculty_id, label, expected_size) VALUES ($1, $2, $3, $4, 30)",
            section, Component, F1, "S" + Suffix(section));
        await s.ExecAsync(
            "INSERT INTO meeting_series (id, section_id, ordinal, week_pattern, duration_minutes) VALUES ($1, $2, 1, 'weekly', 80)",
            series, section);
        return series;
    }

    public async Task<Guid> NewOccurrenceAsync(Session s, Guid series, int weekNo, DateTime from, DateTime to, Guid room, Guid? faculty = null, Guid? version = null)
    {
        var id = NewId();
        await s.ExecAsync(
            "INSERT INTO session_occurrence (id, meeting_series_id, version_id, faculty_id, semester_id, week_no, day, starts_at, ends_at, room_id, status) " +
            "VALUES ($1, $2, $3, $4, $5, $6, $7::timestamptz::date, $7, $8, $9, 'scheduled')",
            id, series, version ?? Version1, faculty ?? F1, OpenSemester, (short)weekNo, from, to, room);
        return id;
    }

    /// <summary>
    /// Inserts one commitment. The caller holds the semester lock. A commitment comes from an occurrence when one is given,
    /// otherwise from a booking (the shared event booking by default).
    /// </summary>
    public async Task<Guid> InsertCommitmentAsync(
        Session s,
        string kind,
        Guid resource,
        DateTime from,
        DateTime to,
        string status = "confirmed",
        Guid? occurrence = null,
        Guid? booking = null,
        Guid? overrideId = null,
        Guid? faculty = null,
        Guid? semester = null,
        string? bookingSource = null,
        Guid? proposal = null,
        bool generalSecretariat = false,
        string? title = null)
    {
        var id = NewId();
        await s.ExecAsync(
            """
            INSERT INTO commitment (id, resource_kind, room_id, teacher_id, group_id, during, status, source_kind,
                                    occurrence_id, booking_id, semester_id, faculty_id, override_id, cancelled_at, expires_at,
                                    proposal_id, title)
            VALUES ($1, $2,
                    CASE WHEN $2 = 'room' THEN $3 END, CASE WHEN $2 = 'teacher' THEN $3 END, CASE WHEN $2 = 'group' THEN $3 END,
                    tstzrange($4, $5, '[)'), $6,
                    CASE WHEN $7::uuid IS NOT NULL THEN 'occurrence' WHEN $13::uuid IS NOT NULL THEN 'proposal' ELSE $8 END,
                    $7, CASE WHEN $7::uuid IS NULL AND $13::uuid IS NULL THEN $9::uuid END,
                    $10, $11, $12, CASE WHEN $6 = 'cancelled' THEN now() END,
                    CASE WHEN $6 = 'held' THEN now() + interval '1 day' END, $13, $14)
            """,
            id, kind, resource, from, to, status, occurrence, bookingSource ?? "event",
            booking ?? EventBooking, semester ?? OpenSemester, generalSecretariat ? null : faculty ?? F1, overrideId, proposal, title);
        return id;
    }

    public async Task<Guid> NewThreadAsync(Session s, string origin = "publish_check", Guid? booking = null)
    {
        var id = NewId();
        await s.ExecAsync(
            "INSERT INTO conflict_thread (id, semester_id, scope, kind, origin, title, owner_faculty_id, dedupe_key, booking_id, due_at) " +
            "VALUES ($1, $2, 'faculty', 'room', $3, 'Test thread', $4, $5, $6, now() + interval '3 days')",
            id, OpenSemester, origin, F1, "k" + id, booking);
        return id;
    }

    public async Task<Guid> NewProposalAsync(Session s, Guid thread, string status = "valid", Guid[]? series = null, string label = "A")
    {
        var id = NewId();
        await s.ExecAsync(
            "INSERT INTO conflict_proposal (id, thread_id, label, author_kind, action_type, changes, affected_series_ids, affected_faculty_ids, " +
            "what_if, status, invalid_reason) VALUES ($1, $2, $3, 'solver', 'move', '[]'::jsonb, $4, ARRAY[$5]::uuid[], '{}'::jsonb, $6, " +
            "CASE WHEN $6 = 'invalid' THEN 'stale' END)",
            id, thread, label, series ?? [], F1, status);
        return id;
    }

    /// <summary>An override request whose subject names the series pair, the weeks and the leaf groups.</summary>
    public async Task<Guid> NewGroupOverrideAsync(Session s, Guid seriesA, Guid seriesB, long weeksMask, Guid leafGroup, string status, Guid? thread = null, Guid? proposal = null)
    {
        var id = NewId();
        var subject = $$"""
            {"kind":"group_overlap","series":["{{seriesA}}","{{seriesB}}"],"weeks_mask":{{weeksMask}},"leaf_groups":["{{leafGroup}}"]}
            """;
        await s.ExecAsync(
            "INSERT INTO constraint_override (id, semester_id, override_type, subject, reason, status, requested_by, requesting_faculty_id, " +
            "approved_by, decided_at, conflict_thread_id, proposal_id) VALUES ($1, $2, 'group_overlap', $3::jsonb, 'force majeure for the test scenario', $4, $5, $6, " +
            "CASE WHEN $4 = 'requested' THEN NULL ELSE $5 END, CASE WHEN $4 = 'requested' THEN NULL ELSE now() END, $7, $8)",
            id, OpenSemester, subject, status, User1, F1, thread, proposal);
        return id;
    }
}

public static class ScenarioBuilder
{
    private static Guid NewId() => Guid.CreateVersion7();

    /// <summary>Inserts the data set as the table owner and returns the ids.</summary>
    public static async Task<Scenario> BuildAsync(TestDatabase database)
    {
        var f1 = NewId();
        var f2 = NewId();
        var open = NewId();
        var archived = NewId();
        var yearOpen = NewId();
        var yearOld = NewId();
        var building = NewId();
        var room1 = NewId();
        var room2 = NewId();
        var teacher1 = NewId();
        var teacher2 = NewId();
        var user1 = NewId();
        var user2 = NewId();
        var program = NewId();
        var yearGroup = NewId();
        var leaf = NewId();
        var delivery = NewId();
        var course = NewId();
        var offering = NewId();
        var component = NewId();
        var section = NewId();
        var series1 = NewId();
        var series2 = NewId();
        var timetable1 = NewId();
        var timetable2 = NewId();
        var run1 = NewId();
        var run2 = NewId();
        var version1 = NewId();
        var versionF2 = NewId();
        var eventBooking = NewId();
        var examBooking = NewId();

        await using var s = await Session.BeginAsync(database, DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO faculty (id, short_code, name, color) VALUES ($1, 'F1', 'Faculty One', '#112233'), ($2, 'F2', 'Faculty Two', '#445566')",
            f1, f2);
        await s.ExecAsync("INSERT INTO building (id, code, name) VALUES ($1, 'B1', 'Building One')", building);
        await s.ExecAsync(
            "INSERT INTO room (id, building_id, number, floor, capacity, room_type) VALUES " +
            "($1, $3, '101', 1, 100, 'lecture_room'), ($2, $3, '102', 1, 60, 'seminar')",
            room1, room2, building);
        await s.ExecAsync(
            "INSERT INTO app_user (id, email, display_name) VALUES ($1, 'user.one@example.test', 'User One'), ($2, 'user.two@example.test', 'User Two')",
            user1, user2);
        await s.ExecAsync(
            "INSERT INTO teacher (id, full_name, email, primary_faculty_id, employment) VALUES " +
            "($1, 'Teacher One', 'teacher.one@example.test', $3, 'tenured'), ($2, 'Teacher Two', 'teacher.two@example.test', $3, 'associate')",
            teacher1, teacher2, f1);
        await s.ExecAsync(
            "INSERT INTO academic_year (id, label, start_date, end_date) VALUES ($1, '2026-2027', '2026-10-01', '2027-09-30'), ($2, '2025-2026', '2025-10-01', '2026-09-30')",
            yearOpen, yearOld);
        await s.ExecAsync(
            "INSERT INTO semester (id, academic_year_id, number, start_date, end_date, status) VALUES ($1, $2, 2, '2027-03-01', '2027-07-15', 'teaching')",
            open, yearOpen);
        await s.ExecAsync(
            "INSERT INTO semester (id, academic_year_id, number, start_date, end_date, status, archived_at) VALUES ($1, $2, 2, '2026-03-01', '2026-07-15', 'archived', now())",
            archived, yearOld);
        await s.ExecAsync(
            "INSERT INTO teaching_week (semester_id, week_no, monday) SELECT $1, n, DATE '2027-03-01' + (n - 1) * 7 FROM generate_series(1, 14) AS n",
            open);
        await s.ExecAsync(
            "INSERT INTO delivery_period (id, semester_id, code, label, first_week, last_week, week_mask, is_default) VALUES ($1, $2, 'M1', 'Module one', 1, 7, 127, true)",
            delivery, open);
        await s.ExecAsync(
            "INSERT INTO program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, 'P1', 'Program One', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM time_grid ORDER BY name LIMIT 1), 3",
            program, f1);
        await s.ExecAsync(
            "INSERT INTO student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) VALUES " +
            "($1, $3, $4, NULL, 'year', 1, 'Y1', 'Year 1'), ($2, $3, $4, $1, 'group', 1, 'G1', 'Group 1')",
            yearGroup, leaf, program, yearOpen);
        await s.ExecAsync(
            "INSERT INTO course (id, owner_program_id, code, name, study_year, semester_no, ects, nominal_weekly_hours) VALUES ($1, $2, 'C1', 'Course One', 1, 2, 5, '{}')",
            course, program);
        await s.ExecAsync(
            "INSERT INTO course_offering (id, course_id, semester_id, initiating_faculty_id, delivery_period_id) VALUES ($1, $2, $3, $4, $5)",
            offering, course, open, f1, delivery);
        await s.ExecAsync(
            "INSERT INTO offering_component (id, offering_id, activity_type, total_sessions, session_minutes, audience_level, room_types) " +
            "VALUES ($1, $2, 'lecture', 7, 80, 'year', ARRAY['lecture_room'])",
            component, offering);
        await s.ExecAsync(
            "INSERT INTO component_section (id, component_id, scheduling_faculty_id, label, expected_size) VALUES ($1, $2, $3, 'A', 30)",
            section, component, f1);
        await s.ExecAsync(
            "INSERT INTO meeting_series (id, section_id, ordinal, week_pattern, duration_minutes) VALUES ($1, $3, 1, 'weekly', 80), ($2, $3, 2, 'weekly', 80)",
            series1, series2, section);
        await s.ExecAsync(
            "INSERT INTO timetable (id, faculty_id, semester_id) VALUES ($1, $3, $5), ($2, $4, $5)",
            timetable1, timetable2, f1, f2, open);
        await s.ExecAsync(
            "INSERT INTO timetable_version (id, timetable_id, faculty_id, version_no, status) VALUES ($1, $3, $5, 1, 'draft'), ($2, $4, $6, 1, 'draft')",
            version1, versionF2, timetable1, timetable2, f1, f2);
        await s.ExecAsync(
            "INSERT INTO generation_run (id, timetable_id, faculty_id, ga_config, seed, requested_by) VALUES " +
            "($1, $3, $5, '{}', 1, $7), ($2, $4, $6, '{}', 2, $7)",
            run1, run2, timetable1, timetable2, f1, f2, user1);
        await s.ExecAsync(
            "INSERT INTO booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, status, requested_by, requesting_faculty_id) VALUES " +
            "($1, $3, $4, 'event', 'Seed event', 'single', '2027-03-20T10:00:00Z', '2027-03-20T12:00:00Z', 'confirmed', $5, $6), " +
            "($2, $3, $4, 'exam', 'Seed exam', 'single', '2027-03-21T10:00:00Z', '2027-03-21T12:00:00Z', 'confirmed', $5, $6)",
            eventBooking, examBooking, open, room1, user1, f1);
        await s.CommitAsync();

        return new Scenario
        {
            F1 = f1,
            F2 = f2,
            OpenSemester = open,
            ArchivedSemester = archived,
            Building = building,
            Room1 = room1,
            Room2 = room2,
            Teacher1 = teacher1,
            Teacher2 = teacher2,
            User1 = user1,
            User2 = user2,
            Program1 = program,
            YearGroup = yearGroup,
            LeafGroup = leaf,
            DeliveryM1 = delivery,
            Offering = offering,
            Component = component,
            Section = section,
            Series1 = series1,
            Series2 = series2,
            Timetable1 = timetable1,
            Timetable2 = timetable2,
            Run1 = run1,
            Run2 = run2,
            Version1 = version1,
            VersionF2 = versionF2,
            EventBooking = eventBooking,
            ExamBooking = examBooking,
        };
    }
}

/// <summary>A fixture shared by the tests of one class: one clone of the migrated template plus the scenario data.</summary>
public sealed class ScenarioFixture(PostgresFixture postgres) : IAsyncLifetime
{
    public PostgresFixture Postgres { get; } = postgres;

    public TestDatabase Database { get; private set; } = null!;

    public Scenario Data { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Database = await Postgres.CloneAsync("scenario");
        Data = await ScenarioBuilder.BuildAsync(Database);
    }

    public async ValueTask DisposeAsync() => await Database.DisposeAsync();

    public Task<Session> BeginAsync(string role) => Session.BeginAsync(Database, role);
}
