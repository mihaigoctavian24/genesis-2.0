using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The study programs (D-14): everyone signed in reads them, the secretariat of the owning faculty creates and changes them.
/// A program carries its time grid and its calendar mode. It is deactivated, never deleted; its faculty, code and cycle never change.
/// </summary>
internal sealed class Programs(AcademicWriter writer, AcademicAccess access, ReferenceDataCache cache, AcademicRowsCache rows)
{
    private const int MaxCodeLength = 32;

    /// <summary>The programs by faculty and code, optionally of one faculty, cycle or language, with the entity tag of the list.</summary>
    public async Task<AcademicResult<ListView<ProgramDto>>> ListAsync(Guid? faculty, string? cycle, string? language, string queryString, CancellationToken ct)
    {
        var programs = (await rows.ProgramsAsync(ct))
            .Where(p => (faculty is null || p.Program.FacultyId == faculty)
                        && (cycle is null || p.Program.Cycle == cycle)
                        && (language is null || p.Program.Language == language))
            .ToList();
        return AcademicResult.Success(new ListView<ProgramDto>(
            [.. programs.Select(p => p.Program)],
            AcademicViews.CollectionTag(AcademicViews.ListScope("programs", queryString), programs.Select(p => p.ETag))));
    }

    /// <summary>Creates a program in a faculty the caller manages; a code already used in the faculty is 409, an unknown time grid 422.</summary>
    public Task<AcademicResult<ProgramInfo>> CreateAsync(ProgramCreate? body, CancellationToken ct) =>
        writer.RunAsync(
            async scope =>
            {
                if (body is null)
                {
                    return AcademicValidation.InvalidResult<ProgramInfo>(new() { ["body"] = ["A program definition is required."] }, "The program is not valid.");
                }

                if (await access.RequireManageAsync(body.FacultyId, ct) is { } forbidden)
                {
                    return AcademicResult.Failed<ProgramInfo>(forbidden);
                }

                var errors = new Dictionary<string, string[]>();
                var code = AcademicValidation.Required(body.Code, "code", MaxCodeLength, errors);
                var name = AcademicValidation.Required(body.Name, "name", AcademicValidation.MaxNameLength, errors);
                AcademicValidation.OneOf(body.Cycle, ProgramValues.Cycles, "cycle", errors);
                AcademicValidation.OneOf(body.Language, ProgramValues.Languages, "language", errors);
                AcademicValidation.OneOf(body.StudyForm, ProgramValues.StudyForms, "studyForm", errors);
                AcademicValidation.OneOf(body.CalendarMode, ProgramValues.CalendarModes, "calendarMode", errors);
                AcademicValidation.InRange(body.DurationYears, ProgramValues.MinDurationYears, ProgramValues.MaxDurationYears, "durationYears", errors);
                if (body.TimeGridId == Guid.Empty)
                {
                    errors["timeGridId"] = ["A time grid is required."];
                }

                if (errors.Count > 0)
                {
                    return AcademicValidation.InvalidResult<ProgramInfo>(errors, "The program is not valid.");
                }

                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var program = new StudyProgram(body.FacultyId, code!, name!, body.Cycle)
                {
                    Language = body.Language,
                    StudyForm = body.StudyForm,
                    CalendarMode = body.CalendarMode,
                    TimeGridId = body.TimeGridId,
                    DurationYears = (short)body.DurationYears,
                    CreatedBy = scope.Context.UserId,
                };
                db.Programs.Add(program);
                await db.SaveChangesAsync(ct);
                cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicStructure, ReferenceTags.AcademicFaculty(program.FacultyId));
                return AcademicResult.Success(AcademicViews.ToInfo(program));
            },
            ct);

    /// <summary>Changes the given members of a program of a faculty the caller manages. Needs the row's entity tag, or the tag of the full list, in <c>If-Match</c>.</summary>
    public Task<AcademicResult<ProgramInfo>> PatchAsync(Guid id, ProgramPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var program = await db.Programs.FirstOrDefaultAsync(p => p.Id == id, ct);
                if (program is null)
                {
                    return AcademicValidation.NotFound<ProgramInfo>("program");
                }

                if (await access.RequireManageAsync(program.FacultyId, ct) is { } forbidden)
                {
                    return AcademicResult.Failed<ProgramInfo>(forbidden);
                }

                if (await AcademicPreconditions.CheckRowOrCollectionAsync(
                        request,
                        AcademicViews.ToInfo(program).ETag,
                        async () => AcademicViews.CollectionTag(
                            "programs",
                            (await db.Programs.AsNoTracking().ToListAsync(ct)).Select(p => AcademicViews.ToInfo(p).ETag))) is { } refused)
                {
                    return AcademicResult.Failed<ProgramInfo>(refused);
                }

                if (patch is null)
                {
                    return AcademicValidation.InvalidResult<ProgramInfo>(new() { ["body"] = ["A change is required."] }, "The program is not valid.");
                }

                var errors = new Dictionary<string, string[]>();
                var name = patch.Name is null ? program.Name : AcademicValidation.Required(patch.Name, "name", AcademicValidation.MaxNameLength, errors);
                if (patch.Language is not null)
                {
                    AcademicValidation.OneOf(patch.Language, ProgramValues.Languages, "language", errors);
                }

                if (patch.StudyForm is not null)
                {
                    AcademicValidation.OneOf(patch.StudyForm, ProgramValues.StudyForms, "studyForm", errors);
                }

                if (patch.CalendarMode is not null)
                {
                    AcademicValidation.OneOf(patch.CalendarMode, ProgramValues.CalendarModes, "calendarMode", errors);
                }

                if (patch.DurationYears is { } years)
                {
                    AcademicValidation.InRange(years, ProgramValues.MinDurationYears, ProgramValues.MaxDurationYears, "durationYears", errors);
                }

                if (patch.TimeGridId == Guid.Empty)
                {
                    errors["timeGridId"] = ["A time grid is required."];
                }

                if (errors.Count > 0)
                {
                    return AcademicValidation.InvalidResult<ProgramInfo>(errors, "The program is not valid.");
                }

                program.Name = name!;
                program.Language = patch.Language ?? program.Language;
                program.StudyForm = patch.StudyForm ?? program.StudyForm;
                program.CalendarMode = patch.CalendarMode ?? program.CalendarMode;
                program.TimeGridId = patch.TimeGridId ?? program.TimeGridId;
                program.DurationYears = (short)(patch.DurationYears ?? program.DurationYears);
                program.IsActive = patch.IsActive ?? program.IsActive;
                await db.SaveChangesAsync(ct);
                cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicStructure, ReferenceTags.AcademicFaculty(program.FacultyId));
                return AcademicResult.Success(AcademicViews.ToInfo(program));
            },
            ct);
    }
}
