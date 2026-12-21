using System.Net;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// The Calendar test host (D-33): real API on a database clone as genesis_api, with header identity, header roles
/// (D-30: injectable in tests, fail closed in production) and a fake clock.
/// </summary>
public sealed class CalendarApiFactoryTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await CalendarTestData.CreateAsync(fixture, nameof(CalendarApiFactoryTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task D_33_a_request_without_the_test_user_header_is_401_problem_json()
    {
        var response = await _data.Anonymous().GetAsync("/api/v1/me", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task D_33_the_test_user_header_authenticates_as_that_user()
    {
        var user = Guid.CreateVersion7();

        var response = await _data.Client(user, roles: null).GetAsync("/api/v1/__test/caller", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<CalendarApiFactory.CallerProbe>(Ct))!.UserId.Should().Be(user);
    }

    [Fact]
    public async Task D_30_the_host_resolves_the_header_snapshot_reader_and_the_fake_clock()
    {
        using var scope = _data.Factory.Services.CreateScope();

        scope.ServiceProvider.GetRequiredService<ICallerSnapshotReader>().Should().BeOfType<HeaderSnapshotReader>();
        scope.ServiceProvider.GetRequiredService<TimeProvider>().Should().BeSameAs(_data.Factory.Clock);
    }

    [Fact]
    public async Task D_30_the_caller_context_returns_the_header_user_and_roles()
    {
        var user = Guid.CreateVersion7();
        using var client = _data.Client(user, "general_secretariat, admin");

        var probe = await client.GetFromJsonAsync<CalendarApiFactory.CallerProbe>("/api/v1/__test/caller", Ct);

        probe!.UserId.Should().Be(user);
        probe.Roles.Should().BeEquivalentTo(["general_secretariat", "admin"]);
    }

    [Fact]
    public async Task D_30_a_caller_without_the_roles_header_has_no_roles()
    {
        var probe = await _data.AsUserWithoutRoles().GetFromJsonAsync<CalendarApiFactory.CallerProbe>("/api/v1/__test/caller", Ct);

        probe!.Roles.Should().BeEmpty();
    }

    [Fact]
    public async Task D_33_the_clock_is_controllable()
    {
        var before = _data.Factory.Clock.GetUtcNow();

        _data.Factory.Clock.Advance(TimeSpan.FromDays(2));

        using var scope = _data.Factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().Should().Be(before.AddDays(2));
    }

    [Fact]
    public async Task D_33_the_host_connects_to_the_clone_as_genesis_api()
    {
        await using var connection = await new NpgsqlDataSourceBuilder(_data.Database.ConnectionString(DatabaseRoles.Api)).Build().OpenConnectionAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT current_user || '/' || current_database()", connection);

        ((string)(await command.ExecuteScalarAsync(Ct))!).Should().Be($"{DatabaseRoles.Api}/{_data.Database.Name}");
    }

    [Fact]
    public async Task D_33_seeded_actor_offering_and_published_version_are_visible_to_genesis_api()
    {
        var semester = Guid.CreateVersion7();
        var year = Guid.CreateVersion7();
        var period = Guid.CreateVersion7();
        await using (var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync("INSERT INTO academic_year (id, label, start_date, end_date) VALUES ($1, '2026-2027', '2026-10-01', '2027-09-30')", year);
            await s.ExecAsync("INSERT INTO semester (id, academic_year_id, number, start_date, end_date, status) VALUES ($1, $2, 2, '2027-03-01', '2027-07-15', 'teaching')", semester, year);
            await s.ExecAsync("INSERT INTO delivery_period (id, semester_id, code, label, first_week, last_week, week_mask, is_default) VALUES ($1, $2, 'M1', 'Module one', 1, 7, 127, true)", period, semester);
            await s.CommitAsync();
        }

        var offering = await _data.SeedOfferingAsync(period);
        var version = await _data.PublishTimetableVersionAsync(semester);

        // genesis_api has no row-level-security context here, so it reads through the RLS context the way the API does.
        await using var api = await Session.BeginAsync(_data.Database, DatabaseRoles.Api);
        await api.SetContextAsync(_data.Actor, roles: ["admin"]);
        (await api.ScalarAsync<long>("SELECT count(*) FROM course_offering WHERE id = $1", offering)).Should().Be(1);
        (await api.ScalarAsync<long>("SELECT count(*) FROM timetable_version WHERE id = $1 AND status = 'published'", version)).Should().Be(1);
        (await api.ScalarAsync<bool>("SELECT genesis.semester_has_published_timetable($1)", semester)).Should().BeTrue();
        (await api.ScalarAsync<long>("SELECT count(*) FROM app_user WHERE id = $1", _data.Actor)).Should().Be(1);
    }

    [Fact]
    public async Task D_30_production_has_no_test_reader_in_src()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !Directory.Exists(Path.Combine(root, "src", "Genesis.Api")))
        {
            root = Path.GetDirectoryName(root);
        }

        root.Should().NotBeNull();
        var hits = Directory.EnumerateFiles(Path.Combine(root!, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("TestAuthHandler", StringComparison.Ordinal)
                        || File.ReadAllText(f).Contains("HeaderSnapshotReader", StringComparison.Ordinal));
        hits.Should().BeEmpty();
        await Task.CompletedTask;
    }
}
