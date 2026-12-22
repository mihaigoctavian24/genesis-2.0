using System.Net;
using Genesis.Contracts.Rules;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Availability;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Rules;

/// <summary>
/// SRS-RUL-01, SRS-RUL-02, SRS-RUL-03 and SRS-NFR-FLX-06 through the API (D-30, D-31, D-34, D-45): the catalog of 17 types with
/// the schemas of their parameters, the writes of the secretariat of the owner faculty alone, the checks of strength, weight,
/// parameters and target, the impact of a temporal rule, and conditional reads of the list.
/// </summary>
public sealed class SRS_RUL_01_RuleApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private RuleTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await RuleTestData.CreateAsync(fixture, nameof(SRS_RUL_01_RuleApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private HttpClient Sf1 => _data.Sf(_data.F1);

    private async Task<Guid> TeacherAsync() => await _data.TeacherOfAsync(_data.F1);

    [Fact]
    public async Task SRS_RUL_02_the_catalog_lists_the_seventeen_types_with_their_schemas_and_answers_304()
    {
        using var response = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, "/api/v1/rule-types");
        var types = await AcademicTestData.ReadAsync<RuleTypeDto[]>(response);

        types.Select(t => t.Key).Should().BeEquivalentTo(
            "max_hours_per_day", "max_days", "day_off", "not_before", "building_only", "fixed_day", "time_window", "room_pin", "same_day_as",
            "after", "alternate_with", "free_day", "no_gaps_over", "preferred_buildings", "blocked_window", "avoid_window", "online_weeks");
        var window = types.Single(t => t.Key == "time_window");
        window.Schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().BeEquivalentTo("from", "to");
        window.Schema.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
        types.Single(t => t.Key == "blocked_window").FixedStrength.Should().Be("hard");
        types.Single(t => t.Key == "avoid_window").FixedStrength.Should().Be("soft");
        types.Single(t => t.Key == "fixed_day").Targets.Should().Contain("teacher");

        using var notModified = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, "/api/v1/rule-types", ifNoneMatch: AcademicTestData.TagOf(response));
        notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_RUL_01_a_valid_hard_rule_is_created_without_a_weight_and_is_audited_for_its_faculty()
    {
        var teacher = await TeacherAsync();

        var (created, tag) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "max_hours_per_day", """{"hours":6}"""));

        created.Rule.Should().Match<RuleDto>(r =>
            r.Strength == "hard" && r.Weight == null && r.IsActive && r.OwnerFacultyId == _data.F1 && r.TargetId == teacher && !r.TargetMissing && r.Contradictions.Count == 0);
        created.Rule.Params.GetProperty("hours").GetInt32().Should().Be(6);
        created.Impact.Should().BeNull("a limit of hours does not restrict a day or a time");
        tag.Should().NotBeNullOrEmpty();
        var audit = await _data.Availability.AuditAsync("scheduling_rule", created.Rule.Id);
        audit.Should().ContainSingle().Which.Should().Match<AvailabilityTestData.AuditRow>(a => a.Action == "create" && a.Faculty == _data.F1);
    }

    [Fact]
    public async Task SRS_RUL_01_a_soft_rule_needs_a_weight_from_one_to_a_thousand_and_a_hard_rule_has_none()
    {
        var teacher = await TeacherAsync();

        var (soft, _) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}""", strength: "soft", weight: 40));
        soft.Rule.Should().Match<RuleDto>(r => r.Strength == "soft" && r.Weight == 40);

        foreach (var weight in new int?[] { 0, 1001, null })
        {
            using var refused = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}""", strength: "soft", weight: weight));
            await CalendarApiCalls.ExpectProblemAsync(refused, HttpStatusCode.UnprocessableEntity, "rules.weight.invalid", Ct);
        }

        using var hardWithWeight = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}""", strength: "hard", weight: 5));
        await CalendarApiCalls.ExpectProblemAsync(hardWithWeight, HttpStatusCode.UnprocessableEntity, "rules.weight.invalid", Ct);
    }

    [Fact]
    public async Task SRS_RUL_03_parameters_that_do_not_fit_the_type_are_422_at_the_parameter_path()
    {
        var teacher = await TeacherAsync();

        using var zero = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "max_hours_per_day", """{"hours":0}"""));
        (await CalendarApiCalls.ExpectProblemAsync(zero, HttpStatusCode.UnprocessableEntity, "rules.params.invalid", Ct)).Errors!.Keys.Should().Contain("params.hours");

        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);
        using var reversed = await RuleTestData.PostAsync(Sf1, _data.Body("program", program.Id, "time_window", """{"from":"16:00","to":"08:00"}"""));
        (await CalendarApiCalls.ExpectProblemAsync(reversed, HttpStatusCode.UnprocessableEntity, "rules.params.invalid", Ct)).Errors!.Keys.Should().Contain("params.to");

        using var badDay = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "day_off", """{"day":8}"""));
        (await CalendarApiCalls.ExpectProblemAsync(badDay, HttpStatusCode.UnprocessableEntity, "rules.params.invalid", Ct)).Errors!.Keys.Should().Contain("params.day");

        using var unknown = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "day_off", """{"day":1,"colour":"red"}"""));
        (await CalendarApiCalls.ExpectProblemAsync(unknown, HttpStatusCode.UnprocessableEntity, "rules.params.unknown_member", Ct)).Errors!.Keys.Should().Contain("params.colour");

        using var misaligned = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "not_before", """{"time":"10:03"}"""));
        (await CalendarApiCalls.ExpectProblemAsync(misaligned, HttpStatusCode.UnprocessableEntity, "rules.params.invalid", Ct)).Errors!.Keys.Should().Contain("params.time");

        (await _data.RuleCountAsync()).Should().Be(0, "a refused rule is not stored");
    }

    [Fact]
    public async Task SRS_RUL_01_a_type_that_does_not_exist_or_does_not_take_the_target_kind_is_422()
    {
        var teacher = await TeacherAsync();

        using var unknown = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "invented_rule", "{}"));
        await CalendarApiCalls.ExpectProblemAsync(unknown, HttpStatusCode.UnprocessableEntity, "rules.type.invalid", Ct);

        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);
        using var wrongKind = await RuleTestData.PostAsync(Sf1, _data.Body("program", program.Id, "day_off", """{"day":1}"""));
        (await CalendarApiCalls.ExpectProblemAsync(wrongKind, HttpStatusCode.UnprocessableEntity, "rules.type.invalid", Ct)).Errors!.Keys.Should().Contain("targetKind");
    }

    [Fact]
    public async Task SRS_RUL_01_blocked_and_online_types_are_always_hard_and_avoid_window_always_soft()
    {
        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);
        var blocked = """{"day":3,"from":"08:30","to":"12:50"}""";

        using var softBlocked = await RuleTestData.PostAsync(Sf1, _data.Body("program", program.Id, "blocked_window", blocked, strength: "soft", weight: 10));
        await CalendarApiCalls.ExpectProblemAsync(softBlocked, HttpStatusCode.UnprocessableEntity, "rules.strength.fixed", Ct);
        using var hardAvoid = await RuleTestData.PostAsync(Sf1, _data.Body("program", program.Id, "avoid_window", blocked, strength: "hard"));
        await CalendarApiCalls.ExpectProblemAsync(hardAvoid, HttpStatusCode.UnprocessableEntity, "rules.strength.fixed", Ct);

        var (hard, _) = await RuleTestData.AddAsync(Sf1, _data.Body("program", program.Id, "blocked_window", blocked));
        hard.Rule.Strength.Should().Be("hard");
        var (soft, _) = await RuleTestData.AddAsync(Sf1, _data.Body("program", program.Id, "avoid_window", blocked, strength: null, weight: 25));
        soft.Rule.Should().Match<RuleDto>(r => r.Strength == "soft" && r.Weight == 25);
    }

    [Fact]
    public async Task SRS_RUL_01_only_the_secretariat_of_the_owner_faculty_writes()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var body = _data.Body("teacher", teacher, "max_days", """{"days":3}""");

        using var otherFaculty = await RuleTestData.PostAsync(_data.Sf(_data.F2), body with { OwnerFacultyId = _data.F1 });
        await CalendarApiCalls.ExpectProblemAsync(otherFaculty, HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        using var general = await RuleTestData.PostAsync(_data.Sg(), body with { OwnerFacultyId = _data.F1 });
        general.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var (created, tag) = await RuleTestData.AddAsync(Sf1, body);

        using var foreignPatch = await RuleTestData.PatchAsync(_data.Sf(_data.F2), created.Rule.Id, new RulePatch(IsActive: false), tag);
        await CalendarApiCalls.ExpectProblemAsync(foreignPatch, HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        using var foreignDelete = await RuleTestData.DeleteAsync(_data.Sf(_data.F2), created.Rule.Id, tag);
        await CalendarApiCalls.ExpectProblemAsync(foreignDelete, HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        (await _data.RuleCountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task SRS_RUL_01_a_secretariat_of_two_faculties_names_the_owner()
    {
        var teacher = await TeacherAsync();
        var both = _data.Sf(_data.F1, _data.F2);

        using var unnamed = await RuleTestData.PostAsync(both, _data.Body("teacher", teacher, "max_days", """{"days":3}"""));
        (await CalendarApiCalls.ExpectProblemAsync(unnamed, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct)).Errors!.Keys.Should().Contain("ownerFacultyId");

        var (named, _) = await RuleTestData.AddAsync(both, _data.Body("teacher", teacher, "max_days", """{"days":3}""", owner: _data.F1));
        named.Rule.OwnerFacultyId.Should().Be(_data.F1);
    }

    [Fact]
    public async Task SRS_RUL_01_patch_and_delete_need_the_tag_and_change_the_rule_for_the_owner()
    {
        var teacher = await TeacherAsync();
        var (created, tag) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "max_hours_per_day", """{"hours":6}"""));
        var id = created.Rule.Id;

        using var missing = await RuleTestData.PatchAsync(Sf1, id, new RulePatch(IsActive: false), null);
        await CalendarApiCalls.ExpectProblemAsync(missing, HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        using var stale = await RuleTestData.PatchAsync(Sf1, id, new RulePatch(IsActive: false), "\"stale\"");
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        stale.Headers.ETag!.Tag.Should().Be(tag, "a refused precondition carries the current tag");

        using var patched = await RuleTestData.PatchAsync(Sf1, id, new RulePatch(Params: RuleTestData.P("""{"hours":5}"""), Note: "Din cauza navetei"), tag);
        patched.StatusCode.Should().Be(HttpStatusCode.OK, because: await patched.Content.ReadAsStringAsync(Ct));
        var changed = await AcademicTestData.ReadAsync<RuleWriteResultDto>(patched);
        changed.Rule.Params.GetProperty("hours").GetInt32().Should().Be(5);
        changed.Rule.Note.Should().Be("Din cauza navetei");
        var newTag = AcademicTestData.TagOf(patched);
        newTag.Should().NotBe(tag);

        using var deactivated = await RuleTestData.PatchAsync(Sf1, id, new RulePatch(IsActive: false), newTag);
        (await AcademicTestData.ReadAsync<RuleWriteResultDto>(deactivated)).Rule.IsActive.Should().BeFalse();

        using var gone = await RuleTestData.DeleteAsync(Sf1, id, AcademicTestData.TagOf(deactivated));
        gone.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var absent = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/rules/{id}");
        absent.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await _data.Availability.AuditAsync("scheduling_rule", id)).Select(a => a.Action).Should().Equal("create", "update", "update", "delete");
    }

    [Fact]
    public async Task SRS_RUL_01_a_change_of_strength_keeps_the_weight_rule_and_an_empty_change_is_422()
    {
        var teacher = await TeacherAsync();
        var (created, tag) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}""", strength: "soft", weight: 30));

        using var toHard = await RuleTestData.PatchAsync(Sf1, created.Rule.Id, new RulePatch(Strength: "hard"), tag);
        var hard = await AcademicTestData.ReadAsync<RuleWriteResultDto>(toHard);
        hard.Rule.Should().Match<RuleDto>(r => r.Strength == "hard" && r.Weight == null);

        using var toSoftWithoutWeight = await RuleTestData.PatchAsync(Sf1, created.Rule.Id, new RulePatch(Strength: "soft"), AcademicTestData.TagOf(toHard));
        await CalendarApiCalls.ExpectProblemAsync(toSoftWithoutWeight, HttpStatusCode.UnprocessableEntity, "rules.weight.invalid", Ct);

        using var empty = await RuleTestData.PatchAsync(Sf1, created.Rule.Id, new RulePatch(), AcademicTestData.TagOf(toHard));
        await CalendarApiCalls.ExpectProblemAsync(empty, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
    }

    [Fact]
    public async Task SRS_RUL_01_an_archived_semester_takes_no_rule()
    {
        var teacher = await TeacherAsync();

        using var response = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}""", semester: _data.ArchivedSemester));

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester_archived", Ct);
        using var missingSemester = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}""", semester: Guid.CreateVersion7()));
        missingSemester.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_RUL_01_the_target_must_exist_belong_to_the_owner_and_the_semester()
    {
        using var unknown = await RuleTestData.PostAsync(Sf1, _data.Body("program", Guid.CreateVersion7(), "time_window", """{"from":"08:30","to":"14:50"}"""));
        (await CalendarApiCalls.ExpectProblemAsync(unknown, HttpStatusCode.UnprocessableEntity, "rules.target.not_found", Ct)).Errors!.Keys.Should().Contain("targetId");

        var (foreign, _) = await _data.Academic.CreateProgramAsync(_data.F2);
        using var otherFaculty = await RuleTestData.PostAsync(Sf1, _data.Body("program", foreign.Id, "time_window", """{"from":"08:30","to":"14:50"}"""));
        await CalendarApiCalls.ExpectProblemAsync(otherFaculty, HttpStatusCode.Forbidden, "auth.forbidden", Ct);

        using var facultyTarget = await RuleTestData.PostAsync(Sf1, _data.Body("faculty", _data.F2, "preferred_buildings", $$"""{"building_ids":["{{Guid.CreateVersion7()}}"]}"""));
        await CalendarApiCalls.ExpectProblemAsync(facultyTarget, HttpStatusCode.Forbidden, "auth.forbidden", Ct);

        var foreignTeacher = await _data.TeacherOfAsync(_data.F2);
        using var unaffiliated = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", foreignTeacher, "max_days", """{"days":3}"""));
        await CalendarApiCalls.ExpectProblemAsync(unaffiliated, HttpStatusCode.UnprocessableEntity, "availability.teacher.not_affiliated", Ct);

        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);
        var group = (await _data.Academic.CreateGroupAsync(program.Id, "year")).Group;
        var (created, _) = await RuleTestData.AddAsync(Sf1, _data.Body("group", group.Id, "free_day", """{"day":5}"""));
        created.Rule.TargetId.Should().Be(group.Id);
    }

    [Fact]
    public async Task SRS_RUL_01_a_building_or_a_room_the_parameters_name_must_exist()
    {
        var teacher = await TeacherAsync();

        using var building = await RuleTestData.PostAsync(Sf1, _data.Body("teacher", teacher, "building_only", $$"""{"building_id":"{{Guid.CreateVersion7()}}"}"""));
        (await CalendarApiCalls.ExpectProblemAsync(building, HttpStatusCode.UnprocessableEntity, "rules.params.invalid", Ct)).Errors!.Keys.Should().Contain("params.building_id");

        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);
        using var room = await RuleTestData.PostAsync(Sf1, _data.Body("program", program.Id, "online_weeks", $$"""{"weeks_mask":3584,"room_id":"{{Guid.CreateVersion7()}}"}"""));
        (await CalendarApiCalls.ExpectProblemAsync(room, HttpStatusCode.UnprocessableEntity, "rules.params.invalid", Ct)).Errors!.Keys.Should().Contain("params.room_id");

        var real = (await _data.Academic.Data.CreateBuildingAsync()).Id;
        var (ok, _) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "building_only", $$"""{"building_id":"{{real}}"}"""));
        ok.Rule.RuleType.Should().Be("building_only");
    }

    [Fact]
    public async Task SRS_RUL_01_a_temporal_rule_on_a_programme_returns_the_share_of_starts_it_removes_and_other_rules_none()
    {
        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);

        var (window, _) = await RuleTestData.AddAsync(Sf1, _data.Body("program", program.Id, "time_window", """{"from":"10:00","to":"14:00"}"""));
        window.Impact.Should().BeGreaterThan(0).And.BeLessThan(1);

        var (all, _) = await RuleTestData.AddAsync(Sf1, _data.Body("program", program.Id, "blocked_window", """{"day":2,"from":"00:00","to":"23:55"}"""));
        all.Impact.Should().BeGreaterThan(0).And.BeLessThan(1, "one day of the week is gone, not all of them");

        var group = (await _data.Academic.CreateGroupAsync(program.Id, "year")).Group;
        var (gaps, _) = await RuleTestData.AddAsync(Sf1, _data.Body("group", group.Id, "no_gaps_over", """{"minutes":120}"""));
        gaps.Impact.Should().BeNull();

        var teacher = await TeacherAsync();
        var (notBefore, _) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "not_before", """{"time":"10:00"}"""));
        notBefore.Impact.Should().BeNull("a teacher has no single programme grid");
    }

    [Fact]
    public async Task SRS_RUL_01_alternate_with_joins_two_sections_of_the_same_biweekly_component()
    {
        var (_, sections) = await _data.BiweeklySectionsAsync("ALT1");
        var parameters = $$"""{"section_id":"{{sections[1]}}"}""";

        var (ok, _) = await RuleTestData.AddAsync(Sf1, _data.Body("section", sections[0], "alternate_with", parameters));
        ok.Rule.TargetId.Should().Be(sections[0]);

        using var self = await RuleTestData.PostAsync(Sf1, _data.Body("section", sections[0], "alternate_with", $$"""{"section_id":"{{sections[0]}}"}"""));
        await CalendarApiCalls.ExpectProblemAsync(self, HttpStatusCode.UnprocessableEntity, "rules.alternate_with.invalid", Ct);

        using var unknown = await RuleTestData.PostAsync(Sf1, _data.Body("section", sections[0], "alternate_with", $$"""{"section_id":"{{Guid.CreateVersion7()}}"}"""));
        await CalendarApiCalls.ExpectProblemAsync(unknown, HttpStatusCode.UnprocessableEntity, "rules.target.not_found", Ct);

        var (_, otherSections) = await _data.BiweeklySectionsAsync("ALT2");
        using var otherComponent = await RuleTestData.PostAsync(Sf1, _data.Body("section", sections[0], "alternate_with", $$"""{"section_id":"{{otherSections[0]}}"}"""));
        await CalendarApiCalls.ExpectProblemAsync(otherComponent, HttpStatusCode.UnprocessableEntity, "rules.alternate_with.invalid", Ct);

        var (_, weeklySections) = await _data.BiweeklySectionsAsync("ALT3", policy: "weekly");
        using var weekly = await RuleTestData.PostAsync(Sf1, _data.Body("section", weeklySections[0], "alternate_with", $$"""{"section_id":"{{weeklySections[1]}}"}"""));
        await CalendarApiCalls.ExpectProblemAsync(weekly, HttpStatusCode.UnprocessableEntity, "rules.alternate_with.invalid", Ct);
    }

    [Fact]
    public async Task SRS_NFR_FLX_06_the_list_answers_304_to_its_tag_and_a_new_tag_after_each_write()
    {
        var teacher = await TeacherAsync();
        var (first, firstTag) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}"""));
        var (list, tag) = await RuleTestData.ListAsync(Sf1, _data.Semester);
        list.Items.Select(r => r.Id).Should().Equal(first.Rule.Id);

        using var notModified = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/rules?semester={_data.Semester}", ifNoneMatch: tag);
        notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);

        var (second, _) = await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "day_off", """{"day":5}"""));
        var (afterPost, tagAfterPost) = await RuleTestData.ListAsync(Sf1, _data.Semester);
        tagAfterPost.Should().NotBe(tag);
        afterPost.Items.Should().HaveCount(2);
        (await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/rules?semester={_data.Semester}", ifNoneMatch: tag)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var patched = await RuleTestData.PatchAsync(Sf1, second.Rule.Id, new RulePatch(Params: RuleTestData.P("""{"day":4}""")), AcademicTestData.TagOf(await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/rules/{second.Rule.Id}")));
        patched.StatusCode.Should().Be(HttpStatusCode.OK);
        var (_, tagAfterPatch) = await RuleTestData.ListAsync(Sf1, _data.Semester);
        tagAfterPatch.Should().NotBe(tagAfterPost);

        using var deleted = await RuleTestData.DeleteAsync(Sf1, first.Rule.Id, firstTag);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var (_, tagAfterDelete) = await RuleTestData.ListAsync(Sf1, _data.Semester);
        tagAfterDelete.Should().NotBe(tagAfterPatch);
    }

    [Fact]
    public async Task SRS_RUL_01_a_get_without_a_semester_is_400_and_an_unknown_filter_value_too()
    {
        using var noSemester = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, "/api/v1/rules");
        await CalendarApiCalls.ExpectProblemAsync(noSemester, HttpStatusCode.BadRequest, "request.malformed", Ct);

        using var badKind = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/rules?semester={_data.Semester}&targetKind=moon");
        await CalendarApiCalls.ExpectProblemAsync(badKind, HttpStatusCode.BadRequest, "request.malformed", Ct);

        using var otherFaculty = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/rules?semester={_data.Semester}&faculty={_data.F2}");
        otherFaculty.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var noSuchSemester = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/rules?semester={Guid.CreateVersion7()}");
        noSuchSemester.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_RUL_01_a_rule_whose_target_was_deleted_is_marked_missing_and_stays_readable()
    {
        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);
        var group = (await _data.Academic.CreateGroupAsync(program.Id, "year")).Group;
        var (created, _) = await RuleTestData.AddAsync(Sf1, _data.Body("group", group.Id, "free_day", """{"day":5}"""));

        await using (var s = await Session.BeginAsync(_data.Academic.Data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("DELETE FROM student_group WHERE id = $1", group.Id);
            await s.CommitAsync();
        }

        var (list, _) = await RuleTestData.ListAsync(Sf1, _data.Semester);
        list.Items.Should().ContainSingle().Which.Should().Match<RuleDto>(r => r.Id == created.Rule.Id && r.TargetMissing);
        var (single, _) = await RuleTestData.GetAsync(Sf1, created.Rule.Id);
        single.TargetMissing.Should().BeTrue();
    }

    [Fact]
    public async Task SRS_RUL_01_the_general_secretariat_reads_every_rule_and_a_student_none()
    {
        var teacher = await TeacherAsync();
        await RuleTestData.AddAsync(Sf1, _data.Body("teacher", teacher, "max_days", """{"days":3}"""));

        (await RuleTestData.ListAsync(_data.Sg(), _data.Semester)).List.Items.Should().HaveCount(1);
        using var student = await AcademicTestData.SendAsync(_data.Academic.Data.AsStudent(), HttpMethod.Get, $"/api/v1/rules?semester={_data.Semester}");
        student.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
