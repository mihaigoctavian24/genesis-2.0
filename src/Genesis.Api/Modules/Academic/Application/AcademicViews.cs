using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>A list of items with the entity tag of the list.</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Items">The items in the order of the list.</param>
/// <param name="ETag">The list's entity tag.</param>
internal sealed record ListView<T>(IReadOnlyList<T> Items, string ETag);

/// <summary>The group tree of a programme and year with its entity tag.</summary>
/// <param name="Tree">The tree.</param>
/// <param name="ETag">The tag of the tree.</param>
internal sealed record GroupTreeView(GroupTreeDto Tree, string ETag);

/// <summary>The mapping of Academic rows to their API form and the entity tags they are served under.</summary>
internal static class AcademicViews
{
    public static FacultyInfo ToInfo(Faculty faculty) =>
        new(
            new FacultyDto(faculty.Id, faculty.ShortCode, faculty.Name, faculty.NameEn, faculty.Color, faculty.HomeBuildingId, faculty.IsActive),
            ConcurrencyHeaders.ForRow(faculty.Id, faculty.Version));

    public static DepartmentInfo ToInfo(Department department) =>
        new(
            new DepartmentDto(department.Id, department.Code, department.Name, department.NameEn, department.HomeFacultyId, department.IsActive),
            ConcurrencyHeaders.ForRow(department.Id, department.Version));

    public static ProgramInfo ToInfo(StudyProgram program) =>
        new(
            new ProgramDto(
                program.Id,
                program.FacultyId,
                program.Code,
                program.Name,
                program.Cycle,
                program.Language,
                program.StudyForm,
                program.CalendarMode,
                program.TimeGridId,
                program.DurationYears,
                program.IsActive),
            ConcurrencyHeaders.ForRow(program.Id, program.Version));

    public static GroupInfo ToInfo(StudentGroup group) =>
        new(
            new GroupDto(group.Id, group.ProgramId, group.AcademicYearId, group.ParentId, group.Kind, group.StudyYear, group.Code, group.Label, group.Size),
            ConcurrencyHeaders.ForRow(group.Id, group.Version));

    public static CourseInfo ToInfo(Course course) =>
        new(
            new CourseDto(
                course.Id,
                course.OwnerProgramId,
                course.Code,
                course.Name,
                course.NameEn,
                course.StudyYear,
                course.SemesterNo,
                course.Ects,
                NominalHours.FromJson(course.NominalWeeklyHoursJson),
                course.IsOptional,
                course.DepartmentId),
            ConcurrencyHeaders.ForRow(course.Id, course.Version));

    /// <summary>The tag of a collection: the same scope and rows give the same tag.</summary>
    public static string CollectionTag(string scope, IEnumerable<string> rowTags) =>
        ConcurrencyHeaders.ForCollection(scope, rowTags.Select(tag => (tag, 0u)));

    /// <summary>The scope of the tag of a whole resource list, or of a filtered one, which carries its query so two queries never share a tag.</summary>
    public static string ListScope(string name, string queryString) =>
        queryString.Length == 0 ? name : name + queryString;

    /// <summary>The scope of the tag of the flat list of one programme's groups in one academic year.</summary>
    public static string GroupListScope(Guid programId, Guid academicYearId) => $"groups:{programId:N}:{academicYearId:N}";

    /// <summary>The scope of the tag of the tree of one programme's groups in one academic year.</summary>
    public static string GroupTreeScope(Guid programId, Guid academicYearId) => $"groups-tree:{programId:N}:{academicYearId:N}";

    /// <summary>The nodes of a tree in the order the tree is served: study year, then level, then code.</summary>
    public static GroupTreeDto BuildTree(Guid programId, Guid academicYearId, IReadOnlyList<GroupDto> groups)
    {
        var sizes = GroupTreeRules.EffectiveSizes([.. groups.Select(g => new GroupNode(g.Id, g.ParentId, g.Kind, g.Size))]).Effective;
        var ids = groups.Select(g => g.Id).ToHashSet();
        var children = groups.Where(g => g.ParentId is { } p && ids.Contains(p)).ToLookup(g => g.ParentId!.Value);

        GroupTreeNodeDto Node(GroupDto group, int depth) =>
            new(
                group.Id,
                group.Kind,
                group.StudyYear,
                group.Code,
                group.Label,
                group.Size,
                sizes.GetValueOrDefault(group.Id),
                depth >= GroupKinds.All.Count
                    ? []
                    : [.. children[group.Id].OrderBy(c => c.Code, StringComparer.Ordinal).Select(c => Node(c, depth + 1))]);

        var roots = groups
            .Where(g => g.ParentId is not { } p || !ids.Contains(p))
            .OrderBy(g => g.StudyYear)
            .ThenBy(g => g.Code, StringComparer.Ordinal)
            .Select(g => Node(g, 1));
        return new GroupTreeDto(programId, academicYearId, [.. roots]);
    }
}
