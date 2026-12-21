using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

public static class PersistenceSetup
{
    /// <summary>The connection string name; the value is the genesis_api role's connection.</summary>
    public const string ConnectionStringName = "genesis";

    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Registers data access when <c>ConnectionStrings:genesis</c> is configured; without it nothing is registered,
    /// so hosts and tests that need no database keep working.
    /// </summary>
    public static WebApplicationBuilder AddGenesisPersistence(this WebApplicationBuilder builder)
    {
        var connectionString = builder.Configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return builder;
        }

        builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
        builder.Services.AddOptions<PersistenceOptions>()
            .BindConfiguration(PersistenceOptions.SectionName)
            .Validate(options => options.IsValid(), "Persistence:LockTimeout must be between zero and int.MaxValue milliseconds.")
            .ValidateOnStart();
        builder.Services.AddScoped<UnitOfWork>();
        builder.Services.AddScoped<IUnitOfWork>(services => services.GetRequiredService<UnitOfWork>());
        builder.Services.AddScoped<ILedgerUnitOfWork>(services => services.GetRequiredService<UnitOfWork>());

        // No IRlsContextProvider here: in the API every unit of work acts for the request's user, and a default system
        // provider would let request work be audited as system work. See IRlsContextProvider.
        builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(
            DatabaseHealthCheck.Name,
            failureStatus: HealthStatus.Unhealthy,
            tags: ["ready"],
            timeout: HealthTimeout);

        return builder;
    }
}
