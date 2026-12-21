namespace Genesis.Api.Modules.Calendar.Endpoints;

/// <summary>Routes of the Calendar module under <c>/api/v1</c>.</summary>
public static class CalendarEndpoints
{
    internal const string Tag = "Calendar";

    /// <summary>Largest body a Calendar write accepts: 64 KB.</summary>
    internal const long MaxBodyBytes = 64 * 1024;

    /// <summary>Maps the Calendar routes onto the version group.</summary>
    public static RouteGroupBuilder MapCalendarEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapAcademicYearEndpoints();
        v1.MapSemesterEndpoints();
        v1.MapDeliveryPeriodEndpoints();
        v1.MapCalendarExceptionEndpoints();
        v1.MapPlanningPhaseEndpoints();
        v1.MapTimeGridEndpoints();
        return v1;
    }
}
