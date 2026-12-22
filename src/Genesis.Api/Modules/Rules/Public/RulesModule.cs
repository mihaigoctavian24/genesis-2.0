using Genesis.Api.Modules.Rules.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Rules.Public;

/// <summary>Registration of the Rules module: the catalog of rule types and the scheduling rules of the secretariats.</summary>
public static class RulesModule
{
    public const string Name = "Rules";

    /// <summary>Registers the Rules services; idempotent.</summary>
    public static IServiceCollection AddRulesModule(this IServiceCollection services)
    {
        services.TryAddScoped<RulesReadScope>();
        services.TryAddScoped<RulesWriter>();
        services.TryAddScoped<RuleAccess>();
        services.TryAddScoped<RuleTargets>();
        services.TryAddScoped<RuleService>();
        services.TryAddScoped<IRuleService>(provider => provider.GetRequiredService<RuleService>());
        services.TryAddScoped<Application.Rules>();
        return services;
    }
}
