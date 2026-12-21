using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Derivation;

/// <summary>Input of <see cref="SeriesDerivation.Derive"/>.</summary>
/// <param name="SessionCount">Planned sessions N of one component, at least 1.</param>
/// <param name="Period">Weeks in which the component may be taught; non-empty.</param>
/// <param name="Policy">Recurrence policy.</param>
/// <param name="FixedParity">Fixed parity for derived or biweekly policies.</param>
/// <param name="ExplicitMask">Mask for the custom policy.</param>
public sealed record DerivationRequest(
    int SessionCount,
    WeekMask Period,
    RecurrencePolicy Policy,
    ParityChoice FixedParity = ParityChoice.Free,
    WeekMask? ExplicitMask = null);
