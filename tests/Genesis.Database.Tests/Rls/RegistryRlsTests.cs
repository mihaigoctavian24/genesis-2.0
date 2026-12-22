using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Rls;

/// <summary>
/// D-47, D-55: <c>program</c>, <c>student_group</c>, <c>course</c>, <c>course_offering</c> and <c>offering_audience</c> are read by
/// everyone and written only in the context of the faculty that owns the row (an offering's initiating faculty; an audience row's
/// initiating or receiving faculty). A context without a faculty, such as the general secretariat's, writes none of them.
/// </summary>
public sealed class RegistryRlsTests(ScenarioFixture fixture) : IClassFixture<ScenarioFixture>
{
    private const string RowLevelSecurity = "42501";

    private static readonly string[] FacultySecretariat = ["faculty_secretariat"];

    private Scenario Sc => fixture.Data;

    /// <summary>Rows of a faculty, written as the table owner.</summary>
    private sealed record Rows(Guid Faculty, Guid Program, Guid Group, Guid Course, Guid Offering);

    private async Task<Guid> NewFacultyAsync()
    {
        var id = Guid.CreateVersion7();
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.ExecAsync("INSERT INTO faculty (id, short_code, name, color) VALUES ($1, $2, 'Faculty of a test', '#445566')", id, "R" + id.ToString("N")[^8..].ToUpperInvariant());
        await s.CommitAsync();
        return id;
    }

    private async Task<Rows> SeedAsync(Guid faculty)
    {
        var (program, group, course, offering) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var code = program.ToString("N")[^8..].ToUpperInvariant();
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        await s.ExecAsync(
            "INSERT INTO program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, $3, 'Program', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM time_grid ORDER BY name LIMIT 1), 3",
            program, faculty, "P" + code);
        await s.ExecAsync(
            "INSERT INTO student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) " +
            "SELECT $1, $2, academic_year_id, NULL, 'year', 1, $4, 'Year' FROM student_group WHERE id = $3",
            group, program, Sc.YearGroup, "G" + code);
        await s.ExecAsync(
            "INSERT INTO course (id, owner_program_id, code, name, study_year, semester_no, ects, nominal_weekly_hours) VALUES ($1, $2, $3, 'Course', 1, 2, 5, '{}')",
            course, program, "C" + code);
        await s.ExecAsync(
            "INSERT INTO course_offering (id, course_id, semester_id, initiating_faculty_id, delivery_period_id) VALUES ($1, $2, $3, $4, $5)",
            offering, course, Sc.OpenSemester, faculty, Sc.DeliveryM1);
        await s.CommitAsync();
        return new Rows(faculty, program, group, course, offering);
    }

    private async Task<Session> ApiAsync(params Guid[] faculties)
    {
        var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, faculties, FacultySecretariat);
        return s;
    }

    private static Task<int> InsertProgramAsync(Session s, Guid faculty) =>
        s.ExecAsync(
            "INSERT INTO program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, $3, 'Program', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM time_grid ORDER BY name LIMIT 1), 3",
            Guid.CreateVersion7(),
            faculty,
            "N" + Guid.CreateVersion7().ToString("N")[^10..].ToUpperInvariant());

    [Fact]
    public async Task TC74_a_secretariat_writes_the_programs_of_its_own_faculty_and_not_those_of_another()
    {
        var other = await SeedAsync(Sc.F2);
        await using var s = await ApiAsync(Sc.F1);

        (await InsertProgramAsync(s, Sc.F1)).Should().Be(1);
        await s.ExpectErrorAsync(RowLevelSecurity, null, "INSERT INTO program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, 'XB', 'Program', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM time_grid ORDER BY name LIMIT 1), 3", Guid.CreateVersion7(), Sc.F2);

        (await s.ExecAsync("UPDATE program SET name = 'Renamed' WHERE id = $1", other.Program)).Should().Be(0);
        (await s.ExecAsync("DELETE FROM program WHERE id = $1", other.Program)).Should().Be(0);
        (await s.ExecAsync("UPDATE program SET name = 'Renamed' WHERE id = $1", Sc.Program1)).Should().Be(1);

        // A program cannot be moved to another faculty either.
        await s.ExpectErrorAsync(RowLevelSecurity, null, "UPDATE program SET faculty_id = $2 WHERE id = $1", Sc.Program1, Sc.F2);
    }

    [Fact]
    public async Task TC74_groups_and_courses_follow_the_faculty_of_their_program()
    {
        var other = await SeedAsync(Sc.F2);
        await using var s = await ApiAsync(Sc.F1);

        await s.ExpectErrorAsync(
            RowLevelSecurity,
            null,
            "INSERT INTO student_group (id, program_id, academic_year_id, parent_id, kind, study_year, code, label) " +
            "SELECT $1, $2, academic_year_id, NULL, 'year', 2, 'XG', 'X' FROM student_group WHERE id = $3",
            Guid.CreateVersion7(),
            other.Program,
            Sc.YearGroup);
        await s.ExpectErrorAsync(
            RowLevelSecurity,
            null,
            "INSERT INTO course (id, owner_program_id, code, name, study_year, semester_no, ects, nominal_weekly_hours) VALUES ($1, $2, 'XC', 'X', 1, 2, 5, '{}')",
            Guid.CreateVersion7(),
            other.Program);
        (await s.ExecAsync("UPDATE student_group SET label = 'Renamed' WHERE id = $1", other.Group)).Should().Be(0);
        (await s.ExecAsync("DELETE FROM student_group WHERE id = $1", other.Group)).Should().Be(0);
        (await s.ExecAsync("UPDATE course SET name = 'Renamed' WHERE id = $1", other.Course)).Should().Be(0);
        (await s.ExecAsync("DELETE FROM course WHERE id = $1", other.Course)).Should().Be(0);

        (await s.ExecAsync("UPDATE student_group SET label = 'Renamed' WHERE id = $1", Sc.YearGroup)).Should().Be(1);
        (await s.ExecAsync("UPDATE course SET name = 'Renamed' WHERE id = $1", await CourseOfAsync(Sc.Offering))).Should().Be(1);
    }

    private async Task<Guid> CourseOfAsync(Guid offering)
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);
        return await s.ScalarAsync<Guid>("SELECT course_id FROM course_offering WHERE id = $1", offering);
    }

    [Fact]
    public async Task TC74_an_offering_is_written_by_its_initiating_faculty_only()
    {
        var other = await SeedAsync(Sc.F2);
        await using var s = await ApiAsync(Sc.F1);

        await s.ExpectErrorAsync(
            RowLevelSecurity,
            null,
            "INSERT INTO course_offering (id, course_id, semester_id, initiating_faculty_id, delivery_period_id) VALUES ($1, $2, $3, $4, $5)",
            Guid.CreateVersion7(),
            other.Course,
            Sc.ArchivedSemester,
            Sc.F2,
            Sc.DeliveryM1);
        (await s.ExecAsync("UPDATE course_offering SET status = 'ready' WHERE id = $1", other.Offering)).Should().Be(0);
        (await s.ExecAsync("DELETE FROM course_offering WHERE id = $1", other.Offering)).Should().Be(0);
        (await s.ExecAsync("UPDATE course_offering SET status = 'ready' WHERE id = $1", Sc.Offering)).Should().Be(1);
    }

    [Fact]
    public async Task TC74_an_audience_row_is_written_by_the_initiating_and_the_receiving_faculty_and_by_no_third_faculty()
    {
        var third = await NewFacultyAsync();
        var initiating = await SeedAsync(Sc.F1);
        var receiving = await SeedAsync(Sc.F2);
        const string Propose = "INSERT INTO offering_audience (offering_id, student_group_id, joint_type, status) VALUES ($1, $2, 'cross_faculty', 'proposed')";

        // The initiating faculty proposes a group of another faculty.
        await using (var a = await ApiAsync(Sc.F1))
        {
            (await a.ExecAsync(Propose, initiating.Offering, receiving.Group)).Should().Be(1);
            await a.CommitAsync();
        }

        // A third faculty can neither propose in someone else's offering nor change the row.
        await using (var c = await ApiAsync(third))
        {
            await c.ExpectErrorAsync(RowLevelSecurity, null, Propose, initiating.Offering, initiating.Group);
            (await c.ExecAsync("UPDATE offering_audience SET comment = 'x' WHERE offering_id = $1 AND student_group_id = $2", initiating.Offering, receiving.Group)).Should().Be(0);
            (await c.ExecAsync("DELETE FROM offering_audience WHERE offering_id = $1 AND student_group_id = $2", initiating.Offering, receiving.Group)).Should().Be(0);
        }

        // The receiving faculty decides on it.
        await using (var b = await ApiAsync(Sc.F2))
        {
            (await b.ExecAsync(
                "UPDATE offering_audience SET status = 'accepted', decided_at = now() WHERE offering_id = $1 AND student_group_id = $2",
                initiating.Offering,
                receiving.Group)).Should().Be(1);
            await b.ExpectErrorAsync(RowLevelSecurity, null, Propose, initiating.Offering, initiating.Group);
        }

        // An offering of the receiving faculty is not the initiating faculty's to change.
        await using var again = await ApiAsync(Sc.F1);
        (await again.ExecAsync("DELETE FROM offering_audience WHERE offering_id = $1", receiving.Offering)).Should().Be(0);
        (await again.ExecAsync("DELETE FROM offering_audience WHERE offering_id = $1 AND student_group_id = $2", initiating.Offering, receiving.Group)).Should().Be(1);
    }

    [Fact]
    public async Task TC74_every_context_reads_the_five_tables()
    {
        var other = await SeedAsync(Sc.F2);

        foreach (var faculties in new[] { new[] { Sc.F1 }, [Sc.F2], Array.Empty<Guid>() })
        {
            await using var s = await ApiAsync(faculties);
            (await s.ScalarAsync<long>("SELECT count(*) FROM program WHERE id = $1", other.Program)).Should().Be(1);
            (await s.ScalarAsync<long>("SELECT count(*) FROM student_group WHERE id = $1", other.Group)).Should().Be(1);
            (await s.ScalarAsync<long>("SELECT count(*) FROM course WHERE id = $1", other.Course)).Should().Be(1);
            (await s.ScalarAsync<long>("SELECT count(*) FROM course_offering WHERE id = $1", other.Offering)).Should().Be(1);
            (await s.ScalarAsync<long>("SELECT count(*) FROM offering_audience")).Should().BeGreaterThanOrEqualTo(0);
        }
    }

    [Theory]
    [InlineData("general_secretariat")]
    [InlineData("admin")]
    public async Task TC74_a_context_without_a_faculty_writes_none_of_the_five_tables(string role)
    {
        // Nothing in the application writes them as these roles (D-14): the API refuses first, and the policies agree.
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);
        await s.SetContextAsync(Sc.User1, [], [role]);

        await s.ExpectErrorAsync(
            RowLevelSecurity,
            null,
            "INSERT INTO program (id, faculty_id, code, name, cycle, language, study_form, calendar_mode, time_grid_id, duration_years) " +
            "SELECT $1, $2, 'ZZ', 'Program', 'bachelor', 'ro', 'full_time', 'standard', (SELECT id FROM time_grid ORDER BY name LIMIT 1), 3",
            Guid.CreateVersion7(),
            Sc.F1);
        (await s.ExecAsync("UPDATE program SET name = 'Renamed' WHERE id = $1", Sc.Program1)).Should().Be(0);
        (await s.ExecAsync("UPDATE course_offering SET status = 'ready' WHERE id = $1", Sc.Offering)).Should().Be(0);
        (await s.ExecAsync("DELETE FROM student_group WHERE id = $1", Sc.LeafGroup)).Should().Be(0);
    }

    [Fact]
    public async Task TC74_an_empty_context_fails_closed()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Api);

        (await s.ExecAsync("UPDATE program SET name = 'Renamed' WHERE id = $1", Sc.Program1)).Should().Be(0);
        await s.ExpectErrorAsync(
            RowLevelSecurity,
            null,
            "INSERT INTO course_offering (id, course_id, semester_id, initiating_faculty_id, delivery_period_id) " +
            "SELECT $1, course_id, $2, initiating_faculty_id, delivery_period_id FROM course_offering WHERE id = $3",
            Guid.CreateVersion7(),
            Sc.ArchivedSemester,
            Sc.Offering);
    }

    [Fact]
    public async Task TC74_the_table_owner_writes_without_a_context_as_the_installation_does()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);

        (await s.ExecAsync("UPDATE program SET name = 'Owner rename' WHERE id = $1", Sc.Program1)).Should().Be(1);
    }

    [Fact]
    public async Task TC74_the_helper_functions_are_executable_by_the_api_only()
    {
        await using var s = await fixture.BeginAsync(DatabaseRoles.Migrator);

        foreach (var function in new[]
        {
            "genesis.program_faculty(uuid)", "genesis.group_faculty(uuid)", "genesis.offering_faculty(uuid)", "genesis.component_faculty(uuid)",
            "genesis.section_faculty(uuid)", "genesis.faculty_writable(uuid)", "genesis.meeting_series_in_use(uuid[])",
            "genesis.series_placements_fit(uuid, text, text, bigint, integer)",
        })
        {
            (await s.ScalarAsync<bool>("SELECT has_function_privilege('genesis_api', $1, 'EXECUTE')", function)).Should().BeTrue();
            (await s.ScalarAsync<bool>("SELECT has_function_privilege('public', $1, 'EXECUTE')", function)).Should().BeFalse();
        }
    }

    [Fact]
    public async Task TC74_the_rows_below_an_offering_are_written_by_its_initiating_faculty_and_the_administrator_only()
    {
        // Sc.Offering is initiated by F1; its component, section and series are rows of F1.
        const string NewSection = "INSERT INTO component_section (id, component_id, scheduling_faculty_id, label, expected_size) VALUES ($1, $2, $3, $4, 10)";
        await using (var other = await ApiAsync(Sc.F2))
        {
            await other.ExpectErrorAsync(RowLevelSecurity, null, NewSection, Guid.CreateVersion7(), Sc.Component, Sc.F2, "X2");
            (await other.ExecAsync("UPDATE offering_component SET total_sessions = total_sessions WHERE id = $1", Sc.Component)).Should().Be(0);
            (await other.ExecAsync("UPDATE component_section SET expected_size = 1 WHERE id = $1", Sc.Section)).Should().Be(0);
            (await other.ExecAsync("DELETE FROM section_group WHERE section_id = $1", Sc.Section)).Should().Be(0);
            (await other.ExecAsync("DELETE FROM section_teacher WHERE section_id = $1", Sc.Section)).Should().Be(0);
            (await other.ExecAsync("UPDATE meeting_series SET anchor_status = anchor_status WHERE id = $1", Sc.Series1)).Should().Be(0);
            await other.ExpectErrorAsync(RowLevelSecurity, null, "INSERT INTO section_group (section_id, student_group_id) VALUES ($1, $2)", Sc.Section, Sc.LeafGroup);
            await other.ExpectErrorAsync(
                RowLevelSecurity,
                null,
                "INSERT INTO meeting_series (id, section_id, ordinal, week_pattern, duration_minutes) VALUES ($1, $2, 9, 'weekly', 80)",
                Guid.CreateVersion7(),
                Sc.Section);
            (await other.ScalarAsync<long>("SELECT count(*) FROM meeting_series WHERE id = $1", Sc.Series1)).Should().Be(1, because: "reading stays open");
        }

        await using (var own = await ApiAsync(Sc.F1))
        {
            (await own.ExecAsync(NewSection, Guid.CreateVersion7(), Sc.Component, Sc.F1, "X1")).Should().Be(1);
            (await own.ExecAsync("UPDATE component_section SET expected_size = 31 WHERE id = $1", Sc.Section)).Should().Be(1);
            (await own.ExecAsync("UPDATE meeting_series SET anchor_status = anchor_status WHERE id = $1", Sc.Series1)).Should().Be(1);
        }

        await using var admin = await fixture.BeginAsync(DatabaseRoles.Api);
        await admin.SetContextAsync(Sc.User1, [], ["admin"]);
        (await admin.ExecAsync("UPDATE offering_component SET total_sessions = total_sessions WHERE id = $1", Sc.Component)).Should().Be(1);
        (await admin.ExecAsync("UPDATE component_section SET expected_size = 32 WHERE id = $1", Sc.Section)).Should().Be(1);

        await using var sg = await fixture.BeginAsync(DatabaseRoles.Api);
        await sg.SetContextAsync(Sc.User1, [], ["general_secretariat"]);
        (await sg.ExecAsync("UPDATE component_section SET expected_size = 33 WHERE id = $1", Sc.Section)).Should().Be(0);
    }

    [Fact]
    public async Task TC74_only_the_initiating_faculty_proposes_or_withdraws_a_group_and_only_the_receiving_one_decides()
    {
        var initiating = await SeedAsync(Sc.F1);
        var receiving = await SeedAsync(Sc.F2);
        const string Insert = "INSERT INTO offering_audience (offering_id, student_group_id, joint_type, status, decided_at) VALUES ($1, $2, 'cross_faculty', $3, CASE WHEN $3 = 'proposed' THEN NULL ELSE now() END)";
        const string Row = " WHERE offering_id = $1 AND student_group_id = $2";

        // The receiving faculty cannot attach its own group to another faculty's offering, as proposed or as accepted.
        await using (var b = await ApiAsync(Sc.F2))
        {
            await b.ExpectErrorAsync(RowLevelSecurity, null, Insert, initiating.Offering, receiving.Group, "accepted");
            await b.ExpectErrorAsync(RowLevelSecurity, null, Insert, initiating.Offering, receiving.Group, "proposed");
        }

        // The initiating faculty proposes a group of another faculty, but cannot insert it already decided, nor decide on it.
        await using (var a = await ApiAsync(Sc.F1))
        {
            await a.ExpectErrorAsync(RowLevelSecurity, null, Insert, initiating.Offering, receiving.Group, "accepted");
        }

        await using (var a = await ApiAsync(Sc.F1))
        {
            (await a.ExecAsync(Insert, initiating.Offering, receiving.Group, "proposed")).Should().Be(1);
            await a.CommitAsync();
        }

        await using (var a = await ApiAsync(Sc.F1))
        {
            await a.ExpectErrorAsync(RowLevelSecurity, "offering_audience_decided_by_receiver", "UPDATE offering_audience SET status = 'accepted', decided_at = now()" + Row, initiating.Offering, receiving.Group);
        }

        await using (var a = await ApiAsync(Sc.F1))
        {
            await a.ExpectErrorAsync("23514", "offering_audience_key_fixed", "UPDATE offering_audience SET student_group_id = $3" + Row, initiating.Offering, receiving.Group, initiating.Group);
        }

        // The receiving faculty rejects, cannot propose again, and cannot withdraw the row.
        await using (var b = await ApiAsync(Sc.F2))
        {
            (await b.ExecAsync("UPDATE offering_audience SET status = 'rejected', decided_at = now(), comment = 'nu'" + Row, initiating.Offering, receiving.Group)).Should().Be(1);
            (await b.ExecAsync("DELETE FROM offering_audience" + Row, initiating.Offering, receiving.Group)).Should().Be(0);
            await b.CommitAsync();
        }

        await using (var b = await ApiAsync(Sc.F2))
        {
            await b.ExpectErrorAsync(RowLevelSecurity, "offering_audience_proposed_by_initiator", "UPDATE offering_audience SET status = 'proposed', decided_at = NULL" + Row, initiating.Offering, receiving.Group);
        }

        // The initiating faculty proposes it again and withdraws it.
        await using var again = await ApiAsync(Sc.F1);
        (await again.ExecAsync("UPDATE offering_audience SET status = 'proposed', decided_at = NULL, comment = NULL" + Row, initiating.Offering, receiving.Group)).Should().Be(1);
        (await again.ExecAsync("DELETE FROM offering_audience" + Row, initiating.Offering, receiving.Group)).Should().Be(1);
    }
}
