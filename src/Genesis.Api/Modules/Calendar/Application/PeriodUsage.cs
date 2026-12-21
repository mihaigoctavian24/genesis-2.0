using Genesis.Api.Infrastructure.Persistence;
using Npgsql;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// Asks the database whether a delivery period is referenced by a course offering. The Calendar module does not read the
/// offerings itself; the answer comes from <c>genesis.delivery_period_in_use</c>.
/// </summary>
internal static class PeriodUsage
{
    private const string InUseSql = "SELECT genesis.delivery_period_in_use($1)";

    /// <summary>True when at least one course offering uses the period.</summary>
    public static async Task<bool> IsInUseAsync(IUnitOfWorkScope scope, Guid periodId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        await using var command = new NpgsqlCommand(InUseSql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = periodId });
        return await command.ExecuteScalarAsync(ct) is true;
    }
}
