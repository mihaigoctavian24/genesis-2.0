using System.Collections.Immutable;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Derivation;

/// <summary>One series produced by the derivation.</summary>
/// <param name="Ordinal">Stable ordinal, 1-based: weekly series first, then the biweekly or custom one (BR-08).</param>
/// <param name="Pattern">Series shape.</param>
/// <param name="MaskDomain">Admissible masks; one element unless a biweekly parity is still free.</param>
/// <param name="Ambiguous">True when the mask was spread uniformly because no regular pattern fits (case C).</param>
public readonly record struct DerivedSeries(int Ordinal, SeriesPattern Pattern, ImmutableArray<WeekMask> MaskDomain, bool Ambiguous);
