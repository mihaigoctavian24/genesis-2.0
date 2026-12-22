namespace Genesis.Api.Modules.Exchange.Templates;

/// <summary>
/// The guard against formula injection (OWASP "CSV injection") for every file the API writes for a spreadsheet: a text that starts
/// with <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, a tab or a carriage return could be taken for a formula when the file is opened or
/// edited. Imported text is stored as it was typed; the neutralising happens when a file is written, here.
/// </summary>
internal static class SpreadsheetText
{
    /// <summary>Whether a spreadsheet could read <paramref name="value"/> as a formula.</summary>
    public static bool LooksLikeFormula(string? value) =>
        value is { Length: > 0 } && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r';

    /// <summary>The value for a text (CSV) export: a value that looks like a formula is prefixed with an apostrophe.</summary>
    public static string ForCsv(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return LooksLikeFormula(value) ? "'" + value : value;
    }
}
