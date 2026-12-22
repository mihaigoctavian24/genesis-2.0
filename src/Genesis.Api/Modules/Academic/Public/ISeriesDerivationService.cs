using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>What a derivation did to one meeting series of a section.</summary>
public enum SeriesChangeKind
{
    /// <summary>The series did not exist and was inserted.</summary>
    Added,

    /// <summary>The series of the same ordinal changed its pattern, parity, weeks or length in place.</summary>
    Updated,

    /// <summary>The series no longer belongs to the derivation and was deleted.</summary>
    Removed,

    /// <summary>The series of the same ordinal already had exactly the derived values.</summary>
    Kept,
}

/// <summary>One series of one section and what the derivation did to it.</summary>
/// <param name="SectionId">The section.</param>
/// <param name="Ordinal">The series' ordinal in its section.</param>
/// <param name="Kind">What happened to it.</param>
public sealed record SeriesChange(Guid SectionId, int Ordinal, SeriesChangeKind Kind);

/// <summary>
/// Derives the meeting series of an offering component in the caller's transaction (D-19, SRS-ACA-07): the pure derivation of
/// <c>Genesis.Scheduling</c> over the component's session count, recurrence policy and parity, and the weeks of the offering's
/// delivery period as the same transaction sees them. The series are written for every section of the component by ordinal, so
/// a series keeps its identity when its section is derived again.
/// </summary>
public interface ISeriesDerivationService
{
    /// <summary>
    /// Derives the series of the component and writes them for each of its sections; nothing is committed. A refused derivation
    /// (a parity that gives another number of sessions, a custom mask outside the period, a period without weeks) is 422
    /// <c>validation.failed</c> carrying the <c>derivation.*</c> code in its detail, and nothing is written.
    /// </summary>
    Task<AcademicResult<IReadOnlyList<SeriesChange>>> DeriveForComponentAsync(IUnitOfWorkScope scope, Guid componentId, CancellationToken ct);
}
