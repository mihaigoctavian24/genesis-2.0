using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Api.Infrastructure.Persistence;

internal static class PostgresErrors
{
    /// <summary>SQLSTATE of a detected deadlock.</summary>
    public const string DeadlockDetected = "40P01";

    /// <summary>SQLSTATE of a serialization failure.</summary>
    public const string SerializationFailure = "40001";

    /// <summary>
    /// The PostgreSQL error behind <paramref name="exception"/>, looking through <see cref="DbUpdateException"/>
    /// and <see cref="DbUpdateConcurrencyException"/> wrappers; null when there is none.
    /// </summary>
    public static PostgresException? Unwrap(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres;
            }
        }

        return null;
    }

    /// <summary>Whether the failure is a deadlock or serialization failure that the caller may retry as a whole unit of work.</summary>
    public static bool IsRetryable(Exception exception) =>
        Unwrap(exception)?.SqlState is DeadlockDetected or SerializationFailure;
}
