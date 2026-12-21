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

        // One policy for every calendar write, so the identity module changes a single place.
        services.AddAuthorizationBuilder().AddPolicy(
            Policies.CalendarWrite,
            policy => policy
                .RequireAuthenticatedUser()
                .AddRequirements(new RoleRequirement(AppRoles.GeneralSecretariat, AppRoles.Admin)));
        services.AddScoped<IAuthorizationHandler, RoleRequirementHandler>();

        services.TryAddScoped<HttpRlsContextProvider>();
        services.TryAddScoped<ICallerContext>(sp => sp.GetRequiredService<HttpRlsContextProvider>());
        services.TryAddScoped<IRlsContextProvider>(sp => sp.GetRequiredService<HttpRlsContextProvider>());

        return builder;
    }
}
