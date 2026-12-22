using System.Net;
using System.Text.Json;
using Genesis.Contracts.Availability;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Availability;

/// <summary>
/// SRS-AVL-03: a faculty secretariat edits the availability of a teacher of its faculty on the teacher's behalf. The audit trail
/// names the teacher the edit was made for and the answer says it was an edit on behalf; the teacher's own edit names no one.
/// </summary>
public sealed class SRS_AVL_03_OnBehalfTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AvailabilityTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await AvailabilityTestData.CreateAsync(fixture, nameof(SRS_AVL_03_OnBehalfTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static AvailabilityIntervalDto Interval(int day = 1, string kind = "unavailable") => new(day, "10:00", "12:00", kind);

    [Fact]
    public async Task SRS_AVL_03_an_edit_by_the_secretariat_is_audited_on_behalf_of_the_teachers_account_and_flagged()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var account = await _data.LinkAccountAsync(teacher.Id);

        using var response = await _data.PutAvailabilityAsync(_data.Sf(_data.F1), teacher.Id, [Interval()]);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await AcademicTestData.ReadAsync<AvailabilityDto>(response)).EditedOnBehalf.Should().BeTrue();
        var events = await _data.AuditAsync("teacher_availability", teacher.Id);
        var edit = events.Should().ContainSingle().Subject;
        edit.Should().Match<AvailabilityTestData.AuditRow>(e => e.Action == "update" && e.OnBehalfOf == account && e.Actor == _data.Academic.Data.Actor && e.Faculty == _data.F1);
        using var diff = JsonDocument.Parse(edit.Diff!);
        diff.RootElement.GetProperty("edited_on_behalf").GetBoolean().Should().BeTrue();
        diff.RootElement.GetProperty("teacher_id").GetGuid().Should().Be(teacher.Id);
        diff.RootElement.GetProperty("intervals").GetProperty("new").GetArrayLength().Should().Be(1);
        diff.RootElement.GetProperty("intervals").GetProperty("old").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task SRS_AVL_03_a_teacher_without_an_account_is_edited_without_a_user_to_name_and_the_event_still_names_the_teacher()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);

        using var response = await _data.PutAvailabilityAsync(_data.Sf(_data.F1), teacher.Id, [Interval()]);

        (await AcademicTestData.ReadAsync<AvailabilityDto>(response)).EditedOnBehalf.Should().BeTrue();
        var edit = (await _data.AuditAsync("teacher_availability", teacher.Id)).Should().ContainSingle().Subject;
        edit.OnBehalfOf.Should().BeNull();
        edit.Diff.Should().Contain(teacher.Id.ToString());
    }

    [Fact]
    public async Task SRS_AVL_03_the_teachers_own_edit_names_no_one_on_behalf_and_is_not_flagged()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var account = await _data.LinkAccountAsync(teacher.Id);

        using var response = await _data.PutAvailabilityAsync(_data.ClientOf(account, "teacher"), teacher.Id, [Interval()]);

        (await AcademicTestData.ReadAsync<AvailabilityDto>(response)).EditedOnBehalf.Should().BeFalse();
        var edit = (await _data.AuditAsync("teacher_availability", teacher.Id)).Should().ContainSingle().Subject;
        edit.Should().Match<AvailabilityTestData.AuditRow>(e => e.OnBehalfOf == null && e.Actor == account && e.Faculty == null);
    }

    [Fact]
    public async Task SRS_AVL_03_a_put_that_changes_nothing_leaves_no_event_and_a_refused_one_leaves_none_either()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var sf = _data.Sf(_data.F1);
        using var first = await _data.PutAvailabilityAsync(sf, teacher.Id, [Interval()]);
        using var same = await _data.PutAvailabilityAsync(sf, teacher.Id, [Interval()]);
        same.StatusCode.Should().Be(HttpStatusCode.OK);
        using var invalid = await _data.PutAvailabilityAsync(sf, teacher.Id, [Interval(day: 9)]);
        invalid.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        using var refused = await _data.PutAvailabilityAsync(_data.Sf(_data.F2), teacher.Id, [Interval(day: 3)], ifMatch: "*");
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await _data.AuditAsync("teacher_availability", teacher.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task SRS_AVL_03_a_second_edit_records_the_intervals_before_and_after()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var sf = _data.Sf(_data.F1);
        using var first = await _data.PutAvailabilityAsync(sf, teacher.Id, [Interval()]);
        using var second = await _data.PutAvailabilityAsync(sf, teacher.Id, [Interval(day: 2, kind: "avoid")]);
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        var events = await _data.AuditAsync("teacher_availability", teacher.Id);

        events.Should().HaveCount(2);
        using var diff = JsonDocument.Parse(events[1].Diff!);
        diff.RootElement.GetProperty("intervals").GetProperty("old")[0].GetProperty("kind").GetString().Should().Be("unavailable");
        diff.RootElement.GetProperty("intervals").GetProperty("new")[0].GetProperty("kind").GetString().Should().Be("avoid");
    }

    [Fact]
    public async Task SRS_AVL_03_a_read_says_whether_the_current_availability_was_last_edited_on_behalf_of_the_teacher()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        var account = await _data.LinkAccountAsync(teacher.Id);
        var self = _data.ClientOf(account, "teacher");

        (await _data.GetAvailabilityAsync(self, teacher.Id)).Availability.EditedOnBehalf.Should().BeFalse();

        using (var bySecretariat = await _data.PutAvailabilityAsync(_data.Sf(_data.F1), teacher.Id, [Interval()]))
        {
            bySecretariat.EnsureSuccessStatusCode();
        }

        (await _data.GetAvailabilityAsync(self, teacher.Id)).Availability.EditedOnBehalf.Should().BeTrue();
        (await _data.GetAvailabilityAsync(_data.Sf(_data.F1), teacher.Id)).Availability.EditedOnBehalf.Should().BeTrue();

        using (var byTeacher = await _data.PutAvailabilityAsync(self, teacher.Id, [Interval(day: 2)]))
        {
            byTeacher.EnsureSuccessStatusCode();
        }

        (await _data.GetAvailabilityAsync(self, teacher.Id)).Availability.EditedOnBehalf.Should().BeFalse();
    }
}
