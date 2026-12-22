using System.Net;
using System.Text.Json;
using Genesis.Contracts.Rules;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Rules;

/// <summary>
/// SRS-RUL-04 (D-31, BR-24): a rule on a teacher is university-wide. Every faculty the teacher is affiliated with reads it with
/// its owner faculty, a faculty the teacher does not belong to does not, and the teacher reads the rules on themselves.
/// </summary>
public sealed class SRS_RUL_04_SharedTeacherRulesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private RuleTestData _data = null!;
    private Guid _f3;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await RuleTestData.CreateAsync(fixture, nameof(SRS_RUL_04_SharedTeacherRulesTests));
        _f3 = await _data.Academic.Data.SeedFacultyAsync();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task SRS_RUL_04_a_rule_of_faculty_a_on_a_shared_teacher_is_visible_to_faculty_b_with_its_owner_and_not_to_c()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var (created, _) = await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("teacher", teacher, "max_hours_per_day", """{"hours":6}"""));

        var (seenByB, _) = await RuleTestData.ListAsync(_data.Sf(_data.F2), _data.Semester);
        seenByB.Items.Should().ContainSingle().Which.Should().Match<RuleDto>(r => r.Id == created.Rule.Id && r.OwnerFacultyId == _data.F1);

        var (seenByC, _) = await RuleTestData.ListAsync(_data.Sf(_f3), _data.Semester);
        seenByC.Items.Should().BeEmpty();
        using var hiddenFromC = await AcademicTestData.SendAsync(_data.Sf(_f3), HttpMethod.Get, $"/api/v1/rules/{created.Rule.Id}");
        hiddenFromC.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var visibleToB = await AcademicTestData.SendAsync(_data.Sf(_data.F2), HttpMethod.Get, $"/api/v1/rules/{created.Rule.Id}");
        visibleToB.StatusCode.Should().Be(HttpStatusCode.OK);
        (await RuleTestData.ListAsync(_data.Sg(), _data.Semester)).List.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task SRS_RUL_04_only_the_owner_faculty_changes_a_rule_that_another_faculty_reads()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var (created, tag) = await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("teacher", teacher, "max_days", """{"days":3}"""));

        using var byB = await RuleTestData.PatchAsync(_data.Sf(_data.F2), created.Rule.Id, new RulePatch(IsActive: false), tag);

        byB.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await RuleTestData.GetAsync(_data.Sf(_data.F1), created.Rule.Id)).Rule.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task SRS_RUL_04_the_author_is_warned_that_a_rule_on_a_shared_teacher_holds_for_the_other_faculties()
    {
        var shared = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var own = await _data.TeacherOfAsync(_data.F1);

        var (sharedRule, _) = await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("teacher", shared, "max_days", """{"days":3}"""));
        var (ownRule, _) = await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("teacher", own, "max_days", """{"days":3}"""));

        var warning = sharedRule.Warnings.Should().ContainSingle(w => w.Code == "rules.teacher.shared").Subject;
        warning.Data.GetProperty("facultyIds").EnumerateArray().Select(e => e.GetGuid()).Should().Equal(_data.F2);
        ownRule.Warnings.Should().BeEmpty("a teacher of one faculty has nobody else to warn");
    }

    [Fact]
    public async Task SRS_RUL_04_the_teacher_reads_the_rules_on_themselves_and_nobody_elses()
    {
        var (teacher, _) = await _data.Availability.CreateTeacherAsync(_data.F1);
        var (other, _) = await _data.Availability.CreateTeacherAsync(_data.F1);
        var account = await _data.Availability.LinkAccountAsync(teacher.Id);
        var self = _data.Availability.ClientOf(account, "teacher");
        var (mine, _) = await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("teacher", teacher.Id, "day_off", """{"day":5}"""));
        await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("teacher", other.Id, "day_off", """{"day":4}"""));

        var (seen, _) = await RuleTestData.ListAsync(self, _data.Semester);

        seen.Items.Should().ContainSingle().Which.Id.Should().Be(mine.Rule.Id);
        using var theirs = await AcademicTestData.SendAsync(self, HttpMethod.Get, $"/api/v1/rules?semester={_data.Semester}&targetKind=teacher&targetId={other.Id}");
        (await AcademicTestData.ReadAsync<RuleListDto>(theirs)).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_RUL_04_the_faculty_filter_keeps_the_rules_a_faculty_sees()
    {
        var shared = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var onlyB = await _data.TeacherOfAsync(_data.F2);
        await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("teacher", shared, "max_days", """{"days":3}"""));
        await RuleTestData.AddAsync(_data.Sf(_data.F2), _data.Body("teacher", onlyB, "max_days", """{"days":2}"""));

        (await RuleTestData.ListAsync(_data.Sg(), _data.Semester, $"&faculty={_data.F1}")).List.Items.Should().HaveCount(1);
        (await RuleTestData.ListAsync(_data.Sg(), _data.Semester, $"&faculty={_data.F2}")).List.Items.Should().HaveCount(2);
        (await RuleTestData.ListAsync(_data.Sg(), _data.Semester, $"&faculty={_f3}")).List.Items.Should().BeEmpty();
        (await RuleTestData.ListAsync(_data.Sf(_data.F2), _data.Semester)).List.Items.Should().HaveCount(2);
        (await RuleTestData.ListAsync(_data.Sf(_data.F1), _data.Semester)).List.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task SRS_RUL_04_deleting_a_group_leaves_the_rules_that_target_it_in_place()
    {
        var (program, _) = await _data.Academic.CreateProgramAsync(_data.F1);
        var group = (await _data.Academic.CreateGroupAsync(program.Id, "year")).Group;
        var (created, _) = await RuleTestData.AddAsync(_data.Sf(_data.F1), _data.Body("group", group.Id, "max_hours_per_day", """{"hours":6}"""));

        await using (var s = await Session.BeginAsync(_data.Academic.Data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("DELETE FROM student_group WHERE id = $1", group.Id);
            await s.CommitAsync();
        }

        (await _data.RuleCountAsync()).Should().Be(1);
        var (list, _) = await RuleTestData.ListAsync(_data.Sf(_data.F1), _data.Semester);
        list.Items.Single().Should().Match<RuleDto>(r => r.Id == created.Rule.Id && r.TargetMissing);
        JsonSerializer.Serialize(list.Items.Single().Params).Should().Contain("hours");
    }
}
