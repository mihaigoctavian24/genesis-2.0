namespace Genesis.Api.Infrastructure.Persistence.Auditing;

/// <summary>Marks an entity whose changes are written to the audit trail under <see cref="Category"/>.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
internal sealed class AuditedAttribute(string category) : Attribute
{
    public string Category { get; } = category;
}
