namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>An active commitment that overlaps a probe.</summary>
/// <param name="CommitmentId">The overlapping commitment.</param>
/// <param name="ResourceKind"><c>room</c>, <c>teacher</c> or <c>group</c>.</param>
/// <param name="ResourceId">The room, teacher or group.</param>
/// <param name="Start">Inclusive start.</param>
/// <param name="End">Exclusive end.</param>
/// <param name="Status"><c>held</c> or <c>confirmed</c>.</param>
/// <param name="OverrideId">
/// The force-majeure override the commitment is written under, or null. A row with an override blocks every overlap
/// except the approved pair it covers; the deferred coverage check refuses the others at commit.
/// </param>
public sealed record CommitmentOverlap(
    Guid CommitmentId,
    string ResourceKind,
    Guid ResourceId,
    DateTimeOffset Start,
    DateTimeOffset End,
    string Status,
    Guid? OverrideId = null);
