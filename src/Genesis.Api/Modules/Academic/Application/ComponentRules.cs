using System.Globalization;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Contracts.Academic;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>The component fields after a valid update, ready to write.</summary>
/// <param name="TotalSessions">Sessions each section attends.</param>
/// <param name="SessionMinutes">Length of one session.</param>
/// <param name="AudienceLevel">The level of the group tree the sections are made of.</param>
/// <param name="RoomTypes">The room types the sessions may use.</param>
/// <param name="RecurrencePolicy">One of the <see cref="RecurrencePolicies"/>.</param>
/// <param name="CustomWeekMask">The weeks of the custom policy; null for the other policies.</param>
/// <param name="Parity">One of the <see cref="Parities"/>.</param>
/// <param name="Warnings">What the change accepted but a secretariat should check.</param>
internal sealed record ComponentChange(
    short TotalSessions,
    short SessionMinutes,
    string AudienceLevel,
    string[] RoomTypes,
    string RecurrencePolicy,
    WeekMask? CustomWeekMask,
    string Parity,
    IReadOnlyList<ComponentWarningDto> Warnings);

/// <summary>
/// The rules of a component update (SRS-ACA-06, SRS-ACA-08, SRS-ACA-09, BR-09, BR-10), shared by the endpoint and any import that
/// sets the same fields: ranges, closed lists, a custom mask inside the delivery period, a parity only where a biweekly series
/// can have one. A mask whose weeks differ in number from the sessions is accepted with a warning, not refused.
/// </summary>
internal static class ComponentRules
{
    public const int MinSessions = 1;
    public const int MaxSessions = 126;
    public const int MaxSessionMinutes = 720;

    public static readonly IReadOnlyList<string> AudienceLevels = ["year", "series", "group", "subgroup"];

    public static readonly IReadOnlyList<string> RoomTypes =
        ["amphitheatre", "lecture_room", "seminar", "lab", "computer_lab", "studio", "sport", "virtual"];

    public static readonly IReadOnlyList<string> Policies =
        [RecurrencePolicies.Derived, RecurrencePolicies.Weekly, RecurrencePolicies.Biweekly, RecurrencePolicies.Custom];

    public static readonly IReadOnlyList<string> ParityChoices = [Parities.Free, Parities.Odd, Parities.Even];

    /// <summary>
    /// Applies <paramref name="update"/> to the values <paramref name="current"/> has. Returns the new values, or the field errors
    /// (<paramref name="errors"/> is then not empty). <paramref name="period"/> are the weeks of the offering's delivery period and
    /// <paramref name="widestWindowMinutes"/> the widest day window of the program's time grid (0 when unknown).
    /// </summary>
    public static ComponentChange? Apply(
        ComponentUpdate update,
        OfferingComponent current,
        WeekMask period,
        int widestWindowMinutes,
        Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(errors);

        var sessions = update.TotalSessions ?? current.TotalSessions;
        AcademicValidation.InRange(sessions, MinSessions, MaxSessions, "totalSessions", errors);

        var minutes = update.SessionMinutes ?? current.SessionMinutes;
        CheckSessionMinutes(minutes, widestWindowMinutes, errors);

        var level = update.AudienceLevel ?? current.AudienceLevel;
        AcademicValidation.OneOf(level, AudienceLevels, "audienceLevel", errors);

        var roomTypes = CheckRoomTypes(update.RoomTypes, current.RoomTypes, errors);

        var policy = update.RecurrencePolicy ?? current.RecurrencePolicy;
        var parity = update.Parity ?? current.Parity;
        AcademicValidation.OneOf(policy, Policies, "recurrencePolicy", errors);
        AcademicValidation.OneOf(parity, ParityChoices, "parity", errors);

        // A parity belongs to a biweekly series, which only the derived and the biweekly policy make (BR-09); a parity the
        // component already had is dropped when the policy no longer makes one, one the request names is refused.
        var biweeklyCapable = policy is RecurrencePolicies.Derived or RecurrencePolicies.Biweekly;
        if (!biweeklyCapable && parity != Parities.Free)
        {
            if (update.Parity is not null)
            {
                errors["parity"] = ["A parity can be fixed only with the derived or the biweekly recurrence policy."];
            }
            else
            {
                parity = Parities.Free;
            }
        }

        var mask = CheckMask(policy, update.CustomWeekMask ?? current.CustomWeekMask?.ToInt64(), period, errors);
        if (errors.Count > 0)
        {
            return null;
        }

        var warnings = new List<ComponentWarningDto>();
        if (mask is { } custom && custom.Count != sessions)
        {
            warnings.Add(new ComponentWarningDto(ErrorCodes.AcademicComponentMaskSessionMismatch, custom.Count, sessions));
        }

        return new ComponentChange((short)sessions, (short)minutes, level, roomTypes!, policy, mask, parity, warnings);
    }

    private static void CheckSessionMinutes(int minutes, int widestWindowMinutes, Dictionary<string, string[]> errors)
    {
        if (minutes is <= 0 or > MaxSessionMinutes || minutes % 5 != 0)
        {
            errors["sessionMinutes"] = [string.Create(CultureInfo.InvariantCulture, $"A session lasts a multiple of 5 minutes, from 5 to {MaxSessionMinutes}.")];
        }
        else if (widestWindowMinutes > 0 && minutes > widestWindowMinutes)
        {
            errors["sessionMinutes"] = [string.Create(CultureInfo.InvariantCulture, $"A session cannot be longer than the widest day window of the program's time grid ({widestWindowMinutes} minutes).")];
        }
    }

    private static string[]? CheckRoomTypes(IReadOnlyList<string>? wanted, string[] current, Dictionary<string, string[]> errors)
    {
        if (wanted is null)
        {
            return current;
        }

        var distinct = wanted.Distinct(StringComparer.Ordinal).ToArray();
        if (distinct.Length == 0 || distinct.Any(t => !RoomTypes.Contains(t, StringComparer.Ordinal)))
        {
            errors["roomTypes"] = [$"Use a non-empty set of: {string.Join(", ", RoomTypes)}."];
            return null;
        }

        return distinct;
    }

    // A custom mask must lie inside the delivery period (BR-10); any other policy has no mask, whatever the request carries.
    private static WeekMask? CheckMask(string policy, long? bits, WeekMask period, Dictionary<string, string[]> errors)
    {
        if (policy != RecurrencePolicies.Custom)
        {
            return null;
        }

        if (bits is not > 0)
        {
            errors["customWeekMask"] = ["The custom recurrence policy needs a mask with at least one week."];
            return null;
        }

        var mask = WeekMask.FromInt64(bits.Value);
        if (!mask.IsSubsetOf(period))
        {
            errors["customWeekMask"] = ["The mask has weeks outside the delivery period."];
            return null;
        }

        return mask;
    }
}
