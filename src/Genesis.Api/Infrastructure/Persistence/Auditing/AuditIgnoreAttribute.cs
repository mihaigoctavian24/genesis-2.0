namespace Genesis.Api.Infrastructure.Persistence.Auditing;

/// <summary>Keeps the values of a property (personal data) out of the audit trail; a change to it is recorded as <c>{"changed": true}</c>.</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
internal sealed class AuditIgnoreAttribute : Attribute;
