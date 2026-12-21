using System.Text.RegularExpressions;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The upper-case code of a faculty or a department: a capital, then up to 15 capitals, digits or underscores.</summary>
internal static partial class UpperCode
{
    /// <summary>Whether <paramref name="code"/> is a code the tables accept.</summary>
    public static bool IsValid(string code) => Pattern().IsMatch(code);

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,15}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
