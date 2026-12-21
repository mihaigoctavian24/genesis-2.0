namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Reads the <see cref="CallerSnapshot"/> of a user by the token's <c>sub</c>. Public so test hosts can supply their own reader.</summary>
public interface ICallerSnapshotReader
{
    ValueTask<CallerSnapshot> ReadAsync(Guid userId, CancellationToken ct);
}
