using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Calendar.Public;

/// <summary>Registration of the Calendar module: academic years, semesters, teaching weeks, periods and time grids.</summary>
public static class CalendarModule
{
    public const string Name = "Calendar";

    /// <summary>Registers the Calendar module's shared services; the services of years and semesters are registered here.</summary>
    public static IServiceCollection AddCalendarModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<CalendarAccess>();
        services.TryAddScoped<SemesterQueries>();
        services.TryAddScoped<SemesterService>();
        services.TryAddScoped<CalendarReadScope>();
        services.TryAddScoped<CalendarRowsCache>();
        services.TryAddScoped<ISemesterService, SemesterLookup>();
        services.TryAddScoped<AcademicYearService>();
        services.TryAddScoped<IInstitutionTimeZone, InstitutionTimeZone>();
        services.TryAddScoped<SemesterUpdate>();
        services.TryAddScoped<TeachingWeeksUpdate>();
        services.TryAddScoped<SemesterLifecycle>();
        services.TryAddScoped<DeliveryPeriodsUpdate>();
        services.TryAddScoped<CalendarExceptions>();
        services.TryAddScoped<PlanningPhases>();
        services.TryAddScoped<TimeGrids>();
        services.TryAddScoped<SemesterCalendarReader>();
        services.TryAddScoped<ISemesterCalendar, SemesterCalendar>();
        services.TryAddScoped<ITimeGridService, TimeGridLookup>();
        return services;
    }
}
