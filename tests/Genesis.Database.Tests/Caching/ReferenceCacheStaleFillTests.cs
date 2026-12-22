using Genesis.Api.Infrastructure.Caching;
using Genesis.Database.Tests.Identity.Infrastructure;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Genesis.Database.Tests.Caching;

/// <summary>
/// SRS-NFR-PRF-13 (D-44, review SA-B-02): a fill that read the data before a write committed, and finishes after the write's
/// invalidation, must not survive that invalidation. HybridCache 11.1 dates an in-process entry when its fill completes, so
/// without the generation check of <see cref="ReferenceDataCache"/> the stale fill stayed on the instance that wrote. The tests
/// run against the real HybridCache, in process only and with Redis as the shared level, and with the fill and the write on two
/// instances.
/// </summary>
public sealed class ReferenceCacheStaleFillTests(RedisFixture redis) : IAsyncDisposable
{
    private sealed record Payload(string Name);

    private readonly List<ServiceProvider> _providers = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        foreach (var provider in _providers)
        {
            await provider.DisposeAsync();
        }
    }

    private ReferenceDataCache NewCache(string? instance)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHybridCache();
        if (instance is not null)
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redis.ConnectionString;
                options.InstanceName = instance;
            });
        }

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return new ReferenceDataCache(provider.GetRequiredService<HybridCache>(), NullLogger<ReferenceDataCache>.Instance);
    }

    /// <summary>The "database": a value a write replaces, and a fill that reads it and then waits to be released.</summary>
    private sealed class Rows
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _slow = 1;

        public string Current { get; set; } = "old";

        public Task Entered => _entered.Task;

        public void Release() => _release.TrySetResult();

        // The first load reads its snapshot and then stalls until released; every later load reads the current value at once.
        public async ValueTask<Payload?> LoadAsync(CancellationToken ct)
        {
            var snapshot = Current;
            if (Interlocked.Exchange(ref _slow, 0) == 1)
            {
                _entered.TrySetResult();
                await _release.Task.WaitAsync(ct);
            }

            return new Payload(snapshot);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFillThatStartedBeforeAnInvalidationOnTheSameInstanceDoesNotSurviveIt(bool withRedis)
    {
        var instance = withRedis ? $"genesis:test:{Guid.NewGuid():N}:" : null;
        var cache = NewCache(instance);
        var rows = new Rows();

        var slowFill = cache.GetAsync<Payload>("k", ["t"], rows.LoadAsync, Ct).AsTask();
        await rows.Entered.WaitAsync(Ct);

        rows.Current = "new";
        await cache.InvalidateAsync(["t"], Ct);
        rows.Release();
        await slowFill;

        var next = await cache.GetAsync<Payload>("k", ["t"], rows.LoadAsync, Ct);
        next.Should().Be(new Payload("new"), "a read that starts after the invalidation must not be served the stale fill");

        if (instance is not null)
        {
            var replica = NewCache(instance);
            (await replica.GetAsync<Payload>("k", ["t"], rows.LoadAsync, Ct)).Should().Be(new Payload("new"), "Redis must not keep the stale fill either");
        }
    }

    [Fact]
    public async Task AStaleFillOnAnotherInstanceIsNotServedFromRedis()
    {
        var instance = $"genesis:test:{Guid.NewGuid():N}:";
        var reader = NewCache(instance);
        var writer = NewCache(instance);
        var rows = new Rows();

        var slowFill = reader.GetAsync<Payload>("k", ["t"], rows.LoadAsync, Ct).AsTask();
        await rows.Entered.WaitAsync(Ct);

        rows.Current = "new";
        await writer.InvalidateAsync(["t"], Ct);
        rows.Release();
        (await slowFill).Should().Be(new Payload("old"), "the reader cannot see the writer's invalidation, so its fill is the stale one");

        // The stale fill did reach Redis; the shared level judges it by the tag invalidation it records, so a third instance
        // loads the current rows.
        await using (var connection = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(redis.ConnectionString))
        {
            var server = connection.GetServer(connection.GetEndPoints()[0]);
            server.Keys(pattern: instance + "k*").Should().NotBeEmpty("the reader wrote its fill to the shared level");
        }

        (await NewCache(instance).GetAsync<Payload>("k", ["t"], rows.LoadAsync, Ct)).Should().Be(new Payload("new"));
    }

    [Fact]
    public async Task AFailingLoaderIsRethrownAndRunsOnce()
    {
        var cache = NewCache(null);
        var loads = 0;

        var act = async () => await cache.GetAsync<Payload>("k", ["t"], _ => { loads++; throw new InvalidOperationException("database down"); }, Ct);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("database down");
        loads.Should().Be(1);
    }
}
