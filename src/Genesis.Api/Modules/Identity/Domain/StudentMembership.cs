namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>
/// A student's link to a student group. The key is (user, group), which the entity audit trail cannot identify, so the
/// operations that change memberships record semantic audit events instead.
/// </summary>
internal sealed class StudentMembership
{
    private StudentMembership()
    {
    }

    public StudentMembership(Guid userId, Guid studentGroupId, Guid? createdBy = null)
    {
        UserId = userId;
        StudentGroupId = studentGroupId;
        CreatedBy = createdBy;
    }

    public Guid UserId { get; private set; }

    public Guid StudentGroupId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }
}
