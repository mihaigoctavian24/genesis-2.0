using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Spaces.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Spaces.Application;

/// <summary>
/// Translates the database's refusals of Spaces writes to problem codes, so a constraint violation never surfaces as a 500 and
/// never names a constraint or a table. Anything not listed stays unexpected and is rethrown by the caller.
/// </summary>
internal static class SpacesErrors
{
    private const string UniqueViolation = "23505";
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";
    private const string InvalidText = "22P02";
    private const string NumericOutOfRange = "22003";

    /// <summary>The failure for <paramref name="exception"/>, or null when it is not one the Spaces tables report.</summary>
    public static SpacesResult<T>? Translate<T>(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is DbUpdateConcurrencyException)
        {
            return SpacesResult.Failed<T>(
                StatusCodes.Status412PreconditionFailed,
                ErrorCodes.PreconditionFailed,
                "The resource changed since it was read; fetch it again and retry.");
        }

        var postgres = PostgresErrors.Unwrap(exception);
        if (postgres is null)
        {
            return null;
        }

        return postgres.SqlState switch
        {
            UniqueViolation => postgres.ConstraintName switch
            {
                "room_number_uk" => Conflict<T>(ErrorCodes.SpacesRoomDuplicate, "The building already has a room with this number."),
                "building_code_uk" => Conflict<T>(ErrorCodes.SpacesBuildingDuplicate, "A building with this code already exists."),
                "room_composition_part_uk" => SpacesResult.Failed<T>(
                    StatusCodes.Status422UnprocessableEntity, ErrorCodes.SpacesRoomCompositionInvalid, "A part already belongs to another divisible room."),
                "room_composition_pkey" => SpacesResult.Failed<T>(
                    StatusCodes.Status412PreconditionFailed, ErrorCodes.PreconditionFailed, "The resource changed since it was read; fetch it again and retry."),
                _ => null,
            },
            CheckViolation when postgres.ConstraintName is "room_capacity_ck" =>
                Invalid<T>("A virtual room has no capacity and every other room needs one."),
            CheckViolation when postgres.ConstraintName is "room_policy_ck" =>
                Invalid<T>("A priority or restricted room needs a priority faculty."),
            CheckViolation when postgres.TableName is "room" or "building" or "room_feature_definition" =>
                Invalid<T>("The request violates a rule of the room data."),
            ForeignKeyViolation when postgres.TableName is "room" or "building" or "room_composition" =>
                Invalid<T>("The request refers to a row that does not exist."),
            InvalidText or NumericOutOfRange => Invalid<T>("A value is outside what the room data can hold."),
            PostgresErrors.LockNotAvailable or PostgresErrors.DeadlockDetected =>
                Conflict<T>(ErrorCodes.SpacesRoomBusy, "The room data is being changed by another request; try again."),
            _ => null,
        };
    }

    private static SpacesResult<T> Conflict<T>(string code, string detail) =>
        SpacesResult.Failed<T>(StatusCodes.Status409Conflict, code, detail);

    private static SpacesResult<T> Invalid<T>(string detail) =>
        SpacesResult.Failed<T>(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail);
}
