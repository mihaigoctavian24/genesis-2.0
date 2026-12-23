using Genesis.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Infrastructure.Auth;

public static class AuthorizationSetup
{
    /// <summary>
    /// Registers the caller snapshot reader (fail closed unless a reader was registered earlier), the named policies and the
    /// request-scoped caller context. Called unconditionally, also during build-time OpenAPI generation.
    /// </summary>
    public static WebApplicationBuilder AddGenesisAuthorization(this WebApplicationBuilder builder)
    {
        var services = builder.Services;

        services.AddHttpContextAccessor();
        services.TryAddScoped<ICallerSnapshotReader, FailClosedSnapshotReader>();

        // One policy per kind of privileged action, so the identity module changes a single place.
        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.CalendarWrite, RolePolicy(AppRoles.GeneralSecretariat, AppRoles.Admin))
            .AddPolicy(Policies.SpacesWrite, RolePolicy(AppRoles.GeneralSecretariat, AppRoles.Admin))
            .AddPolicy(
                Policies.RoomsRead,
                RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat, AppRoles.DeanOffice, AppRoles.Teacher))
            .AddPolicy(Policies.RoomAvailabilityRead, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat))
            .AddPolicy(Policies.AcademicAdmin, RolePolicy(AppRoles.Admin))
            .AddPolicy(Policies.AcademicReference, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat))
            .AddPolicy(Policies.AcademicStructureWrite, RolePolicy(AppRoles.FacultySecretariat))
            .AddPolicy(
                Policies.CoursesRead,
                RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat, AppRoles.DeanOffice))
            .AddPolicy(
                Policies.OfferingsRead,
                RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat, AppRoles.DeanOffice))
            .AddPolicy(Policies.CouplingsRead, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat))
            .AddPolicy(Policies.TeachersManage, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat))
            .AddPolicy(
                Policies.TeacherSelfService,
                RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat, AppRoles.Teacher))
            .AddPolicy(
                Policies.RulesRead,
                RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat, AppRoles.Teacher))
            .AddPolicy(Policies.RulesWrite, RolePolicy(AppRoles.FacultySecretariat))
            .AddPolicy(Policies.IdentityAdmin, RolePolicy(AppRoles.Admin))
            .AddPolicy(Policies.UsersManage, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat))
            .AddPolicy(Policies.UsersInvite, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat))
            .AddPolicy(Policies.InstitutionWrite, RolePolicy(AppRoles.Admin))
            .AddPolicy(
                Policies.GroupStudentsRead,
                RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat, AppRoles.DeanOffice))
            .AddPolicy(
                Policies.GroupStudentsWrite,
                RolePolicy(AppRoles.Admin, AppRoles.FacultySecretariat))
            .AddPolicy(Policies.ImportsUse, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat))
            .AddPolicy(Policies.ChecklistRead, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat))
            .AddPolicy(Policies.PrivacyNoticeConfirm, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(Policies.SemesterDashboardRead, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat))
            .AddPolicy(Policies.OccupancyRead, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat, AppRoles.FacultySecretariat))
            .AddPolicy(Policies.BookingsRead, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat))
            .AddPolicy(Policies.BookingsWrite, RolePolicy(AppRoles.Admin, AppRoles.GeneralSecretariat));
        services.Replace(ServiceDescriptor.Singleton<IAuthorizationMiddlewareResultHandler, MfaAwareResultHandler>());
        services.AddScoped<IAuthorizationHandler, RoleRequirementHandler>();

        services.TryAddScoped<IFacultyScopeAuthorizer, FacultyScopeAuthorizer>();
        services.TryAddScoped<HttpRlsContextProvider>();
        services.TryAddScoped<ICallerContext>(sp => sp.GetRequiredService<HttpRlsContextProvider>());
        services.TryAddScoped<IRlsContextProvider>(sp => sp.GetRequiredService<HttpRlsContextProvider>());

        return builder;
    }

    private static Action<AuthorizationPolicyBuilder> RolePolicy(params string[] roles) =>
        policy => policy.RequireAuthenticatedUser().AddRequirements(new RoleRequirement(roles));
}
