using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Infrastructure.Http;

/// <summary>The web origins allowed to call the API, bound from <c>Cors</c>.</summary>
public sealed class CorsSettings
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = [];
}

public static class CorsSetup
{
    public const string PolicyName = "genesis-web";

    /// <summary>
    /// Allows exactly the configured web origins: no wildcard and no credentials (cookies are not used, tokens travel in the
    /// Authorization header). The browser SignalR client sends <c>X-Requested-With</c> and <c>X-SignalR-User-Agent</c> on
    /// negotiate, so both are allowed; it also asks for credentials by default, so the web client must build its hub
    /// connection with <c>withCredentials: false</c> (see <see cref="Realtime.RealtimeSetup.HubPath"/>).
    /// </summary>
    public static WebApplicationBuilder AddGenesisCors(this WebApplicationBuilder builder)
    {
        // Bound lazily (configuration sources added after the builder is created are honoured) and validated
        // at startup, so a bad origin refuses the start instead of failing every browser request.
        var settings = builder.Services.AddOptions<CorsSettings>().BindConfiguration(CorsSettings.SectionName);
        if (!ServiceDefaultsExtensions.IsOpenApiDocumentGeneration)
        {
            settings.ValidateOnStart();
            builder.Services.AddSingleton<IValidateOptions<CorsSettings>, CorsSettingsValidator>();
        }

        builder.Services.AddOptions<CorsOptions>().Configure<IOptions<CorsSettings>>((options, cors) =>
        {
            var origins = cors.Value.AllowedOrigins;

            void Configure(CorsPolicyBuilder policy) => policy
                .WithOrigins([.. origins.Select(o => o.TrimEnd('/'))])
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                .WithHeaders("Authorization", "Content-Type", "If-Match", "Idempotency-Key", "X-Requested-With", "X-SignalR-User-Agent")
                .WithExposedHeaders("ETag", "Retry-After", "Location", "Idempotent-Replayed", CorrelationIdMiddleware.HeaderName);

            options.AddPolicy(PolicyName, Configure);
            options.AddDefaultPolicy(Configure);
        });
        builder.Services.AddCors();

        return builder;
    }
}

/// <summary>Each origin must be an exact <c>https://host[:port]</c> (plain <c>http</c> only in Development).</summary>
internal sealed class CorsSettingsValidator(IHostEnvironment environment) : IValidateOptions<CorsSettings>
{
    public ValidateOptionsResult Validate(string? name, CorsSettings options)
    {
        var failures = options.AllowedOrigins
            .Where(origin => !IsExactOrigin(origin))
            .Select(origin => $"Cors:AllowedOrigins must list exact origins such as https://app.example, found '{origin}'.")
            .ToList();

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private bool IsExactOrigin(string origin)
    {
        if (string.IsNullOrWhiteSpace(origin)
            || origin.Contains('*', StringComparison.Ordinal)
            || origin.Contains('?', StringComparison.Ordinal)
            || origin.Contains('#', StringComparison.Ordinal)
            || !Uri.TryCreate(origin, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var schemeAllowed = uri.Scheme == Uri.UriSchemeHttps
            || (uri.Scheme == Uri.UriSchemeHttp && environment.IsDevelopment());

        return schemeAllowed
            && uri.AbsolutePath == "/"
            && string.IsNullOrEmpty(uri.UserInfo);
    }
}
