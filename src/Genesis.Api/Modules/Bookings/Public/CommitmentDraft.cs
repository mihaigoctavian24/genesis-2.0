namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>A commitment to be written: one resource over a half-open interval, on behalf of one source.</summary>
/// <param name="ResourceKind"><c>room</c>, <c>teacher</c> or <c>group</c> (a leaf group).</param>
/// <param name="ResourceId">The room, teacher or group.</param>
/// <param name="Start">Inclusive start.</param>
/// <param name="End">Exclusive end.</param>
/// <param name="Status"><c>held</c> or <c>confirmed</c>.</param>
/// <param name="SourceKind"><c>occurrence</c>, <c>event</c>, <c>exam</c>, <c>maintenance</c>, <c>hold</c> or <c>proposal</c>.</param>
/// <param name="SourceId">The occurrence, booking or proposal named by <paramref name="SourceKind"/>.</param>
/// <param name="SemesterId">Must equal the semester of the ledger transaction.</param>
/// <param name="FacultyId">The faculty the commitment belongs to, when it has one.</param>
/// <param name="Title">A short label.</param>
/// <param name="OverrideId">The approved force-majeure override covering a group overlap.</param>
/// <param name="ExpiresAt">When a held commitment lapses.</param>
/// <param name="Id">Generated (UUID v7) when not given.</param>
public sealed record CommitmentDraft(
    string ResourceKind,
    Guid ResourceId,
    DateTimeOffset Start,
    DateTimeOffset End,
    string Status,
    string SourceKind,
    Guid SourceId,
    Guid SemesterId,
    Guid? FacultyId = null,
    string? Title = null,
    Guid? OverrideId = null,
    DateTimeOffset? ExpiresAt = null,
    Guid? Id = null);
