using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Identity.Public;

/// <summary>What <see cref="IStudentMembershipLinker.LinkByEmailAsync"/> did.</summary>
public enum LinkOutcome
{
    /// <summary>The student has an account; a membership was added.</summary>
    Linked,

    /// <summary>The student has no account yet; the link waits for the first sign-in.</summary>
    Pending,

    /// <summary>The student already belongs to the group.</summary>
    AlreadyLinked,

    /// <summary>The address is already waiting for a first sign-in in this group.</summary>
    AlreadyPending,

    /// <summary>The address is not a student address of the institution, or its account is not a student's; nothing was written.</summary>
    NotStudent,
}

/// <summary>
/// Attaches a student, known by e-mail address, to a student group: at once when the student already has an account,
/// otherwise as a pending link that the first sign-in turns into a membership. It works inside the caller's unit of work
/// and opens none of its own, so the link commits or rolls back with whatever the caller does (group endpoints now,
/// roster imports later).
/// </summary>
public interface IStudentMembershipLinker
{
    /// <summary>
    /// Links <paramref name="email"/> to <paramref name="groupId"/> on <paramref name="scope"/>. The caller has already
    /// checked that the group exists and that the actor may change it. Nothing is committed here.
    /// </summary>
    Task<LinkOutcome> LinkByEmailAsync(IUnitOfWorkScope scope, Guid groupId, string email, CancellationToken ct);
}
