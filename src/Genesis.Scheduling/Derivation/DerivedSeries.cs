using System.Collections.Immutable;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Derivation;

/// <summary>One series produced by the derivation.</summary>
/// <param name="Ordinal">Stable ordinal, 1-based: weekly series first, then the biweekly or custom one (BR-08).</param>
/// <param name="Pattern">Series shape.</param>
/// <param name="MaskDomain">Admissible masks; one element unless a biweekly parity is still free.</param>
/// <param name="Ambiguous">True when the mask was spread uniformly because no regular pattern fits (case C).</param>
/// <remarks>Equality compares the mask domain element by element, not by array reference.</remarks>
public readonly record struct DerivedSeries(int Ordinal, SeriesPattern Pattern, ImmutableArray<WeekMask> MaskDomain, bool Ambiguous)
{
    /// <inheritdoc />
    public bool Equals(DerivedSeries other) =>
        Ordinal == other.Ordinal && Pattern == other.Pattern && Ambiguous == other.Ambiguous
        && MaskDomain.AsSpan().SequenceEqual(other.MaskDomain.AsSpan());

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Ordinal, Pattern, Ambiguous, MaskDomain.IsDefault ? 0 : MaskDomain.Length);
}
