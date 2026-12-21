using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>The time grids with the entity tag of the collection.</summary>
/// <param name="Grids">The grids by name.</param>
/// <param name="ETag">The collection entity tag over the grids and their row tags.</param>
internal sealed record TimeGridsView(IReadOnlyList<TimeGridDto> Grids, string ETag);

/// <summary>A time grid with the entity tag of its row.</summary>
/// <param name="Grid">The grid in its API form.</param>
/// <param name="ETag">The row's entity tag.</param>
internal sealed record TimeGridView(TimeGridDto Grid, string ETag);

/// <summary>
/// The time grids of the institution (D-16): reading is open to every signed-in user, creating and changing is for the
/// general secretariat. There is no delete, because programs reference their grid. A grid change is audited; it does not
/// re-check placements already made on the grid, which the planning and generation phases validate themselves.
/// </summary>
internal sealed class TimeGrids(IUnitOfWork unitOfWork, ICallerContext caller, ReferenceDataCache cache, CalendarRowsCache rows)
{
    private const int MaxNameLength = 100;
    private const int MaxSessionMinutes = 720;

    /// <summary>Every grid, by name.</summary>
    public async Task<CalendarResult<TimeGridsView>> ListAsync(CancellationToken ct)
    {
        var grids = await rows.TimeGridsAsync(ct);
        return CalendarResult<TimeGridsView>.Success(new TimeGridsView(
            [.. grids.Select(g => g.Grid)],
            ConcurrencyHeaders.ForCollection("time-grids", grids.Select(g => (g.ETag, 0u)))));
    }

    /// <summary>One grid with its entity tag, or 404.</summary>
    public async Task<CalendarResult<TimeGridView>> GetAsync(Guid id, CancellationToken ct)
    {
        var view = await rows.TimeGridAsync(id, ct);
        return view is null ? NotFound() : CalendarResult<TimeGridView>.Success(view);
    }

    /// <summary>Creates a grid; a name already taken is 409, an invalid definition 422 with the field errors.</summary>
    public async Task<CalendarResult<TimeGridView>> CreateAsync(TimeGridCreate? body, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);

        var errors = new Dictionary<string, string[]>();
        var name = ValidName(body?.Name, errors);
        var valid = body is null
            ? null
            : Check(body.TickMinutes, body.DayWindow, body.StartTimes, errors);
        var sessionMinutes = body is null ? Domain.TimeGrid.DefaultSessionMinutes : CheckSessionMinutes(body.SessionMinutes ?? Domain.TimeGrid.DefaultSessionMinutes, body.DayWindow, errors);
        if (body is null || valid is null || errors.Count > 0)
        {
            return Invalid<TimeGridView>(errors, body is null);
        }

        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var grid = new Domain.TimeGrid(name!, (short)valid.TickMinutes, valid.DayWindowJson, valid.StartTimesJson, sessionMinutes) { CreatedBy = context.UserId };
            db.TimeGrids.Add(grid);
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.TimeGrids);
            await scope.CommitAsync(ct);
            return CalendarResult<TimeGridView>.Success(ToView(grid));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<TimeGridView>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>
    /// Changes the given members of a grid; the result is validated as a whole. Needs the row's entity tag in <c>If-Match</c>
    /// (428 absent, 412 stale, also when another request changed the row in between).
    /// </summary>
    public async Task<CalendarResult<TimeGridView>> PatchAsync(Guid id, TimeGridPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var grid = await db.TimeGrids.FirstOrDefaultAsync(g => g.Id == id, ct);
            if (grid is null)
            {
                return NotFound();
            }

            if (Preconditions.Check(request, ConcurrencyHeaders.ForRow(grid.Id, grid.Version)) is { } refused)
            {
                return CalendarResult<TimeGridView>.Failed(refused);
            }

            if (patch is null)
            {
                return Invalid<TimeGridView>([], missingBody: true);
            }

            var errors = new Dictionary<string, string[]>();
            var name = patch.Name is null ? grid.Name : ValidName(patch.Name, errors);
            var (currentWindow, currentStarts) = TimeGridJson.ToApi(grid.DayWindowJson, grid.StartTimesJson);
            var valid = Check(
                patch.TickMinutes ?? grid.TickMinutes,
                patch.DayWindow ?? currentWindow,
                patch.StartTimes ?? currentStarts,
                errors);
            var sessionMinutes = CheckSessionMinutes(patch.SessionMinutes ?? grid.SessionMinutes, patch.DayWindow ?? currentWindow, errors);
            if (valid is null || errors.Count > 0)
            {
                return Invalid<TimeGridView>(errors, missingBody: false);
            }

            // jsonb normalises whitespace, so the stored text is compared by content: a change that restates the same grid writes nothing.
            var (newWindow, newStarts) = TimeGridJson.ToApi(valid.DayWindowJson, valid.StartTimesJson);
            grid.Name = name!;
            grid.TickMinutes = (short)valid.TickMinutes;
            grid.SessionMinutes = sessionMinutes;
            if (!SameWindows(currentWindow, newWindow))
            {
                grid.DayWindowJson = valid.DayWindowJson;
            }

            if (!currentStarts.SequenceEqual(newStarts, StringComparer.Ordinal))
            {
                grid.StartTimesJson = valid.StartTimesJson;
            }

            await db.SaveChangesAsync(ct);

            db.ChangeTracker.Clear();
            var saved = await db.TimeGrids.AsNoTracking().FirstAsync(g => g.Id == id, ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.TimeGrids);
            await scope.CommitAsync(ct);
            return CalendarResult<TimeGridView>.Success(ToView(saved));
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request changed the row between the load and the save. Its committed version is visible to a new
            // statement (read committed), so the 412 carries the current tag like every other refused precondition.
            db.ChangeTracker.Clear();
            var current = await db.TimeGrids.AsNoTracking().Where(g => g.Id == id).Select(g => (uint?)g.Version).FirstOrDefaultAsync(ct);
            return CalendarResult<TimeGridView>.Failed(new CalendarFailure(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.",
                CurrentETag: current is { } version ? ConcurrencyHeaders.ForRow(id, version) : null));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<TimeGridView>(exception) is { } failure)
        {
            return failure;
        }
    }

    public static TimeGridDto ToDto(Domain.TimeGrid grid)
    {
        var (window, starts) = TimeGridJson.ToApi(grid.DayWindowJson, grid.StartTimesJson);
        return new TimeGridDto(grid.Id, grid.Name, grid.TickMinutes, window, starts, grid.SessionMinutes);
    }

    internal static TimeGridView ToView(Domain.TimeGrid grid) => new(ToDto(grid), ConcurrencyHeaders.ForRow(grid.Id, grid.Version));

    private static bool SameWindows(IReadOnlyDictionary<string, DayWindowDto> left, IReadOnlyDictionary<string, DayWindowDto> right) =>
        left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out var other) && other == pair.Value);

    private static string? ValidName(string? name, Dictionary<string, string[]> errors)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            errors["name"] = [string.Create(CultureInfo.InvariantCulture, $"A name has 1 to {MaxNameLength} characters.")];
            return null;
        }

        return trimmed;
    }

    private static ValidGrid? Check(int tick, IReadOnlyDictionary<string, DayWindowDto>? windows, IReadOnlyList<string>? starts, Dictionary<string, string[]> errors)
    {
        var (grid, gridErrors) = TimeGridJson.Validate(tick, windows, starts);
        foreach (var (key, messages) in gridErrors)
        {
            errors[key] = messages;
        }

        return grid;
    }

    // A session is a positive multiple of 5 minutes, at most 720, and fits in the widest day window of the grid; windows that are
    // not valid are reported by the grid's own validation, so an unreadable window is skipped here.
    private static short CheckSessionMinutes(int minutes, IReadOnlyDictionary<string, DayWindowDto>? windows, Dictionary<string, string[]> errors)
    {
        if (minutes is <= 0 or > MaxSessionMinutes || minutes % 5 != 0)
        {
            errors["sessionMinutes"] = [string.Create(CultureInfo.InvariantCulture, $"A session lasts a multiple of 5 minutes, from 5 to {MaxSessionMinutes}.")];
            return Domain.TimeGrid.DefaultSessionMinutes;
        }

        var widest = windows?.Values
            .Where(w => w is not null)
            .Select(w => TimeOnly.TryParseExact(w.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                && TimeOnly.TryParseExact(w.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
                    ? (int)(end - start).TotalMinutes
                    : 0)
            .DefaultIfEmpty(0)
            .Max() ?? 0;
        if (widest > 0 && minutes > widest)
        {
            errors["sessionMinutes"] = [string.Create(CultureInfo.InvariantCulture, $"A session cannot be longer than the widest day window ({widest} minutes).")];
        }

        return (short)minutes;
    }

    private static CalendarResult<T> Invalid<T>(Dictionary<string, string[]> errors, bool missingBody)
    {
        if (missingBody)
        {
            errors = new Dictionary<string, string[]> { ["body"] = ["A time grid definition is required."] };
        }

        return CalendarResult<T>.Failed(
            StatusCodes.Status422UnprocessableEntity,
            ErrorCodes.ValidationFailed,
            "The time grid is not valid.",
            errors);
    }

    private static CalendarResult<TimeGridView> NotFound() =>
        CalendarResult<TimeGridView>.Failed(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The time grid does not exist.");
}
