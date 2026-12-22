using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>A department. It is deactivated, never deleted: teachers and courses refer to it.</summary>
[Audited("department")]
internal sealed class Department
{
    private Department()
    {
    }

    public Department(string code, string name)
    {
        Id = Guid.CreateVersion7();
        Code = code;
        Name = name;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? NameEn { get; set; }

    public Guid? HomeFacultyId { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
