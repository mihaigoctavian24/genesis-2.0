using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Availability.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Availability.Public;

/// <summary>Registration of the Availability module: teachers, their availability and their link to user accounts.</summary>
public static class AvailabilityModule
{
    public const string Name = "Availability";

    /// <summary>Registers the Availability services and the module's part of user provisioning; idempotent.</summary>
    public static IServiceCollection AddAvailabilityModule(this IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IUserProvisioningParticipant, TeacherProvisioningParticipant>());
        services.TryAddScoped<AvailabilityReadScope>();
        services.TryAddScoped<AvailabilityWriter>();
        services.TryAddScoped<TeacherAccess>();
        services.TryAddScoped<TeacherDirectory>();
        services.TryAddScoped<ITeacherDirectory>(provider => provider.GetRequiredService<TeacherDirectory>());
        services.TryAddScoped<AvailabilityService>();
        services.TryAddScoped<IAvailabilityService>(provider => provider.GetRequiredService<AvailabilityService>());
        services.TryAddScoped<Teachers>();
        services.TryAddScoped<Availabilities>();
        return services;
    }
}
