using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Public;
using Microsoft.AspNetCore.Builder;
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

    [Fact]
    public void The_api_host_registers_no_system_context_provider()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration[$"ConnectionStrings:{PersistenceSetup.ConnectionStringName}"] = "Host=127.0.0.1;Port=1;Database=none;Username=none";
        builder.AddGenesisPersistence();

        builder.Services.Should().Contain(d => d.ServiceType == typeof(IUnitOfWork));
        builder.Services.Should().NotContain(d => d.ServiceType == typeof(IRlsContextProvider));
    }
}
