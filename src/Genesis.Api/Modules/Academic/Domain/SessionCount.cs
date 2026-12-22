namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>Why a session count could not be computed, or that there is nothing to teach.</summary>
internal static class SessionCountReasons
{
    /// <summary>The activity has no weekly hours: there is no component for it.</summary>
    public const string NoHours = "no_hours";

    /// <summary>The count is below 1 or above <see cref="SessionCount.MaxSessions"/>.</summary>
    public const string OutOfRange = "out_of_range";

    /// <summary>The hours, the weeks or the session length are not positive numbers in range.</summary>
    public const string InvalidInput = "invalid_input";
}

/// <summary>The outcome of <see cref="SessionCount.Compute"/>: a number of sessions, or the reason there is none.</summary>
/// <param name="Sessions">Sessions each section attends over the delivery period; null when there is a <paramref name="Reason"/>.</param>
/// <param name="Reason">One of <see cref="SessionCountReasons"/>; null when <paramref name="Sessions"/> is set.</param>
internal readonly record struct SessionCountResult(int? Sessions, string? Reason)
{
    public static SessionCountResult Of(int sessions) => new(sessions, null);

    public static SessionCountResult Without(string reason) => new(null, reason);
}

/// <summary>
/// The number of sessions of a component (D-18, D-54): the weekly hours of the curriculum times the weeks of the delivery
/// period, in nominal hours of <see cref="NominalHourMinutes"/> minutes, divided by the session length of the programme's time
/// grid and rounded half up. It is computed in integers, so the same inputs give the same count on every machine.
/// </summary>
internal static class SessionCount
{
    /// <summary>
    /// Minutes of one nominal teaching hour of the curriculum (D-54): the hours of the curriculum are counted in these, not in
    /// clock hours, so 14 weeks of 2 hours in sessions of 80 minutes are 14 sessions.
    /// </summary>
    public const int NominalHourMinutes = 40;

    /// <summary>Most sessions a component may have (<c>offering_component_sessions_ck</c>).</summary>
    public const int MaxSessions = 126;

    /// <summary>
    /// <c>N = (2·H·W·NominalHourMinutes + d) / (2·d)</c>, which is ⌊H·W·NominalHourMinutes/d + ½⌋. No hours is
    /// <see cref="SessionCountReasons.NoHours"/>; a count outside 1 to <see cref="MaxSessions"/> is <see cref="SessionCountReasons.OutOfRange"/>.
    /// </summary>
    /// <param name="weeklyHours">Hours per week of the activity in the curriculum.</param>
    /// <param name="weeks">Weeks of the delivery period.</param>
    /// <param name="sessionMinutes">Minutes of one session on the programme's time grid.</param>
    public static SessionCountResult Compute(int weeklyHours, int weeks, int sessionMinutes)
    {
        if (weeklyHours == 0)
        {
            return SessionCountResult.Without(SessionCountReasons.NoHours);
        }

        if (weeklyHours < 0 || weeks is < 1 or > 63 || sessionMinutes < 1)
        {
            return SessionCountResult.Without(SessionCountReasons.InvalidInput);
        }

        var sessions = ((2L * weeklyHours * weeks * NominalHourMinutes) + sessionMinutes) / (2L * sessionMinutes);
        return sessions is >= 1 and <= MaxSessions
            ? SessionCountResult.Of((int)sessions)
            : SessionCountResult.Without(SessionCountReasons.OutOfRange);
    }
}
