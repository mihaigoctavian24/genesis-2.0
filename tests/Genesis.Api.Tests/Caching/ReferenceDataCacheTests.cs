using Genesis.Api.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Genesis.Api.Tests.Caching;

public sealed class ReferenceDataCacheTests
{
    private sealed record Payload(string Name);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ReferenceDataCache NewCache(HybridCache? hybrid = null)
    {
        if (hybrid is null)
        {
            var services = new ServiceCollection();
            services.AddHybridCache();
            hybrid = services.BuildServiceProvider().GetRequiredService<HybridCache>();
        }

        return new ReferenceDataCache(hybrid, NullLogger<ReferenceDataCache>.Instance);
    }

    [Fact]
    public async Task TwoReadsOfTheSameKeyLoadOnce()
    {
        var cache = NewCache();
        var loads = 0;
        ValueTask<Payload?> Load(CancellationToken _)
        {
            loads++;
            return ValueTask.FromResult<Payload?>(new Payload("a"));
        }

        var first = await cache.GetAsync("k", ["t"], Load, Ct);
        var second = await cache.GetAsync("k", ["t"], Load, Ct);

        first.Should().Be(new Payload("a"));
        second.Should().Be(first);
        loads.Should().Be(1);
    }

    [Fact]
    public async Task InvalidatingATagMakesTheNextReadLoadAgain()
    {
        var cache = NewCache();
        var loads = 0;
        ValueTask<Payload?> Load(CancellationToken _) => ValueTask.FromResult<Payload?>(new Payload($"v{++loads}"));

        await cache.GetAsync("k", ["t"], Load, Ct);
        await cache.InvalidateAsync(["t"], Ct);
        var after = await cache.GetAsync("k", ["t"], Load, Ct);

        after.Should().Be(new Payload("v2"));
    }

    [Fact]
    public async Task AnInvalidationOfAnotherTagLeavesTheEntryInPlace()
    {
        var cache = NewCache();
        var loads = 0;
        ValueTask<Payload?> Load(CancellationToken _) => ValueTask.FromResult<Payload?>(new Payload($"v{++loads}"));

        await cache.GetAsync("k", ["t"], Load, Ct);
        await cache.InvalidateAsync(["other"], Ct);
        var after = await cache.GetAsync("k", ["t"], Load, Ct);

        after.Should().Be(new Payload("v1"));
    }

    [Fact]
    public async Task AMissingRecordIsNotKept()
    {
        var cache = NewCache();
        var loads = 0;
        ValueTask<Payload?> Load(CancellationToken _)
        {
            loads++;
            return ValueTask.FromResult<Payload?>(null);
        }

        (await cache.GetAsync("missing", ["t"], Load, Ct)).Should().BeNull();
        (await cache.GetAsync("missing", ["t"], Load, Ct)).Should().BeNull();

        loads.Should().Be(2);
    }

    [Fact]
    public async Task ACacheThatThrowsFallsBackToTheLoader()
    {
        var cache = NewCache(new ThrowingHybridCache(new InvalidOperationException("l2 down")));

        var value = await cache.GetAsync<Payload>("k", ["t"], _ => ValueTask.FromResult<Payload?>(new Payload("db")), Ct);
        await cache.InvalidateAsync(["t"], Ct);

        value.Should().Be(new Payload("db"));
    }

    [Fact]
    public async Task CancellationIsNotSwallowed()
    {
        var cache = NewCache(new ThrowingHybridCache(new OperationCanceledException()));

        var act = async () => await cache.GetAsync<Payload>("k", ["t"], _ => ValueTask.FromResult<Payload?>(new Payload("db")), Ct);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private sealed class ThrowingHybridCache(Exception failure) : HybridCache
    {
        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key,
            TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default) => throw failure;

        public override ValueTask SetAsync<T>(string key, T value, HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default) => throw failure;

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) => throw failure;

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) => throw failure;
    }
}
