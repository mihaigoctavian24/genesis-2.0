using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>Adds endpoints that exist only in tests, to exercise error handling and logging.</summary>
internal sealed partial class TestEndpointsStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app);
        app.UseEndpoints(endpoints =>
        {
            // Any authenticated caller; hosts without a database cannot serve /me, which reads the account.
            endpoints.MapGet("/api/v1/__test/whoami", (System.Security.Claims.ClaimsPrincipal user) =>
                Results.Ok(new { id = user.FindFirst("sub")?.Value })).RequireAuthorization();

            endpoints.MapGet("/api/v1/__test/throw", (Func<IResult>)(() =>
                throw new InvalidOperationException("secret internal failure detail"))).RequireAuthorization();

            endpoints.MapGet("/api/v1/__test/throw-json", (Func<IResult>)(() =>
                throw new System.Text.Json.JsonException("stored payload is corrupt"))).RequireAuthorization();

            endpoints.MapPost("/api/v1/__test/echo", (EchoBody body) => Results.Ok(body)).RequireAuthorization();

            // The in-memory test server has no request body size limit; Kestrel signals an oversized body with exactly this exception.
            endpoints.MapPost("/api/v1/__test/too-large", (Func<IResult>)(() =>
                throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge))).RequireAuthorization();

            endpoints.MapGet("/api/v1/__test/log", (ILogger<TestEndpointsStartupFilter> logger) =>
            {
                LogTestRecord(logger);
                return Results.NoContent();
            }).RequireAuthorization();
        });
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "test log record")]
    private static partial void LogTestRecord(ILogger logger);

    internal sealed record EchoBody(string Name);
}
