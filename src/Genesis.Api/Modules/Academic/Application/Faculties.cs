using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The faculties (D-14): everyone signed in reads them, administrators create them, administrators and the general secretariat
/// change them. A faculty is deactivated, never deleted; its short code never changes.
/// </summary>
internal sealed class Faculties(AcademicWriter writer, ReferenceDataCache cache, AcademicRowsCache rows)
{
    /// <summary>Every faculty by short code, with the entity tag of the list.</summary>
    public async Task<AcademicResult<ListView<FacultyDto>>> ListAsync(CancellationToken ct)
    {
        var faculties = await rows.FacultiesAsync(ct);
        return AcademicResult.Success(new ListView<FacultyDto>(
            [.. faculties.Select(f => f.Faculty)],
            AcademicViews.CollectionTag("faculties", faculties.Select(f => f.ETag))));
    }

    /// <summary>Creates a faculty; a short code already taken is 409, an invalid definition 422 with the field errors.</summary>
    public Task<AcademicResult<FacultyInfo>> CreateAsync(FacultyCreate? body, CancellationToken ct) =>
        writer.RunAsync(
            async scope =>
            {
                if (body is null)
                {
                    return AcademicValidation.InvalidResult<FacultyInfo>(new() { ["body"] = ["A faculty definition is required."] }, "The faculty is not valid.");
                }

                var errors = new Dictionary<string, string[]>();
                var shortCode = body.ShortCode?.Trim() ?? string.Empty;
                if (!Faculty.IsValidShortCode(shortCode))
                {
                    errors["shortCode"] = ["A short code is a capital letter followed by up to 15 capitals, digits or underscores."];
                }

                var name = AcademicValidation.Required(body.Name, "name", AcademicValidation.MaxNameLength, errors);
                var nameEn = AcademicValidation.Optional(body.NameEn, "nameEn", AcademicValidation.MaxNameLength, errors);
                var color = body.Color?.Trim() ?? string.Empty;
                if (!Faculty.IsValidColor(color))
                {
                    errors["color"] = ["A colour is written #RRGGBB."];
                }

                if (errors.Count > 0)
                {
                    return AcademicValidation.InvalidResult<FacultyInfo>(errors, "The faculty is not valid.");
                }

                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var faculty = new Faculty(shortCode, name!, color)
                {
                    NameEn = nameEn,
                    HomeBuildingId = body.HomeBuildingId,
                    CreatedBy = scope.Context.UserId,
                };
                db.Faculties.Add(faculty);
                await db.SaveChangesAsync(ct);
                cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicStructure);
                return AcademicResult.Success(AcademicViews.ToInfo(faculty));
            },
            ct);

    /// <summary>
    /// Changes the given members of a faculty. Needs the row's entity tag, or the tag of the list, in <c>If-Match</c> (428 absent,
    /// 412 stale, also when another request changed the row in between).
    /// </summary>
    public Task<AcademicResult<FacultyInfo>> PatchAsync(Guid id, FacultyPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var faculty = await db.Faculties.FirstOrDefaultAsync(f => f.Id == id, ct);
                if (faculty is null)
                {
                    return AcademicValidation.NotFound<FacultyInfo>("faculty");
                }

                if (await AcademicPreconditions.CheckRowOrCollectionAsync(
                        request,
                        AcademicViews.ToInfo(faculty).ETag,
                        async () => AcademicViews.CollectionTag(
                            "faculties",
                            (await db.Faculties.AsNoTracking().ToListAsync(ct)).Select(f => AcademicViews.ToInfo(f).ETag))) is { } refused)
                {
                    return AcademicResult.Failed<FacultyInfo>(refused);
                }

                if (patch is null)
                {
                    return AcademicValidation.InvalidResult<FacultyInfo>(new() { ["body"] = ["A change is required."] }, "The faculty is not valid.");
                }

                var errors = new Dictionary<string, string[]>();
                var name = patch.Name is null ? faculty.Name : AcademicValidation.Required(patch.Name, "name", AcademicValidation.MaxNameLength, errors);
                var nameEn = patch.NameEn is null ? faculty.NameEn : AcademicValidation.Optional(patch.NameEn, "nameEn", AcademicValidation.MaxNameLength, errors);
                var color = patch.Color is null ? faculty.Color : patch.Color.Trim();
                if (!Faculty.IsValidColor(color))
                {
                    errors["color"] = ["A colour is written #RRGGBB."];
                }

                if (patch.ClearHomeBuilding == true && patch.HomeBuildingId is not null)
                {
                    errors["clearHomeBuilding"] = ["Give a main building or ask to clear it, not both."];
                }

                if (patch.ClearHomeBuilding == true && patch.HomeBuildingId is not null)
                {
                    errors["clearHomeBuilding"] = ["Give a main building or ask to clear it, not both."];
                }

                if (errors.Count > 0)
                {
                    return AcademicValidation.InvalidResult<FacultyInfo>(errors, "The faculty is not valid.");
                }

                faculty.Name = name!;
                faculty.NameEn = nameEn;
                faculty.Color = color;
                faculty.HomeBuildingId = patch.ClearHomeBuilding == true ? null : patch.HomeBuildingId ?? faculty.HomeBuildingId;
                faculty.IsActive = patch.IsActive ?? faculty.IsActive;
                await db.SaveChangesAsync(ct);
                cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicStructure, ReferenceTags.AcademicFaculty(faculty.Id));
                return AcademicResult.Success(AcademicViews.ToInfo(faculty));
            },
            ct);
    }
}
