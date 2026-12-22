using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Genesis.Api.Infrastructure.Persistence;
using Microsoft.Extensions.Caching.Hybrid;

namespace Genesis.Api.Infrastructure.Caching;

/// <summary>
/// The read cache of reference data (calendar, time grids, spaces, academic structure) over <see cref="HybridCache"/>: a
/// short in-process copy and, when Redis is configured, a shared one. Every failure of the cache, including an unreachable
/// or corrupt Redis, is logged (exception type only) and answered from the database, so the cache can only make a read
/// faster, never fail it. A failure of the loader itself is the database's and is rethrown as is. Values are immutable
/// records of API data that does not depend on the caller; the caller's visibility rules are applied after the read.
/// </summary>
/// <remarks>
/// <see cref="HybridCache"/> dates an in-process entry when its fill completes, so a fill that read the rows before a write
/// committed and completes after the write's tag invalidation on this instance would survive that invalidation (a test against
/// HybridCache 11.1 shows it; the shared level in Redis is not affected). Every invalidation therefore bumps a generation per tag,
/// and a fill during which a generation of its tags moved loads again, or after <see cref="MaxFillAttempts"/> answers without
/// being kept. Another instance's in-process copy is not reached by an invalidation and lives at most
/// <see cref="CachingSetup.LocalExpiration"/>, as documented.
/// </remarks>
internal sealed partial class ReferenceDataCache(HybridCache cache, ILogger<ReferenceDataCache> logger)
{
    /// <summary>How many times a fill loads again when an invalidation of its tags happens while it runs.</summary>
    internal const int MaxFillAttempts = 3;

    private readonly ConcurrentDictionary<string, long> _generations = new(StringComparer.Ordinal);

    /// <summary>
    /// The cached value for <paramref name="key"/>, or the result of <paramref name="load"/>, which then fills the cache under
    /// <paramref name="tags"/>. A <see langword="null"/> result is not kept: an absent record is looked up again, so requests for
    /// identifiers that do not exist cannot fill the cache.
    /// </summary>
    public async ValueTask<T?> GetAsync<T>(
        string key,
        IReadOnlyCollection<string> tags,
        Func<CancellationToken, ValueTask<T?>> load,
        CancellationToken ct)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(tags);

        T? value;
        try
        {
            value = await cache.GetOrCreateAsync(
                key,
                (Cache: this, Tags: tags, Load: load),
                static (state, token) => state.Cache.FillAsync(state.Tags, state.Load, token),
                new HybridCacheEntryOptions(),
                tags,
                ct);
        }
        catch (LoaderException failure)
        {
            ExceptionDispatchInfo.Throw(failure.InnerException!);
            throw;
        }
        catch (UnsettledFillException unsettled)
        {
            return (T?)unsettled.Value;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReadFailed(exception.GetType().Name);
            return await load(ct);
        }

        if (value is null)
        {
            await RemoveQuietlyAsync(key, ct);
        }

        return value;
    }

    /// <summary>Drops every entry carrying one of <paramref name="tags"/>. Never throws: a failure is logged and the entries expire on their own.</summary>
    public async ValueTask InvalidateAsync(IReadOnlyCollection<string> tags, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tags);
        foreach (var tag in tags)
        {
            _generations.AddOrUpdate(tag, 1, static (_, generation) => generation + 1);
        }

        try
        {
            await cache.RemoveByTagAsync(tags, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogInvalidateFailed(exception.GetType().Name);
        }
    }

    /// <summary>Invalidates <paramref name="tags"/> once <paramref name="scope"/> has committed; a rolled-back scope invalidates nothing.</summary>
    public void InvalidateAfterCommit(IUnitOfWorkScope scope, params string[] tags)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(tags);
        scope.AfterCommit(ct => InvalidateAsync(tags, ct));
    }

    // Loads again when this instance invalidated one of the tags while the load ran, so what HybridCache keeps was read after
    // the last invalidation it knows of. A load that keeps being overtaken answers its caller without being kept.
    private async ValueTask<T?> FillAsync<T>(IReadOnlyCollection<string> tags, Func<CancellationToken, ValueTask<T?>> load, CancellationToken ct)
        where T : class
    {
        for (var attempt = 1; ; attempt++)
        {
            var before = GenerationOf(tags);
            T? value;
            try
            {
                value = await load(ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new LoaderException(exception);
            }

            if (GenerationOf(tags) == before)
            {
                return value;
            }

            if (attempt == MaxFillAttempts)
            {
                throw new UnsettledFillException(value);
            }
        }
    }

    private long GenerationOf(IReadOnlyCollection<string> tags)
    {
        long sum = 0;
        foreach (var tag in tags)
        {
            sum += _generations.TryGetValue(tag, out var generation) ? generation : 0;
        }

        return sum;
    }

    private async ValueTask RemoveQuietlyAsync(string key, CancellationToken ct)
    {
        try
        {
            await cache.RemoveAsync(key, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogInvalidateFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The reference cache failed on a read ({ExceptionType}); the value is read from the database")]
    private partial void LogReadFailed(string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The reference cache could not drop entries ({ExceptionType}); they expire on their own")]
    private partial void LogInvalidateFailed(string exceptionType);

    /// <summary>Carries a failure of the loader through the cache, so it is not taken for a failure of the cache.</summary>
    private sealed class LoaderException(Exception inner) : Exception("The loader of a reference cache entry failed.", inner);

    /// <summary>Carries a value that was read while its tags kept being invalidated, so the cache does not keep it.</summary>
    private sealed class UnsettledFillException(object? value) : Exception("The reference data changed while it was being loaded.")
    {
        public object? Value { get; } = value;
    }
}
