using System.Diagnostics;
using Serilog.Context;

namespace Genesis.Api.Infrastructure.Http;

/// <summary>
/// Exposes the W3C trace id of the request as <c>X-Correlation-Id</c>, so a response, its problem body and
/// its log records share one id. The trace id is never client-controlled: an inbound <c>traceparent</c> is ignored
/// (see <see cref="UntrustedTraceContext"/>, and Caddy strips it at the edge), and an inbound <c>X-Correlation-Id</c>
/// only appears in logs as <c>ClientCorrelationId</c> after it passes a length and character check.
/// Request headers (Authorization included) are never logged.
/// </summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";

    private const int MaxClientIdLength = 64;

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(static state =>
        {
            var http = (HttpContext)state;
            http.Response.Headers[HeaderName] = Activity.Current?.TraceId.ToHexString() ?? http.TraceIdentifier;
            return Task.CompletedTask;
        }, context);

        var inbound = context.Request.Headers[HeaderName].ToString();
        if (!IsAcceptableClientId(inbound))
        {
            return next(context);
        }

        return InvokeWithClientIdAsync(context, inbound);
    }

    private async Task InvokeWithClientIdAsync(HttpContext context, string clientId)
    {
        using (LogContext.PushProperty("ClientCorrelationId", clientId))
        {
            await next(context);
        }
    }

    private static bool IsAcceptableClientId(string value) =>
        value.Length is > 0 and <= MaxClientIdLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}

public static class CorrelationIdMiddlewareExtensions
{
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>();
}
