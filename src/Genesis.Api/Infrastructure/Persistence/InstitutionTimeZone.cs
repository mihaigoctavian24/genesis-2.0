using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

/// <summary>Reads <c>genesis.institution.time_zone</c> once per scope of the dependency container.</summary>
internal sealed class InstitutionTimeZone : IInstitutionTimeZone
{
    private const string Sql = "SELECT time_zone FROM genesis.institution ORDER BY created_at, id LIMIT 1";

    private TimeZoneInfo? _cached;

    public async Task<TimeZoneInfo> GetAsync(IUnitOfWorkScope scope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (_cached is not null)
        {
            return _cached;
        }

        await using var command = new NpgsqlCommand(Sql, scope.Connection, scope.Transaction);
        var id = await command.ExecuteScalarAsync(ct) as string
            ?? throw new InvalidOperationException("The institution has no time zone configured.");
        _cached = TimeZoneInfo.FindSystemTimeZoneById(id);
        return _cached;
    }
}
