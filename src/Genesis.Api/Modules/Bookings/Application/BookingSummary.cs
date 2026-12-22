using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Bookings.Public;
using Npgsql;
using NpgsqlTypes;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>Counts over the bookings of the general secretariat, read from the commitment registry in the caller's transaction.</summary>
internal sealed class BookingSummary : IBookingSummary
{
    private static readonly string CountSql =
        $"""
        SELECT count(DISTINCT c.booking_id)
        FROM genesis.commitment c
        WHERE c.resource_kind = 'room'
          AND c.booking_id IS NOT NULL
          AND c.faculty_id IS NULL
          AND c.semester_id = @semester
          AND {RoomOccupancy.LiveCommitment}
          AND c.during && tstzrange(@from, @to, '[)')
        """;

    /// <inheritdoc />
    public async Task<int> CountGeneralSecretariatBookingsAsync(IUnitOfWorkScope scope, Guid semesterId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var command = new NpgsqlCommand(CountSql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter("semester", NpgsqlDbType.Uuid) { Value = semesterId });
        command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.TimestampTz) { Value = from.ToUniversalTime() });
        command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = to.ToUniversalTime() });
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }
}
