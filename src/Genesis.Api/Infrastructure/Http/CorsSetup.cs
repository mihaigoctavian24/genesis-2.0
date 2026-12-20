using Microsoft.AspNetCore.Cors.Infrastructure;

namespace Genesis.Api.Infrastructure.Http;

public static class CorsSetup
{
    public const string PolicyName = "genesis-web";

    private const string SectionName = "Cors:AllowedOrigins";

    /// <summary>Allows exactly the configured web origins: no wildcard and no credentials (cookies are not used, tokens travel in the Authorization header).</summary>
    public static WebApplicationBuilder AddGenesisCors(this WebApplicationBuilder builder)
    {
        // Read lazily: configuration sources added after the builder is created must still be honoured.
        builder.Services.AddOptions<CorsOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            var origins = configuration.GetSection(SectionName).Get<string[]>() ?? [];
            foreach (var origin in origins)
            {
                if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/" || origin.Contains('*', StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"{SectionName} must list exact origins such as https://app.example, found '{origin}'.");
                }
            }

            void Configure(CorsPolicyBuilder policy) => policy
                .WithOrigins([.. origins.Select(o => o.TrimEnd('/'))])
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                .WithHeaders("Authorization", "Content-Type", "If-Match", "Idempotency-Key")
                .WithExposedHeaders("ETag", "Retry-After", "Location", CorrelationIdMiddleware.HeaderName);

            options.AddPolicy(PolicyName, Configure);
            options.AddDefaultPolicy(Configure);
        });
        builder.Services.AddCors();

        return builder;
    }
}
