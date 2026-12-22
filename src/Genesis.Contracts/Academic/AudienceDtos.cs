using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A student group an offering is taught to, with the state of the agreement when the group belongs to another faculty.</summary>
/// <param name="GroupId">The student group.</param>
/// <param name="GroupCode">The group's code.</param>
/// <param name="ProgramId">The programme of the group.</param>
/// <param name="FacultyId">The faculty of the group's programme: the faculty that decides a coupling.</param>
/// <param name="IsPrimary">True for the groups of the programme that owns the course; they cannot be removed from the audience.</param>
/// <param name="JointType"><c>none</c> (a group of the owning programme), <c>intra_faculty</c> (another programme of the initiating faculty) or <c>cross_faculty</c> (a group of another faculty).</param>
/// <param name="Status"><c>accepted</c>, or for a cross-faculty group <c>proposed</c> until the receiving faculty decides, then <c>accepted</c> or <c>rejected</c>.</param>
/// <param name="RequestedBy">The user who proposed a cross-faculty group.</param>
/// <param name="AcceptedBy">The user of the receiving faculty who accepted it.</param>
/// <param name="DecidedAt">When the receiving faculty decided.</param>
/// <param name="Comment">The reason of a rejection, or the comment of the receiving faculty on a proposal.</param>
/// <param name="Warnings">What a secretariat should check about the group, such as a section it takes part in that no room can hold; empty when there is none.</param>
public sealed record AudienceDto(
    Guid GroupId,
    string GroupCode,
    Guid ProgramId,
    Guid FacultyId,
    bool IsPrimary,
    string JointType,
    string Status,
    Guid? RequestedBy,
    Guid? AcceptedBy,
    DateTimeOffset? DecidedAt,
    string? Comment,
    IReadOnlyList<WarningDto> Warnings);

/// <summary>A student group in the audience a replacement request describes.</summary>
/// <param name="GroupId">An existing student group of the semester's academic year.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AudienceInput(Guid GroupId);
