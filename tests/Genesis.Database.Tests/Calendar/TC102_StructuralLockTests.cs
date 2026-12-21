using System.Net;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// TC-102 (c): once any faculty has published, the teaching weeks are frozen; the check runs under the semester lock the
/// publication takes, so a structural write cannot slip in between a publication and its commit (D-26, T-03-42).
/// </summary>
public sealed class TC102_StructuralLockTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private SemesterDto _semester = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(TC102_StructuralLockTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        _semester = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))![0];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Theory]
    [InlineData("published")]
    [InlineData("superseded")]
    public async Task TC_102_c_a_published_or_superseded_timetable_freezes_the_weeks_and_nothing_changes(string status)
    {
        await _data.PublishTimetableVersionAsync(_semester.Id, status);
        var mondays = await MondaysAsync();

        var response = await PutAsync(mondays.Take(13));

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.has_published_timetables", Ct);
        (await MondaysAsync()).Should().Equal(mondays);
    }

    [Fact]
    public async Task TC_102_c_a_draft_version_does_not_freeze_the_weeks()
    {
        await _data.PublishTimetableVersionAsync(_semester.Id, "draft");

        var response = await PutAsync((await MondaysAsync()).Take(13));

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task TC_102_c_dates_that_keep_every_week_inside_stay_editable_after_publication()
    {
        await _data.PublishTimetableVersionAsync(_semester.Id);
        var client = _data.AsSg();

        using var response = await CalendarApiCalls.PatchSemesterAsync(
            client, _semester.Id, new { endDate = "2027-01-24" }, await CalendarApiCalls.SemesterETagAsync(client, _semester.Id, Ct), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task TC_102_c_a_put_that_waits_for_a_publication_answers_409_once_it_committed()
    {
        var mondays = await MondaysAsync();
        var etag = await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _semester.Id, Ct);

        // The publication's transaction holds the semester lock; the PUT arrives while it is still open.
        await using var publication = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await publication.LockAsync(_semester.Id);

        var put = CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _semester.Id, mondays.Take(13), etag, Ct);
        var finished = await Task.WhenAny(put, Task.Delay(TimeSpan.FromMilliseconds(300), Ct));
        finished.Should().NotBeSameAs(put, because: "the write must wait for the lock instead of reading a state that is about to change");
        put.IsCompleted.Should().BeFalse();

        await _data.PublishTimetableVersionAsync(_semester.Id);
        await publication.CommitAsync();

        using var response = await put.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester.has_published_timetables", Ct);
        (await MondaysAsync()).Should().Equal(mondays);
    }

    [Fact]
    public async Task TC_102_c_a_put_that_waits_for_a_publication_that_did_not_publish_goes_through()
    {
        var mondays = await MondaysAsync();
        var etag = await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _semester.Id, Ct);

        await using var holder = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await holder.LockAsync(_semester.Id);
        var put = CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _semester.Id, mondays.Take(13), etag, Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(300), Ct);
        put.IsCompleted.Should().BeFalse();

        await holder.CommitAsync();

        using var response = await put.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
    }

    private async Task<List<DateOnly>> MondaysAsync() =>
        [.. (await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{_semester.Id}/weeks", Ct))!.Select(w => w.Monday)];

    private async Task<HttpResponseMessage> PutAsync(IEnumerable<DateOnly> mondays)
    {
        var client = _data.AsSg();
        return await CalendarApiCalls.PutWeeksAsync(client, _semester.Id, mondays, await CalendarApiCalls.WeeksETagAsync(client, _semester.Id, Ct), Ct);
    }
}

/// <summary>
/// A structural write that cannot get the semester lock within the lock timeout answers 409 <c>calendar.semester_busy</c>
/// (D-26, Pitfall 7); the date-driven lifecycle skips that semester and still advances the others.
/// </summary>
public sealed class TC102_StructuralLockTimeoutTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private SemesterDto _semester = null!;
    private SemesterDto _second = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(TC102_StructuralLockTimeoutTests), lockTimeout: "00:00:00.200");
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        var semesters = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))!;
        _semester = semesters[0];
        _second = semesters[1];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task TC_102_a_a_busy_semester_does_not_stop_the_lifecycle_from_advancing_the_others()
    {
        foreach (var semester in new[] { _semester, _second })
        {
            var etag = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), semester.Id, Ct);
            using var opened = await CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), semester.Id, new { status = "planning" }, etag, Ct);
            opened.StatusCode.Should().Be(HttpStatusCode.OK, because: await opened.Content.ReadAsStringAsync(Ct));
        }

        // Both semesters are due. The lifecycle visits them in id order, so the one held elsewhere is the lower id: the loop
        // meets it first and must carry on past it.
        var busy = _semester.Id.CompareTo(_second.Id) < 0 ? _semester : _second;
        var free = busy == _semester ? _second : _semester;
        SemesterAdvanceRun run;
        await using (var holder = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await holder.LockAsync(busy.Id);
            await using var scope = _data.Factory.Services.CreateAsyncScope();
            run = await scope.ServiceProvider.GetRequiredService<SemesterLifecycle>()
                .AdvanceDueSemesters(new FakeTimeProvider(new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.Zero)), Ct);
        }

        run.Advanced.Should().Be(1);
        run.Busy.Should().Equal(busy.Id);
        (await StatusAsync(busy)).Should().Be("planning", because: "the busy semester is left for the next run");
        (await StatusAsync(free)).Should().Be("teaching");
    }

    [Fact]
    public async Task TC_102_c_put_weeks_with_the_lock_held_elsewhere_is_409_semester_busy()
    {
        var mondays = (await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{_semester.Id}/weeks", Ct))!.Select(w => w.Monday).ToList();
        var etag = await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _semester.Id, Ct);

        await using var holder = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await holder.LockAsync(_semester.Id);

        using var response = await CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _semester.Id, mondays.Take(13), etag, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester_busy", Ct);
    }

    [Fact]
    public async Task TC_102_c_patch_with_the_lock_held_elsewhere_is_409_semester_busy()
    {
        var etag = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _semester.Id, Ct);

        await using var holder = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await holder.LockAsync(_semester.Id);

        using var response = await CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), _semester.Id, new { status = "planning" }, etag, Ct);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "calendar.semester_busy", Ct);
    }

    private async Task<string> StatusAsync(SemesterDto semester) =>
        (await _data.AsSg().GetFromJsonAsync<SemesterDto>($"/api/v1/semesters/{semester.Id}", Ct))!.Status;
}
