using System.Text.Json;

namespace Genesis.Contracts.Academic;

/// <summary>Something a secretariat should look at in data the API accepted: it is a hint, never a refusal.</summary>
/// <param name="Code">Stable code, for example <c>academic.section.capacity_exceeded</c>.</param>
/// <param name="Message">A short explanation in English; interfaces show their own text for the code.</param>
/// <param name="Data">The values the warning is about, a JSON object whose members depend on the code.</param>
public sealed record WarningDto(string Code, string? Message, JsonElement Data);
