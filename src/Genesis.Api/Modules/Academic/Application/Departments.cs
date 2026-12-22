using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The departments (D-14): everyone signed in reads them, administrators and the general secretariat create and change them.
/// A department is deactivated, never deleted; its code never changes.
/// </summary>
internal sealed class Departments(AcademicWriter writer, ReferenceDataCache cache, AcademicRowsCache rows)
{
    /// <summary>The departments by code, optionally those of one host faculty and those active or not, with the entity tag of the list.</summary>
    public async Task<AcademicResult<ListView<DepartmentDto>>> ListAsync(Guid? faculty, bool? active, string queryString, CancellationToken ct)
    {
        var departments = (await rows.DepartmentsAsync(ct))
            .Where(d => (faculty is null || d.Department.HomeFacultyId == faculty) && (active is null || d.Department.IsActive == active))
            .ToList();
        return AcademicResult.Success(new ListView<DepartmentDto>(
            [.. departments.Select(d => d.Department)],
            AcademicViews.CollectionTag(AcademicViews.ListScope("departments", queryString), departments.Select(d => d.ETag))));
    }

    /// <summary>Creates a department; a code already taken is 409, an invalid definition 422 with the field errors.</summary>
    public Task<AcademicResult<DepartmentInfo>> CreateAsync(DepartmentCreate? body, CancellationToken ct) =>
        writer.RunAsync(
            async scope =>
            {
                if (body is null)
                {
                    return AcademicValidation.InvalidResult<DepartmentInfo>(new() { ["body"] = ["A department definition is required."] }, "The department is not valid.");
                }

                var errors = new Dictionary<string, string[]>();
                var code = body.Code?.Trim() ?? string.Empty;
                if (!UpperCode.IsValid(code))
                {
                    errors["code"] = ["A code is a capital letter followed by up to 15 capitals, digits or underscores."];
                }

                var name = AcademicValidation.Required(body.Name, "name", AcademicValidation.MaxNameLength, errors);
                var nameEn = AcademicValidation.Optional(body.NameEn, "nameEn", AcademicValidation.MaxNameLength, errors);
                if (errors.Count > 0)
                {
                    return AcademicValidation.InvalidResult<DepartmentInfo>(errors, "The department is not valid.");
                }

                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var department = new Department(code, name!)
                {
                    NameEn = nameEn,
                    HomeFacultyId = body.HomeFacultyId,
                    CreatedBy = scope.Context.UserId,
                };
                db.Departments.Add(department);
                await db.SaveChangesAsync(ct);
                cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicStructure);
                return AcademicResult.Success(AcademicViews.ToInfo(department));
            },
            ct);

    /// <summary>Changes the given members of a department. Needs the row's entity tag, or the tag of the full list, in <c>If-Match</c>.</summary>
    public Task<AcademicResult<DepartmentInfo>> PatchAsync(Guid id, DepartmentPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var department = await db.Departments.FirstOrDefaultAsync(d => d.Id == id, ct);
                if (department is null)
                {
                    return AcademicValidation.NotFound<DepartmentInfo>("department");
                }

                if (await AcademicPreconditions.CheckRowOrCollectionAsync(
                        request,
                        AcademicViews.ToInfo(department).ETag,
                        async () => AcademicViews.CollectionTag(
                            "departments",
                            (await db.Departments.AsNoTracking().ToListAsync(ct)).Select(d => AcademicViews.ToInfo(d).ETag))) is { } refused)
                {
                    return AcademicResult.Failed<DepartmentInfo>(refused);
                }

                if (patch is null)
                {
                    return AcademicValidation.InvalidResult<DepartmentInfo>(new() { ["body"] = ["A change is required."] }, "The department is not valid.");
                }

                var errors = new Dictionary<string, string[]>();
                var name = patch.Name is null ? department.Name : AcademicValidation.Required(patch.Name, "name", AcademicValidation.MaxNameLength, errors);
                var nameEn = patch.NameEn is null ? department.NameEn : AcademicValidation.Optional(patch.NameEn, "nameEn", AcademicValidation.MaxNameLength, errors);
                if (patch.ClearHomeFaculty == true && patch.HomeFacultyId is not null)
                {
                    errors["clearHomeFaculty"] = ["Give a host faculty or ask to clear it, not both."];
                }

                if (errors.Count > 0)
                {
                    return AcademicValidation.InvalidResult<DepartmentInfo>(errors, "The department is not valid.");
                }

                department.Name = name!;
                department.NameEn = nameEn;
                department.HomeFacultyId = patch.ClearHomeFaculty == true ? null : patch.HomeFacultyId ?? department.HomeFacultyId;
                department.IsActive = patch.IsActive ?? department.IsActive;
                await db.SaveChangesAsync(ct);
                cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicStructure);
                return AcademicResult.Success(AcademicViews.ToInfo(department));
            },
            ct);
    }
}
