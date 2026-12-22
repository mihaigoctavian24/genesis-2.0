using System.Globalization;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Spaces.Public;

namespace Genesis.Api.Modules.Exchange.Application.Handlers;

/// <summary>The string-to-value steps that row handlers share; they check the shape of a cell, never a domain rule.</summary>
internal static partial class CellParsing
{
    /// <summary>The text of a required cell, or null with a <c>validation.failed</c> issue added.</summary>
    public static string? Required(ImportRow row, string column, List<RowIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(issues);

        var value = row[column];
        if (value is null)
        {
            issues.Add(new RowIssue(column, ImportSeverity.Error, ErrorCodes.ValidationFailed, "The value is required."));
        }

        return value;
    }

    /// <summary>The whole number in an optional cell; null when the cell is empty or, with an issue added, not a whole number.</summary>
    public static int? OptionalInteger(ImportRow row, string column, List<RowIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(issues);

        var value = row[column];
        if (value is null)
        {
            return null;
        }

        if (int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        issues.Add(new RowIssue(
            column,
            ImportSeverity.Error,
            ErrorCodes.ExchangeImportNotAnInteger,
            $"'{value}' is not a whole number.",
            Value: value));
        return null;
    }

    /// <summary>The whole number in a required cell; null with an issue added when it is empty or not a whole number.</summary>
    public static int? RequiredInteger(ImportRow row, string column, List<RowIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(issues);

        return row[column] is null ? RequiredMissing(column, issues) : OptionalInteger(row, column, issues);
    }

    /// <summary>The refusal of a Spaces operation as row issues, each under the template column its field belongs to.</summary>
    public static IReadOnlyList<RowIssue> FromSpaces(SpacesFailure failure, Func<string, string?> columnOf)
    {
        ArgumentNullException.ThrowIfNull(failure);
        ArgumentNullException.ThrowIfNull(columnOf);

        if (failure.Errors is not { Count: > 0 } errors)
        {
            return [new RowIssue(null, ImportSeverity.Error, failure.Code, failure.Detail)];
        }

        var issues = new List<RowIssue>();
        foreach (var (field, messages) in errors)
        {
            var column = columnOf(field);
            foreach (var message in messages)
            {
                var suggestion = Suggestion().Match(message) is { Success: true } match ? match.Groups[1].Value : null;
                issues.Add(new RowIssue(column, ImportSeverity.Error, failure.Code, message, suggestion));
            }
        }

        return issues;
    }

    private static int? RequiredMissing(string column, List<RowIssue> issues)
    {
        issues.Add(new RowIssue(column, ImportSeverity.Error, ErrorCodes.ValidationFailed, "The value is required."));
        return null;
    }

    [GeneratedRegex(@"Did you mean: (.+?)\?")]
    private static partial Regex Suggestion();
}
