using Genesis.Api.Modules.Academic.Public;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The couplings behind <c>GET /couplings</c> (D-25): until the notifications of phase 14, the list is how the receiving faculty
/// learns that a group of its own was proposed. A faculty secretariat sees the couplings it proposed or received, the general
/// secretariat and the administrator all of them.
/// </summary>
internal sealed class Couplings(AcademicReadScope readScope, CouplingService service)
{
    /// <summary>The couplings of the caller that match <paramref name="query"/>; a status or direction that is not one of the allowed values is 400.</summary>
    public Task<AcademicResult<CouplingListInfo>> ListAsync(CouplingQuery query, CancellationToken ct) =>
        readScope.ReadAsync(scope => service.ListAsync(scope, query, ct), ct);
}
