namespace Genesis.Api.Infrastructure.Caching;

/// <summary>
/// The invalidation tags of the cached reference data. A tag is built only from internal identifiers, never from request
/// text, so a caller cannot choose a key or a tag.
/// </summary>
internal static class ReferenceTags
{
    /// <summary>The calendar rows of one semester: weeks, delivery periods, exceptions and planning phases.</summary>
    public static string Calendar(Guid semesterId) => $"ref:calendar:{semesterId:N}";

    /// <summary>The academic years and the semester list.</summary>
    public const string CalendarYears = "ref:calendar:years";

    /// <summary>The institution's time grids.</summary>
    public const string TimeGrids = "ref:time-grids";

    /// <summary>The buildings, rooms and room features.</summary>
    public const string Spaces = "ref:spaces";

    /// <summary>The academic structure of one faculty.</summary>
    public static string AcademicFaculty(Guid facultyId) => $"ref:academic:faculty:{facultyId:N}";

    /// <summary>The faculties, departments and programs across the institution.</summary>
    public const string AcademicStructure = "ref:academic:structure";
}
