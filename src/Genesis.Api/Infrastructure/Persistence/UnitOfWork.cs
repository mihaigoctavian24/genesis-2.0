using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

internal sealed class UnitOfWork(
    NpgsqlDataSource dataSource,
    IEnumerable<IUnitOfWorkInterceptorFactory> interceptorFactories,
    IOptions<PersistenceOptions>? options = null) : IUnitOfWork, ILedgerUnitOfWork
{
    private const string LockSql = "SELECT pg_advisory_xact_lock(1195724371, hashtext($1))";

    // Transaction-scoped (is_local = true): the settings vanish at commit or rollback, so a pooled connection never carries a context over.
    private const string SetContextSql =
        "SELECT set_config('genesis.user_id',$1,true), set_config('genesis.faculty_ids',$2,true), "
        + "set_config('genesis.roles',$3,true), set_config('genesis.context',$4,true), "
        + "set_config('genesis.proposal_id',$5,true), set_config('genesis.override_id',$6,true), "
        + "set_config('genesis.run_id',$7,true)";

    // Transaction-scoped like the context: bounds every lock wait of the unit of work, the semester lock included.
    private const string LockTimeoutSql = "SELECT set_config('lock_timeout', $1, true)";

    private readonly string _lockTimeout = LockTimeoutSetting(options?.Value ?? new PersistenceOptions());

    public Task<IUnitOfWorkScope> BeginAsync(RlsContext context, CancellationToken ct = default) =>
        BeginCoreAsync(context, ledgerSemesterId: null, ct);

    public Task<IUnitOfWorkScope> BeginLedgerAsync(Guid semesterId, RlsContext context, CancellationToken ct = default) =>
        BeginCoreAsync(context, semesterId, ct);

    private async Task<IUnitOfWorkScope> BeginCoreAsync(RlsContext context, Guid? ledgerSemesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        Validate(context);

        var connection = await dataSource.OpenConnectionAsync(ct);
        try
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                await using var batch = new NpgsqlBatch(connection, transaction);

                // It touches no data; it only bounds the wait for the semester lock below, so it precedes it.
                var timeoutCommand = new NpgsqlBatchCommand(LockTimeoutSql);
                timeoutCommand.Parameters.Add(new NpgsqlParameter { Value = _lockTimeout });
                batch.BatchCommands.Add(timeoutCommand);

                // The semester lock is the first statement of the transaction (ADR-0014); it is a separate command from the context.
                if (ledgerSemesterId is { } semesterId)
                {
                    var lockCommand = new NpgsqlBatchCommand(LockSql);
                    lockCommand.Parameters.Add(new NpgsqlParameter { Value = "publish:" + semesterId.ToString("D", CultureInfo.InvariantCulture) });
                    batch.BatchCommands.Add(lockCommand);
                }

                var contextCommand = new NpgsqlBatchCommand(SetContextSql);
                contextCommand.Parameters.Add(new NpgsqlParameter { Value = Text(context.UserId) });
                contextCommand.Parameters.Add(new NpgsqlParameter { Value = UuidArray(context.FacultyIds) });
                contextCommand.Parameters.Add(new NpgsqlParameter { Value = TextArray(context.Roles) });
                contextCommand.Parameters.Add(new NpgsqlParameter { Value = context.Kind });
                contextCommand.Parameters.Add(new NpgsqlParameter { Value = Text(context.ProposalId) });
                contextCommand.Parameters.Add(new NpgsqlParameter { Value = Text(context.OverrideId) });
                contextCommand.Parameters.Add(new NpgsqlParameter { Value = Text(context.RunId) });
                batch.BatchCommands.Add(contextCommand);

                await batch.ExecuteNonQueryAsync(ct);
                return new UnitOfWorkScope(connection, transaction, context, ledgerSemesterId, interceptorFactories);
            }
            catch
            {
                await transaction.DisposeAsync();
                throw;
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    // audit_event.actor_kind accepts user, system and worker, and a user actor needs its id (audit_event_actor_ck):
    // refused here rather than as a raw check violation when the first audit event is written.
    private static void Validate(RlsContext context)
    {
        if (context.ActorKind is not ("user" or "system" or "worker"))
        {
            throw new ArgumentException($"Unknown actor kind '{context.ActorKind}'.", nameof(context));
        }

        if (context.ActorKind == "user" && context.UserId is null)
        {
            throw new ArgumentException("A user actor needs a UserId; system work sets ActorKind to system.", nameof(context));
        }
    }

    private static string LockTimeoutSetting(PersistenceOptions settings)
    {
        if (!settings.IsValid())
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.LockTimeout, "The lock timeout must be between zero and int.MaxValue milliseconds.");
        }

        return ((long)settings.LockTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + "ms";
    }

    private static string Text(Guid? value) => value?.ToString("D", CultureInfo.InvariantCulture) ?? string.Empty;

    private static string UuidArray(IReadOnlyList<Guid> values) =>
        values.Count == 0 ? string.Empty : "{" + string.Join(',', values.Select(value => value.ToString("D", CultureInfo.InvariantCulture))) + "}";

    // Elements are double-quoted with backslash escapes, the array literal syntax PostgreSQL parses back to text[].
    private static string TextArray(IReadOnlyList<string> values)
    {
        if (values.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder("{");
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(',');
            }

            builder.Append('"').Append(values[i].Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)).Append('"');
        }

        return builder.Append('}').ToString();
    }
}
