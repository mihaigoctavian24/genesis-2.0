using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Caches the issuer's signing keys and keeps serving them when a reload fails (last-known-good).
/// <list type="bullet">
/// <item>Only the very first load runs on the request path; there is nothing to serve before it.</item>
/// <item>A scheduled refresh runs in the background, one at a time, while requests keep using the cached keys.
/// A failed refresh keeps the cached keys and is retried after <c>failureBackoff</c>.</item>
/// <item>A token naming an unknown <c>kid</c> triggers an awaited reload, rate limited so forged kids cannot
/// turn the API into a JWKS hammer.</item>
/// </list>
/// </summary>
public sealed partial class JwksConfigurationManager : IConfigurationManager<OpenIdConnectConfiguration>, IDisposable
{
    /// <summary>Retry delay after a failed scheduled refresh, while the cached keys keep being served.</summary>
    public static readonly TimeSpan DefaultFailureBackoff = TimeSpan.FromMinutes(1);

    private readonly string _jwksUrl;
    private readonly IConfigurationRetriever<OpenIdConnectConfiguration> _retriever;
    private readonly IDocumentRetriever _documentRetriever;
    private readonly TimeSpan _automaticRefreshInterval;
    private readonly TimeSpan _unknownKidRefreshInterval;
    private readonly TimeSpan _failureBackoff;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _disposed = new();

    // Published as one immutable reference, so readers outside the gate never see a torn pair.
    private Snapshot? _snapshot;
    private DateTimeOffset? _lastUnknownKidRefresh;
    private int _loadAttempts;
    private Task _backgroundRefresh = Task.CompletedTask;
    private int _backgroundRefreshRunning;

    public JwksConfigurationManager(
        string jwksUrl,
        IConfigurationRetriever<OpenIdConnectConfiguration> retriever,
        IDocumentRetriever documentRetriever,
        TimeSpan automaticRefreshInterval,
        TimeSpan unknownKidRefreshInterval,
        TimeProvider timeProvider,
        ILogger? logger = null,
        TimeSpan? failureBackoff = null)
    {
        _jwksUrl = jwksUrl;
        _retriever = retriever;
        _documentRetriever = documentRetriever;
        _automaticRefreshInterval = automaticRefreshInterval;
        _unknownKidRefreshInterval = unknownKidRefreshInterval;
        _timeProvider = timeProvider;
        _logger = logger ?? NullLogger.Instance;
        _failureBackoff = failureBackoff ?? DefaultFailureBackoff;
    }

    /// <summary>The scheduled refresh currently running in the background (a completed task when none is).</summary>
    public Task BackgroundRefresh => Volatile.Read(ref _backgroundRefresh);

    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(CancellationToken cancel)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        if (snapshot is null)
        {
            return await LoadFirstAsync(cancel);
        }

        if (_timeProvider.GetUtcNow() >= snapshot.RefreshDueAt)
        {
            StartBackgroundRefresh();
        }

        return snapshot.Configuration;
    }

    /// <summary>The bearer handler's own refresh request; reloads are driven by <see cref="EnsureKeyAsync"/> instead.</summary>
    public void RequestRefresh()
    {
    }

    /// <summary>Makes sure the key set holds <paramref name="kid"/>, reloading it at most once per rate-limit window.</summary>
    public async Task EnsureKeyAsync(string kid, CancellationToken cancel)
    {
        var configuration = await GetConfigurationAsync(cancel);
        if (configuration.SigningKeys.Any(key => key.KeyId == kid))
        {
            return;
        }

        await _gate.WaitAsync(cancel);
        try
        {
            var now = _timeProvider.GetUtcNow();
            if (_lastUnknownKidRefresh is { } last && now - last < _unknownKidRefreshInterval)
            {
                return;
            }

            _lastUnknownKidRefresh = now;
            try
            {
                await LoadAsync(cancel);
            }
            catch (Exception ex) when (!cancel.IsCancellationRequested)
            {
                // Keep serving the cached keys; the next window retries. An HTTP timeout lands here too.
                LogRefreshFailed(_logger, ex);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed.IsCancellationRequested)
        {
            return;
        }

        _disposed.Cancel();
        _disposed.Dispose();
    }

    // Single flight: callers that queued behind a failed first load fail with it instead of fetching again.
    private async Task<OpenIdConnectConfiguration> LoadFirstAsync(CancellationToken cancel)
    {
        var attemptsSeen = Volatile.Read(ref _loadAttempts);
        await _gate.WaitAsync(cancel);
        try
        {
            if (Volatile.Read(ref _snapshot) is { } loaded)
            {
                return loaded.Configuration;
            }

            if (_loadAttempts != attemptsSeen)
            {
                throw new InvalidOperationException("The signing keys could not be loaded from the issuer.");
            }

            return await LoadAsync(cancel);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void StartBackgroundRefresh()
    {
        if (Interlocked.CompareExchange(ref _backgroundRefreshRunning, 1, 0) != 0)
        {
            return;
        }

        Volatile.Write(ref _backgroundRefresh, Task.Run(RefreshInBackgroundAsync));
    }

    private async Task RefreshInBackgroundAsync()
    {
        try
        {
            var cancel = _disposed.Token;
            await _gate.WaitAsync(cancel);
            try
            {
                var current = Volatile.Read(ref _snapshot);
                if (current is null || _timeProvider.GetUtcNow() < current.RefreshDueAt)
                {
                    return; // another load already ran
                }

                try
                {
                    await LoadAsync(cancel);
                }
                catch (Exception ex) when (!cancel.IsCancellationRequested)
                {
                    // Last-known-good: keep the cached keys and retry after the backoff.
                    LogRefreshFailed(_logger, ex);
                    Volatile.Write(ref _snapshot, current with { RefreshDueAt = _timeProvider.GetUtcNow() + _failureBackoff });
                }
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // Disposed while waiting.
        }
        catch (ObjectDisposedException)
        {
            // Disposed while waiting.
        }
        finally
        {
            Volatile.Write(ref _backgroundRefreshRunning, 0);
        }
    }

    // Callers hold the gate.
    private async Task<OpenIdConnectConfiguration> LoadAsync(CancellationToken cancel)
    {
        Interlocked.Increment(ref _loadAttempts);
        var configuration = await _retriever.GetConfigurationAsync(_jwksUrl, _documentRetriever, cancel);
        Volatile.Write(ref _snapshot, new Snapshot(configuration, _timeProvider.GetUtcNow() + _automaticRefreshInterval));
        return configuration;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reloading the issuer's signing keys failed; the cached keys stay in use")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);

    private sealed record Snapshot(OpenIdConnectConfiguration Configuration, DateTimeOffset RefreshDueAt);
}
