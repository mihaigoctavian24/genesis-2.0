using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Public;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// Runs one Academic write of an endpoint in a unit of work of its own: opens it under the caller's row-level-security context,
/// commits it when the write succeeded, and turns the database's refusals into problem codes. It is the only holder of the unit
/// of work, so the types that implement the scope-taking ports depend on it through the endpoints' services, not on
/// <see cref="IUnitOfWork"/>.
/// </summary>
internal sealed class AcademicWriter(IUnitOfWork unitOfWork, ICallerContext caller)
{
    /// <summary>Runs <paramref name="write"/>; a refused outcome is rolled back. <paramref name="deleting"/> tells the translation that a foreign-key refusal means the row is still used.</summary>
    public async Task<AcademicResult<T>> RunAsync<T>(Func<IUnitOfWorkScope, Task<AcademicResult<T>>> write, CancellationToken ct, bool deleting = false)
    {
        ArgumentNullException.ThrowIfNull(write);

        var context = await caller.GetRlsContextAsync(ct);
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
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<T>(exception, deleting) is { } failure)
        {
            return failure;
        }
    }
}
