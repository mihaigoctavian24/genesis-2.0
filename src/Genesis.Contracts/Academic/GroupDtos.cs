using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A node of the student-group tree of a programme in an academic year.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="ProgramId">The programme the tree belongs to.</param>
/// <param name="AcademicYearId">The academic year the structure is valid in.</param>
/// <param name="ParentId">The parent node; null on a <c>year</c> node.</param>
/// <param name="Kind"><c>year</c>, <c>series</c>, <c>group</c> or <c>subgroup</c>.</param>
/// <param name="StudyYear">Year of study, 1 to 6.</param>
/// <param name="Code">Code, unique within the programme and academic year.</param>
/// <param name="Label">Display label.</param>
/// <param name="Size">The stored size: entered on a leaf, an optional override on an inner node.</param>
/// <param name="Warnings">
/// What a secretariat should check after <c>POST /groups</c>, such as a parent that kept its size as an override because the size
/// does not equal the sum of its children; empty when there is none, and null on every other answer.
/// </param>
public sealed record GroupDto(
    Guid Id,
    Guid ProgramId,
    Guid AcademicYearId,
    Guid? ParentId,
    string Kind,
    int StudyYear,
    string Code,
    string Label,
    int? Size,
    IReadOnlyList<WarningDto>? Warnings = null);

/// <summary>Body of <c>POST /groups</c>.</summary>
/// <param name="Kind"><c>year</c>, <c>series</c>, <c>group</c> or <c>subgroup</c>; a child has the level immediately below its parent.</param>
/// <param name="Code">Code, unique within the programme and academic year.</param>
/// <param name="ParentId">The parent node; required except on a <c>year</c> node, which has none.</param>
/// <param name="ProgramId">The programme; required on a <c>year</c> node, inherited from the parent otherwise.</param>
/// <param name="AcademicYearId">The academic year; required on a <c>year</c> node, inherited from the parent otherwise.</param>
/// <param name="StudyYear">Year of study, 1 to 6; required on a <c>year</c> node, inherited from the parent otherwise.</param>
/// <param name="Label">Display label; the code when absent.</param>
/// <param name="Size">Number of students; required on a leaf, an optional override on an inner node.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GroupCreate(
    string Kind,
    string Code,
    Guid? ParentId = null,
    Guid? ProgramId = null,
    Guid? AcademicYearId = null,
    int? StudyYear = null,
    string? Label = null,
    int? Size = null);

/// <summary>Body of <c>PATCH /groups/{id}</c>; a null member is absent (F-15). The place of a node in the tree never changes.</summary>
/// <param name="Code">New code, or null.</param>
/// <param name="Label">New label, or null.</param>
/// <param name="Size">New size, or null.</param>
/// <param name="ClearSize">True removes the stored size of an inner node, so its size is the sum of its leaves again.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GroupPatch(string? Code = null, string? Label = null, int? Size = null, bool? ClearSize = null);

/// <summary>A node of <see cref="GroupTreeDto"/> with its children.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Kind"><c>year</c>, <c>series</c>, <c>group</c> or <c>subgroup</c>.</param>
/// <param name="StudyYear">Year of study.</param>
/// <param name="Code">Code.</param>
/// <param name="Label">Display label.</param>
/// <param name="Size">The stored size: entered on a leaf, an override on an inner node, otherwise null.</param>
/// <param name="EffectiveSize">The size that counts: the leaf's size, an inner node's override or else the sum of its leaves.</param>
/// <param name="Children">The nodes one level down, by code.</param>
public sealed record GroupTreeNodeDto(
    Guid Id,
    string Kind,
    int StudyYear,
    string Code,
    string Label,
    int? Size,
    int EffectiveSize,
    IReadOnlyList<GroupTreeNodeDto> Children);

/// <summary>The group tree of a programme in an academic year (<c>GET /groups?tree=true</c>).</summary>
/// <param name="ProgramId">The programme.</param>
/// <param name="AcademicYearId">The academic year.</param>
/// <param name="Roots">The <c>year</c> nodes, by study year then code.</param>
public sealed record GroupTreeDto(Guid ProgramId, Guid AcademicYearId, IReadOnlyList<GroupTreeNodeDto> Roots);
