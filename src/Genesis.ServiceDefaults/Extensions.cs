using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;
using Serilog.Sinks.OpenTelemetry;

namespace Microsoft.Extensions.Hosting;

/// <summary>Cross-cutting host defaults shared by the API and the worker: telemetry, logging, service discovery and health.</summary>
public static class ServiceDefaultsExtensions
{
    private const string OtlpEndpointVariable = "OTEL_EXPORTER_OTLP_ENDPOINT";
    private const string LiveTag = "live";

    /// <summary>
    /// True while the build generates the OpenAPI document: the tooling starts the entry point under
    /// the <c>GetDocument.Insider</c> assembly, and hosts must not export telemetry or validate options then.
    /// </summary>
    public static bool IsOpenApiDocumentGeneration { get; } =
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureLogging();
        builder.ConfigureOpenTelemetry();

        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), [LiveTag]);

        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();
            http.AddServiceDiscovery();
        });

        return builder;
    }

    /// <summary>
    /// Maps <c>/health/live</c> (process only) and <c>/health/ready</c> (every check); both are anonymous in every
    /// environment and are reachable from the internet, so they answer with the overall status word only: no
    /// component names, descriptions or exceptions.
    /// </summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(LiveTag),
            ResponseWriter = WriteStatusOnly,
        }).WithName("healthLive").AllowAnonymous();

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            ResponseWriter = WriteStatusOnly,
        }).WithName("healthReady").AllowAnonymous();

        return app;
    }

    private static Task WriteStatusOnly(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "text/plain";
        context.Response.Headers.CacheControl = "no-store";
        return context.Response.WriteAsync(report.Status.ToString());
    }

    private static string? OtlpEndpoint<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var endpoint = builder.Configuration[OtlpEndpointVariable];
        return string.IsNullOrWhiteSpace(endpoint) ? null : endpoint;
    }

    private static void ConfigureLogging<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var endpoint = builder.OtlpEndpoint();
        var protocol = builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"];
        var serviceName = builder.Configuration["OTEL_SERVICE_NAME"] ?? builder.Environment.ApplicationName;

        builder.Services.AddSerilog((_, logger) =>
        {
            logger
                .ReadFrom.Configuration(builder.Configuration)
                .Enrich.FromLogContext();

            // The console stays on even with a collector: `docker logs` keeps working and nothing is lost while it is down.
            logger.WriteTo.Console(new RenderedCompactJsonFormatter());
            if (endpoint is null)
            {
                return;
            }

            // The sink also reads OTEL_EXPORTER_OTLP_HEADERS and appends /v1/logs for http/protobuf itself
            // (checked against Serilog.Sinks.OpenTelemetry 4.3.1).
            logger.WriteTo.OpenTelemetry(options =>
            {
                options.Endpoint = endpoint;
                options.Protocol = string.Equals(protocol, "http/protobuf", StringComparison.OrdinalIgnoreCase)
                    ? OtlpProtocol.HttpProtobuf
                    : OtlpProtocol.Grpc;
                options.ResourceAttributes = new Dictionary<string, object>
                {
                    ["service.name"] = serviceName,
                };
            });
        });
    }

    private static void ConfigureOpenTelemetry<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var telemetry = builder.Services.AddOpenTelemetry();

        telemetry.WithTracing(tracing => tracing
            .AddSource("Genesis.*")
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation());

        telemetry.WithMetrics(metrics => metrics
            .AddMeter("Genesis.*")
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation());

        if (builder.OtlpEndpoint() is not null)
        {
            telemetry.WithTracing(tracing => tracing.AddOtlpExporter());
            telemetry.WithMetrics(metrics => metrics.AddOtlpExporter());
        }
    }
}
