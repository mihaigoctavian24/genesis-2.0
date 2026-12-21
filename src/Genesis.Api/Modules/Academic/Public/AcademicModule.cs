using Genesis.Api.Modules.Academic.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>Registration of the Academic module: faculties, departments, programs, the student-group tree and courses.</summary>
public static class AcademicModule
{
    public const string Name = "Academic";

    /// <summary>Registers the Academic services; idempotent.</summary>
    public static IServiceCollection AddAcademicModule(this IServiceCollection services)
    {
        services.TryAddScoped<AcademicReadScope>();
        services.TryAddScoped<AcademicRowsCache>();
        services.TryAddScoped<AcademicWriter>();
        services.TryAddScoped<AcademicAccess>();
        services.TryAddScoped<GroupHierarchy>();
        services.TryAddScoped<IGroupHierarchy>(provider => provider.GetRequiredService<GroupHierarchy>());
        services.TryAddScoped<CurriculumService>();
        services.TryAddScoped<ICurriculumService>(provider => provider.GetRequiredService<CurriculumService>());
        services.TryAddScoped<SeriesDerivationService>();
        services.TryAddScoped<ISeriesDerivationService>(provider => provider.GetRequiredService<SeriesDerivationService>());
        services.TryAddScoped<OfferingGenerator>();
        services.TryAddScoped<OfferingService>();
        services.TryAddScoped<IOfferingService>(provider => provider.GetRequiredService<OfferingService>());
        services.TryAddScoped<Offerings>();
        services.TryAddScoped<Components>();
        services.TryAddScoped<CapacityWarnings>();
        services.TryAddScoped<Sections>();
        services.TryAddScoped<CouplingService>();
        services.TryAddScoped<ICouplingService>(provider => provider.GetRequiredService<CouplingService>());
        services.TryAddScoped<Audience>();
        services.TryAddScoped<Couplings>();
        services.TryAddScoped<Faculties>();
        services.TryAddScoped<Departments>();
        services.TryAddScoped<Programs>();
        services.TryAddScoped<Groups>();
        services.TryAddScoped<Courses>();
        return services;
    }
}
