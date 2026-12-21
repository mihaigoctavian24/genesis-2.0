using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Modules.Availability.Domain;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Contracts.Availability;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>The mapping of teacher rows to their API form and the entity tags they are served under.</summary>
internal static class TeacherViews
{
    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 16 };

    /// <summary>The faculties a teacher is affiliated with: the primary faculty and each assignment.</summary>
    public static HashSet<Guid> Faculties(Teacher teacher, IEnumerable<TeacherFacultyAssignment> assignments) =>
        [teacher.FacultyId, .. assignments.Select(a => a.FacultyId)];

    /// <summary>The teacher in its API form; the address is left out unless <paramref name="withEmail"/>.</summary>
    public static TeacherDto ToDto(Teacher teacher, IEnumerable<TeacherFacultyAssignment> assignments, bool withEmail)
    {
        ArgumentNullException.ThrowIfNull(teacher);
        return new TeacherDto(
            teacher.Id,
            withEmail ? teacher.Email : null,
            teacher.FullName,
            teacher.AcademicTitle,
            teacher.FacultyId,
            teacher.DepartmentId,
            teacher.Employment,
            Preferences(teacher.PreferencesJson),
            teacher.IsActive,
            teacher.UserId is not null,
            Affiliations(teacher, assignments));
    }

    /// <summary>The teacher with the address and the tag the changes need.</summary>
    public static TeacherInfo ToInfo(Teacher teacher, IEnumerable<TeacherFacultyAssignment> assignments)
    {
        var rows = assignments.ToList();
        return new TeacherInfo(ToDto(teacher, rows, withEmail: true), Tag(teacher, rows, withEmail: true));
    }

    /// <summary>
    /// The tag of a teacher: the row and the affiliations, which live in another table and so do not change the row's version.
    /// The tag of a view without the address differs from the tag of the full view.
    /// </summary>
    public static string Tag(Teacher teacher, IEnumerable<TeacherFacultyAssignment> assignments, bool withEmail) =>
        ConcurrencyHeaders.ForCollection(
            $"teacher:{teacher.Id:N}:{(withEmail ? "full" : "public")}",
            assignments.Select(a => ($"{a.FacultyId:N}:{a.Role}", 0u)).Append(("row", teacher.Version)));

    /// <summary>The affiliations by faculty: the assignments, and the primary faculty when it has no assignment.</summary>
    public static List<TeacherAffiliationDto> Affiliations(Teacher teacher, IEnumerable<TeacherFacultyAssignment> assignments)
    {
        var list = assignments.Select(a => new TeacherAffiliationDto(a.FacultyId, a.Role)).ToList();
        if (list.TrueForAll(a => a.FacultyId != teacher.FacultyId))
        {
            list.Add(new TeacherAffiliationDto(teacher.FacultyId, DefaultRole(teacher.Employment)));
        }

        list.Sort((a, b) => a.FacultyId.CompareTo(b.FacultyId));
        return list;
    }

    /// <summary>The way a faculty is affiliated when the request does not say: tenured for a tenured teacher, associate otherwise.</summary>
    public static string DefaultRole(string employment) => employment == "tenured" ? "tenured" : "associate";

    private static JsonElement Preferences(string json)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json, ParseOptions);
        return document.RootElement.Clone();
    }
}
