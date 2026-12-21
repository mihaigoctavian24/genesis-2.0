using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>
/// Opens one read-only unit of work under the caller's RLS context for the Availability reads that have no caller transaction. It
/// is the only holder of the unit of work, so the type that implements the scope-taking port depends on it instead of on
/// <see cref="IUnitOfWork"/>.
/// </summary>
internal sealed class AvailabilityReadScope(IUnitOfWork unitOfWork, ICallerContext caller)
{
    /// <summary>Runs <paramref name="read"/> in a new unit of work that is disposed without committing.</summary>
    public async Task<T> ReadAsync<T>(Func<IUnitOfWorkScope, Task<T>> read, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(read);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        return await read(scope);
    }
}
