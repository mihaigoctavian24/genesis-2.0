using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A student group of another faculty that an offering is taught to, and where the agreement of that faculty stands.</summary>
/// <param name="OfferingId">The offering.</param>
/// <param name="SemesterId">The semester of the offering.</param>
/// <param name="CourseCode">The code of the offered course.</param>
/// <param name="CourseName">The name of the offered course.</param>
/// <param name="InitiatingFacultyId">The faculty that offers the course and proposed the coupling.</param>
/// <param name="GroupId">The proposed student group.</param>
/// <param name="GroupCode">The group's code.</param>
/// <param name="ReceivingFacultyId">The faculty of the group's programme, which decides.</param>
/// <param name="Status"><c>proposed</c>, <c>accepted</c> or <c>rejected</c>.</param>
/// <param name="RequestedBy">The user who proposed it.</param>
/// <param name="AcceptedBy">The user of the receiving faculty who accepted it.</param>
/// <param name="DecidedAt">When the receiving faculty decided.</param>
/// <param name="Comment">The reason of a rejection, or the comment of the receiving faculty on a proposal.</param>
public sealed record CouplingDto(
    Guid OfferingId,
    Guid SemesterId,
    string CourseCode,
    string CourseName,
    Guid InitiatingFacultyId,
    Guid GroupId,
    string GroupCode,
    Guid ReceivingFacultyId,
    string Status,
    Guid? RequestedBy,
    Guid? AcceptedBy,
    DateTimeOffset? DecidedAt,
    string? Comment);

/// <summary>Body of <c>POST /offerings/{id}/audience/{groupId}/reject</c>.</summary>
/// <param name="Reason">Why the receiving faculty refuses, 1 to 1000 characters; the initiating faculty reads it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CouplingDecision(string Reason);

/// <summary>Body of <c>POST /offerings/{id}/audience/{groupId}/comment</c>.</summary>
/// <param name="Comment">What the receiving faculty asks to change, 1 to 1000 characters; the proposal stays undecided.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CouplingComment(string Comment);
