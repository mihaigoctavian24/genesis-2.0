using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace Genesis.Database.Tests.Persistence;

/// <summary>
/// A new interceptor per unit-of-work scope must not make EF build a new internal service provider per scope
/// (<c>ManyServiceProvidersCreatedWarning</c>, an unbounded memory and CPU cost on a long-running API).
/// </summary>
public sealed class InterceptorServiceProviderTests(PostgresFixture fixture)
{
    private const int Scopes = 60;

    [Fact]
    public async Task Many_scopes_with_a_fresh_interceptor_each_share_one_internal_service_provider()
    {
        await using var database = await fixture.CloneAsync(nameof(InterceptorServiceProviderTests));
        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString(DatabaseRoles.Api));
        var factory = new CountingFactory();
        var uow = new UnitOfWork(dataSource, [factory]);

        var providers = new HashSet<ICoreSingletonOptions>(ReferenceEqualityComparer.Instance as IEqualityComparer<ICoreSingletonOptions>);
        for (var i = 0; i < Scopes; i++)
        {
            await using var scope = await uow.BeginAsync(RlsContext.Empty, ct: TestContext.Current.CancellationToken);
            await using var context = scope.CreateDbContext<IdentityDbContext>();
            (await context.Institutions.AsNoTracking().CountAsync(TestContext.Current.CancellationToken)).Should().Be(1);
            providers.Add(context.GetService<ICoreSingletonOptions>());
        }

        factory.Created.Should().Be(Scopes, because: "each scope gets its own interceptor");
        providers.Should().HaveCount(1, because: "interceptor instances must not change the EF internal service provider (ManyServiceProvidersCreatedWarning)");
    }

    private sealed class CountingFactory : IUnitOfWorkInterceptorFactory
    {
        private int _created;

        public int Created => _created;

        public IInterceptor Create(IUnitOfWorkScope scope)
        {
            Interlocked.Increment(ref _created);
            return new Marker(scope);
        }
    }

    private sealed class Marker(IUnitOfWorkScope scope) : SaveChangesInterceptor
    {
        public IUnitOfWorkScope Scope { get; } = scope;
    }
}
