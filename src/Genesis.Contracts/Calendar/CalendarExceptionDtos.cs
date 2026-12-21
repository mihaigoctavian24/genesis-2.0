using System.Text.Json.Serialization;

namespace Genesis.Contracts.Calendar;

/// <summary>A calendar exception: a holiday, a no-teaching day or a makeup day.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Day">The date.</param>
/// <param name="Kind">Snake-case kind of the exception.</param>
/// <param name="FacultyId">Faculty the exception applies to, or null for the whole university.</param>
/// <param name="Note">Free note, or null.</param>
public sealed record CalendarExceptionDto(Guid Id, DateOnly Day, string Kind, Guid? FacultyId, string? Note);

/// <summary>Body of <c>POST /semesters/{id}/exceptions</c>.</summary>
/// <param name="Day">The date.</param>
/// <param name="Kind">Snake-case kind of the exception.</param>
/// <param name="FacultyId">Faculty scope, or null for the whole university.</param>
/// <param name="Note">Free note, or null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CalendarExceptionCreate(DateOnly Day, string Kind, Guid? FacultyId = null, string? Note = null);
