using Genesis.Api.Infrastructure.Persistence;
using Microsoft.Extensions.Caching.Hybrid;

namespace Genesis.Api.Infrastructure.Caching;

/// <summary>
/// The read cache of reference data (calendar, time grids, spaces, academic structure) over <see cref="HybridCache"/>: a
/// short in-process copy and, when Redis is configured, a shared one. Every failure of the cache, including an unreachable
/// or corrupt Redis, is logged (exception type only) and answered from the database, so the cache can only make a read
/// faster, never fail it. Values are immutable records of API data that does not depend on the caller; the caller's
/// visibility rules are applied after the read.
/// </summary>
internal sealed partial class ReferenceDataCache(HybridCache cache, ILogger<ReferenceDataCache> logger)
{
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

        T? value;
        try
        {
            value = await cache.GetOrCreateAsync(key, load, static (factory, token) => factory(token), new HybridCacheEntryOptions(), tags, ct);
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
}
