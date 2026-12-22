using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Calendar.Public;

/// <summary>How a semester reference of a request resolved.</summary>
public enum SemesterReferenceOutcome
{
    /// <summary>The semester was found.</summary>
    Found,

    /// <summary>The text is neither <c>current</c> nor an identifier.</summary>
    Malformed,

    /// <summary>No visible semester has the identifier.</summary>
    NotFound,

    /// <summary>The text is <c>current</c> and no semester is current or upcoming.</summary>
    NoCurrent,
}

/// <summary>The result of resolving a semester reference.</summary>
/// <param name="Outcome">How the reference resolved.</param>
/// <param name="Semester">The semester when <paramref name="Outcome"/> is <see cref="SemesterReferenceOutcome.Found"/>.</param>
public sealed record SemesterReferenceResult(SemesterReferenceOutcome Outcome, SemesterSummary? Semester);

/// <summary>The semester reference of a route or query: an identifier, or the alias <c>current</c>.</summary>
public static class SemesterReference
{
    /// <summary>The alias of the current semester.</summary>
    public const string Current = "current";

    /// <summary>Resolves <paramref name="reference"/> in the caller's transaction.</summary>
    public static async Task<SemesterReferenceResult> ResolveAsync(this ISemesterService semesters, IUnitOfWorkScope scope, string? reference, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(semesters);

        if (string.Equals(reference, Current, StringComparison.Ordinal))
        {
            var current = await semesters.FindCurrentAsync(scope, ct);
            return current is null
                ? new SemesterReferenceResult(SemesterReferenceOutcome.NoCurrent, null)
                : new SemesterReferenceResult(SemesterReferenceOutcome.Found, current);
        }

        if (!Guid.TryParse(reference, out var id))
        {
            return new SemesterReferenceResult(SemesterReferenceOutcome.Malformed, null);
        }

        var found = await semesters.FindAsync(scope, id, ct);
        return found is null
            ? new SemesterReferenceResult(SemesterReferenceOutcome.NotFound, null)
            : new SemesterReferenceResult(SemesterReferenceOutcome.Found, found);
    }
}
