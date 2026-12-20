using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;

namespace Genesis.Api.Infrastructure.Http;

/// <summary>
/// The API is called from the internet, so an inbound W3C <c>traceparent</c>, <c>tracestate</c> or <c>baggage</c>
/// is not trusted: every request starts its own trace, and the trace id (which is also <c>X-Correlation-Id</c>
/// and the problem <c>traceId</c>) is never chosen by the caller. Outbound calls still propagate the context.
/// </summary>
public static class UntrustedTraceContext
{
    public static WebApplicationBuilder IgnoreInboundTraceContext(this WebApplicationBuilder builder)
    {
        // The hosting layer extracts the parent context through the DistributedContextPropagator in DI.
        builder.Services.RemoveAll<DistributedContextPropagator>();
        builder.Services.AddSingleton<DistributedContextPropagator>(new OutboundOnlyPropagator());

        // The OpenTelemetry ASP.NET Core instrumentation re-extracts with its own propagator unless it is the plain
        // W3C trace-context one, which leaves the extraction to the hosting layer above.
        Sdk.SetDefaultTextMapPropagator(new TraceContextPropagator());

        return builder;
    }

    private sealed class OutboundOnlyPropagator : DistributedContextPropagator
    {
        private static readonly DistributedContextPropagator Outbound = CreateDefaultPropagator();

        public override IReadOnlyCollection<string> Fields => Outbound.Fields;

        public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter) =>
            Outbound.Inject(activity, carrier, setter);

        public override void ExtractTraceIdAndState(
            object? carrier,
            PropagatorGetterCallback? getter,
            out string? traceId,
            out string? traceState)
        {
            traceId = null;
            traceState = null;
        }

        public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier, PropagatorGetterCallback? getter) =>
            null;
    }
}
