using System.Globalization;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The checks of a section replacement that need no data: the fields, the groups and the teachers each section names. A draft
/// section may have no teacher at all (the generation writes sections without any), and a section may have several teachers with
/// the same role, co-teaching included: the teacher table of the database design (P08.30) restricts only the role to
/// <c>main</c> or <c>assistant</c> and the pair of section and teacher to be unique.
/// </summary>
internal static class SectionRules
{
    /// <summary>The most sections one replacement carries.</summary>
    public const int MaxSections = 500;

    /// <summary>The most groups one section is made of.</summary>
    public const int MaxGroupsPerSection = 200;

    /// <summary>The most teachers one section has.</summary>
    public const int MaxTeachersPerSection = 20;

    /// <summary>Validates <paramref name="sections"/>; every problem is added to <paramref name="errors"/> under <c>sections[i].field</c>.</summary>
    public static void Validate(IReadOnlyList<SectionInput> sections, Dictionary<string, string[]> errors)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(errors);

        if (sections.Count > MaxSections)
        {
            errors["sections"] = [string.Create(CultureInfo.InvariantCulture, $"A request carries at most {MaxSections} sections.")];
            return;
        }

        var labels = new HashSet<(Guid, string)>();
        for (var i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            var at = string.Create(CultureInfo.InvariantCulture, $"sections[{i}]");
            if (section is null)
            {
                errors[at] = ["A section is required."];
                continue;
            }

            var label = AcademicValidation.Required(section.Label, at + ".label", AcademicValidation.MaxLabelLength, errors);
            if (label is not null && !labels.Add((section.ComponentId, label)))
            {
                errors[at + ".label"] = ["The component already has a section with this label in the request."];
            }

            if (section.ExpectedSize < 0)
            {
                errors[at + ".expectedSize"] = ["The expected size is 0 or more."];
            }

            ValidateGroups(section.GroupIds, at, errors);
            ValidateTeachers(section.Teachers, at, errors);
        }
    }

    private static void ValidateGroups(IReadOnlyList<Guid>? groups, string at, Dictionary<string, string[]> errors)
    {
        if (groups is null or { Count: 0 })
        {
            errors[at + ".groupIds"] = ["A section is made of at least one student group."];
        }
        else if (groups.Count > MaxGroupsPerSection)
        {
            errors[at + ".groupIds"] = [string.Create(CultureInfo.InvariantCulture, $"A section is made of at most {MaxGroupsPerSection} groups.")];
        }
        else if (groups.Distinct().Count() != groups.Count)
        {
            errors[at + ".groupIds"] = ["A group is named once in a section."];
        }
    }

    private static void ValidateTeachers(IReadOnlyList<SectionTeacherInput>? teachers, string at, Dictionary<string, string[]> errors)
    {
        if (teachers is null)
        {
            errors[at + ".teachers"] = ["The teachers are required; send an empty list for none."];
            return;
        }

        if (teachers.Count > MaxTeachersPerSection)
        {
            errors[at + ".teachers"] = [string.Create(CultureInfo.InvariantCulture, $"A section has at most {MaxTeachersPerSection} teachers.")];
            return;
        }

        var seen = new HashSet<Guid>();
        for (var t = 0; t < teachers.Count; t++)
        {
            var teacher = teachers[t];
            var field = string.Create(CultureInfo.InvariantCulture, $"{at}.teachers[{t}]");
            if (teacher is null)
            {
                errors[field] = ["A teacher is required."];
                continue;
            }

            AcademicValidation.OneOf(teacher.Role, SectionTeacherRoles.All, field + ".role", errors);
            if (!seen.Add(teacher.TeacherId))
            {
                errors[field + ".teacherId"] = ["A teacher is named once in a section."];
            }
        }
    }
}
