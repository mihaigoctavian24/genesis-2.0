using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Audit.Public;

/// <summary>Registration of the Audit module.</summary>
public static class AuditModule
{
    public const string Name = "Audit";

    /// <summary>Registers the audit writer and the per-scope interceptor that records changes of audited entities.</summary>
    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.TryAddSingleton<IAuditWriter, AuditWriter>();
        services.AddSingleton<IUnitOfWorkInterceptorFactory, AuditInterceptorFactory>();
        return services;
    }
}
