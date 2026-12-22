using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Rules.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>
/// Translates the database's refusals of Rules writes to problem codes, so a constraint violation never surfaces as a 500 and
/// never names a constraint or a table. Anything not listed stays unexpected and is rethrown by the caller.
/// </summary>
internal static class RulesErrors
{
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";
    private const string InvalidText = "22P02";

    /// <summary>The failure for <paramref name="exception"/>, or null when it is not one the rules table reports.</summary>
    public static RulesResult<T>? Translate<T>(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is DbUpdateConcurrencyException)
        {
            return RulesResult.Failed<T>(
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
            CheckViolation when postgres.ConstraintName is "semester_archived" =>
                RulesResult.Failed<T>(StatusCodes.Status409Conflict, ErrorCodes.CalendarSemesterArchived, "The semester is archived and no longer accepts changes."),
            CheckViolation when postgres.ConstraintName is "scheduling_rule_weight_ck" =>
                RulesResult.Failed<T>(
                    StatusCodes.Status422UnprocessableEntity,
                    ErrorCodes.RulesWeightInvalid,
                    "A hard rule has no weight and a soft rule a weight from 1 to 1000.",
                    new Dictionary<string, string[]> { ["weight"] = ["A hard rule has no weight and a soft rule a weight from 1 to 1000."] }),
            CheckViolation when postgres.TableName is "scheduling_rule" => Invalid<T>("The request violates a rule of the scheduling rules."),
            ForeignKeyViolation => RulesResult.Failed<T>(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The request refers to a row that does not exist.",
                new Dictionary<string, string[]> { [postgres.ConstraintName?.Contains("faculty", StringComparison.Ordinal) == true ? "ownerFacultyId" : "semesterId"] = ["The row does not exist."] }),
            InvalidText => Invalid<T>("A value is outside what the rule can hold."),
            PostgresErrors.LockNotAvailable or PostgresErrors.DeadlockDetected =>
                RulesResult.Failed<T>(StatusCodes.Status409Conflict, ErrorCodes.PreconditionFailed, "The rules are being changed by another request; try again."),
            _ => null,
        };
    }

    private static RulesResult<T> Invalid<T>(string detail) =>
        RulesResult.Failed<T>(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail);
}
