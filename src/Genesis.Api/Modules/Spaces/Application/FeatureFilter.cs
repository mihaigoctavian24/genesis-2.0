using System.Globalization;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Public;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>The outcome of reading the <c>feature</c> expressions of a room search.</summary>
/// <param name="Clauses">The typed conditions, in the order given; meaningful only when <see cref="Failure"/> is null.</param>
/// <param name="Failure">The first expression that is not valid, as a 400 problem; null when every expression is.</param>
internal sealed record FeatureFilterResult(IReadOnlyList<FeatureClause> Clauses, SpacesFailure? Failure)
{
    public bool IsValid => Failure is null;
}

/// <summary>
/// The grammar of the <c>feature</c> query parameter (P09 §1.5): <c>key</c> (a boolean feature is true), <c>key&gt;=n</c>,
/// <c>key&lt;=n</c> and <c>key=n</c> (a counted feature), <c>key:value</c> (an enum or text feature). A pure parser: it knows
/// the catalog but no database, and what it returns is already safe to hand to SQL as parameters.
/// </summary>
internal static partial class FeatureFilter
{
    /// <summary>The most expressions one request may carry.</summary>
    public const int MaxExpressions = 16;

    /// <summary>The largest number a counted-feature expression may name.</summary>
    public const int MaxNumber = 100_000;

    private const int MaxValueLength = 200;
    private const int MaxEchoLength = 60;

    /// <summary>
    /// Reads <paramref name="expressions"/> against <paramref name="catalog"/>. A key outside the catalog is
    /// <c>spaces.room.unknown_feature</c> with the closest keys as suggestions; any other expression that does not parse, names a
    /// feature that cannot be filtered, or does not fit the feature's type is <c>request.malformed</c>. Both answer 400.
    /// </summary>
    public static FeatureFilterResult Parse(IReadOnlyList<string> expressions, IReadOnlyDictionary<string, FeatureDefinition> catalog)
    {
        ArgumentNullException.ThrowIfNull(expressions);
        ArgumentNullException.ThrowIfNull(catalog);

        if (expressions.Count > MaxExpressions)
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"A search takes at most {MaxExpressions} feature expressions."));
        }

        var clauses = new List<FeatureClause>(expressions.Count);
        foreach (var expression in expressions)
        {
            var parsed = ParseOne(expression ?? string.Empty, catalog);
            if (parsed.Failure is not null)
            {
                return parsed;
            }

            clauses.Add(parsed.Clauses[0]);
        }

        return new FeatureFilterResult(clauses, null);
    }

    private static FeatureFilterResult ParseOne(string expression, IReadOnlyDictionary<string, FeatureDefinition> catalog)
    {
        var match = ExpressionPattern().Match(expression);
        if (!match.Success)
        {
            return Malformed(expression, "Use key, key>=n, key<=n, key=n or key:value, with a key of lowercase letters, digits and underscores.");
        }

        var key = match.Groups["key"].Value;
        if (!catalog.TryGetValue(key, out var definition))
        {
            var suggestions = RoomFeatureValidator.Suggest(key, catalog.Keys);
            var hint = suggestions.Count == 0 ? string.Empty : " Did you mean: " + string.Join(", ", suggestions) + "?";
            return new FeatureFilterResult(
                [],
                new SpacesFailure(
                    StatusCodes.Status400BadRequest,
                    ErrorCodes.SpacesRoomUnknownFeature,
                    $"The room feature '{key}' is not in the catalog.{hint}",
                    new Dictionary<string, string[]> { ["feature"] = [$"The room feature '{key}' is not in the catalog.{hint}"] }));
        }

        if (!definition.IsFilterable)
        {
            return Malformed(expression, $"The feature '{key}' cannot be used as a filter.");
        }

        if (!match.Groups["op"].Success)
        {
            return definition.ValueType == FeatureTypes.Boolean
                ? Ok(new FeatureClause(key, FeatureComparison.IsTrue))
                : Malformed(expression, $"'{key}' is not a boolean feature; compare it with >=, <=, = or :.");
        }

        var op = match.Groups["op"].Value;
        var operand = match.Groups["value"].Value;
        return op == ":" ? ParseValue(expression, definition, operand) : ParseNumber(expression, definition, op, operand);
    }

    private static FeatureFilterResult ParseNumber(string expression, FeatureDefinition definition, string op, string operand)
    {
        if (definition.ValueType != FeatureTypes.Integer)
        {
            return Malformed(expression, $"'{definition.Key}' is not a counted feature; use {definition.Key}:value or just {definition.Key}.");
        }

        if (!int.TryParse(operand, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number > MaxNumber)
        {
            return Malformed(expression, string.Create(CultureInfo.InvariantCulture, $"The number is a whole number from 0 to {MaxNumber}."));
        }

        var comparison = op switch
        {
            ">=" => FeatureComparison.AtLeast,
            "<=" => FeatureComparison.AtMost,
            _ => FeatureComparison.NumberEquals,
        };
        return Ok(new FeatureClause(definition.Key, comparison, Number: number));
    }

    private static FeatureFilterResult ParseValue(string expression, FeatureDefinition definition, string operand)
    {
        switch (definition.ValueType)
        {
            case FeatureTypes.Enum:
                return definition.Options.Contains(operand, StringComparer.Ordinal)
                    ? Ok(new FeatureClause(definition.Key, FeatureComparison.ValueEquals, Value: operand))
                    : Malformed(expression, "The value must be one of: " + string.Join(", ", definition.Options) + ".");
            case FeatureTypes.Text:
                return operand.Length <= MaxValueLength && !operand.Any(char.IsControl)
                    ? Ok(new FeatureClause(definition.Key, FeatureComparison.ValueEquals, Value: operand))
                    : Malformed(expression, string.Create(CultureInfo.InvariantCulture, $"The value is text of 1 to {MaxValueLength} characters without control characters."));
            default:
                return Malformed(expression, $"'{definition.Key}' is not an enum or text feature; use >=, <=, = or no operator.");
        }
    }

    private static FeatureFilterResult Ok(FeatureClause clause) => new([clause], null);

    private static FeatureFilterResult Fail(string detail) =>
        new([], new SpacesFailure(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, detail, new Dictionary<string, string[]> { ["feature"] = [detail] }));

    private static FeatureFilterResult Malformed(string expression, string reason)
    {
        var shown = new string([.. expression.Take(MaxEchoLength).Select(c => char.IsControl(c) ? '?' : c)]);
        return Fail($"The feature filter '{shown}' is not valid. {reason}");
    }

    [GeneratedRegex(@"^(?<key>[a-z][a-z0-9_]{0,49})(?:(?<op>>=|<=|=|:)(?<value>[^\r\n]+))?\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex ExpressionPattern();
}
