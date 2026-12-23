using System.Net;
using Genesis.Api.Modules.Exchange.Application;
using Genesis.Contracts.Errors;
using Genesis.Contracts.Exchange;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// SRS-NFR-PRF-12 (D-16, D-39): the command-centre screen loads from one request. <c>GET /semesters/{id}/dashboard</c> answers
/// with the semester, each faculty's stage, the rooms and the sections that have no source yet, takes the alias <c>current</c>,
/// answers 304 to a matching tag, and runs its database branches at the same time (a barrier that releases only when every branch
/// holds its own scope proves it). The checklist takes the same alias.
/// </summary>
public sealed class SRS_NFR_PRF_12_DashboardTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_NFR_PRF_12_DashboardTests), withScenario: true);

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private Scenario Sc => _data.Scenario!;

    private async Task<SemesterDashboardDto> DashboardAsync(string semester, HttpClient? client = null)
    {
        using var response = await (client ?? _data.AsSg()).GetAsync($"/api/v1/semesters/{semester}/dashboard", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<SemesterDashboardDto>(Ct))!;
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_the_alias_current_answers_the_semester_in_progress_with_its_faculties_and_empty_sections()
    {
        var dashboard = await DashboardAsync("current");

        dashboard.Semester.Id.Should().Be(Sc.OpenSemester);
        dashboard.Semester.Status.Should().Be("teaching");
        dashboard.Semester.WeekCount.Should().Be(14);
        dashboard.Semester.CurrentWeek.Should().Be(1, because: "the test clock reads 1 March 2027, the Monday of week 1");
        dashboard.Faculties.Select(f => f.ShortCode).Should().Equal("F1", "F2");
        dashboard.Faculties.Should().OnlyContain(f => f.TimetableStatus == "none" && f.Steps.Count == 6);
        dashboard.Faculties.Single(f => f.FacultyId == Sc.F1).Steps.Single(s => s.Key == "programs").Done.Should().Be(1);
        dashboard.Faculties.Single(f => f.FacultyId == Sc.F2).ChecklistStatus.Should().Be("missing");
        dashboard.Rooms.ActiveRooms.Should().Be(2);
        dashboard.ForceMajeure.Should().BeEmpty();
        dashboard.Escalations.Should().BeEmpty();
        dashboard.Generations.Should().BeEmpty();
        dashboard.UnresolvedCouplings.Should().BeNull();
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_the_identifier_of_the_current_semester_answers_the_same_dashboard()
    {
        var byAlias = await DashboardAsync("current");
        var byId = await DashboardAsync(Sc.OpenSemester.ToString());

        byId.Should().BeEquivalentTo(byAlias);
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_the_week_of_the_general_secretariat_is_counted_once_per_booking()
    {
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.LockAsync(Sc.OpenSemester);

            // Two commitments of one booking in the week of 1 March, one in the week after; the booking of F1 does not count.
            await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, new DateTime(2027, 3, 2, 8, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, 2, 9, 0, 0, DateTimeKind.Utc), generalSecretariat: true, booking: Sc.EventBooking);
            await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, new DateTime(2027, 3, 3, 8, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, 3, 9, 0, 0, DateTimeKind.Utc), generalSecretariat: true, booking: Sc.EventBooking);
            await Sc.InsertCommitmentAsync(s, "room", Sc.Room1, new DateTime(2027, 3, 9, 8, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, 9, 9, 0, 0, DateTimeKind.Utc), generalSecretariat: true, booking: Sc.ExamBooking);
            await Sc.InsertCommitmentAsync(s, "room", Sc.Room2, new DateTime(2027, 3, 4, 8, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, 4, 9, 0, 0, DateTimeKind.Utc), faculty: Sc.F1, booking: Sc.ExamBooking);
            await s.CommitAsync();
        }

        (await DashboardAsync("current")).Rooms.SgBookingsThisWeek.Should().Be(1);
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_a_semester_that_does_not_exist_or_is_not_an_identifier_is_404_without_a_hint()
    {
        foreach (var semester in new[] { Guid.NewGuid().ToString(), "next", "not-a-guid" })
        {
            using var response = await _data.AsSg().GetAsync($"/api/v1/semesters/{semester}/dashboard", Ct);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, because: semester);
        }
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_without_a_current_or_upcoming_semester_the_alias_is_404_calendar_semester_none_current()
    {
        _data.Factory.Clock.Advance(TimeSpan.FromDays(600));

        using var response = await _data.AsSg().GetAsync("/api/v1/semesters/current/dashboard", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("calendar.semester.none_current");
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_a_matching_if_none_match_answers_304()
    {
        using var first = await _data.AsSg().GetAsync("/api/v1/semesters/current/dashboard", Ct);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var tag = first.Headers.ETag!.Tag;

        using var second = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, "/api/v1/semesters/current/dashboard", ifNoneMatch: tag);

        second.StatusCode.Should().Be(HttpStatusCode.NotModified);

        // A change in what the dashboard shows changes the tag.
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "INSERT INTO room (id, building_id, number, floor, capacity, room_type) VALUES ($1, $2, '103', 1, 30, 'seminar')",
                Guid.CreateVersion7(), Sc.Building);
            await s.CommitAsync();
        }

        using var third = await SpacesTestData.SendAsync(_data.AsSg(), HttpMethod.Get, "/api/v1/semesters/current/dashboard", ifNoneMatch: tag);
        third.StatusCode.Should().Be(HttpStatusCode.OK);
        third.Headers.ETag!.Tag.Should().NotBe(tag);
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_only_the_general_level_with_a_second_factor_reads_the_dashboard()
    {
        foreach (var client in new[] { _data.AsSf(), _data.AsTeacher(), _data.AsStudent() })
        {
            using var refused = await client.GetAsync("/api/v1/semesters/current/dashboard", Ct);
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        using var anonymous = await _data.Anonymous().GetAsync("/api/v1/semesters/current/dashboard", Ct);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var withoutSecondFactor = await _data.Client("general_secretariat", aal: "aal1").GetAsync("/api/v1/semesters/current/dashboard", Ct);
        withoutSecondFactor.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await withoutSecondFactor.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!.Code.Should().Be("auth.mfa_required");
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_the_branches_run_at_the_same_time_each_in_a_scope_of_its_own()
    {
        var probe = new BarrierProbe(expected: 4, TimeSpan.FromSeconds(5));

        using var response = await ClientWith(probe).GetAsync("/api/v1/semesters/current/dashboard", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        probe.Arrived.Should().BeEquivalentTo(["calendar", "faculties", "rooms", "bookings"]);
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_the_barrier_does_not_open_when_a_branch_is_missing_so_serial_execution_would_fail_it()
    {
        // The same barrier waits for five branches while the dashboard has four: it must time out, which is exactly what a
        // serial run would do with the real count.
        var probe = new BarrierProbe(expected: 5, TimeSpan.FromSeconds(1));

        using var response = await ClientWith(probe).GetAsync("/api/v1/semesters/current/dashboard", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        probe.Arrived.Should().HaveCount(4);
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_the_checklist_takes_the_alias_current_and_answers_what_the_identifier_answers()
    {
        using var byAlias = await _data.AsSg().GetAsync($"/api/v1/faculties/{Sc.F1}/checklist?semester=current", Ct);
        using var byId = await _data.AsSg().GetAsync($"/api/v1/faculties/{Sc.F1}/checklist?semester={Sc.OpenSemester}", Ct);

        byAlias.StatusCode.Should().Be(HttpStatusCode.OK, because: await byAlias.Content.ReadAsStringAsync(Ct));
        byId.StatusCode.Should().Be(HttpStatusCode.OK);
        var left = (await byAlias.Content.ReadFromJsonAsync<OnboardingChecklistDto>(Ct))!;
        var right = (await byId.Content.ReadFromJsonAsync<OnboardingChecklistDto>(Ct))!;
        left.Should().BeEquivalentTo(right);
        left.SemesterId.Should().Be(Sc.OpenSemester);
    }

    [Fact]
    public async Task SRS_NFR_PRF_12_the_dashboard_stage_of_a_faculty_is_its_checklist()
    {
        using var response = await _data.AsSg().GetAsync($"/api/v1/faculties/{Sc.F1}/checklist?semester=current", Ct);
        var checklist = (await response.Content.ReadFromJsonAsync<OnboardingChecklistDto>(Ct))!;

        var stage = (await DashboardAsync("current")).Faculties.Single(f => f.FacultyId == Sc.F1);

        stage.Steps.Should().BeEquivalentTo(checklist.Steps, options => options.WithStrictOrdering());
    }

    private HttpClient ClientWith(IDashboardBranchProbe probe)
    {
        var factory = _data.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDashboardBranchProbe>();
            services.AddSingleton(probe);
        }));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, _data.Actor.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.AalHeader, "aal2");
        client.DefaultRequestHeaders.Add(HeaderSnapshotReader.RolesHeader, "general_secretariat");
        return client;
    }

    /// <summary>Releases every branch only when <c>expected</c> of them have arrived, and fails a branch that waits longer than the timeout.</summary>
    private sealed class BarrierProbe(int expected, TimeSpan timeout) : IDashboardBranchProbe
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> _arrived = [];

        public IReadOnlyList<string> Arrived
        {
            get
            {
                lock (_arrived)
                {
                    return [.. _arrived];
                }
            }
        }

        public async Task ReachedAsync(string branch, CancellationToken ct)
        {
            lock (_arrived)
            {
                _arrived.Add(branch);
                if (_arrived.Count == expected)
                {
                    _all.TrySetResult();
                }
            }

            await _all.Task.WaitAsync(timeout, ct);
        }
    }
}
