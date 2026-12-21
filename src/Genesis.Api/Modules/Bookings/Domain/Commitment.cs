using NpgsqlTypes;

namespace Genesis.Api.Modules.Bookings.Domain;

/// <summary>One row of the registry; written only through the ledger.</summary>
internal sealed class Commitment
{
    public Guid Id { get; set; }

    public string ResourceKind { get; set; } = string.Empty;

    public Guid? RoomId { get; set; }

    public Guid? TeacherId { get; set; }

    public Guid? GroupId { get; set; }

    public Guid? ResourceId { get; private set; }

    public NpgsqlRange<DateTime> During { get; set; }

    public string Status { get; set; } = string.Empty;

    public string SourceKind { get; set; } = string.Empty;

    public Guid? OccurrenceId { get; set; }

    public Guid? BookingId { get; set; }

    public Guid? ProposalId { get; set; }

    public Guid? SourceId { get; private set; }

    public Guid SemesterId { get; set; }

    public Guid? FacultyId { get; set; }

    public string? Title { get; set; }

    public Guid? OverrideId { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }
}
