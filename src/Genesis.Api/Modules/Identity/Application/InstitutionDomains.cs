using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Identity.Application;

/// <summary>Reads the institution's e-mail domains for callers that have no signed-in user, such as the identity provider's hook.</summary>
internal sealed class InstitutionDomains(IUnitOfWork unitOfWork)
{
    /// <summary>The domains an account may be created with; empty when the institution is not set up. Not cached: it is read only after a valid signature.</summary>
    public async Task<IReadOnlyList<string>> AllowedAsync(CancellationToken ct)
    {
        var context = RlsContext.Empty with { Kind = "system_job", Channel = "system", ActorKind = "system", ContextRef = Guid.CreateVersion7() };
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<IdentityDbContext>();

        var institution = await db.Institutions.AsNoTracking().FirstOrDefaultAsync(ct);
        return institution is null ? [] : [.. institution.AllowedEmailDomains];
    }
}
