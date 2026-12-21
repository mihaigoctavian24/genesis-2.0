using System.Data.Common;
using System.Security.Cryptography;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.Realtime;
using Genesis.Api.Modules.Identity.Application;
using Genesis.Database.Tests.Identity.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StackExchange.Redis;

namespace Genesis.Database.Tests.Identity;

/// <summary>
/// SRS-IAM-05: the caller snapshot comes from the database, is served from Redis for at most 60 seconds, is dropped after a
/// committed access change and never makes a request fail when Redis is absent or down.
/// </summary>
public sealed class SRS_IAM_05_CallerSnapshotTests(PostgresFixture postgres, RedisFixture redis) : IAsyncLifetime
{
    private TestDatabase _database = null!;
    private Scenario _scenario = null!;
    private NpgsqlDataSource _dataSource = null!;
    private CountingInterceptorFactory _counter = null!;
    private ConnectionMultiplexer _multiplexer = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CloneAsync(nameof(SRS_IAM_05_CallerSnapshotTests));
        _scenario = await ScenarioBuilder.BuildAsync(_database);
        _dataSource = NpgsqlDataSource.Create(_database.ConnectionString(DatabaseRoles.Api));
        _counter = new CountingInterceptorFactory();
        _multiplexer = await ConnectionMultiplexer.ConnectAsync(redis.ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await _multiplexer.DisposeAsync();
        await _dataSource.DisposeAsync();
        await _database.DisposeAsync();
    }

    // No hub connections and no Redis publisher: only the cache is under test here.
    private static AccessChangeBus NewBus(ICallerSnapshotCache cache) =>
        new(cache, new HubConnectionRegistry(), new ServiceCollection().BuildServiceProvider(), NullLogger<AccessChangeBus>.Instance);

    private UnitOfWork NewUnitOfWork() => new(_dataSource, [_counter]);

    private RedisCallerSnapshotCache NewCache(IConnectionMultiplexer? connection = null) =>
        new(connection ?? _multiplexer, NullLogger<RedisCallerSnapshotCache>.Instance);

    // No HTTP context: the reader never provisions, so a subject without an account stays not provisioned.
    private CallerSnapshotReader NewReader(ICallerSnapshotCache cache)
    {
        var unitOfWork = NewUnitOfWork();
        var provisioning = new IdentityProvisioning(unitOfWork, [], NewBus(cache), new MembershipAuditor(new DiscardingAccessAuditSink()), TimeProvider.System, NullLogger<IdentityProvisioning>.Instance);
        return new CallerSnapshotReader(unitOfWork, cache, provisioning, new HttpContextAccessor(), NullLogger<CallerSnapshotReader>.Instance);
    }

    [Fact]
    public async Task A_subject_without_an_account_is_not_provisioned_and_nothing_is_written_or_cached()
    {
        var cache = NewCache();
        var reader = NewReader(cache);
        var userId = Guid.CreateVersion7();

        var snapshot = await reader.ReadAsync(userId, Ct);

        snapshot.State.Should().Be(CallerState.NotProvisioned);
        snapshot.Roles.Should().BeEmpty();
        (await cache.GetAsync(userId, Ct)).Snapshot.Should().BeNull();
        (await _multiplexer.GetDatabase().KeyExistsAsync(RedisCallerSnapshotCache.Key(userId))).Should().BeFalse();
        await using var connection = await _database.OpenAsync(DatabaseRoles.Migrator);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM genesis.app_user WHERE id = $1", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = userId });
        ((long)(await command.ExecuteScalarAsync(Ct))!).Should().Be(0);
    }

    [Fact]
    public async Task An_active_user_gets_every_scoped_role_the_groups_and_the_email()
    {
        var user = await IdentitySeed.UserAsync(_database, email: "ana.pop@ura.example");
        await IdentitySeed.RoleAsync(_database, user, AppRoles.FacultySecretariat, _scenario.F1);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Teacher);
        await IdentitySeed.MembershipAsync(_database, user, _scenario.LeafGroup);

        var snapshot = await NewReader(new NoCallerSnapshotCache()).ReadAsync(user, Ct);

        snapshot.State.Should().Be(CallerState.Active);
        snapshot.Email.Should().Be("ana.pop@ura.example");
        snapshot.Roles.Should().BeEquivalentTo(
            [new ScopedRole(AppRoles.FacultySecretariat, _scenario.F1, null), new ScopedRole(AppRoles.Teacher, null, null)]);
        snapshot.StudentGroupIds.Should().Equal(_scenario.LeafGroup);
        snapshot.TeacherId.Should().BeNull();
    }

    [Theory]
    [InlineData("suspended", CallerState.Suspended)]
    [InlineData("deactivated", CallerState.Deactivated)]
    public async Task A_suspended_or_deactivated_user_reports_its_state_with_the_roles_kept(string status, CallerState expected)
    {
        var user = await IdentitySeed.UserAsync(_database, status);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Admin);

        var snapshot = await NewReader(new NoCallerSnapshotCache()).ReadAsync(user, Ct);

        snapshot.State.Should().Be(expected);
        snapshot.Roles.Should().ContainSingle().Which.Role.Should().Be(AppRoles.Admin);
    }

    [Fact]
    public async Task A_second_read_comes_from_redis_with_a_ttl_of_at_most_60_seconds()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Admin);
        var reader = NewReader(NewCache());

        var first = await reader.ReadAsync(user, Ct);
        var queriesAfterFirst = _counter.Commands;
        var second = await reader.ReadAsync(user, Ct);

        queriesAfterFirst.Should().BeGreaterThan(0);
        _counter.Commands.Should().Be(queriesAfterFirst);
        second.Should().BeEquivalentTo(first);
        var ttl = await _multiplexer.GetDatabase().KeyTimeToLiveAsync(RedisCallerSnapshotCache.Key(user));
        ttl.Should().NotBeNull();
        ttl!.Value.Should().BeGreaterThan(TimeSpan.Zero).And.BeLessThanOrEqualTo(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task A_committed_change_that_invalidates_drops_the_key_and_the_next_read_sees_the_new_roles()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Teacher);
        var cache = NewCache();
        var reader = NewReader(cache);
        var bus = NewBus(cache);
        (await reader.ReadAsync(user, Ct)).Roles.Should().ContainSingle();

        await using (var scope = await NewUnitOfWork().BeginAsync(RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system", ContextRef = user }, Ct))
        {
            bus.Invalidate(scope, user);
            await scope.CommitAsync(Ct);
        }

        (await _multiplexer.GetDatabase().KeyExistsAsync(RedisCallerSnapshotCache.Key(user))).Should().BeFalse();
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Admin);
        (await reader.ReadAsync(user, Ct)).Roles.Select(r => r.Role).Should().BeEquivalentTo([AppRoles.Teacher, AppRoles.Admin]);
    }

    [Fact]
    public async Task A_rolled_back_change_leaves_the_cached_snapshot_in_place()
    {
        var user = await IdentitySeed.UserAsync(_database);
        var cache = NewCache();
        var reader = NewReader(cache);
        await reader.ReadAsync(user, Ct);

        await using (var scope = await NewUnitOfWork().BeginAsync(RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system", ContextRef = user }, Ct))
        {
            NewBus(cache).Invalidate(scope, user);
        }

        (await _multiplexer.GetDatabase().KeyExistsAsync(RedisCallerSnapshotCache.Key(user))).Should().BeTrue();
    }

    [Fact]
    public async Task A_read_that_started_before_a_revocation_cannot_write_the_old_snapshot_back()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Admin);
        var cache = NewCache();

        // The request misses the cache and loads the roles; the revocation commits before it writes them back.
        var miss = await cache.GetAsync(user, Ct);
        var stale = await NewReader(new NoCallerSnapshotCache()).ReadAsync(user, Ct);
        await using (var scope = await NewUnitOfWork().BeginAsync(RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system", ContextRef = user }, Ct))
        {
            NewBus(cache).Invalidate(scope, user);
            await scope.CommitAsync(Ct);
        }

        await cache.SetAsync(stale, miss.Version, Ct);

        miss.Snapshot.Should().BeNull();
        (await _multiplexer.GetDatabase().KeyExistsAsync(RedisCallerSnapshotCache.Key(user))).Should().BeFalse();
        (await cache.GetAsync(user, Ct)).Snapshot.Should().BeNull();
    }

    [Fact]
    public async Task A_snapshot_cached_before_an_invalidation_is_ignored_even_when_its_key_survived()
    {
        var user = await IdentitySeed.UserAsync(_database);
        var cache = NewCache();
        await NewReader(cache).ReadAsync(user, Ct);
        var entry = await _multiplexer.GetDatabase().StringGetAsync(RedisCallerSnapshotCache.Key(user));

        // The invalidation moved the version on, but the delete of the entry was lost.
        await cache.RemoveAsync(user, Ct);
        await _multiplexer.GetDatabase().StringSetAsync(RedisCallerSnapshotCache.Key(user), entry, TimeSpan.FromSeconds(60));

        (await cache.GetAsync(user, Ct)).Snapshot.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_entry_not_signed_by_the_api_is_a_miss(bool sameKey)
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Teacher);
        var key = RandomNumberGenerator.GetBytes(32);
        await new RedisCallerSnapshotCache(_multiplexer, NullLogger<RedisCallerSnapshotCache>.Instance, key).SetAsync(
            new CallerSnapshot(user, CallerState.Active, "x@ura.example", [new ScopedRole(AppRoles.Admin, null, null)], [], null), string.Empty, Ct);

        var reader = new RedisCallerSnapshotCache(_multiplexer, NullLogger<RedisCallerSnapshotCache>.Instance, sameKey ? key : RandomNumberGenerator.GetBytes(32));
        var read = await reader.GetAsync(user, Ct);

        if (sameKey)
        {
            read.Snapshot!.Roles.Should().ContainSingle().Which.Role.Should().Be(AppRoles.Admin);
        }
        else
        {
            read.Snapshot.Should().BeNull();
        }
    }

    [Fact]
    public async Task A_hand_written_entry_without_a_signature_is_a_miss()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await _multiplexer.GetDatabase().StringSetAsync(
            RedisCallerSnapshotCache.Key(user),
            $$"""{"userId":"{{user}}","state":"Active","email":"x@ura.example","roles":[{"role":"admin"}],"studentGroupIds":[]}""",
            TimeSpan.FromSeconds(60));

        (await NewCache().GetAsync(user, Ct)).Snapshot.Should().BeNull();
    }

    [Fact]
    public async Task With_redis_stopped_the_read_still_succeeds_from_the_database_and_a_warning_is_logged()
    {
        var user = await IdentitySeed.UserAsync(_database);
        await IdentitySeed.RoleAsync(_database, user, AppRoles.Admin);
        var container = await RedisFixture.StartContainerAsync();
        var options = ConfigurationOptions.Parse(RedisFixture.ConnectionStringOf(container));
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        options.AsyncTimeout = 1000;
        await using var connection = await ConnectionMultiplexer.ConnectAsync(options);
        var log = new ListLogger<RedisCallerSnapshotCache>();
        var cache = new RedisCallerSnapshotCache(connection, log);
        var reader = NewReader(cache);
        (await reader.ReadAsync(user, Ct)).Roles.Should().ContainSingle();

        await container.StopAsync(Ct);
        await container.DisposeAsync();
        var snapshot = await reader.ReadAsync(user, Ct);

        snapshot.State.Should().Be(CallerState.Active);
        snapshot.Roles.Should().ContainSingle().Which.Role.Should().Be(AppRoles.Admin);
        log.Messages.Should().NotBeEmpty().And.OnlyContain(m => !m.Contains(user.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_a_redis_connection_every_read_goes_to_the_database()
    {
        var user = await IdentitySeed.UserAsync(_database);
        var reader = NewReader(new NoCallerSnapshotCache());

        await reader.ReadAsync(user, Ct);
        var first = _counter.Commands;
        await reader.ReadAsync(user, Ct);

        _counter.Commands.Should().Be(first * 2);
    }

    private sealed class CountingInterceptorFactory : IUnitOfWorkInterceptorFactory
    {
        private readonly CountingInterceptor _interceptor = new();

        public int Commands => _interceptor.Count;

        public IInterceptor Create(IUnitOfWorkScope scope) => _interceptor;
    }

    private sealed class CountingInterceptor : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add($"{logLevel}: {formatter(state, exception)}");
    }

    // The reader never provisions here, so nothing reaches the sink.
    private sealed class DiscardingAccessAuditSink : IAccessAuditSink
    {
        public Task RecordAsync(IUnitOfWorkScope scope, AccessAuditEvent auditEvent, CancellationToken ct) => Task.CompletedTask;
    }
}
