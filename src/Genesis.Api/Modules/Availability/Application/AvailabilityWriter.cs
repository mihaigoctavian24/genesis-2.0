using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Availability.Public;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>
/// Runs one Availability write of an endpoint in a unit of work of its own: opens it under the caller's row-level-security
/// context, commits it when the write succeeded, and turns the database's refusals into problem codes. It is the only holder
/// of the unit of work, so the types that implement the scope-taking ports depend on it through the endpoints' services, not
/// on <see cref="IUnitOfWork"/>.
/// </summary>
internal sealed class AvailabilityWriter(IUnitOfWork unitOfWork, ICallerContext caller)
{
    /// <summary>
    /// Runs <paramref name="write"/>; a refused outcome is rolled back. <paramref name="onBehalfOf"/> names the user the caller
    /// acts for, which the audit trail records on every event of the write.
    /// </summary>
    public async Task<AvailabilityResult<T>> RunAsync<T>(Func<IUnitOfWorkScope, Task<AvailabilityResult<T>>> write, CancellationToken ct, Guid? onBehalfOf = null)
    {
        ArgumentNullException.ThrowIfNull(write);

        var context = await caller.GetRlsContextAsync(ct);
        if (onBehalfOf is not null)
        {
            context = context with { OnBehalfOf = onBehalfOf };
        }

        await using var scope = await unitOfWork.BeginAsync(context, ct);
        try
        {
            var result = await write(scope);
            if (result.IsSuccess)
            {
                await scope.CommitAsync(ct);
            }

            return result;
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AvailabilityErrors.Translate<T>(exception) is { } failure)
        {
            return failure;
        }
    }
}
