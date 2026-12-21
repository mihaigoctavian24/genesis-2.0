using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Audit.Public;

/// <summary>Registration of the Audit module.</summary>
public static class AuditModule
{
    public const string Name = "Audit";

    /// <summary>
    /// Registers the audit writer and the per-scope interceptor that records changes of audited entities. Idempotent:
    /// a second call does not attach a second interceptor, which would log every change twice.
    /// </summary>
    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.TryAddSingleton<IAuditWriter, AuditWriter>();
        services.TryAddSingleton<IAccessAuditSink, AccessAuditSink>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IUnitOfWorkInterceptorFactory, AuditInterceptorFactory>());
        return services;
    }
}
