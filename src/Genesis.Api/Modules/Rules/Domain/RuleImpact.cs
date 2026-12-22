using System.Text.Json;
using Genesis.Scheduling.Time;

namespace Genesis.Api.Modules.Rules.Domain;

/// <summary>
/// The estimated impact of a temporal rule on a program's time grid (D-34, A7.3): the fraction of the grid's start times, over
/// the teaching days, that the rule removes. A pure estimate, without the engine and without the length of a session.
/// </summary>
internal static class RuleImpact
{
    /// <summary>
    /// The removed fraction between 0 and 1, rounded to four decimals; null for a type that does not restrict the time of day or
    /// the day, and for a grid that offers no start time.
    /// </summary>
    public static double? Estimate(RuleTypeDefinition type, JsonElement parameters, TimeGrid grid)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(grid);

        if (!type.IsTemporal || Removes(type.Key, parameters) is not { } removes)
        {
            return null;
        }

        var total = 0;
        var removed = 0;
        for (var day = 1; day <= 7; day++)
        {
            foreach (var minute in StartMinutes(grid, day))
            {
                total++;
                if (removes(day, minute))
                {
                    removed++;
                }
            }
        }

        return total == 0 ? null : Math.Round(removed / (double)total, 4);
    }

    // The start minutes of a day: the declared starts inside its window, or every aligned minute of the window when none is declared.
    private static IEnumerable<int> StartMinutes(TimeGrid grid, int day)
    {
        if (grid.WindowOf(day) is null)
        {
            return [];
        }

        var starts = grid.StartTimes.IsDefaultOrEmpty
            ? Enumerable.Range(0, 1440 / grid.TickMinutes).Select(i => i * grid.TickMinutes)
            : grid.StartTimes.Select(t => (t.Hour * 60) + t.Minute);
        return starts.Where(minute => grid.CanStart(day, new TimeOnly(minute / 60, minute % 60), 1));
    }

    private static Func<int, int, bool>? Removes(string key, JsonElement p)
    {
        switch (key)
        {
            case "not_before" when RuleParameterReader.Minute(p, "time") is { } time:
                return (_, minute) => minute < time;
            case "time_window" when RuleParameterReader.Minute(p, "from") is { } from && RuleParameterReader.Minute(p, "to") is { } to:
                var days = RuleParameterReader.Days(p, "days");
                return (day, minute) => (days.Count == 0 || days.Contains(day)) && (minute < from || minute >= to);
            case "blocked_window" or "avoid_window"
                when RuleParameterReader.Int(p, "day") is { } blockedDay
                    && RuleParameterReader.Minute(p, "from") is { } blockedFrom
                    && RuleParameterReader.Minute(p, "to") is { } blockedTo:
                return (day, minute) => day == blockedDay && minute >= blockedFrom && minute < blockedTo;
            case "day_off" or "free_day" when RuleParameterReader.Int(p, "day") is { } off:
                return (day, _) => day == off;
            case "fixed_day":
                var fixedDays = RuleParameterReader.Days(p, "days");
                return fixedDays.Count == 0 ? null : (day, _) => !fixedDays.Contains(day);
            default:
                return null;
        }
    }
}
