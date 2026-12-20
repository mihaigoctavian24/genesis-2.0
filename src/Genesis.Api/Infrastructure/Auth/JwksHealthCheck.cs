using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Readiness: the API can validate tokens only once the issuer's signing keys are loaded. The check loads them
/// if needed (the same single-flight first load as a request) and afterwards reads the cached, last-known-good set.
/// </summary>
internal sealed class JwksHealthCheck(IOptionsMonitor<JwtBearerOptions> bearerOptions) : IHealthCheck
{
    public const string Name = "jwks";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var manager = bearerOptions.Get(JwtBearerDefaults.AuthenticationScheme).ConfigurationManager;
        if (manager is null)
        {
            return HealthCheckResult.Unhealthy("No key-set manager is configured.");
        }

        try
        {
            var configuration = await manager.GetConfigurationAsync(cancellationToken);
            return configuration.SigningKeys.Count > 0
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("The issuer publishes no signing keys.");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("The issuer's signing keys could not be loaded.", ex);
        }
    }
}
