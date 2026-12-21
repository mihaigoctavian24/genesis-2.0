using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Calendar.Public;

/// <summary>Registration of the Calendar module: academic years, semesters, teaching weeks, periods and time grids.</summary>
public static class CalendarModule
{
    public const string Name = "Calendar";

    /// <summary>Registers the Calendar module's shared services; its services are added by the features that implement them.</summary>
    public static IServiceCollection AddCalendarModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
