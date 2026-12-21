using System.Net;
using Genesis.Contracts;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-05 and SRS-ACA-06 through the API: the offerings of a semester are generated from the curricula, idempotently on the
/// course and the semester; only the secretariat of the program's faculty generates; an archived semester takes no offerings; the
/// reads carry entity tags and answer 304; an offering is created, listed and changed by its initiating faculty.
/// </summary>
public sealed class SRS_ACA_05_OfferingGenerationTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_05_OfferingGenerationTests));
        _offerings = new OfferingTestData(_academic);
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string uri, object? body = null, string? ifMatch = null, string? ifNoneMatch = null) =>
        AcademicTestData.SendAsync(client, method, uri, body, ifMatch, ifNoneMatch);

    // A program with the 54-student tree and three courses: one with lecture, seminar and lab, one with a project only, one without hours.
    private async Task<(Guid Program, TreeIds Tree, CourseDto Full, CourseDto ProjectOnly, CourseDto Empty)> SeedAsync(string calendarMode = "standard")
    {
        var (program, _) = await _academic.CreateProgramAsync(calendarMode: calendarMode);
        var tree = await _offerings.NewTreeAsync(program.Id);
        var full = await _offerings.NewCourseAsync(program.Id, "FULL1", OfferingTestData.Hours(lecture: 2, seminar: 1, lab: 2));
        var projectOnly = await _offerings.NewCourseAsync(program.Id, "PROJ1", OfferingTestData.Hours(project: 1));
        var empty = await _offerings.NewCourseAsync(program.Id, "EMPTY1", OfferingTestData.Hours());
        return (program.Id, tree, full, projectOnly, empty);
    }

    [Fact]
    public async Task SRS_ACA_05_generation_creates_the_offerings_with_components_sections_audience_and_series_and_skips_a_course_without_hours()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, tree, full, projectOnly, empty) = await SeedAsync();

        var result = await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 1));

        result.Should().Match<OfferingGenerationResultDto>(r => r.Created == 2 && r.Completed == 0 && r.Existing == 0);
        result.Skipped.Should().ContainSingle().Which.Should().Be(new OfferingSkippedDto(empty.Id, "EMPTY1", "no_hours"));

        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        var offering = await s.RowsAsync(
            "SELECT o.initiating_faculty_id, p.code, o.status FROM course_offering o JOIN delivery_period p ON p.id = o.delivery_period_id WHERE o.course_id = $1",
            full.Id);
        offering.Should().ContainSingle().Which.Should().Equal(_academic.F1, "FULL", "draft");

        var components = await s.RowsAsync(
            "SELECT activity_type, total_sessions, session_minutes, audience_level, array_to_string(room_types, ','), recurrence_policy, parity " +
            "FROM offering_component WHERE offering_id = (SELECT id FROM course_offering WHERE course_id = $1) ORDER BY activity_type",
            full.Id);
        components.Select(c => string.Join('|', c)).Should().Equal(
            "lab|14|80|subgroup|lab,computer_lab|derived|free",
            "lecture|14|80|series|amphitheatre,lecture_room|derived|free",
            "seminar|7|80|group|seminar,lecture_room|derived|free");

        var projectComponents = await s.RowsAsync(
            "SELECT activity_type, total_sessions, audience_level, array_to_string(room_types, ',') FROM offering_component WHERE offering_id = (SELECT id FROM course_offering WHERE course_id = $1)",
            projectOnly.Id);
        projectComponents.Should().ContainSingle().Which.Should().Equal("project", (short)7, "group", "seminar");

        // the audience is the year node, the primary one
        var audience = await s.RowsAsync(
            "SELECT student_group_id, is_primary, joint_type, status FROM offering_audience WHERE offering_id = (SELECT id FROM course_offering WHERE course_id = $1)",
            full.Id);
        audience.Should().ContainSingle().Which.Should().Equal(tree.Year, true, "none", "accepted");

        // sections by level: the lecture is one section on the series, the seminar one per group, the lab one per subgroup and the unsplit group
        async Task<List<string>> Sections(string activity) =>
            [.. (await s.RowsAsync(
                "SELECT s.label || ':' || s.expected_size || ':' || s.scheduling_faculty_id || ':' || g.student_group_id FROM component_section s " +
                "JOIN section_group g ON g.section_id = s.id JOIN offering_component c ON c.id = s.component_id " +
                "WHERE c.activity_type = $2 AND c.offering_id = (SELECT id FROM course_offering WHERE course_id = $1) ORDER BY s.label",
                full.Id,
                activity)).Select(r => (string)r[0]!)];
        (await Sections("lecture")).Should().Equal($"SA:54:{_academic.F1}:{tree.Series}");
        (await Sections("seminar")).Should().Equal($"GA1:30:{_academic.F1}:{tree.GroupA1}", $"GA2:24:{_academic.F1}:{tree.GroupA2}");
        (await Sections("lab")).Should().Equal($"GA2:24:{_academic.F1}:{tree.GroupA2}", $"S11:15:{_academic.F1}:{tree.SubA11}", $"S12:15:{_academic.F1}:{tree.SubA12}");

        // every section has its series: 14 sessions over 14 weeks is one weekly series, 7 sessions one biweekly series
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM meeting_series m JOIN component_section s ON s.id = m.section_id JOIN offering_component c ON c.id = s.component_id " +
            "WHERE c.offering_id = (SELECT id FROM course_offering WHERE course_id = $1) AND c.activity_type = 'lecture' " +
            "AND m.week_pattern = 'weekly' AND m.ordinal = 1 AND m.duration_minutes = 80 AND m.fixed_week_mask IS NULL",
            full.Id)).Should().Be(1);
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM meeting_series m JOIN component_section s ON s.id = m.section_id JOIN offering_component c ON c.id = s.component_id " +
            "WHERE c.offering_id = (SELECT id FROM course_offering WHERE course_id = $1) AND c.activity_type = 'seminar' " +
            "AND m.week_pattern = 'biweekly' AND m.parity = 'free' AND m.ordinal = 1",
            full.Id)).Should().Be(2);

        // the creation is audited with the semester
        (await s.ScalarAsync<long>(
            "SELECT count(*) FROM audit_event WHERE entity = 'course_offering' AND action = 'create' AND semester_id = $1", _offerings.Semester)).Should().Be(2);
    }

    [Fact]
    public async Task SRS_ACA_05_a_second_run_creates_nothing_and_counts_the_offerings_as_existing()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _, _, _, empty) = await SeedAsync();
        var request = OfferingTestData.Request(_offerings.Semester, [program], 1);
        await OfferingTestData.GenerateAsync(Sf1, request);
        var before = await _offerings.CountsAsync();

        var second = await OfferingTestData.GenerateAsync(Sf1, request);

        second.Should().Match<OfferingGenerationResultDto>(r => r.Created == 0 && r.Completed == 0 && r.Existing == 2);
        second.Skipped.Should().ContainSingle().Which.CourseId.Should().Be(empty.Id);
        (await _offerings.CountsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task SRS_ACA_05_a_modular_program_is_taught_in_M1_and_a_standard_one_in_FULL()
    {
        var full = await _offerings.AddFullPeriodAsync();
        var (standard, _, standardCourse, _, _) = await SeedAsync();
        var (modular, _) = await _academic.CreateProgramAsync(code: "MOD1", calendarMode: "modular");
        await _offerings.NewTreeAsync(modular.Id);
        var modularCourse = await _offerings.NewCourseAsync(modular.Id, "MODC1", OfferingTestData.Hours(lecture: 2));

        var result = await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [standard, modular.Id], 1));

        result.Created.Should().Be(3);
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<Guid>("SELECT delivery_period_id FROM course_offering WHERE course_id = $1", standardCourse.Id)).Should().Be(full);
        (await s.ScalarAsync<Guid>("SELECT delivery_period_id FROM course_offering WHERE course_id = $1", modularCourse.Id)).Should().Be(_academic.Scenario.DeliveryM1);
        // 2 weekly hours over the 7 weeks of M1: 2·7·40 = 560 nominal minutes in sessions of 80 is 7 sessions
        (await s.ScalarAsync<short>(
            "SELECT total_sessions FROM offering_component WHERE offering_id = (SELECT id FROM course_offering WHERE course_id = $1)", modularCourse.Id)).Should().Be(7);
    }

    [Fact]
    public async Task SRS_ACA_05_a_course_whose_period_does_not_exist_is_skipped_with_period_missing()
    {
        var (program, _, full, _, _) = await SeedAsync();

        var result = await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 1));

        result.Created.Should().Be(0);
        result.Skipped.Select(s => (s.CourseCode, s.Reason)).Should().BeEquivalentTo([("FULL1", "period_missing"), ("PROJ1", "period_missing"), ("EMPTY1", "period_missing")]);
        (await _offerings.CountsAsync()).Offerings.Should().Be(1, because: "only the scenario's own offering exists");
        full.Should().NotBeNull();
    }

    [Fact]
    public async Task SRS_ACA_05_an_activity_that_needs_more_than_126_sessions_skips_the_whole_course()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _) = await _academic.CreateProgramAsync();
        await _offerings.NewTreeAsync(program.Id);
        var heavy = await _offerings.NewCourseAsync(program.Id, "HEAVY", OfferingTestData.Hours(lecture: 2, seminar: 40));

        var result = await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program.Id], 1));

        result.Created.Should().Be(0);
        result.Skipped.Should().ContainSingle().Which.Should().Be(new OfferingSkippedDto(heavy.Id, "HEAVY", "sessions_out_of_range"));
        (await _offerings.CountsAsync()).Components.Should().Be(1, because: "no partial offering is written; the scenario's component remains");
    }

    [Fact]
    public async Task SRS_ACA_05_a_program_without_groups_in_the_year_skips_its_courses_with_no_groups()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _) = await _academic.CreateProgramAsync();
        var course = await _offerings.NewCourseAsync(program.Id, "NOGRP", OfferingTestData.Hours(lecture: 2));

        var result = await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program.Id], 1));

        result.Skipped.Should().ContainSingle().Which.Should().Be(new OfferingSkippedDto(course.Id, "NOGRP", "no_groups"));
    }

    [Fact]
    public async Task SRS_ACA_05_only_the_courses_of_the_chosen_years_and_of_the_semester_number_are_offered()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _) = await _academic.CreateProgramAsync();
        await _offerings.NewTreeAsync(program.Id);
        await _offerings.NewCourseAsync(program.Id, "Y1S2", OfferingTestData.Hours(lecture: 2));
        await _offerings.NewCourseAsync(program.Id, "Y1S1", OfferingTestData.Hours(lecture: 2), semesterNo: 1);
        await _offerings.NewCourseAsync(program.Id, "Y2S2", OfferingTestData.Hours(lecture: 2), studyYear: 2);

        var result = await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program.Id], 1));

        result.Created.Should().Be(1);
        result.Skipped.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_05_an_existing_offering_that_lacks_a_component_is_completed()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _, full, _, _) = await SeedAsync();
        var request = OfferingTestData.Request(_offerings.Semester, [program], 1);
        await OfferingTestData.GenerateAsync(Sf1, request);
        var offering = await _offerings.OfferingOfAsync(full.Id);
        await using (var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "DELETE FROM meeting_series WHERE section_id IN (SELECT s.id FROM component_section s JOIN offering_component c ON c.id = s.component_id WHERE c.offering_id = $1 AND c.activity_type = 'lab')",
                offering);
            await s.ExecAsync(
                "DELETE FROM section_group WHERE section_id IN (SELECT s.id FROM component_section s JOIN offering_component c ON c.id = s.component_id WHERE c.offering_id = $1 AND c.activity_type = 'lab')",
                offering);
            await s.ExecAsync("DELETE FROM component_section WHERE component_id IN (SELECT id FROM offering_component WHERE offering_id = $1 AND activity_type = 'lab')", offering);
            await s.ExecAsync("DELETE FROM offering_component WHERE offering_id = $1 AND activity_type = 'lab'", offering);
            await s.CommitAsync();
        }

        var result = await OfferingTestData.GenerateAsync(Sf1, request);

        result.Should().Match<OfferingGenerationResultDto>(r => r.Created == 0 && r.Completed == 1 && r.Existing == 1);
        await using var check = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        (await check.ScalarAsync<long>("SELECT count(*) FROM offering_component WHERE offering_id = $1", offering)).Should().Be(3);
        (await check.ScalarAsync<long>(
            "SELECT count(*) FROM meeting_series m JOIN component_section s ON s.id = m.section_id JOIN offering_component c ON c.id = s.component_id WHERE c.offering_id = $1 AND c.activity_type = 'lab'",
            offering)).Should().Be(3);
    }

    [Fact]
    public async Task SRS_ACA_05_the_secretariat_of_another_faculty_is_403_and_nothing_is_written()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _, _, _, _) = await SeedAsync();
        var before = await _offerings.CountsAsync();

        using var response = await OfferingTestData.PostGenerateAsync(_academic.Sf(_academic.F2), OfferingTestData.Request(_offerings.Semester, [program], 1));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _offerings.CountsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task SRS_ACA_05_one_foreign_program_among_own_ones_refuses_the_whole_request()
    {
        await _offerings.AddFullPeriodAsync();
        var (own, _, _, _, _) = await SeedAsync();
        var (foreign, _) = await _academic.CreateProgramAsync(_academic.F2);
        var before = await _offerings.CountsAsync();

        using var response = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [own, foreign.Id], 1));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _offerings.CountsAsync()).Should().Be(before);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("general_secretariat")]
    [InlineData("dean_office")]
    [InlineData("teacher")]
    public async Task SRS_ACA_05_the_other_roles_cannot_generate(string role)
    {
        var (program, _, _, _, _) = await SeedAsync();

        using var response = await OfferingTestData.PostGenerateAsync(_academic.Data.Client(role), OfferingTestData.Request(_offerings.Semester, [program], 1));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SRS_ACA_05_an_archived_semester_takes_no_offerings_409()
    {
        var (program, _, _, _, _) = await SeedAsync();
        var before = await _offerings.CountsAsync();

        using var response = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(_academic.Scenario.ArchivedSemester, [program], 1));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<Genesis.Contracts.Errors.GenesisProblem>(Ct))!.Code.Should().Be("calendar.semester_archived");
        (await _offerings.CountsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task SRS_ACA_05_an_unknown_semester_is_404_and_an_unknown_program_422()
    {
        var (program, _, _, _, _) = await SeedAsync();

        using var noSemester = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(Guid.CreateVersion7(), [program], 1));
        using var noProgram = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [Guid.CreateVersion7()], 1));

        noSemester.StatusCode.Should().Be(HttpStatusCode.NotFound);
        noProgram.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task SRS_ACA_05_the_request_arrays_are_bounded()
    {
        var (program, _, _, _, _) = await SeedAsync();
        var fifty = Enumerable.Range(0, 51).Select(_ => Guid.CreateVersion7());

        using var empty = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [], 1));
        using var tooMany = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, fifty, 1));
        using var badYear = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 7));
        using var noYear = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program]));
        using var noSemester = await OfferingTestData.PostGenerateAsync(Sf1, OfferingTestData.Request(Guid.Empty, [program], 1));
        new[] { empty, tooMany, badYear, noYear, noSemester }.Select(r => r.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task SRS_ACA_05_an_offering_is_created_by_hand_and_a_second_one_for_the_course_is_409()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, tree, full, _, _) = await SeedAsync();

        using var created = await Send(Sf1, HttpMethod.Post, "/api/v1/offerings", new OfferingCreate(full.Id, _offerings.Semester));

        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync(Ct));
        var offering = (await created.Content.ReadFromJsonAsync<OfferingDto>(Ct))!;
        offering.Should().Match<OfferingDto>(o => o.CourseId == full.Id && o.CourseCode == "FULL1" && o.ProgramId == program && o.Status == "draft" && !o.IsJoint
            && o.InitiatingFacultyId == _academic.F1 && o.SemesterId == _offerings.Semester);
        created.Headers.Location!.ToString().Should().EndWith($"/api/v1/offerings/{offering.Id}");
        AcademicTestData.TagOf(created).Should().NotBeNullOrEmpty();
        (await Send(_academic.Data.AsAdmin(), HttpMethod.Get, $"/api/v1/offerings/{offering.Id}/components")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var again = await Send(Sf1, HttpMethod.Post, "/api/v1/offerings", new OfferingCreate(full.Id, _offerings.Semester));

        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await again.Content.ReadFromJsonAsync<Genesis.Contracts.Errors.GenesisProblem>(Ct))!.Code.Should().Be("academic.offering.duplicate");
        tree.Should().NotBeNull();
    }

    [Fact]
    public async Task SRS_ACA_05_a_hand_made_offering_names_its_period_or_takes_the_default_and_refuses_a_course_it_cannot_offer()
    {
        var (_, _, full, _, empty) = await SeedAsync();

        using var noFull = await Send(Sf1, HttpMethod.Post, "/api/v1/offerings", new OfferingCreate(full.Id, _offerings.Semester));
        using var named = await Send(Sf1, HttpMethod.Post, "/api/v1/offerings", new OfferingCreate(full.Id, _offerings.Semester, _academic.Scenario.DeliveryM1));
        using var noHours = await Send(Sf1, HttpMethod.Post, "/api/v1/offerings", new OfferingCreate(empty.Id, _offerings.Semester, _academic.Scenario.DeliveryM1));
        using var foreignPeriod = await Send(Sf1, HttpMethod.Post, "/api/v1/offerings", new OfferingCreate(empty.Id, _offerings.Semester, Guid.CreateVersion7()));
        using var foreign = await Send(_academic.Sf(_academic.F2), HttpMethod.Post, "/api/v1/offerings", new OfferingCreate(empty.Id, _offerings.Semester, _academic.Scenario.DeliveryM1));

        noFull.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, because: "the semester has no FULL period yet");
        named.StatusCode.Should().Be(HttpStatusCode.Created);
        noHours.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        foreignPeriod.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        foreign.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SRS_ACA_05_the_list_pages_by_course_code_and_filters_by_semester_faculty_program_status_and_joint()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _, _, _, _) = await SeedAsync();
        await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 1));

        async Task<Page<OfferingDto>> Read(string query)
        {
            using var response = await Send(Sf1, HttpMethod.Get, "/api/v1/offerings" + query);
            return await AcademicTestData.ReadAsync<Page<OfferingDto>>(response);
        }

        var all = await Read($"?semester={_offerings.Semester}&program={program}");
        all.Items.Select(o => o.CourseCode).Should().Equal("FULL1", "PROJ1");
        all.HasMore.Should().BeFalse();

        var first = await Read($"?program={program}&limit=1");
        first.Items.Should().ContainSingle().Which.CourseCode.Should().Be("FULL1");
        first.HasMore.Should().BeTrue();
        var second = await Read($"?program={program}&limit=1&cursor={Uri.EscapeDataString(first.NextCursor!)}");
        second.Items.Should().ContainSingle().Which.CourseCode.Should().Be("PROJ1");

        (await Read($"?program={program}&status=ready")).Items.Should().BeEmpty();
        (await Read($"?program={program}&status=draft")).Items.Should().HaveCount(2);
        (await Read($"?program={program}&joint=true")).Items.Should().BeEmpty();
        (await Read($"?program={program}&joint=false")).Items.Should().HaveCount(2);
        (await Read($"?faculty={_academic.F1}&program={program}")).Items.Should().HaveCount(2);
        (await Read($"?faculty={_academic.F2}&program={program}")).Items.Should().BeEmpty();
        (await Read($"?semester={_academic.Scenario.ArchivedSemester}&program={program}")).Items.Should().BeEmpty();

        using var badStatus = await Send(Sf1, HttpMethod.Get, "/api/v1/offerings?status=bogus");
        using var badLimit = await Send(Sf1, HttpMethod.Get, "/api/v1/offerings?limit=0");
        using var badCursor = await Send(Sf1, HttpMethod.Get, "/api/v1/offerings?cursor=garbage");
        new[] { badStatus, badLimit, badCursor }.Select(r => r.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SRS_ACA_05_the_secretariat_of_another_faculty_does_not_see_an_offering_and_the_general_secretariat_does()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _, full, _, _) = await SeedAsync();
        await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 1));
        var id = await _offerings.OfferingOfAsync(full.Id);

        using var foreign = await Send(_academic.Sf(_academic.F2), HttpMethod.Get, $"/api/v1/offerings/{id}");
        using var foreignComponents = await Send(_academic.Sf(_academic.F2), HttpMethod.Get, $"/api/v1/offerings/{id}/components");
        using var general = await Send(_academic.Data.Client("general_secretariat"), HttpMethod.Get, $"/api/v1/offerings/{id}");
        using var dean = await Send(_academic.Dean(_academic.F1), HttpMethod.Get, $"/api/v1/offerings/{id}");
        using var list = await Send(_academic.Sf(_academic.F2), HttpMethod.Get, $"/api/v1/offerings?program={program}");

        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        foreignComponents.StatusCode.Should().Be(HttpStatusCode.NotFound);
        general.StatusCode.Should().Be(HttpStatusCode.OK);
        dean.StatusCode.Should().Be(HttpStatusCode.OK);
        (await AcademicTestData.ReadAsync<Page<OfferingDto>>(list)).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_05_the_reads_answer_304_to_a_matching_tag_and_a_patch_gives_a_new_tag_304()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _, full, _, _) = await SeedAsync();
        await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 1));
        var id = await _offerings.OfferingOfAsync(full.Id);
        var listUri = $"/api/v1/offerings?program={program}";
        var componentsUri = $"/api/v1/offerings/{id}/components";

        using var list = await Send(Sf1, HttpMethod.Get, listUri);
        using var components = await Send(Sf1, HttpMethod.Get, componentsUri);
        using var one = await Send(Sf1, HttpMethod.Get, $"/api/v1/offerings/{id}");
        var (listTag, componentsTag, oneTag) = (AcademicTestData.TagOf(list), AcademicTestData.TagOf(components), AcademicTestData.TagOf(one));

        (await Send(Sf1, HttpMethod.Get, listUri, ifNoneMatch: listTag)).StatusCode.Should().Be(HttpStatusCode.NotModified);
        (await Send(Sf1, HttpMethod.Get, componentsUri, ifNoneMatch: componentsTag)).StatusCode.Should().Be(HttpStatusCode.NotModified);
        (await Send(Sf1, HttpMethod.Get, $"/api/v1/offerings/{id}", ifNoneMatch: oneTag)).StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var patched = await Send(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{id}", new OfferingPatch(Status: "ready"), ifMatch: oneTag);

        patched.StatusCode.Should().Be(HttpStatusCode.OK, because: await patched.Content.ReadAsStringAsync(Ct));
        AcademicTestData.TagOf(patched).Should().NotBe(oneTag);
        using var changed = await Send(Sf1, HttpMethod.Get, listUri, ifNoneMatch: listTag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(changed).Should().NotBe(listTag);
        (await AcademicTestData.ReadAsync<Page<OfferingDto>>(changed)).Items.Single(o => o.Id == id).Status.Should().Be("ready");
        (await Send(Sf1, HttpMethod.Get, listUri, ifNoneMatch: AcademicTestData.TagOf(changed))).StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_ACA_05_a_patch_needs_the_tag_and_the_initiating_faculty_and_validates_the_status_and_the_period()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _, full, _, _) = await SeedAsync();
        await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 1));
        var id = await _offerings.OfferingOfAsync(full.Id);
        using var read = await Send(Sf1, HttpMethod.Get, $"/api/v1/offerings/{id}");
        var tag = AcademicTestData.TagOf(read);

        using var noTag = await Send(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{id}", new OfferingPatch(Status: "ready"));
        using var stale = await Send(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{id}", new OfferingPatch(Status: "ready"), ifMatch: "\"stale\"");
        using var foreign = await Send(_academic.Sf(_academic.F2), HttpMethod.Patch, $"/api/v1/offerings/{id}", new OfferingPatch(Status: "ready"), ifMatch: tag);
        using var badStatus = await Send(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{id}", new OfferingPatch(Status: "bogus"), ifMatch: tag);
        using var badPeriod = await Send(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{id}", new OfferingPatch(DeliveryPeriodId: Guid.CreateVersion7()), ifMatch: tag);
        using var missing = await Send(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{Guid.CreateVersion7()}", new OfferingPatch(Status: "ready"), ifMatch: tag);

        noTag.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        foreign.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        badStatus.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        badPeriod.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_ACA_05_a_new_delivery_period_derives_the_series_of_every_component_again()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, _) = await _academic.CreateProgramAsync();
        await _offerings.NewTreeAsync(program.Id);
        var course = await _offerings.NewCourseAsync(program.Id, "MOVE1", OfferingTestData.Hours(lecture: 2));
        await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program.Id], 1));
        var id = await _offerings.OfferingOfAsync(course.Id);
        using var read = await Send(Sf1, HttpMethod.Get, $"/api/v1/offerings/{id}");

        // 14 sessions over the 14 weeks of FULL are one weekly series; over the 7 weeks of M1 they are two
        using var patched = await Send(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{id}", new OfferingPatch(DeliveryPeriodId: _academic.Scenario.DeliveryM1), ifMatch: AcademicTestData.TagOf(read));

        patched.StatusCode.Should().Be(HttpStatusCode.OK, because: await patched.Content.ReadAsStringAsync(Ct));
        (await patched.Content.ReadFromJsonAsync<OfferingDto>(Ct))!.DeliveryPeriodId.Should().Be(_academic.Scenario.DeliveryM1);
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        (await s.RowsAsync(
                "SELECT m.ordinal, m.week_pattern FROM meeting_series m JOIN component_section c ON c.id = m.section_id JOIN offering_component k ON k.id = c.component_id WHERE k.offering_id = $1 ORDER BY m.ordinal",
                id))
            .Select(r => $"{r[0]}:{r[1]}").Should().Equal("1:weekly", "2:weekly");
    }

    [Fact]
    public async Task SRS_ACA_05_the_components_list_carries_sections_series_and_the_pattern_flag()
    {
        await _offerings.AddFullPeriodAsync();
        var (program, tree, full, _, _) = await SeedAsync();
        await OfferingTestData.GenerateAsync(Sf1, OfferingTestData.Request(_offerings.Semester, [program], 1));
        var id = await _offerings.OfferingOfAsync(full.Id);

        using var response = await Send(Sf1, HttpMethod.Get, $"/api/v1/offerings/{id}/components");

        var components = await AcademicTestData.ReadAsync<ComponentDto[]>(response);
        components.Select(c => c.ActivityType).Should().Equal("lecture", "seminar", "lab");
        var lecture = components[0];
        lecture.Should().Match<ComponentDto>(c => c.TotalSessions == 14 && c.SessionMinutes == 80 && c.AudienceLevel == "series" && c.RecurrencePolicy == "derived" && c.Parity == "free" && !c.NeedsPattern && c.CustomWeekMask == null);
        lecture.RoomTypes.Should().Equal("amphitheatre", "lecture_room");
        lecture.RequiredFeatures.ValueKind.Should().Be(System.Text.Json.JsonValueKind.Object);
        var section = lecture.Sections.Should().ContainSingle().Subject;
        section.Should().Match<SectionDto>(s => s.Label == "SA" && s.ExpectedSize == 54 && s.SchedulingFacultyId == _academic.F1);
        section.GroupIds.Should().Equal(tree.Series);
        var series = section.Series.Should().ContainSingle().Subject;
        series.Should().Match<SeriesDto>(s => s.Ordinal == 1 && s.Pattern == "weekly" && s.Parity == "free" && s.WeekMask == null && s.Weeks.Count == 0 && s.DurationMinutes == 80);
        components[1].Sections.Select(s => s.Label).Should().Equal("GA1", "GA2");
        components[2].Sections.Select(s => s.Label).Should().Equal("GA2", "S11", "S12");
    }
}
