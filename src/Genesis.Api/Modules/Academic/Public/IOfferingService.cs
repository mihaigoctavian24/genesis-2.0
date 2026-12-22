using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>What a faculty has offered in a semester.</summary>
/// <param name="Offerings">Offerings the faculty initiates, whatever their status.</param>
/// <param name="Components">Components of those offerings.</param>
/// <param name="Sections">Sections of those components.</param>
/// <param name="Series">Meeting series of those sections.</param>
/// <param name="ComponentsNeedingPattern">Components whose derived pattern was ambiguous, so a secretariat still has to confirm or choose the weeks.</param>
public sealed record OfferingCounts(int Offerings, int Components, int Sections, int Series, int ComponentsNeedingPattern = 0);

/// <summary>
/// The offerings for the other modules (P05 §6.1) and the import. Every method works inside the caller's transaction and
/// row-level-security context and never opens a unit of work of its own; writes check that the caller manages the faculty
/// that owns the offering and are not committed: the caller commits its unit of work.
/// </summary>
public interface IOfferingService
{
    /// <summary>
    /// Creates or completes the offerings of a semester from the curricula of the given programmes and years of study, as
    /// <c>POST /offerings/generate</c> does. All of it or nothing: a programme of a faculty the caller does not manage is 403,
    /// an archived semester 409, and nothing is written.
    /// </summary>
    Task<AcademicResult<OfferingGenerationResultDto>> GenerateAsync(IUnitOfWorkScope scope, OfferingGenerationRequest request, CancellationToken ct);

    /// <summary>The offering with its entity tag, or null when it does not exist.</summary>
    Task<OfferingInfo?> GetAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The faculty that initiates the offering, or null when it does not exist.</summary>
    Task<Guid?> FacultyOfOfferingAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The place of a component in the structure, or null when it does not exist.</summary>
    Task<ComponentRef?> FindComponentAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The place of a section in the structure, or null when it does not exist.</summary>
    Task<SectionRef?> FindSectionAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The identifiers among <paramref name="ids"/> that belong to a component.</summary>
    Task<IReadOnlySet<Guid>> ExistingComponentsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>The identifiers among <paramref name="ids"/> that belong to a section.</summary>
    Task<IReadOnlySet<Guid>> ExistingSectionsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>What the faculty has offered in the semester.</summary>
    Task<OfferingCounts> CountsForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct);
}
