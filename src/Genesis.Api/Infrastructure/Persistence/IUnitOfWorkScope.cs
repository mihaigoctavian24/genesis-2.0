using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>
/// One transaction shared by every module DbContext created from it. Public because module Public surfaces
/// expose it; the implementation stays internal. Disposing without <see cref="CommitAsync"/> rolls back.
/// </summary>
public interface IUnitOfWorkScope : IAsyncDisposable
{
    NpgsqlConnection Connection { get; }

    NpgsqlTransaction Transaction { get; }

    RlsContext Context { get; }

    /// <summary>A context of type <typeparamref name="TContext"/> that runs on this scope's connection and transaction.</summary>
    TContext CreateDbContext<TContext>()
        where TContext : DbContext;

    Task CommitAsync(CancellationToken ct = default);
}
