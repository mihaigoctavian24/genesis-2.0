using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>D-24: an academic year whose semesters are all in setup exists only for SG and admin in a second-factor session.</summary>
public sealed class SA01_AcademicYearVisibilityTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private AcademicYearDto _setupOnly = null!;
    private AcademicYearDto _planning = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(SA01_AcademicYearVisibilityTests));
        _setupOnly = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2027-2028", new DateOnly(2027, 9, 27), new DateOnly(2028, 9, 30), ct: Ct);
        await CalendarApiCalls.CreateSemesterAsync(
            _data.AsSg(), new SemesterCreate(_setupOnly.Id, 1, new DateOnly(2027, 9, 27), new DateOnly(2028, 1, 22), []), Ct);

        _planning = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", new DateOnly(2026, 9, 28), new DateOnly(2027, 9, 30), ct: Ct);
        var semester = await CalendarApiCalls.CreateSemesterAsync(
            _data.AsSg(), new SemesterCreate(_planning.Id, 2, new DateOnly(2027, 2, 22), new DateOnly(2027, 6, 6), []), Ct);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        await s.ExecAsync("UPDATE semester SET status = 'planning' WHERE id = $1", semester.Id);
        await s.CommitAsync();
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static async Task<Guid[]> ListAsync(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<AcademicYearDto[]>("/api/v1/academic-years", Ct))!.Select(y => y.Id)];

    private HttpClient AsSgInFirstFactorSession()
    {
        var client = _data.AsSg();
        client.DefaultRequestHeaders.Add(TestAuthHandler.AalHeader, "aal1");
        return client;
    }

    [Fact]
    public async Task D_24_a_user_without_roles_does_not_see_a_year_with_only_setup_semesters()
    {
        (await ListAsync(_data.AsUserWithoutRoles())).Should().Equal(_planning.Id);
    }

    [Fact]
    public async Task D_24_a_year_with_a_planning_semester_is_visible_to_a_user_without_roles()
    {
        (await ListAsync(_data.AsUserWithoutRoles())).Should().Contain(_planning.Id);
    }

    [Fact]
    public async Task D_24_sg_in_a_second_factor_session_sees_both_years()
    {
        (await ListAsync(_data.AsSg())).Should().Equal(_setupOnly.Id, _planning.Id);
    }

    [Fact]
    public async Task D_24_sg_in_a_first_factor_session_gets_the_rule_of_the_others()
    {
        (await ListAsync(AsSgInFirstFactorSession())).Should().Equal(_planning.Id);
    }
}
