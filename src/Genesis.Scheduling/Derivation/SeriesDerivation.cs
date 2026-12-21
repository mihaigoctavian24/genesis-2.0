using System.Collections.Immutable;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Derivation;

/// <summary>
/// Derives the recurrence series of one component from its session count and period (P10 Algorithm P10.1,
/// BR-05..BR-10, D-05..D-08). Pure and deterministic; persists nothing.
/// Compound alternate_with series are not derived here (D-09).
/// </summary>
public static class SeriesDerivation
{
    /// <summary>Upper bound on N, so the number of weekly series stays bounded.</summary>
    public const int MaxSessionCount = 10_000;

    private const string InvalidInput = "derivation.invalid_input";
    private const string ParityMismatch = "derivation.parity_count_mismatch";
    private const string CustomEmpty = "derivation.custom_mask_empty";
    private const string CustomOutside = "derivation.custom_mask_outside_period";

    /// <summary>
    /// Derives the series; refusals come back as <see cref="DerivationResult.Error"/>. The fixed parity applies only to the
    /// derived and biweekly policies and the explicit mask only to the custom policy; each is ignored elsewhere.
    /// </summary>
    public static DerivationResult Derive(DerivationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SessionCount is < 1 or > MaxSessionCount)
        {
            return DerivationResult.Failure(InvalidInput, $"SessionCount must be within 1..{MaxSessionCount}.");
        }

        if (request.Period.IsEmpty)
        {
            return DerivationResult.Failure(InvalidInput, "The period has no weeks.");
        }

        if (!Enum.IsDefined(request.FixedParity))
        {
            return DerivationResult.Failure(InvalidInput, "Unknown parity choice.");
        }

        return request.Policy switch
        {
            RecurrencePolicy.Derived => DeriveFromCount(request),
            RecurrencePolicy.Weekly => Single(SeriesPattern.Weekly, [request.Period], false),
            RecurrencePolicy.Biweekly => DeriveBiweekly(request),
            RecurrencePolicy.Custom => DeriveCustom(request),
            _ => DerivationResult.Failure(InvalidInput, "Unknown recurrence policy."),
        };
    }

    private static DerivationResult DeriveFromCount(DerivationRequest request)
    {
        var period = request.Period;
        var width = period.Count;
        var full = request.SessionCount / width;
        var rest = request.SessionCount - (full * width);

        var series = ImmutableArray.CreateBuilder<DerivedSeries>(full + 1);
        for (var i = 1; i <= full; i++)
        {
            series.Add(new DerivedSeries(i, SeriesPattern.Weekly, [period], false));
        }

        if (rest == 0)
        {
            return DerivationResult.Success(series.ToImmutable());
        }

        var ordinal = full + 1;
        if (request.FixedParity != ParityChoice.Free)
        {
            var fixedMask = ParityMask(period, request.FixedParity);
            if (fixedMask.Count != rest)
            {
                return DerivationResult.Failure(
                    ParityMismatch,
                    $"The chosen parity gives {fixedMask.Count} sessions per period, not {rest}.");
            }

            series.Add(new DerivedSeries(ordinal, SeriesPattern.Biweekly, [fixedMask], false));
            return DerivationResult.Success(series.ToImmutable());
        }

        var domain = BiweeklyOptions(period).Where(m => m.Count == rest).ToImmutableArray();
        if (rest == width / 2 || rest == (width + 1) / 2)
        {
            if (!domain.IsEmpty)
            {
                series.Add(new DerivedSeries(ordinal, SeriesPattern.Biweekly, domain, false));
                return DerivationResult.Success(series.ToImmutable());
            }
        }

        series.Add(new DerivedSeries(ordinal, SeriesPattern.Custom, [UniformMask.Spread(period, rest)], true));
        return DerivationResult.Success(series.ToImmutable());
    }

    private static DerivationResult DeriveBiweekly(DerivationRequest request)
    {
        var period = request.Period;
        if (request.FixedParity != ParityChoice.Free)
        {
            var fixedMask = ParityMask(period, request.FixedParity);
            return fixedMask.IsEmpty
                ? DerivationResult.Failure(ParityMismatch, "The chosen parity has no week in the period.")
                : Single(SeriesPattern.Biweekly, [fixedMask], false);
        }

        var odd = ParityMask(period, ParityChoice.Odd);
        var even = ParityMask(period, ParityChoice.Even);
        if (odd.Count == even.Count)
        {
            return Single(SeriesPattern.Biweekly, [odd, even], false);
        }

        // Unequal parities: the parity with more weeks wins. On a contiguous period that is always the parity of its
        // first week (BR-09, Q-04); on a non-contiguous one (D-08) it keeps a "biweekly" series from losing most weeks.
        return Single(SeriesPattern.Biweekly, [odd.Count > even.Count ? odd : even], false);
    }

    private static DerivationResult DeriveCustom(DerivationRequest request)
    {
        var mask = request.ExplicitMask;
        if (mask is not { IsEmpty: false })
        {
            return DerivationResult.Failure(CustomEmpty, "The custom mask has no weeks.");
        }

        return mask.Value.IsSubsetOf(request.Period)
            ? Single(SeriesPattern.Custom, [mask.Value], false)
            : DerivationResult.Failure(CustomOutside, "The custom mask has weeks outside the period.");
    }

    private static DerivationResult Single(SeriesPattern pattern, ImmutableArray<WeekMask> domain, bool ambiguous) =>
        DerivationResult.Success([new DerivedSeries(1, pattern, domain, ambiguous)]);

    private static WeekMask ParityMask(WeekMask period, ParityChoice parity) => parity switch
    {
        ParityChoice.Odd => WeekMask.Odd(WeekMask.MaxWeeks).Within(period),
        ParityChoice.Even => WeekMask.Even(WeekMask.MaxWeeks).Within(period),
        _ => throw new ArgumentOutOfRangeException(nameof(parity), parity, "Only an odd or even parity has a mask."),
    };

    private static ImmutableArray<WeekMask> BiweeklyOptions(WeekMask period) =>
        [ParityMask(period, ParityChoice.Odd), ParityMask(period, ParityChoice.Even)];
}
