using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Rules.Public;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>
/// Runs one Rules write of an endpoint in a unit of work of its own: opens it under the caller's row-level-security context,
/// commits it when the write succeeded, and turns the database's refusals into problem codes. It is the only holder of the unit of
/// work for writes, so the types that implement the scope-taking ports never depend on <see cref="IUnitOfWork"/>.
/// </summary>
internal sealed class RulesWriter(IUnitOfWork unitOfWork, ICallerContext caller)
{
    /// <summary>Runs <paramref name="write"/>; a refused outcome is rolled back.</summary>
    public async Task<RulesResult<T>> RunAsync<T>(Func<IUnitOfWorkScope, Task<RulesResult<T>>> write, CancellationToken ct)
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
        catch (Exception exception) when (exception is not OperationCanceledException && RulesErrors.Translate<T>(exception) is { } failure)
        {
            return failure;
        }
    }
}
