using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Api.Modules.Identity.Application;

namespace Genesis.Api.Modules.Identity.Endpoints;

/// <summary>
/// The identity provider's <c>before-user-created</c> HTTP hook: it runs before an account is created at the provider and
/// refuses e-mail addresses outside the institution's domains (ADR-0017 §2). It decides on the domain alone, never on
/// invitations or on whether an account exists, so it cannot be used to probe accounts.
/// </summary>
internal static partial class AuthHookEndpoints
{
    public const string Route = "/api/v1/auth/hooks/before-user-created";
    public const string EndpointName = "authBeforeUserCreatedHook";

    private const int MaxBodyBytes = 32 * 1024;
    private const string Json = "application/json";

    public static IEndpointRouteBuilder MapAuthHook(this IEndpointRouteBuilder app)
    {
        app.MapPost(Route, HandleAsync)
            .WithName(EndpointName)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitSetup.Hook)
            .ExcludeFromDescription();
        return app;
    }

    private static async Task<IResult> HandleAsync(
        HttpRequest request,
        StandardWebhookVerifier verifier,
        IServiceProvider services,
        ILoggerFactory loggers,
        CancellationToken ct)
    {
        var logger = loggers.CreateLogger("Genesis.Api.Identity.AuthHook");

        // Fail closed: without a secret nobody can prove a call comes from the identity provider.
        if (!verifier.IsConfigured)
        {
            LogNotConfigured(logger);
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        var body = await ReadBodyAsync(request, ct);
        if (body is null)
        {
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        if (!verifier.IsValid(request.Headers, body))
        {
            LogBadSignature(logger);
            return Results.StatusCode(StatusCodes.Status401Unauthorized);
        }

        // The provider turns any non-200 answer into a generic 500 and drops the message, so every decision, a refusal
        // included, is a 200 with a JSON body.
        // Resolved only now: a host without a database has no institution (and no InstitutionDomains), and the earlier
        // refusals must not need one. Without it every sign-up is refused, still with a 200 JSON refusal.
        var domains = services.GetService<InstitutionDomains>() is { } institution ? await institution.AllowedAsync(ct) : [];
        var domain = EmailDomainOf(body);
        if (domain is not null && domains.Contains(domain, StringComparer.Ordinal))
        {
            LogDecision(logger, "allowed");
            return Results.Content("{}", Json);
        }

        LogDecision(logger, "refused");
        return Results.Content(Rejection(domains), Json);
    }

    /// <summary>The raw body, or null when it is larger than the cap; the cap is enforced while reading, not only from the header.</summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > MaxBodyBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    /// <summary>The lower-cased domain of <c>user.email</c>, or null when the address is missing, empty or malformed.</summary>
    private static string? EmailDomainOf(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("user", out var user)
                && user.ValueKind == JsonValueKind.Object
                && user.TryGetProperty("email", out var email)
                && email.ValueKind == JsonValueKind.String
                && email.GetString() is { } address)
            {
                return EmailDomains.DomainOf(EmailDomains.Normalize(address));
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string Rejection(IReadOnlyList<string> domains)
    {
        var listed = domains.Count switch
        {
            0 => string.Empty,
            1 => $" (@{domains[0]})",
            _ => $" (@{string.Join(", @", domains.Take(domains.Count - 1))} sau @{domains[^1]})",
        };
        var message = $"Folosește adresa ta de email a universității{listed}.";
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["error"] = new Dictionary<string, object> { ["http_code"] = 400, ["message"] = message },
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The before-user-created hook has no secret configured and refuses every call")]
    private static partial void LogNotConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The before-user-created hook refused a call with a missing or invalid signature")]
    private static partial void LogBadSignature(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "The before-user-created hook {Outcome} a sign-up")]
    private static partial void LogDecision(ILogger logger, string outcome);
}
