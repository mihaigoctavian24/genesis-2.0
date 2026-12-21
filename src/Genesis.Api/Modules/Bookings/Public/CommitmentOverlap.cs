namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>An active commitment that overlaps a probe.</summary>
public sealed record CommitmentOverlap(Guid CommitmentId, string ResourceKind, Guid ResourceId, DateTimeOffset Start, DateTimeOffset End, string Status);
