namespace Genesis.Api.Infrastructure.ProblemDetails;

/// <summary>Stable, machine-readable error codes carried in the <c>code</c> member of problem responses.</summary>
public static class ErrorCodes
{
    public const string Unauthenticated = "auth.unauthenticated";

    public const string Forbidden = "auth.forbidden";
}
