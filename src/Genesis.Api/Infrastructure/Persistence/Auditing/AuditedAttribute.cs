namespace Genesis.Api.Infrastructure.Persistence.Auditing;

/// <summary>Marks an entity whose changes are written to the audit trail under <see cref="Category"/>.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
internal sealed class AuditedAttribute(string category) : Attribute
{
    public string Category { get; } = category;

    /// <summary>
    /// The property whose value is recorded as the event's semester; <c>SemesterId</c> when unset. The semester entity
    /// itself names its own key (<c>Id</c>).
    /// </summary>
    public string? SemesterKey { get; init; }
}
