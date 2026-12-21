namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// The time zone of the institution, from which "today" is derived for date-driven transitions. It lives in infrastructure
/// rather than in a module so the Calendar module needs no edge to Identity.
/// </summary>
internal interface IInstitutionTimeZone
{
    /// <summary>The institution's time zone, read with the connection and transaction of <paramref name="scope"/>.</summary>
    Task<TimeZoneInfo> GetAsync(IUnitOfWorkScope scope, CancellationToken ct);
}
