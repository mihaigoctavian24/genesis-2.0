using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

internal sealed partial class UnitOfWorkScope(
    NpgsqlConnection connection,
    NpgsqlTransaction transaction,
    RlsContext context,
    Guid? ledgerSemesterId,
    IEnumerable<IUnitOfWorkInterceptorFactory> interceptorFactories,
    ILogger? logger = null) : IUnitOfWorkScope
{
    private readonly List<Func<CancellationToken, ValueTask>> _afterCommit = [];
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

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

        // Neither the commit nor what follows it is cancelled with the request: a client that disconnects at this moment
        // must not leave a committed change without its after-commit work (dropping cached access, closing connections).
        await Transaction.CommitAsync(CancellationToken.None);

        var actions = _afterCommit.ToArray();
        _afterCommit.Clear();
        foreach (var action in actions)
        {
            try
            {
                await action(CancellationToken.None);
            }
            catch (Exception exception)
            {
                LogAfterCommitFailed(_logger, exception.GetType().Name);
            }
        }
    }

    public void AfterCommit(Func<CancellationToken, ValueTask> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _afterCommit.Add(action);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A post-commit action failed ({ExceptionType}); the commit stands")]
    private static partial void LogAfterCommitFailed(ILogger logger, string exceptionType);

    public async ValueTask DisposeAsync()
    {
        _afterCommit.Clear();

        // Disposing an uncommitted transaction rolls it back; a committed one is already finished.
        await Transaction.DisposeAsync();
        await Connection.DisposeAsync();
    }
}
