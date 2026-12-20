namespace Genesis.Api.Infrastructure.Http;

/// <summary>Carries the request correlation id.</summary>
internal static class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";
}
