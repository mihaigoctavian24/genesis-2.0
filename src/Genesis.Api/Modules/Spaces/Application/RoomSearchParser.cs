using System.Globalization;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Public;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// Checks the raw parameters of a room search and turns them into <see cref="RoomSearchCriteria"/> (D-08): a value out of range,
/// a type or sort that does not exist, a cursor that was not issued for the sort, or a feature expression that is not valid
/// is a 400 before anything reaches the cache or SQL.
/// </summary>
internal static partial class RoomSearchParser
{
    private const int MaxTokens = 50;
    private const int MaxTextLength = 100;

    /// <summary>The criteria for <paramref name="query"/>, or the 400 that names what is wrong.</summary>
    public static SpacesResult<RoomSearchCriteria> Parse(RoomSearchQuery query, IReadOnlyDictionary<string, FeatureDefinition> catalog)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(catalog);

        var errors = new Dictionary<string, string[]>();
        var (ids, codes) = Buildings(query.Building, errors);
        var types = Types(query.Type, errors);
        var floor = Range(query.Floor, "floor", SpacesValidation.MinFloor, SpacesValidation.MaxFloor, errors);
        var minimum = Range(query.MinCapacity, "minCapacity", 1, SpacesValidation.MaxCapacity, errors);
        var limit = Range(query.Limit, "limit", 1, PageCursor.MaxLimit, errors) ?? PageCursor.DefaultLimit;
        var text = Text(query.Q, errors);
        var purpose = Purpose(query.Purpose, errors);
        var sort = Sort(query.Sort, minimum is not null, errors);

        string? cursor = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            if (PageCursor.TryDecodeKeys(query.Cursor, out var keys) && RoomOrder.IsCursorOf(sort, keys))
            {
                cursor = query.Cursor;
            }
            else
            {
                errors["cursor"] = ["The cursor was not issued for this search."];
            }
        }

        if (errors.Count > 0)
        {
            return SpacesResult.Failed<RoomSearchCriteria>(
                StatusCodes.Status400BadRequest,
                ErrorCodes.MalformedRequest,
                "The room search is not valid.",
                errors);
        }

        var features = FeatureFilter.Parse(query.Feature ?? [], catalog);
        if (features.Failure is not null)
        {
            return SpacesResult.Failed<RoomSearchCriteria>(features.Failure);
        }

        return SpacesResult.Success(new RoomSearchCriteria
        {
            BuildingIds = ids,
            BuildingCodes = codes,
            Floor = floor,
            MinCapacity = minimum,
            Types = types,
            Features = features.Clauses,
            Text = text,
            Active = query.Active,
            Purpose = purpose,
            IncludeVirtual = query.IncludeVirtual ?? false,
            Sort = sort,
            Cursor = cursor,
            Limit = limit,
        });
    }

    /// <summary>The 400 for a cursor that is not one of the search's sort.</summary>
    public static SpacesResult<RoomSearchPage> BadCursor() =>
        SpacesResult.Failed<RoomSearchPage>(
            StatusCodes.Status400BadRequest,
            ErrorCodes.MalformedRequest,
            "The room search is not valid.",
            new Dictionary<string, string[]> { ["cursor"] = ["The cursor was not issued for this search."] });

    private static (Guid[] Ids, string[] Codes) Buildings(IReadOnlyList<string>? values, Dictionary<string, string[]> errors)
    {
        var ids = new List<Guid>();
        var codes = new List<string>();
        if (values is { Count: > MaxTokens })
        {
            errors["building"] = [string.Create(CultureInfo.InvariantCulture, $"A search names at most {MaxTokens} buildings.")];
            return ([], []);
        }

        foreach (var token in (values ?? []).Select(v => v?.Trim() ?? string.Empty))
        {
            if (Guid.TryParseExact(token, "D", out var id))
            {
                ids.Add(id);
            }
            else if (BuildingCodePattern().IsMatch(token))
            {
                codes.Add(token);
            }
            else
            {
                errors["building"] = ["A building is its identifier or its code (capital letters, digits, - and _, up to 16)."];
                return ([], []);
            }
        }

        return ([.. ids.Distinct()], [.. codes.Distinct(StringComparer.Ordinal)]);
    }

    private static string[] Types(IReadOnlyList<string>? values, Dictionary<string, string[]> errors)
    {
        var types = (values ?? []).Select(v => v?.Trim() ?? string.Empty).Distinct(StringComparer.Ordinal).ToArray();
        if (types.Any(type => !RoomTypes.All.Contains(type)) || types.Length > RoomTypes.All.Count)
        {
            errors["type"] = ["The type must be one of: " + string.Join(", ", RoomTypes.All) + "."];
            return [];
        }

        return types;
    }

    private static int? Range(int? value, string field, int min, int max, Dictionary<string, string[]> errors)
    {
        if (value is { } number && (number < min || number > max))
        {
            errors[field] = [string.Create(CultureInfo.InvariantCulture, $"Use a value between {min} and {max}.")];
            return null;
        }

        return value;
    }

    private static string? Text(string? value, Dictionary<string, string[]> errors)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > MaxTextLength || trimmed.Any(char.IsControl))
        {
            errors["q"] = [string.Create(CultureInfo.InvariantCulture, $"Search for up to {MaxTextLength} characters, without control characters.")];
            return null;
        }

        return trimmed;
    }

    private static RoomPurpose Purpose(string? value, Dictionary<string, string[]> errors)
    {
        switch (value)
        {
            case null or "" or "planning":
                return RoomPurpose.Planning;
            case "events":
                return RoomPurpose.Events;
            case "all":
                return RoomPurpose.All;
            default:
                errors["purpose"] = ["The purpose is planning, events or all."];
                return RoomPurpose.Planning;
        }
    }

    private static RoomSort Sort(string? value, bool hasMinimum, Dictionary<string, string[]> errors)
    {
        switch (value)
        {
            case null or "":
                return hasMinimum ? RoomSort.CapacityFit : RoomSort.Number;
            case "capacityFit":
                return RoomSort.CapacityFit;
            case "number":
                return RoomSort.Number;
            case "name":
                return RoomSort.Name;
            default:
                errors["sort"] = ["The sort is capacityFit, number or name."];
                return RoomSort.Number;
        }
    }

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9_-]{0,15}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex BuildingCodePattern();
}
