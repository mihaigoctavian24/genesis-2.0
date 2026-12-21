namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Names of the authorization policies endpoints refer to.</summary>
public static class Policies
{
    /// <summary>Writes to the academic calendar: general secretariat or administrator.</summary>
    public const string CalendarWrite = "calendar.write";
}
