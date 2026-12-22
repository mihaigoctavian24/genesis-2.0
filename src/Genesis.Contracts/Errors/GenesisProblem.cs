using System.Text.Json.Serialization;

namespace Genesis.Contracts.Errors;

/// <summary>
/// The documented shape of every API error (RFC 9457 <c>application/problem+json</c>) with the platform's
/// domain <c>code</c> and the <c>traceId</c> that correlates the response with logs and traces.
/// </summary>
public sealed record GenesisProblem
{
    public string? Type { get; init; }

    public string? Title { get; init; }

    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public int? Status { get; init; }

    public string? Detail { get; init; }

    public string? Instance { get; init; }

    /// <summary>Stable machine-readable error code, for example <c>platform.unexpected</c>.</summary>
    public required string Code { get; init; }

    /// <summary>W3C trace id of the failed request; equals the <c>X-Correlation-Id</c> response header.</summary>
    public required string TraceId { get; init; }

    /// <summary>Field-level validation messages keyed by field path; present on <c>validation.failed</c> problems.</summary>
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    /// <summary>
    /// Named values the message of this problem needs, for example the room or the period it concerns, so the interface can
    /// say "room A101 is taken" and not "the room". Optional: absent when the problem has none. Only domain identifiers
    /// (a row, a column, a room or period code, an interval) go here, never personal data.
    /// </summary>
    [JsonPropertyName("params")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? Params { get; init; }
}
