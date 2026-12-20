using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Caches the issuer's signing keys and reloads them, awaited, when a token names an unknown <c>kid</c>.
/// Unknown-kid reloads are rate limited so forged kids cannot turn the API into a JWKS hammer.
/// </summary>
public sealed class JwksConfigurationManager(
    string jwksUrl,
    IConfigurationRetriever<OpenIdConnectConfiguration> retriever,
    IDocumentRetriever documentRetriever,
    TimeSpan automaticRefreshInterval,
    TimeSpan unknownKidRefreshInterval,
    TimeProvider timeProvider) : IConfigurationManager<OpenIdConnectConfiguration>, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private OpenIdConnectConfiguration? _configuration;
    private DateTimeOffset _loadedAt;
    private DateTimeOffset? _lastUnknownKidRefresh;

    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(CancellationToken cancel)
    {
        var current = _configuration;
        if (current is not null && timeProvider.GetUtcNow() - _loadedAt < automaticRefreshInterval)
        {
            return current;
        }

        await _gate.WaitAsync(cancel);
        try
        {
            if (_configuration is null || timeProvider.GetUtcNow() - _loadedAt >= automaticRefreshInterval)
            {
                await LoadAsync(cancel);
            }

            return _configuration!;
        }
        finally
        {
            _gate.Release();
        }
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
            var now = timeProvider.GetUtcNow();
            if (_lastUnknownKidRefresh is { } last && now - last < unknownKidRefreshInterval)
            {
                return;
            }

            _lastUnknownKidRefresh = now;
            try
            {
                await LoadAsync(cancel);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Keep serving the cached keys; the next window retries.
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task LoadAsync(CancellationToken cancel)
    {
        _configuration = await retriever.GetConfigurationAsync(jwksUrl, documentRetriever, cancel);
        _loadedAt = timeProvider.GetUtcNow();
    }
}
