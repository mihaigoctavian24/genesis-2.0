using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Realtime;
using Genesis.Api.Modules.Identity.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Identity.Public;

/// <summary>Anchor of the module namespace convention <c>Genesis.Api.Modules.&lt;Module&gt;.Public</c>, and its registration.</summary>
public static class IdentityModule
{
    public const string Name = "Identity";

    /// <summary>
    /// Registers the database-backed caller snapshot reader in place of the fail-closed default, the after-commit
    /// invalidation of the snapshot cache, first-login provisioning and the services behind <c>/me</c>, <c>/institution</c>, staff invitations (and the port that issues them inside a caller's unit of work), account administration and the linking of students to groups; idempotent.
    /// </summary>
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Replace(ServiceDescriptor.Scoped<ICallerSnapshotReader, CallerSnapshotReader>());
        services.TryAddSingleton<HubConnectionRegistry>();
        services.TryAddSingleton<AccessChangeBus>();
        services.AddHttpContextAccessor();
        services.TryAddScoped<IdentityProvisioning>();
        services.TryAddScoped<PrivacyNotice>();
        services.TryAddScoped<MeService>();
        services.TryAddScoped<InstitutionService>();
        services.TryAddScoped<InstitutionDomains>();
        services.TryAddScoped<InvitationService>();
        services.TryAddScoped<IInvitationIssuer, InvitationIssuer>();
        services.TryAddScoped<UserService>();
        services.TryAddScoped<MembershipAuditor>();
        services.TryAddScoped<IStudentMembershipLinker, StudentMembershipLinker>();
        services.TryAddScoped<GroupStudentService>();
        return services;
    }
}
