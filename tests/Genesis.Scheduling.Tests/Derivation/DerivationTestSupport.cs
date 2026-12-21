using System.Globalization;
using Genesis.Scheduling.Derivation;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Derivation;

internal static class DerivationTestSupport
{
    public static readonly WeekMask Full = WeekMask.Range(1, 14);
    public static readonly WeekMask M1 = WeekMask.Range(1, 7);
    public static readonly WeekMask M2 = WeekMask.Range(8, 14);

    public static IReadOnlyList<DerivedSeries> Ok(WeekMask period, int n, RecurrencePolicy policy = RecurrencePolicy.Derived,
        ParityChoice parity = ParityChoice.Free, WeekMask? explicitMask = null)
    {
        var result = SeriesDerivation.Derive(new DerivationRequest(n, period, policy, parity, explicitMask));
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        return result.Series;
    }

    public static ulong[] Domain(DerivedSeries s) => [.. s.MaskDomain.Select(m => m.Bits)];

    /// <summary>
    /// Derives on a fresh thread under the Turkish culture and an Arabic UI culture, so a dependence on thread state,
    /// culture-sensitive formatting or comparison would show up as a different result.
    /// </summary>
    public static DerivationResult DeriveOnAnotherThreadAndCulture(DerivationRequest request)
    {
        DerivationResult? result = null;
        var thread = new Thread(() =>
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar-SA");
            result = SeriesDerivation.Derive(request);
        });
        thread.Start();
        thread.Join();
        return result ?? throw new InvalidOperationException("The derivation thread produced no result.");
    }
}
