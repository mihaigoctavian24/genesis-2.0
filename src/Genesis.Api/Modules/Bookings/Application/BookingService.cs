using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Bookings.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts;
using Genesis.Contracts.Bookings;
using Genesis.Contracts.Spaces;
using Npgsql;
using NpgsqlTypes;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>
/// The bookings of the general secretariat (SRS-SPA-07, D-18). Every write of a commitment goes through the ledger, inside the
/// transaction the ledger opens on the semester (ADR-0005, ADR-0014): the semester's lock is the first statement, the expired
/// holds of the room are cleaned next, the overlaps are checked and only then are the booking and its commitments written. A
/// weekly booking is a mask of weeks (ADR-0003) and becomes one commitment for each week of it; a divisible room is booked
/// together with its parts, and a part together with its whole (P08 section 3.1). Holds past their expiry are treated as
/// lapsed when they are read and before a write, until the expiry job sweeps them.
/// </summary>
internal sealed class BookingService(
    ICommitmentLedger ledger,
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    IRoomService rooms,
    ISemesterService semesters,
    ISemesterCalendar calendar,
    IInstitutionTimeZone institutionTimeZone,
    IIdempotencyStore idempotency,
    TimeProvider time)
{
    private static readonly string[] Statuses = ["held", "confirmed", "cancelled", "expired"];

    // The status a reader sees: a hold whose expiry has passed is expired although the cleanup has not swept it yet.
    private const string EffectiveStatus = "CASE WHEN b.status = 'held' AND b.expires_at <= now() THEN 'expired' ELSE b.status END";

    private static readonly string SelectSql =
        $"""
        SELECT b.id, b.semester_id, b.room_id, b.kind, b.pattern_kind, b.title, b.starts_at, b.ends_at, b.day_of_week,
               b.start_time, b.end_time, b.week_mask, {EffectiveStatus} AS status, b.status AS stored_status,
               b.expires_at, b.created_at
        FROM genesis.booking b
        """;

    // Commitments of the booking on its own room: the mirrored ones on the parts or the whole are the same use.
    private const string OccurrencesSql =
        """
        SELECT c.booking_id, lower(c.during), upper(c.during), c.status, c.expires_at
        FROM genesis.commitment c
        JOIN genesis.booking b ON b.id = c.booking_id AND c.resource_id = b.room_id
        WHERE c.booking_id = ANY(@ids)
        ORDER BY lower(c.during), c.id
        """;

    private const string InsertSql =
        """
        INSERT INTO genesis.booking (id, semester_id, room_id, kind, title, pattern_kind, starts_at, ends_at, day_of_week,
                                     start_time, end_time, week_mask, status, expires_at, requested_by, decided_by, decided_at, created_by)
        VALUES (@id, @semester, @room, @kind, @title, @pattern, @starts, @ends, @day, @start_time, @end_time, @mask, @status,
                @expires, @user, @user, now(), @user)
        RETURNING created_at
        """;

    // The holds of the room (and of its parts and whole) that have lapsed; the row locks keep a concurrent confirmation out.
    private const string LapsedHoldsSql =
        """
        SELECT id, kind FROM genesis.booking
        WHERE semester_id = @semester AND room_id = ANY(@rooms) AND status = 'held' AND expires_at <= now()
        ORDER BY id
        FOR UPDATE
        """;

    private const string LockRowSql = "SELECT status, kind, expires_at <= now() FROM genesis.booking WHERE id = @id FOR UPDATE";

    /// <summary>Makes a booking: single or weekly, confirmed or held.</summary>
    public async Task<BookingResult<BookingDto>> CreateAsync(BookingCreate? body, IdempotencyContext? idempotent, CancellationToken ct)
    {
        if (body is null)
        {
            return BookingResult.Failed<BookingDto>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The request needs a body.");
        }

        var errors = BookingExpansion.Validate(body, time.GetUtcNow());
        if (errors.Count > 0)
        {
            return Invalid<BookingDto>(errors);
        }

        var context = await WriteContextAsync(ct);
        try
        {
            await using var tx = await ledger.BeginAsync(body.SemesterId, context, ct);
            var scope = tx.Scope;

            // Another request with the same key may have finished while this one waited for the semester; the filter replays it.
            if (idempotent is not null && await idempotency.FindAsync(scope, idempotent.UserId, idempotent.Key, ct) is not null)
            {
                throw new IdempotencyReplayException();
            }

            var semester = await semesters.FindAsync(scope, body.SemesterId, ct);
            if (semester is null)
            {
                return BookingResult.Failed<BookingDto>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The semester does not exist.");
            }

            if (semester.Status == "archived")
            {
                return BookingResult.Failed<BookingDto>(StatusCodes.Status409Conflict, ErrorCodes.CalendarSemesterArchived, "The semester is archived and accepts no bookings.");
            }

            var room = await rooms.GetAsync(scope, body.RoomId, ct);
            if (room is null)
            {
                return BookingResult.Failed<BookingDto>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The room does not exist.");
            }

            if (!room.Room.IsActive)
            {
                return Invalid<BookingDto>(new Dictionary<string, string[]> { ["roomId"] = ["The room is not active."] });
            }

            var view = await calendar.GetAsync(scope, body.SemesterId, ct);
            if (view is null)
            {
                return BookingResult.Failed<BookingDto>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The semester does not exist.");
            }

            var zone = await institutionTimeZone.GetAsync(scope, ct);
            var expansion = BookingExpansion.Expand(body, view, zone, out var problem);
            if (expansion is null)
            {
                return problem == BookingExpansionProblem.OutsideSemester
                    ? BookingResult.Failed<BookingDto>(
                        StatusCodes.Status422UnprocessableEntity,
                        ErrorCodes.BookingsBookingOutsideSemester,
                        "The weeks of the booking are not weeks of the semester.",
                        new Dictionary<string, string[]> { [body.WeekMaskHex is null ? "weeks" : "weekMaskHex"] = ["Name weeks the semester has."] })
                    : Invalid<BookingDto>(new Dictionary<string, string[]> { ["start"] = ["That time does not exist on the day of the booking (the clocks go forward)."] });
            }

            var footprint = Footprint(room.Room);
            await ReleaseLapsedHoldsAsync(tx, body.SemesterId, footprint, ct);

            var bookingId = Guid.CreateVersion7();
            var status = body.Hold ? "held" : "confirmed";
            var drafts = footprint
                .SelectMany(resource => expansion.Slots.Select(slot => new CommitmentDraft(
                    "room",
                    resource,
                    slot.Start,
                    slot.End,
                    status,
                    body.Kind,
                    bookingId,
                    body.SemesterId,
                    FacultyId: null,
                    Title: body.Title.Trim(),
                    ExpiresAt: body.Hold ? body.ExpiresAt : null)))
                .ToList();

            var overlaps = await tx.FindOverlapsAsync(drafts, ct);
            if (overlaps.Count > 0)
            {
                return SlotTaken<BookingDto>(room.Room, FirstTaken(drafts, overlaps) ?? expansion.Slots[0], zone);
            }

            var createdAt = await InsertBookingAsync(scope, bookingId, body, expansion, status, ct);
            await tx.InsertBatchAsync(drafts, ct);

            var occurrences = expansion.Slots
                .Select(slot => new BookingOccurrenceDto(slot.Week, TimeZoneInfo.ConvertTime(slot.Start, zone), TimeZoneInfo.ConvertTime(slot.End, zone), status))
                .ToList();
            var dto = new BookingDto(
                bookingId,
                body.SemesterId,
                body.RoomId,
                body.Kind,
                body.PatternKind,
                status,
                body.Title.Trim(),
                body.PatternKind == "single" ? body.Date : null,
                body.PatternKind == "weekly" ? body.Weekday : null,
                Truncate(body.Start),
                Truncate(body.End),
                body.PatternKind == "weekly" ? expansion.Mask.ToHex() : null,
                body.PatternKind == "weekly" ? [.. expansion.Mask.Weeks()] : [],
                body.Hold ? body.ExpiresAt : null,
                occurrences,
                createdAt);

            if (idempotent is not null)
            {
                await idempotency.CompleteAsync(scope, idempotent, StatusCodes.Status201Created, dto, Location(bookingId), ct);
            }

            await tx.CommitAsync(ct);
            return BookingResult.Success(dto);
        }
        catch (CommitmentConflictException conflict)
        {
            return Refused<BookingDto>(conflict, null);
        }
    }

    /// <summary>Turns a hold into a confirmed booking; one that is not held, or whose hold has lapsed, is 409.</summary>
    public async Task<BookingResult<BookingDto>> ConfirmAsync(Guid id, IdempotencyContext? idempotent, CancellationToken ct)
    {
        var semesterId = await SemesterOfAsync(id, ct);
        if (semesterId is null)
        {
            return NotFound<BookingDto>();
        }

        var context = await WriteContextAsync(ct);
        try
        {
            await using var tx = await ledger.BeginAsync(semesterId.Value, context, ct);
            var scope = tx.Scope;
            if (idempotent is not null && await idempotency.FindAsync(scope, idempotent.UserId, idempotent.Key, ct) is not null)
            {
                throw new IdempotencyReplayException();
            }

            var row = await LockRowAsync(scope, id, ct);
            if (row is null)
            {
                return NotFound<BookingDto>();
            }

            if (row.Status == "expired" || (row.Status == "held" && row.Lapsed))
            {
                // The lapse is made permanent even though the confirmation is refused.
                if (row.Status == "held")
                {
                    await tx.CancelBySourceAsync(row.Kind, id, ct);
                    await SetStatusAsync(scope, id, "expired", ct);
                    await tx.CommitAsync(ct);
                }

                return BookingResult.Failed<BookingDto>(StatusCodes.Status409Conflict, ErrorCodes.BookingsBookingHoldExpired, "The hold on the booking has lapsed.");
            }

            if (row.Status != "held")
            {
                return BookingResult.Failed<BookingDto>(StatusCodes.Status409Conflict, ErrorCodes.BookingsBookingNotHeld, "Only a booking that is held can be confirmed.");
            }

            if (await tx.ConfirmHeldAsync(row.Kind, id, ct) == 0)
            {
                return BookingResult.Failed<BookingDto>(StatusCodes.Status409Conflict, ErrorCodes.BookingsBookingHoldExpired, "The hold on the booking has lapsed.");
            }

            await using (var update = new NpgsqlCommand(
                "UPDATE genesis.booking SET status = 'confirmed', expires_at = NULL, decided_by = @user, decided_at = now() WHERE id = @id",
                scope.Connection,
                scope.Transaction))
            {
                update.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = id });
                update.Parameters.Add(new NpgsqlParameter("user", NpgsqlDbType.Uuid) { Value = scope.Context.UserId });
                await update.ExecuteNonQueryAsync(ct);
            }

            var dto = (await ReadAsync(scope, [id], ct))[0];
            if (idempotent is not null)
            {
                await idempotency.CompleteAsync(scope, idempotent, StatusCodes.Status200OK, dto, null, ct);
            }

            await tx.CommitAsync(ct);
            return BookingResult.Success(dto);
        }
        catch (CommitmentConflictException conflict)
        {
            return Refused<BookingDto>(conflict, null);
        }
    }

    /// <summary>Cancels a booking and frees its commitments; cancelling one that already ended is a no-op that answers 200.</summary>
    public async Task<BookingResult<BookingDto>> CancelAsync(Guid id, IdempotencyContext? idempotent, CancellationToken ct)
    {
        var semesterId = await SemesterOfAsync(id, ct);
        if (semesterId is null)
        {
            return NotFound<BookingDto>();
        }

        var context = await WriteContextAsync(ct);
        try
        {
            await using var tx = await ledger.BeginAsync(semesterId.Value, context, ct);
            var scope = tx.Scope;
            if (idempotent is not null && await idempotency.FindAsync(scope, idempotent.UserId, idempotent.Key, ct) is not null)
            {
                throw new IdempotencyReplayException();
            }

            var row = await LockRowAsync(scope, id, ct);
            if (row is null)
            {
                return NotFound<BookingDto>();
            }

            if (row.Status is not ("cancelled" or "expired" or "rejected"))
            {
                await tx.CancelBySourceAsync(row.Kind, id, ct);
                await SetStatusAsync(scope, id, "cancelled", ct);
            }

            var dto = (await ReadAsync(scope, [id], ct))[0];
            if (idempotent is not null)
            {
                await idempotency.CompleteAsync(scope, idempotent, StatusCodes.Status200OK, dto, null, ct);
            }

            await tx.CommitAsync(ct);
            return BookingResult.Success(dto);
        }
        catch (CommitmentConflictException conflict)
        {
            return Refused<BookingDto>(conflict, null);
        }
    }

    /// <summary>One booking of the caller's view, or 404 when it does not exist.</summary>
    public async Task<BookingResult<BookingDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        var found = await ReadAsync(scope, [id], ct);
        return found.Count == 0 ? NotFound<BookingDto>() : BookingResult.Success(found[0]);
    }

    /// <summary>The bookings of a semester, newest first, with the filters of the request.</summary>
    public async Task<BookingResult<Page<BookingDto>>> ListAsync(string? semester, Guid? room, string? kind, string? status, string? cursor, int? limit, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(semester))
        {
            errors["semester"] = ["The semester is required."];
        }

        if (kind is not null && !BookingExpansion.Kinds.Contains(kind, StringComparer.Ordinal))
        {
            errors["kind"] = ["Use event, exam, maintenance or hold."];
        }

        if (status is not null && !Statuses.Contains(status, StringComparer.Ordinal))
        {
            errors["status"] = ["Use held, confirmed, cancelled or expired."];
        }

        if (limit is < 1 or > PageCursor.MaxLimit)
        {
            errors["limit"] = [string.Create(CultureInfo.InvariantCulture, $"Use between 1 and {PageCursor.MaxLimit}.")];
        }

        if (errors.Count > 0)
        {
            return Invalid<Page<BookingDto>>(errors);
        }

        DateTimeOffset cursorKey = default;
        Guid cursorId = default;
        if (cursor is not null && !PageCursor.TryDecode(cursor, out cursorKey, out cursorId))
        {
            return BookingResult.Failed<Page<BookingDto>>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The cursor is not valid.");
        }

        var take = limit ?? PageCursor.DefaultLimit;
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        var resolved = await semesters.ResolveAsync(scope, semester, ct);
        switch (resolved.Outcome)
        {
            case SemesterReferenceOutcome.Malformed:
                return Invalid<Page<BookingDto>>(new Dictionary<string, string[]> { ["semester"] = ["Use a semester identifier or current."] });
            case SemesterReferenceOutcome.NotFound:
                return BookingResult.Failed<Page<BookingDto>>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The semester does not exist.");
            case SemesterReferenceOutcome.NoCurrent:
                return BookingResult.Failed<Page<BookingDto>>(StatusCodes.Status404NotFound, ErrorCodes.SemesterNotCurrent, "No semester is current or upcoming.");
        }

        var sql =
            $"""
            SELECT b.id FROM genesis.booking b
            WHERE b.semester_id = @semester
              AND (@room::uuid IS NULL OR b.room_id = @room)
              AND (@kind::text IS NULL OR b.kind = @kind)
              AND (@status::text IS NULL OR {EffectiveStatus} = @status)
              AND (@has_cursor = false OR b.created_at < @cursor_key OR (b.created_at = @cursor_key AND b.id < @cursor_id))
            ORDER BY b.created_at DESC, b.id DESC
            LIMIT @take
            """;
        var ids = new List<Guid>();
        await using (var command = new NpgsqlCommand(sql, scope.Connection, scope.Transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("semester", NpgsqlDbType.Uuid) { Value = resolved.Semester!.Id });
            command.Parameters.Add(new NpgsqlParameter("room", NpgsqlDbType.Uuid) { Value = (object?)room ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("kind", NpgsqlDbType.Text) { Value = (object?)kind ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = (object?)status ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("has_cursor", NpgsqlDbType.Boolean) { Value = cursor is not null });
            command.Parameters.Add(new NpgsqlParameter("cursor_key", NpgsqlDbType.TimestampTz) { Value = cursor is null ? DateTime.UnixEpoch : cursorKey.UtcDateTime });
            command.Parameters.Add(new NpgsqlParameter("cursor_id", NpgsqlDbType.Uuid) { Value = cursor is null ? Guid.Empty : cursorId });
            command.Parameters.Add(new NpgsqlParameter("take", NpgsqlDbType.Integer) { Value = take + 1 });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                ids.Add(reader.GetGuid(0));
            }
        }

        var more = ids.Count > take;
        var page = await ReadAsync(scope, [.. ids.Take(take)], ct);
        var next = more && page.Count > 0 ? PageCursor.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return BookingResult.Success(new Page<BookingDto>(page, next, more));
    }

    // The route's policy admits administrators and the general secretariat; the registry's row-level policy knows only the secretariat's
    // role for a commitment that belongs to no faculty, so an administrator writes bookings in the secretariat's name.
    private async Task<RlsContext> WriteContextAsync(CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        return context.Roles.Contains(AppRoles.GeneralSecretariat, StringComparer.Ordinal)
            ? context
            : context with { Roles = [.. context.Roles, AppRoles.GeneralSecretariat] };
    }

    private static string Location(Guid id) => $"/api/v1/bookings/{id}";

    private static TimeOnly Truncate(TimeOnly value) => new(value.Hour, value.Minute, value.Second);

    private static BookingResult<T> Invalid<T>(IReadOnlyDictionary<string, string[]> errors) =>
        BookingResult.Failed<T>(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, "The request is not valid.", errors);

    private static BookingResult<T> NotFound<T>() =>
        BookingResult.Failed<T>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, UndisclosedResource.Detail);

    // The room itself, its parts when it is divisible, and its whole when it is a part: the registry's exclusion works per resource.
    private static Guid[] Footprint(RoomDto room) => [room.Id, .. room.PartRoomIds, .. room.WholeRoomIds];

    private static BookingSlot? FirstTaken(IReadOnlyList<CommitmentDraft> drafts, IReadOnlyList<CommitmentOverlap> overlaps) =>
        drafts
            .Where(d => overlaps.Any(o => o.ResourceId == d.ResourceId && o.Start < d.End && d.Start < o.End))
            .OrderBy(d => d.Start)
            .Select(d => new BookingSlot(null, d.Start, d.End))
            .FirstOrDefault();

    private static BookingResult<T> SlotTaken<T>(RoomDto room, BookingSlot slot, TimeZoneInfo zone)
    {
        var start = TimeZoneInfo.ConvertTime(slot.Start, zone);
        var end = TimeZoneInfo.ConvertTime(slot.End, zone);
        return BookingResult.Failed<T>(
            StatusCodes.Status409Conflict,
            ErrorCodes.BookingsBookingSlotTaken,
            "The room is already taken in that interval.",
            parameters: new Dictionary<string, string>
            {
                ["room"] = $"{room.BuildingCode} {room.Number}",
                ["interval"] = string.Create(CultureInfo.InvariantCulture, $"{start:yyyy-MM-ddTHH:mm:sszzz}/{end:yyyy-MM-ddTHH:mm:sszzz}"),
            });
    }

    private static BookingResult<T> Refused<T>(CommitmentConflictException conflict, RoomDto? room) =>
        conflict.Code switch
        {
            ErrorCodes.CommitmentOverlap or ErrorCodes.CommitmentOverrideCoverage =>
                BookingResult.Failed<T>(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.BookingsBookingSlotTaken,
                    "The room is already taken in that interval.",
                    parameters: room is null ? null : new Dictionary<string, string> { ["room"] = $"{room.BuildingCode} {room.Number}" }),
            ErrorCodes.CommitmentSemesterBusy or ErrorCodes.CommitmentDeadlock =>
                BookingResult.Failed<T>(StatusCodes.Status503ServiceUnavailable, conflict.Code, "The semester is busy; try again."),
            ErrorCodes.CommitmentForbidden =>
                BookingResult.Failed<T>(StatusCodes.Status403Forbidden, conflict.Code, "You may not write this booking."),
            _ => BookingResult.Failed<T>(StatusCodes.Status422UnprocessableEntity, ErrorCodes.CommitmentInvalid, "The booking is not valid."),
        };

    private async Task<Guid?> SemesterOfAsync(Guid id, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var command = new NpgsqlCommand("SELECT semester_id FROM genesis.booking WHERE id = @id", scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = id });
        return await command.ExecuteScalarAsync(ct) as Guid?;
    }

    private static async Task<LockedRow?> LockRowAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(LockRowSql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = id });
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new LockedRow(reader.GetString(0), reader.GetString(1), !reader.IsDBNull(2) && reader.GetBoolean(2))
            : null;
    }

    private static async Task SetStatusAsync(IUnitOfWorkScope scope, Guid id, string status, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("UPDATE genesis.booking SET status = @status WHERE id = @id", scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = id });
        command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = status });
        await command.ExecuteNonQueryAsync(ct);
    }

    // The lapsed holds of other bookings must not block this one: their commitments are cancelled through the ledger and the
    // bookings are marked expired, in this transaction.
    private static async Task ReleaseLapsedHoldsAsync(ILedgerTransaction tx, Guid semesterId, Guid[] roomIds, CancellationToken ct)
    {
        var lapsed = new List<(Guid Id, string Kind)>();
        await using (var command = new NpgsqlCommand(LapsedHoldsSql, tx.Scope.Connection, tx.Scope.Transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("semester", NpgsqlDbType.Uuid) { Value = semesterId });
            command.Parameters.Add(new NpgsqlParameter("rooms", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = roomIds });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                lapsed.Add((reader.GetGuid(0), reader.GetString(1)));
            }
        }

        foreach (var (id, kind) in lapsed)
        {
            await tx.CancelBySourceAsync(kind, id, ct);
            await SetStatusAsync(tx.Scope, id, "expired", ct);
        }
    }

    private static async Task<DateTimeOffset> InsertBookingAsync(
        IUnitOfWorkScope scope,
        Guid id,
        BookingCreate body,
        BookingExpansionResult expansion,
        string status,
        CancellationToken ct)
    {
        var single = body.PatternKind == "single";
        await using var command = new NpgsqlCommand(InsertSql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = id });
        command.Parameters.Add(new NpgsqlParameter("semester", NpgsqlDbType.Uuid) { Value = body.SemesterId });
        command.Parameters.Add(new NpgsqlParameter("room", NpgsqlDbType.Uuid) { Value = body.RoomId });
        command.Parameters.Add(new NpgsqlParameter("kind", NpgsqlDbType.Text) { Value = body.Kind });
        command.Parameters.Add(new NpgsqlParameter("title", NpgsqlDbType.Text) { Value = body.Title.Trim() });
        command.Parameters.Add(new NpgsqlParameter("pattern", NpgsqlDbType.Text) { Value = body.PatternKind });
        command.Parameters.Add(new NpgsqlParameter("starts", NpgsqlDbType.TimestampTz) { Value = single ? expansion.Slots[0].Start.UtcDateTime : DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("ends", NpgsqlDbType.TimestampTz) { Value = single ? expansion.Slots[0].End.UtcDateTime : DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("day", NpgsqlDbType.Smallint) { Value = single ? DBNull.Value : (short)body.Weekday!.Value });
        command.Parameters.Add(new NpgsqlParameter("start_time", NpgsqlDbType.Time) { Value = single ? DBNull.Value : Truncate(body.Start) });
        command.Parameters.Add(new NpgsqlParameter("end_time", NpgsqlDbType.Time) { Value = single ? DBNull.Value : Truncate(body.End) });
        command.Parameters.Add(new NpgsqlParameter("mask", NpgsqlDbType.Bigint) { Value = single ? DBNull.Value : expansion.Mask.ToInt64() });
        command.Parameters.Add(new NpgsqlParameter("status", NpgsqlDbType.Text) { Value = status });
        command.Parameters.Add(new NpgsqlParameter("expires", NpgsqlDbType.TimestampTz) { Value = body.Hold ? body.ExpiresAt!.Value.UtcDateTime : DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter("user", NpgsqlDbType.Uuid) { Value = scope.Context.UserId });
        var created = (DateTime)(await command.ExecuteScalarAsync(ct))!;
        return new DateTimeOffset(DateTime.SpecifyKind(created, DateTimeKind.Utc));
    }

    private async Task<IReadOnlyList<BookingDto>> ReadAsync(IUnitOfWorkScope scope, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0)
        {
            return [];
        }

        var rows = new List<BookingRow>();
        await using (var command = new NpgsqlCommand(SelectSql + " WHERE b.id = ANY(@ids)", scope.Connection, scope.Transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new BookingRow(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetGuid(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.IsDBNull(6) ? null : Utc(reader.GetDateTime(6)),
                    reader.IsDBNull(7) ? null : Utc(reader.GetDateTime(7)),
                    reader.IsDBNull(8) ? null : reader.GetInt16(8),
                    reader.IsDBNull(9) ? null : reader.GetFieldValue<TimeOnly>(9),
                    reader.IsDBNull(10) ? null : reader.GetFieldValue<TimeOnly>(10),
                    reader.IsDBNull(11) ? null : reader.GetInt64(11),
                    reader.GetString(12),
                    reader.IsDBNull(14) ? null : Utc(reader.GetDateTime(14)),
                    Utc(reader.GetDateTime(15))));
            }
        }

        var zone = await institutionTimeZone.GetAsync(scope, ct);
        var views = new Dictionary<Guid, SemesterCalendarView?>();
        foreach (var semesterId in rows.Select(r => r.SemesterId).Distinct())
        {
            views[semesterId] = await calendar.GetAsync(scope, semesterId, ct);
        }

        var slots = new Dictionary<Guid, List<(DateTimeOffset Start, DateTimeOffset End, string Status, DateTimeOffset? Expiry)>>();
        await using (var command = new NpgsqlCommand(OccurrencesSql, scope.Connection, scope.Transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = rows.Select(r => r.Id).ToArray() });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var id = reader.GetGuid(0);
                if (!slots.TryGetValue(id, out var list))
                {
                    slots[id] = list = [];
                }

                list.Add((Utc(reader.GetDateTime(1)), Utc(reader.GetDateTime(2)), reader.GetString(3), reader.IsDBNull(4) ? null : Utc(reader.GetDateTime(4))));
            }
        }

        var now = time.GetUtcNow();
        var byId = rows.ToDictionary(r => r.Id);
        return [.. ids.Where(byId.ContainsKey).Select(id => ToDto(byId[id], slots.GetValueOrDefault(id) ?? [], views[byId[id].SemesterId], zone, now))];
    }

    private static BookingDto ToDto(
        BookingRow row,
        List<(DateTimeOffset Start, DateTimeOffset End, string Status, DateTimeOffset? Expiry)> slots,
        SemesterCalendarView? view,
        TimeZoneInfo zone,
        DateTimeOffset now)
    {
        var weekly = row.PatternKind == "weekly";
        var occurrences = slots
            .Select(slot =>
            {
                var start = TimeZoneInfo.ConvertTime(slot.Start, zone);
                var status = row.Status == "expired" || (slot.Status == "held" && slot.Expiry <= now) ? "expired" : slot.Status;
                return new BookingOccurrenceDto(view?.WeekOf(DateOnly.FromDateTime(start.DateTime)), start, TimeZoneInfo.ConvertTime(slot.End, zone), status);
            })
            .ToList();

        var localStart = row.StartsAt is { } s ? TimeZoneInfo.ConvertTime(s, zone) : (DateTimeOffset?)null;
        var localEnd = row.EndsAt is { } e ? TimeZoneInfo.ConvertTime(e, zone) : (DateTimeOffset?)null;
        return new BookingDto(
            row.Id,
            row.SemesterId,
            row.RoomId,
            row.Kind,
            row.PatternKind,
            row.Status,
            row.Title,
            weekly ? null : localStart is { } ls ? DateOnly.FromDateTime(ls.DateTime) : null,
            weekly ? row.DayOfWeek : null,
            weekly ? row.StartTime ?? default : localStart is { } a ? TimeOnly.FromDateTime(a.DateTime) : default,
            weekly ? row.EndTime ?? default : localEnd is { } b ? TimeOnly.FromDateTime(b.DateTime) : default,
            weekly ? BookingExpansion.ToHex(row.WeekMask) : null,
            weekly ? BookingExpansion.ToWeeks(row.WeekMask) : [],
            row.Status == "held" ? row.ExpiresAt : null,
            occurrences,
            row.CreatedAt);
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record LockedRow(string Status, string Kind, bool Lapsed);

    private sealed record BookingRow(
        Guid Id,
        Guid SemesterId,
        Guid RoomId,
        string Kind,
        string PatternKind,
        string Title,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        short? DayOfWeek,
        TimeOnly? StartTime,
        TimeOnly? EndTime,
        long? WeekMask,
        string Status,
        DateTimeOffset? ExpiresAt,
        DateTimeOffset CreatedAt);
}
