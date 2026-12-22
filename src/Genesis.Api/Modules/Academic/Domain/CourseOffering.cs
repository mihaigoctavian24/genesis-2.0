using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The statuses of an offering.</summary>
internal static class OfferingStatuses
{
    public const string Draft = "draft";
    public const string Ready = "ready";
    public const string Cancelled = "cancelled";

    public static readonly IReadOnlyList<string> All = [Draft, Ready, Cancelled];

    /// <summary>
    /// Whether an offering may move from <paramref name="from"/> to <paramref name="to"/> (P07: <c>MarkReady</c> from draft,
    /// <c>Cancel</c> from draft or ready). A cancelled offering stays cancelled, so its history is kept as it was; staying in the
    /// same status is not a transition and is allowed.
    /// </summary>
    public static bool CanMove(string from, string to) =>
        from == to || (from, to) is (Draft, Ready) or (Draft, Cancelled) or (Ready, Cancelled);
}

/// <summary>A course offered in a semester by the faculty that initiates it, taught in one delivery period of the semester.</summary>
[Audited("course_offering")]
internal sealed class CourseOffering
{
    private CourseOffering()
    {
    }

    public CourseOffering(Guid courseId, Guid semesterId, Guid initiatingFacultyId, Guid deliveryPeriodId)
    {
        Id = Guid.CreateVersion7();
        CourseId = courseId;
        SemesterId = semesterId;
        InitiatingFacultyId = initiatingFacultyId;
        DeliveryPeriodId = deliveryPeriodId;
    }

    public Guid Id { get; private set; }

    public Guid CourseId { get; private set; }

    public Guid SemesterId { get; private set; }

    public Guid InitiatingFacultyId { get; private set; }

    public Guid DeliveryPeriodId { get; set; }

    public string Status { get; set; } = OfferingStatuses.Draft;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
