using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

internal sealed class UnitOfWorkScope(
    NpgsqlConnection connection,
    NpgsqlTransaction transaction,
    RlsContext context,
    Guid? ledgerSemesterId,
    IEnumerable<IUnitOfWorkInterceptorFactory> interceptorFactories) : IUnitOfWorkScope
{
    private readonly IUnitOfWorkInterceptorFactory[] _interceptorFactories = [.. interceptorFactories];

    public NpgsqlConnection Connection { get; } = connection;

    public NpgsqlTransaction Transaction { get; } = transaction;

    public RlsContext Context { get; } = context;

    public Guid? LedgerSemesterId { get; } = ledgerSemesterId;

    public TContext CreateDbContext<TContext>()
        where TContext : DbContext
    {
        var builder = new DbContextOptionsBuilder<TContext>().UseGenesisNpgsql(Connection);
        if (_interceptorFactories.Length > 0)
        {
            builder.AddInterceptors([.. _interceptorFactories.Select(factory => factory.Create(this))]);
        }

        var dbContext = (TContext)Activator.CreateInstance(typeof(TContext), builder.Options)!;
        dbContext.Database.UseTransaction(Transaction);
        return dbContext;
    }

    public bool IsFailed { get; private set; }

    public void MarkFailed() => IsFailed = true;

    public async Task CommitAsync(CancellationToken ct = default)
    {
        if (IsFailed)
        {
            throw new InvalidOperationException("A step of this unit of work failed; it can only be rolled back.");
        }

        await Transaction.CommitAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        // Disposing an uncommitted transaction rolls it back; a committed one is already finished.
        await Transaction.DisposeAsync();
        await Connection.DisposeAsync();
    }
}
