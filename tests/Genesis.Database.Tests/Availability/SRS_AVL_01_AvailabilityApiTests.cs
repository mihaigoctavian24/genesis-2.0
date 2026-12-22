using System.Net;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Contracts.Availability;
using Genesis.Database.Tests.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Availability;

/// <summary>
/// SRS-AVL-01 and SRS-AVL-02 through the API: a teacher has one recurrent availability per semester, replaced as a whole, read
/// conditionally on its tag and checked against the institutional window, the five-minute grid, the semester's weeks and itself.
/// </summary>
public sealed class SRS_AVL_01_AvailabilityApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AvailabilityTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await AvailabilityTestData.CreateAsync(fixture, nameof(SRS_AVL_01_AvailabilityApiTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static AvailabilityIntervalDto Interval(int day = 1, string start = "10:00", string end = "12:00", string kind = "unavailable", long? mask = null) =>
        new(day, start, end, kind, mask);

    private static string Uri(Guid teacher, Guid semester) => $"/api/v1/teachers/{teacher}/availability?semester={semester}";

    private async Task<(Guid Teacher, HttpClient Self)> TeacherWithAccountAsync(Guid? faculty = null)
    {
        var (teacher, _) = await _data.CreateTeacherAsync(faculty ?? _data.F1);
        return (teacher.Id, _data.ClientOf(await _data.LinkAccountAsync(teacher.Id), "teacher"));
    }

    [Fact]
    public async Task SRS_AVL_01_a_teacher_without_intervals_has_an_empty_availability_and_the_one_they_put_replaces_it()
    {
        var (teacher, self) = await TeacherWithAccountAsync();

        var (empty, firstTag) = await _data.GetAvailabilityAsync(self, teacher);
        empty.Should().Match<AvailabilityDto>(a => a.TeacherId == teacher && a.SemesterId == _data.Semester && a.Intervals.Count == 0 && !a.EditedOnBehalf);

        using var put = await _data.PutAvailabilityAsync(self, teacher, [Interval(day: 2, start: "14:00", end: "16:00", kind: "avoid"), Interval()]);

        put.StatusCode.Should().Be(HttpStatusCode.OK, because: await put.Content.ReadAsStringAsync(Ct));
        var saved = await AcademicTestData.ReadAsync<AvailabilityDto>(put);
        saved.Intervals.Select(i => (i.Day, i.Start, i.End, i.Kind)).Should().Equal((1, "10:00", "12:00", "unavailable"), (2, "14:00", "16:00", "avoid"));
        saved.EditedOnBehalf.Should().BeFalse();
        saved.AffectedPublishedOccurrences.Should().BeEmpty();
        AcademicTestData.TagOf(put).Should().NotBe(firstTag);

        using var replaced = await _data.PutAvailabilityAsync(self, teacher, [Interval(day: 3, start: "08:30", end: "09:30", kind: "preferred", mask: 0b101)]);
        (await AcademicTestData.ReadAsync<AvailabilityDto>(replaced)).Intervals.Should().Equal(new AvailabilityIntervalDto(3, "08:30", "09:30", "preferred", 5));
        (await _data.GetAvailabilityAsync(self, teacher)).Availability.Intervals.Should().HaveCount(1, because: "a put replaces the collection, it does not add to it");
    }

    [Fact]
    public async Task SRS_AVL_01_two_replacements_with_the_same_tag_do_not_both_win_and_never_merge()
    {
        var (teacher, self) = await TeacherWithAccountAsync();
        var secretariat = _data.Sf(_data.F1);

        for (var round = 0; round < 5; round++)
        {
            var (_, tag) = await _data.GetAvailabilityAsync(self, teacher);
            var answers = await Task.WhenAll(
                _data.PutAvailabilityAsync(self, teacher, [Interval(day: 1, start: "10:00", end: "12:00", kind: "avoid"), Interval(day: 4, start: $"{9 + round:00}:00", end: $"{10 + round:00}:00")], ifMatch: tag),
                _data.PutAvailabilityAsync(secretariat, teacher, [Interval(day: 1, start: "11:00", end: "13:00", kind: "avoid"), Interval(day: 5, start: $"{9 + round:00}:00", end: $"{10 + round:00}:00")], ifMatch: tag));
            var statuses = answers.Select(a => a.StatusCode).ToList();
            var bodies = string.Join(" | ", await Task.WhenAll(answers.Select(a => a.Content.ReadAsStringAsync(Ct))));
            foreach (var answer in answers)
            {
                answer.Dispose();
            }

            statuses.Count(c => c == HttpStatusCode.OK).Should().Be(1, because: "the second replacement's tag is stale once the first has written: " + bodies);
            statuses.Should().Contain(HttpStatusCode.PreconditionFailed);
            var stored = (await _data.GetAvailabilityAsync(self, teacher)).Availability.Intervals;
            stored.Count(i => i.Kind == "avoid").Should().Be(1, because: "the two requests are never merged into overlapping intervals");
        }
    }

    [Fact]
    public async Task SRS_AVL_01_a_get_answers_304_to_the_current_tag_and_a_put_gives_a_new_tag_that_the_next_get_serves()
    {
        var (teacher, self) = await TeacherWithAccountAsync();
        var (_, tag) = await _data.GetAvailabilityAsync(self, teacher);

        using var notModified = await AcademicTestData.SendAsync(self, HttpMethod.Get, Uri(teacher, _data.Semester), ifNoneMatch: tag);
        notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var put = await _data.PutAvailabilityAsync(self, teacher, [Interval()], ifMatch: tag);
        var newTag = AcademicTestData.TagOf(put);
        newTag.Should().NotBe(tag);

        using var stale = await AcademicTestData.SendAsync(self, HttpMethod.Get, Uri(teacher, _data.Semester), ifNoneMatch: tag);
        stale.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(stale).Should().Be(newTag);
        (await AcademicTestData.SendAsync(self, HttpMethod.Get, Uri(teacher, _data.Semester), ifNoneMatch: newTag)).StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var same = await _data.PutAvailabilityAsync(self, teacher, [Interval()], ifMatch: newTag);
        AcademicTestData.TagOf(same).Should().Be(newTag, because: "the tag follows the content, so the same intervals keep it");
    }

    [Fact]
    public async Task SRS_AVL_01_a_put_needs_the_current_tag_and_a_stale_one_is_412()
    {
        var (teacher, self) = await TeacherWithAccountAsync();
        var (_, tag) = await _data.GetAvailabilityAsync(self, teacher);
        var uri = Uri(teacher, _data.Semester);
        var body = new AvailabilityUpdate([Interval()]);

        var missing = await CalendarApiCalls.ExpectProblemAsync(await AcademicTestData.SendAsync(self, HttpMethod.Put, uri, body), HttpStatusCode.PreconditionRequired, "concurrency.precondition_required", Ct);
        missing.Should().NotBeNull();
        using var first = await AcademicTestData.SendAsync(self, HttpMethod.Put, uri, body, ifMatch: tag);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        using var second = await AcademicTestData.SendAsync(self, HttpMethod.Put, uri, new AvailabilityUpdate([Interval(day: 4)]), ifMatch: tag);
        second.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        second.Headers.ETag!.Tag.Should().Be(AcademicTestData.TagOf(first), because: "a refused precondition carries the current tag");
    }

    [Theory]
    [InlineData(1, "08:00", "09:00")]
    [InlineData(1, "19:00", "20:00")]
    [InlineData(6, "10:00", "12:00")]
    [InlineData(1, "10:03", "12:00")]
    [InlineData(1, "12:00", "10:00")]
    public async Task SRS_AVL_02_an_interval_outside_the_window_off_the_grid_or_reversed_is_422(int day, string start, string end)
    {
        var (teacher, self) = await TeacherWithAccountAsync();

        using var response = await _data.PutAvailabilityAsync(self, teacher, [Interval(day: day, start: start, end: end)]);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        problem.Errors!.Keys.Should().Contain(k => k.StartsWith("intervals[0]", StringComparison.Ordinal));
        (await _data.GetAvailabilityAsync(self, teacher)).Availability.Intervals.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_AVL_02_the_window_is_that_of_the_grids_of_the_teachers_faculties_and_the_widest_when_none_applies()
    {
        // The scenario's F1 has one programme on the Monday to Friday grid, F2 has none: its teachers get every grid, Saturday included.
        var (inF1, self1) = await TeacherWithAccountAsync(_data.F1);
        var (inF2, self2) = await TeacherWithAccountAsync(_data.F2);

        await CalendarApiCalls.ExpectProblemAsync(await _data.PutAvailabilityAsync(self1, inF1, [Interval(day: 6, start: "10:00", end: "12:00")]), HttpStatusCode.UnprocessableEntity, "validation.failed", Ct);
        using var saturday = await _data.PutAvailabilityAsync(self2, inF2, [Interval(day: 6, start: "10:00", end: "12:00"), Interval(day: 2, start: "20:00", end: "20:50")]);
        saturday.StatusCode.Should().Be(HttpStatusCode.OK, because: await saturday.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task SRS_AVL_02_the_same_kind_may_not_overlap_in_time_and_weeks_but_different_kinds_and_other_weeks_may()
    {
        var (teacher, self) = await TeacherWithAccountAsync();

        var overlap = await _data.PutAvailabilityAsync(self, teacher, [Interval(), Interval(start: "11:00", end: "13:00")]);
        (await CalendarApiCalls.ExpectProblemAsync(overlap, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct)).Errors!.Keys.Should().Contain("intervals[1]");

        using var allowed = await _data.PutAvailabilityAsync(
            self,
            teacher,
            [Interval(mask: 0b0101), Interval(mask: 0b1010), Interval(kind: "preferred"), Interval(start: "12:00", end: "13:00")]);
        allowed.StatusCode.Should().Be(HttpStatusCode.OK, because: await allowed.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData(1L << 14)]
    [InlineData(0L)]
    public async Task SRS_AVL_02_a_week_mask_with_a_week_outside_the_semester_or_none_is_422(long mask)
    {
        var (teacher, self) = await TeacherWithAccountAsync();

        var response = await _data.PutAvailabilityAsync(self, teacher, [Interval(mask: mask)]);

        (await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.UnprocessableEntity, "validation.failed", Ct)).Errors!.Keys.Should().Contain("intervals[0].weekMask");
    }

    [Fact]
    public async Task SRS_AVL_01_the_semester_is_required_unknown_ones_are_404_and_an_archived_one_is_409()
    {
        var (teacher, self) = await TeacherWithAccountAsync();

        await CalendarApiCalls.ExpectProblemAsync(await AcademicTestData.SendAsync(self, HttpMethod.Get, $"/api/v1/teachers/{teacher}/availability"), HttpStatusCode.BadRequest, "request.malformed", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await AcademicTestData.SendAsync(self, HttpMethod.Get, Uri(teacher, Guid.NewGuid())), HttpStatusCode.NotFound, "resource.not_found", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await AcademicTestData.SendAsync(self, HttpMethod.Get, Uri(Guid.NewGuid(), _data.Semester)), HttpStatusCode.NotFound, "resource.not_found", Ct);
        await CalendarApiCalls.ExpectProblemAsync(await _data.PutAvailabilityAsync(self, teacher, [Interval()], ifMatch: "*", semester: Guid.NewGuid()), HttpStatusCode.NotFound, "resource.not_found", Ct);
        await CalendarApiCalls.ExpectProblemAsync(
            await _data.PutAvailabilityAsync(self, teacher, [Interval()], semester: _data.ArchivedSemester),
            HttpStatusCode.Conflict,
            "calendar.semester_archived",
            Ct);
        (await _data.GetAvailabilityAsync(self, teacher, _data.ArchivedSemester)).Availability.Intervals.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_AVL_03_only_the_teacher_and_an_affiliated_secretariat_edit_and_the_general_secretariat_reads()
    {
        var (teacher, self) = await TeacherWithAccountAsync(_data.F1);
        var (other, otherSelf) = await TeacherWithAccountAsync(_data.F1);
        using var seeded = await _data.PutAvailabilityAsync(self, teacher, [Interval()]);
        seeded.StatusCode.Should().Be(HttpStatusCode.OK);
        var interval = new[] { Interval(day: 5) };

        foreach (var client in new[] { _data.Sg(), _data.Admin(), _data.Sf(_data.F2), otherSelf })
        {
            await CalendarApiCalls.ExpectProblemAsync(await _data.PutAvailabilityAsync(client, teacher, interval, ifMatch: "*"), HttpStatusCode.Forbidden, "availability.teacher.not_affiliated", Ct);
        }

        foreach (var client in new[] { _data.Sg(), _data.Admin(), _data.Sf(_data.F1), self })
        {
            (await _data.GetAvailabilityAsync(client, teacher)).Availability.Intervals.Should().HaveCount(1);
        }

        foreach (var client in new[] { _data.Sf(_data.F2), otherSelf })
        {
            await CalendarApiCalls.ExpectProblemAsync(
                await AcademicTestData.SendAsync(client, HttpMethod.Get, Uri(teacher, _data.Semester)),
                HttpStatusCode.Forbidden,
                "availability.teacher.not_affiliated",
                Ct);
        }

        foreach (var client in new[] { _data.Academic.Data.AsStudent(), _data.Academic.Dean(_data.F1), _data.Academic.Data.AsUserWithoutRoles() })
        {
            await CalendarApiCalls.ExpectProblemAsync(await AcademicTestData.SendAsync(client, HttpMethod.Get, Uri(other, _data.Semester)), HttpStatusCode.Forbidden, "auth.forbidden", Ct);
        }
    }

    [Fact]
    public async Task SRS_AVL_01_an_availability_is_one_for_all_faculties_a_second_affiliation_edits_and_reads_the_same_one()
    {
        var (teacher, _) = await _data.CreateTeacherAsync(_data.F1);
        using var affiliated = await AcademicTestData.SendAsync(_data.Sf(_data.F2), HttpMethod.Post, "/api/v1/teachers", new TeacherCreate(teacher.Email!, "x", "tenured"));
        affiliated.StatusCode.Should().Be(HttpStatusCode.OK);

        using var put = await _data.PutAvailabilityAsync(_data.Sf(_data.F1), teacher.Id, [Interval()]);
        put.StatusCode.Should().Be(HttpStatusCode.OK, because: await put.Content.ReadAsStringAsync(Ct));

        (await _data.GetAvailabilityAsync(_data.Sf(_data.F2), teacher.Id)).Availability.Intervals.Should().Equal(Interval());
        (await _data.GetAvailabilityAsync(_data.Sg(), teacher.Id)).Availability.Intervals.Should().Equal(Interval());
    }

    [Fact]
    public async Task SRS_AVL_01_a_body_without_intervals_is_422()
    {
        var (teacher, self) = await TeacherWithAccountAsync();
        var (_, tag) = await _data.GetAvailabilityAsync(self, teacher);

        using var response = await AcademicTestData.SendAsync(self, HttpMethod.Put, Uri(teacher, _data.Semester), new { }, ifMatch: tag);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task SRS_AVL_01_the_checklist_counts_and_the_flags_of_the_scope_taking_service_follow_the_availability()
    {
        var (teacher, self) = await TeacherWithAccountAsync(_data.F2);
        using var put = await _data.PutAvailabilityAsync(self, teacher, [Interval()]);
        put.StatusCode.Should().Be(HttpStatusCode.OK);

        using var services = _data.Academic.Data.Factory.Services.CreateScope();
        var service = services.ServiceProvider.GetRequiredService<IAvailabilityService>();
        var directory = services.ServiceProvider.GetRequiredService<ITeacherDirectory>();
        var unitOfWork = services.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var scope = await unitOfWork.BeginAsync(new RlsContext(_data.Academic.Data.Actor, [], ["general_secretariat"], "api"), Ct);

        (await service.HasAvailabilityAsync(scope, teacher, _data.Semester, Ct)).Should().BeTrue();
        (await service.HasAvailabilityAsync(scope, teacher, _data.ArchivedSemester, Ct)).Should().BeFalse();
        (await service.CountTeachersWithAvailabilityAsync(scope, _data.F2, _data.Semester, Ct)).Should().Be(1);
        (await service.CountTeachersWithAvailabilityAsync(scope, _data.F1, _data.Semester, Ct)).Should().Be(0);
        (await directory.CountAffiliatedAsync(scope, _data.F2, Ct)).Should().Be(1);
        (await directory.FindByEmailAsync(scope, "  nobody@ura.example ", Ct)).Should().BeNull();
    }
}
