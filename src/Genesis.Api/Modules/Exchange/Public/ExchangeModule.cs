using Genesis.Api.Modules.Exchange.Application;
using Genesis.Api.Modules.Exchange.Application.Handlers;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Exchange.Public;

/// <summary>Registration of the Exchange module: the file imports and their jobs.</summary>
public static class ExchangeModule
{
    public const string Name = "Exchange";

    /// <summary>Registers the Exchange services; idempotent.</summary>
    public static IServiceCollection AddExchangeModule(this IServiceCollection services)
    {
        services.TryAddScoped<ImportPipeline>();
        services.TryAddScoped<ImportJobs>();
        services.TryAddScoped<ImportHandlers>();
        services.TryAddScoped<FacultyChecklist>();
        services.TryAddScoped<SemesterDashboard>();
        services.TryAddSingleton<IDashboardBranchProbe, NoDashboardBranchProbe>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRowHandler, RoomRowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRowHandler, TeacherRowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRowHandler, CurriculaRowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRowHandler, CoursesRowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRowHandler, GroupRowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRowHandler, UserRowHandler>());
        return services;
    }
}
