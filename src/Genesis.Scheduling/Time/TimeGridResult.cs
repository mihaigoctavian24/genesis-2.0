using System.Collections.Immutable;

namespace Genesis.Scheduling.Time;

/// <summary>
/// Outcome of building a <see cref="TimeGrid"/>: the grid, or the list of what is wrong with the definition. Equality
/// compares the grid by reference and the errors element by element.
/// </summary>
public sealed record TimeGridResult
{
    private TimeGridResult(TimeGrid? grid, ImmutableArray<string> errors)
    {
        Grid = grid;
        Errors = errors;
    }

    /// <summary>The grid; null when there are errors.</summary>
    public TimeGrid? Grid { get; }

    /// <summary>Stable English messages, each naming the offending member and index.</summary>
    public ImmutableArray<string> Errors { get; }

    /// <summary>True when the definition is valid.</summary>
    public bool IsValid => Grid is not null;

    /// <inheritdoc />
    public bool Equals(TimeGridResult? other) =>
        other is not null && ReferenceEquals(Grid, other.Grid) && Errors.AsSpan().SequenceEqual(other.Errors.AsSpan());

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Grid, Errors.Length);

    internal static TimeGridResult Success(TimeGrid grid) => new(grid, []);

    internal static TimeGridResult Failure(ImmutableArray<string> errors) => new(null, errors);
}
