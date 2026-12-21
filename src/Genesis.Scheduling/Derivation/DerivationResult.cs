using System.Collections.Immutable;

namespace Genesis.Scheduling.Derivation;

/// <summary>Outcome of a derivation: the series, or an error (no exceptions on the pure path).</summary>
public sealed record DerivationResult
{
    private DerivationResult(ImmutableArray<DerivedSeries> series, DerivationError? error)
    {
        Series = series;
        Error = error;
    }

    /// <summary>The derived series; empty on failure.</summary>
    public ImmutableArray<DerivedSeries> Series { get; }

    /// <summary>The error, or null on success.</summary>
    public DerivationError? Error { get; }

    /// <summary>True when the request was derived.</summary>
    public bool IsSuccess => Error is null;

    /// <summary>A successful result.</summary>
    public static DerivationResult Success(ImmutableArray<DerivedSeries> series) => new(series, null);

    /// <summary>A failed result.</summary>
    public static DerivationResult Failure(string code, string message) => new([], new DerivationError(code, message));

    /// <inheritdoc />
    public bool Equals(DerivationResult? other) =>
        other is not null && Error == other.Error && Series.AsSpan().SequenceEqual(other.Series.AsSpan());

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Error, Series.IsDefault ? 0 : Series.Length);
}
