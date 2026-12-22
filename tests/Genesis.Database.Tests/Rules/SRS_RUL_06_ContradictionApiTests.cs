using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Contracts.Rules;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Rules;

/// <summary>
/// SRS-RUL-05 and SRS-RUL-06 through the API (D-32, D-33): the combination of the rules of a shared teacher across faculties, and
/// hard contradictions that are reported as warnings on the write and shown on every rule involved to every faculty involved.
/// </summary>
public sealed class SRS_RUL_06_ContradictionApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private RuleTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await RuleTestData.CreateAsync(fixture, nameof(SRS_RUL_06_ContradictionApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private HttpClient A => _data.Sf(_data.F1);

    private HttpClient B => _data.Sf(_data.F2);

    private async Task<RuleListDto> TeacherListAsync(HttpClient client, Guid teacher) =>
        (await RuleTestData.ListAsync(client, _data.Semester, $"&targetKind=teacher&targetId={teacher}")).List;

    [Fact]
    public async Task SRS_RUL_05_six_hours_of_a_and_five_of_b_combine_to_five()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var (a, _) = await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "max_hours_per_day", """{"hours":6}"""));
        var (b, _) = await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "max_hours_per_day", """{"hours":5}"""));

        var list = await TeacherListAsync(A, teacher);

        var limit = list.Combined!.Hard.MaxHoursPerDay!;
        limit.Value.Should().Be(5);
        limit.RuleIds.Should().BeEquivalentTo([a.Rule.Id, b.Rule.Id]);
        list.Combined.Soft.MaxHoursPerDay.Should().BeNull();
        (await TeacherListAsync(B, teacher)).Combined!.Hard.MaxHoursPerDay!.Value.Should().Be(5);
    }

    [Fact]
    public async Task SRS_RUL_05_days_off_of_two_faculties_are_united_and_a_later_start_wins()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "day_off", """{"day":1}"""));
        await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "day_off", """{"day":5}"""));
        await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "not_before", """{"time":"09:00"}"""));
        await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "not_before", """{"time":"10:00"}"""));

        var combined = (await TeacherListAsync(B, teacher)).Combined!;

        combined.Hard.DaysOff.Select(d => d.Day).Should().Equal(1, 5);
        combined.Hard.NotBefore!.Time.Should().Be("10:00");
    }

    [Fact]
    public async Task SRS_RUL_05_soft_rules_are_combined_apart_from_hard_ones_and_an_inactive_rule_does_not_count()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "max_days", """{"days":4}""", strength: "soft", weight: 10));
        var (hard, tag) = await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "max_days", """{"days":3}"""));

        var before = (await TeacherListAsync(A, teacher)).Combined!;
        before.Hard.MaxDays!.Value.Should().Be(3);
        before.Soft.MaxDays!.Value.Should().Be(4);

        using var off = await RuleTestData.PatchAsync(B, hard.Rule.Id, new RulePatch(IsActive: false), tag);
        off.StatusCode.Should().Be(HttpStatusCode.OK);
        (await TeacherListAsync(A, teacher)).Combined!.Hard.MaxDays.Should().BeNull();
    }

    [Fact]
    public async Task SRS_RUL_05_the_combination_is_only_for_one_named_teacher()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1);
        await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "max_days", """{"days":3}"""));

        (await RuleTestData.ListAsync(A, _data.Semester)).List.Combined.Should().BeNull();
        (await TeacherListAsync(A, Guid.CreateVersion7())).Combined.Should().BeNull();
    }

    [Fact]
    public async Task SRS_RUL_06_fixed_monday_against_a_day_off_monday_is_a_warning_on_the_write_and_visible_to_both_owners()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var (fixedMonday, _) = await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "fixed_day", """{"days":[1]}"""));
        fixedMonday.Warnings.Should().NotContain(w => w.Code == "rules.contradiction");

        var (dayOff, _) = await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "day_off", """{"day":1}"""));

        var warning = dayOff.Warnings.Should().ContainSingle(w => w.Code == "rules.contradiction").Subject;
        warning.Data.GetProperty("kind").GetString().Should().Be("fixed_day_vs_day_off");
        warning.Data.GetProperty("ruleIds").EnumerateArray().Select(e => e.GetGuid()).Should().BeEquivalentTo([fixedMonday.Rule.Id, dayOff.Rule.Id]);
        warning.Data.GetProperty("ownerFacultyIds").EnumerateArray().Select(e => e.GetGuid()).Should().BeEquivalentTo([_data.F1, _data.F2]);
        dayOff.Rule.Contradictions.Should().ContainSingle().Which.Others.Should().ContainSingle().Which.Should().Be(new RuleContradictionPartyDto(fixedMonday.Rule.Id, _data.F1));

        foreach (var client in new[] { A, B, _data.Sg() })
        {
            var rules = (await TeacherListAsync(client, teacher)).Items.ToDictionary(r => r.Id);
            rules[fixedMonday.Rule.Id].Contradictions.Should().ContainSingle().Which.Others.Single().Should().Be(new RuleContradictionPartyDto(dayOff.Rule.Id, _data.F2));
            rules[dayOff.Rule.Id].Contradictions.Should().ContainSingle().Which.Kind.Should().Be("fixed_day_vs_day_off");
        }

        (await _data.RuleCountAsync()).Should().Be(2, "the write that contradicts is saved all the same");
    }

    [Fact]
    public async Task SRS_RUL_06_a_contradiction_goes_away_when_a_rule_is_deactivated_or_deleted()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var (fixedMonday, fixedTag) = await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "fixed_day", """{"days":[1]}"""));
        var (dayOff, offTag) = await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "day_off", """{"day":1}"""));

        using var off = await RuleTestData.PatchAsync(B, dayOff.Rule.Id, new RulePatch(IsActive: false), offTag);
        (await AcademicTestData.ReadAsync<RuleWriteResultDto>(off)).Warnings.Should().NotContain(w => w.Code == "rules.contradiction");
        (await TeacherListAsync(A, teacher)).Items.Should().OnlyContain(r => r.Contradictions.Count == 0);

        using var on = await RuleTestData.PatchAsync(B, dayOff.Rule.Id, new RulePatch(IsActive: true), AcademicTestData.TagOf(off));
        (await AcademicTestData.ReadAsync<RuleWriteResultDto>(on)).Warnings.Should().Contain(w => w.Code == "rules.contradiction");

        using var deleted = await RuleTestData.DeleteAsync(A, fixedMonday.Rule.Id, fixedTag);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await TeacherListAsync(B, teacher)).Items.Should().OnlyContain(r => r.Contradictions.Count == 0);
    }

    [Fact]
    public async Task SRS_RUL_06_other_contradictions_are_found_and_soft_or_unrelated_rules_never_contradict()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var other = await _data.TeacherOfAsync(_data.F1, _data.F2);
        await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "fixed_day", """{"days":[2,4]}"""));
        var (limit, _) = await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "max_days", """{"days":1}"""));
        limit.Warnings.Should().ContainSingle(w => w.Code == "rules.contradiction")
            .Which.Data.GetProperty("kind").GetString().Should().Be("max_days_below_fixed_days");

        var (soft, _) = await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "max_days", """{"days":1}""", strength: "soft", weight: 5));
        soft.Warnings.Should().NotContain(w => w.Code == "rules.contradiction");
        var (elsewhere, _) = await RuleTestData.AddAsync(B, _data.Body("teacher", other, "day_off", """{"day":2}"""));
        elsewhere.Warnings.Should().NotContain(w => w.Code == "rules.contradiction", "the fixed days belong to another teacher");
    }

    [Fact]
    public async Task SRS_RUL_06_the_checklist_port_returns_the_contradictions_that_name_a_faculty()
    {
        var teacher = await _data.TeacherOfAsync(_data.F1, _data.F2);
        var alone = await _data.TeacherOfAsync(_data.F2);
        var (fixedMonday, _) = await RuleTestData.AddAsync(A, _data.Body("teacher", teacher, "fixed_day", """{"days":[1]}"""));
        var (dayOff, _) = await RuleTestData.AddAsync(B, _data.Body("teacher", teacher, "day_off", """{"day":1}"""));
        await RuleTestData.AddAsync(B, _data.Body("teacher", alone, "day_off", """{"day":3}"""));

        using var services = _data.Academic.Data.Factory.Services.CreateScope();
        var rules = services.ServiceProvider.GetRequiredService<IRuleService>();
        var unitOfWork = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var scope = await unitOfWork.BeginAsync(new RlsContext(_data.Academic.Data.Actor, [], ["general_secretariat"], "api"), Ct);

        foreach (var faculty in new[] { _data.F1, _data.F2 })
        {
            var found = await rules.ContradictionsForFacultyAsync(scope, faculty, _data.Semester, Ct);
            found.Should().ContainSingle().Which.RuleIds.Should().BeEquivalentTo([fixedMonday.Rule.Id, dayOff.Rule.Id]);
        }

        (await rules.ContradictionsForFacultyAsync(scope, Guid.CreateVersion7(), _data.Semester, Ct)).Should().BeEmpty();
    }
}
