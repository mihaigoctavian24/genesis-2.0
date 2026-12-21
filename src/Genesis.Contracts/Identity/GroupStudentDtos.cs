using System.Text.Json.Serialization;

namespace Genesis.Contracts.Identity;

/// <summary>The students of one group: the accounts that belong to it and the addresses waiting for a first sign-in.</summary>
/// <param name="Members">Students with an account, in name order.</param>
/// <param name="Pending">Student e-mail addresses that become members at their first sign-in, in alphabetical order.</param>
public sealed record GroupStudentsDto(IReadOnlyList<GroupMemberDto> Members, IReadOnlyList<string> Pending);

/// <summary>A student account that belongs to a group; only what the secretariat needs to recognise the person.</summary>
/// <param name="UserId">The account id.</param>
/// <param name="Email">The student's e-mail address.</param>
/// <param name="DisplayName">The name shown in the interface.</param>
public sealed record GroupMemberDto(Guid UserId, string Email, string DisplayName);

/// <summary>Body of <c>POST /groups/{groupId}/students</c>.</summary>
/// <param name="Email">The student's address; it must be on one of the institution's student domains.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GroupStudentAdd(string Email);

/// <summary>Body of <c>POST /groups/{groupId}/students/pending/remove</c>.</summary>
/// <param name="Email">The pending address to remove from the group.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GroupStudentPendingRemove(string Email);

/// <summary>What adding a student to a group did.</summary>
/// <param name="Outcome"><c>linked</c>, <c>pending</c>, <c>already_linked</c> or <c>already_pending</c>.</param>
public sealed record GroupStudentAddResult(string Outcome);
