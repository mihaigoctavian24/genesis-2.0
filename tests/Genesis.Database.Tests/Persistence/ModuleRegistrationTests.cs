using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Public;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Persistence;

/// <summary>Service registration of the persistence-related modules (no database needed).</summary>
public sealed class ModuleRegistrationTests
{
    [Fact]
    public void Registering_the_audit_module_twice_attaches_one_interceptor()
    {
        var services = new ServiceCollection();
        services.AddAuditModule();
        services.AddAuditModule();

        using var provider = services.BuildServiceProvider();
        provider.GetServices<IUnitOfWorkInterceptorFactory>().Should().ContainSingle();
    }
}
