namespace Genesis.Api.Infrastructure.Persistence.Auditing;

/// <summary>Excludes a property (personal data) from the audit trail's recorded values.</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
internal sealed class AuditIgnoreAttribute : Attribute;
