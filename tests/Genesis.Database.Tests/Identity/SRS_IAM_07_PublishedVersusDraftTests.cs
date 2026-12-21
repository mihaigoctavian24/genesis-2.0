using System.Net;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-07, D-22 and criterion 3: the faculty secretariat of faculty A cannot see a draft of faculty B (the API answers
/// 404, as for a version that does not exist), sees B's published version, and cannot change B's data (the row-level-security
/// barrier). Reads are open in the database by design (ADR-0006), so the read rule is the API's.
/// </summary>
public sealed class SRS_IAM_07_PublishedVersusDraftTests(PostgresFixture postgres) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private IdentityApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_07_PublishedVersusDraftTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        _factory = new IdentityApiFactory(_database);
    }

    public async ValueTask DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private async Task<HttpClient> ClientAsync(string role, Guid? faculty, string aal = "aal2")
    {
        var id = Guid.CreateVersion7();
        var email = $"{id:N}@ura.example";
        await IdentitySeed.UserAsync(_database, email: email, id: id);
        await IdentitySeed.RoleAsync(_database, id, role, faculty);
        return _factory.CreateClientFor(id, email, aal);
    }

    private async Task<Guid> PublishedVersionOfBAsync()
    {
        var id = Guid.CreateVersion7();
        await IdentitySeed.ExecAsync(
            _database,
            "INSERT INTO genesis.timetable_version (id, timetable_id, faculty_id, version_no, status, published_at) VALUES ($1, $2, $3, 2, 'published', now())",
            id,
            _scenario.Timetable2,
            _scenario.F2);
        return id;
    }

    private static string Url(Guid version) => $"/api/v1/__test/versions/{version}";

    [Fact]
    public async Task A_draft_of_another_faculty_answers_404_the_same_as_a_version_that_does_not_exist()
    {
        using var secretariat = await ClientAsync(AppRoles.FacultySecretariat, _scenario.F1);

        var draft = await secretariat.GetAsync(Url(_scenario.VersionF2), Ct);
        var missing = await secretariat.GetAsync(Url(Guid.CreateVersion7()), Ct);

        draft.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var draftProblem = await draft.Content.ReadFromJsonAsync<GenesisProblem>(Ct);
        var missingProblem = await missing.Content.ReadFromJsonAsync<GenesisProblem>(Ct);
        draftProblem!.Code.Should().Be(missingProblem!.Code);
        draftProblem.Detail.Should().Be(missingProblem.Detail);
    }

    [Fact]
    public async Task A_published_version_of_another_faculty_and_a_draft_of_the_own_faculty_are_readable()
    {
        var published = await PublishedVersionOfBAsync();
        using var secretariat = await ClientAsync(AppRoles.FacultySecretariat, _scenario.F1);

        (await secretariat.GetAsync(Url(published), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await secretariat.GetAsync(Url(_scenario.Version1), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_dean_of_the_faculty_reads_its_draft_and_the_dean_of_another_faculty_does_not()
    {
        using var ownDean = await ClientAsync(AppRoles.DeanOffice, _scenario.F2);
        using var otherDean = await ClientAsync(AppRoles.DeanOffice, _scenario.F1);

        (await ownDean.GetAsync(Url(_scenario.VersionF2), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await otherDean.GetAsync(Url(_scenario.VersionF2), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_general_secretariat_reads_any_draft_only_in_a_second_factor_session()
    {
        using var elevated = await ClientAsync(AppRoles.GeneralSecretariat, null);
        using var plain = await ClientAsync(AppRoles.GeneralSecretariat, null, aal: "aal1");

        (await elevated.GetAsync(Url(_scenario.VersionF2), Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await plain.GetAsync(Url(_scenario.VersionF2), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_teacher_reads_no_draft()
    {
        using var teacher = await ClientAsync(AppRoles.Teacher, _scenario.F1);

        (await teacher.GetAsync(Url(_scenario.Version1), Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task In_the_context_of_the_secretariat_of_A_an_update_of_a_version_of_B_changes_no_row_and_one_of_A_changes_one()
    {
        await using var s = await Session.BeginAsync(_database, DatabaseRoles.Api);
        await s.SetContextAsync(Guid.CreateVersion7(), [_scenario.F1], [AppRoles.FacultySecretariat]);

        (await s.ExecAsync("UPDATE genesis.timetable_version SET label = 'x' WHERE id = $1", _scenario.VersionF2)).Should().Be(0);
        (await s.ExecAsync("UPDATE genesis.timetable_version SET label = 'x' WHERE id = $1", _scenario.Version1)).Should().Be(1);
        (await s.ExecAsync("DELETE FROM genesis.timetable_version WHERE id = $1", _scenario.VersionF2)).Should().Be(0);
    }
}
