using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Bookings.Public;

namespace Genesis.Api.Modules.Bookings.Application;

internal sealed class CommitmentLedger(IUnitOfWork unitOfWork) : ICommitmentLedger
{
    public async Task<ILedgerTransaction> BeginAsync(Guid semesterId, RlsContext context, CancellationToken ct = default)
    {
        IUnitOfWorkScope scope;
        try
        {
            scope = await unitOfWork.BeginAsync(context, ledgerSemesterId: semesterId, ct: ct);
        }
        catch (Exception exception) when (LedgerErrors.Translate(exception) is { } conflict)
        {
            throw conflict;
        }

        return new LedgerTransaction(scope, semesterId);
    }
}
