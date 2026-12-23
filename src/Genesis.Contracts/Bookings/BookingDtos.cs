namespace Genesis.Contracts.Bookings;

/// <summary>Body of <c>POST /bookings</c>: a booking of the general secretariat on one room, once or on the weeks of a mask.</summary>
/// <param name="SemesterId">The semester the booking is made in; its commitments are written under that semester's lock.</param>
/// <param name="RoomId">The room to book; a divisible room occupies its parts and a part occupies its whole.</param>
/// <param name="Kind">One of <c>event</c>, <c>exam</c>, <c>maintenance</c> or <c>hold</c>; a <c>hold</c> must be sent with <paramref name="Hold"/>.</param>
/// <param name="PatternKind">Either <c>single</c> (on <paramref name="Date"/>) or <c>weekly</c> (on <paramref name="Weekday"/> in the weeks of the mask).</param>
/// <param name="Start">Start time of day in the institution's time zone.</param>
/// <param name="End">End time of day, exclusive.</param>
/// <param name="Title">What the booking is for.</param>
/// <param name="Weekday">ISO weekday, 1 = Monday to 7 = Sunday; required for a weekly booking.</param>
/// <param name="Date">The day of a single booking, in the institution's time zone.</param>
/// <param name="Weeks">The teaching weeks of a weekly booking, from 1; give this or <paramref name="WeekMaskHex"/>.</param>
/// <param name="WeekMaskHex">The weeks of a weekly booking as a hexadecimal bit set (<c>0x</c> prefix, bit w-1 is week w); never a JSON number.</param>
/// <param name="Hold">True for a provisional booking that lapses at <paramref name="ExpiresAt"/> unless it is confirmed.</param>
/// <param name="ExpiresAt">When a hold lapses; required with <paramref name="Hold"/>, absent otherwise.</param>
public sealed record BookingCreate(
    Guid SemesterId,
    Guid RoomId,
    string Kind,
    string PatternKind,
    TimeOnly Start,
    TimeOnly End,
    string Title,
    int? Weekday = null,
    DateOnly? Date = null,
    IReadOnlyList<int>? Weeks = null,
    string? WeekMaskHex = null,
    bool Hold = false,
    DateTimeOffset? ExpiresAt = null);

/// <summary>One occurrence of a booking: the interval it takes on the room.</summary>
/// <param name="Week">The teaching week the occurrence falls in; null for a day outside every teaching week.</param>
/// <param name="StartsAt">Start instant, with the offset of the institution's time zone.</param>
/// <param name="EndsAt">End instant, exclusive.</param>
/// <param name="Status">One of <c>confirmed</c>, <c>held</c>, <c>cancelled</c> or <c>expired</c> (a hold past its expiry, even before the cleanup has swept it).</param>
public sealed record BookingOccurrenceDto(int? Week, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Status);

/// <summary>A booking of the general secretariat.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="SemesterId">The semester.</param>
/// <param name="RoomId">The room.</param>
/// <param name="Kind">One of <c>event</c>, <c>exam</c>, <c>maintenance</c> or <c>hold</c>.</param>
/// <param name="PatternKind">Either <c>single</c> or <c>weekly</c>.</param>
/// <param name="Status">One of <c>held</c>, <c>confirmed</c>, <c>cancelled</c> or <c>expired</c>; a hold past its expiry reads as <c>expired</c> before the cleanup has swept it.</param>
/// <param name="Title">What the booking is for.</param>
/// <param name="Date">The day of a single booking.</param>
/// <param name="Weekday">ISO weekday of a weekly booking.</param>
/// <param name="Start">Start time of day in the institution's time zone.</param>
/// <param name="End">End time of day, exclusive.</param>
/// <param name="WeekMaskHex">The weeks of a weekly booking as a hexadecimal bit set; null for a single booking.</param>
/// <param name="Weeks">The teaching weeks of a weekly booking; empty for a single booking.</param>
/// <param name="ExpiresAt">When a hold lapses; null once it is confirmed.</param>
/// <param name="Occurrences">The intervals the booking takes on its room, by start.</param>
/// <param name="CreatedAt">When the booking was made.</param>
public sealed record BookingDto(
    Guid Id,
    Guid SemesterId,
    Guid RoomId,
    string Kind,
    string PatternKind,
    string Status,
    string Title,
    DateOnly? Date,
    int? Weekday,
    TimeOnly Start,
    TimeOnly End,
    string? WeekMaskHex,
    IReadOnlyList<int> Weeks,
    DateTimeOffset? ExpiresAt,
    IReadOnlyList<BookingOccurrenceDto> Occurrences,
    DateTimeOffset CreatedAt);
