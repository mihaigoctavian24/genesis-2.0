using System.Globalization;
using System.Numerics;

namespace Genesis.Scheduling.Model;

/// <summary>
/// The weeks of a semester on which something happens, as a bit set: bit (w - 1) is week w, for w in 1..63.
/// Bit 63 is always zero, so the value fits a positive signed 64-bit column (ADR-0003, P10 §4.2).
/// Recurrence is expressed only through this mask.
/// </summary>
public readonly record struct WeekMask
{
    /// <summary>All 63 legal week bits.</summary>
    public const ulong AllWeeks = 0x7FFF_FFFF_FFFF_FFFF;

    /// <summary>Highest week number a mask can hold.</summary>
    public const int MaxWeeks = 63;

    private const ulong OddBits = 0x5555_5555_5555_5555;

    /// <summary>Creates a mask from raw bits; bit 63 must be clear.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Bit 63 is set.</exception>
    public WeekMask(ulong bits)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bits, AllWeeks);
        Bits = bits;
    }

    /// <summary>The raw bits (bit 63 is always zero).</summary>
    public ulong Bits { get; }

    /// <summary>The mask with no weeks.</summary>
    public static WeekMask Empty => default;

    /// <summary>The mask with every legal week.</summary>
    public static WeekMask All => new(AllWeeks);

    /// <summary>Number of weeks in the mask.</summary>
    public int Count => BitOperations.PopCount(Bits);

    /// <summary>True when no week is set.</summary>
    public bool IsEmpty => Bits == 0;

    /// <summary>First (lowest) week, or null when empty.</summary>
    public int? FirstWeek => Bits == 0 ? null : BitOperations.TrailingZeroCount(Bits) + 1;

    /// <summary>Last (highest) week, or null when empty.</summary>
    public int? LastWeek => Bits == 0 ? null : BitOperations.Log2(Bits) + 1;

    /// <summary>A mask holding one week (1..63).</summary>
    public static WeekMask FromWeek(int week)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(week, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(week, MaxWeeks);
        return new WeekMask(1UL << (week - 1));
    }

    /// <summary>A mask holding the given weeks (each 1..63).</summary>
    public static WeekMask FromWeeks(IEnumerable<int> weeks)
    {
        ArgumentNullException.ThrowIfNull(weeks);
        ulong bits = 0;
        foreach (var week in weeks)
        {
            bits |= FromWeek(week).Bits;
        }

        return new WeekMask(bits);
    }

    /// <summary>A mask holding the given weeks (each 1..63).</summary>
    public static WeekMask FromWeeks(ReadOnlySpan<int> weeks)
    {
        ulong bits = 0;
        foreach (var week in weeks)
        {
            bits |= FromWeek(week).Bits;
        }

        return new WeekMask(bits);
    }

    /// <summary>The contiguous weeks first..last inclusive (1 &lt;= first &lt;= last &lt;= 63).</summary>
    public static WeekMask Range(int first, int last)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(first, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(last, MaxWeeks);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first, last);
        var count = last - first + 1;
        var run = count == 64 ? ulong.MaxValue : (1UL << count) - 1;
        return new WeekMask(run << (first - 1));
    }

    /// <summary>Reads a mask from its database representation; negative values are refused.</summary>
    public static WeekMask FromInt64(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        return new WeekMask((ulong)value);
    }

    /// <summary>The database representation (always non-negative).</summary>
    public long ToInt64() => (long)Bits;

    /// <summary>The odd didactic weeks 1, 3, 5... among weeks 1..weekCount.</summary>
    public static WeekMask Odd(int weekCount) => Parity(weekCount, OddBits);

    /// <summary>The even didactic weeks 2, 4, 6... among weeks 1..weekCount.</summary>
    public static WeekMask Even(int weekCount) => Parity(weekCount, OddBits << 1);

    private static WeekMask Parity(int weekCount, ulong pattern)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(weekCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(weekCount, MaxWeeks);
        return new WeekMask(pattern & AllWeeks & ((1UL << weekCount) - 1));
    }

    /// <summary>True when the two masks share at least one week.</summary>
    public bool Overlaps(WeekMask other) => (Bits & other.Bits) != 0;

    /// <summary>True when every week of this mask is also in <paramref name="other"/>.</summary>
    public bool IsSubsetOf(WeekMask other) => (Bits & ~other.Bits) == 0;

    /// <summary>True when the week is in the mask; weeks outside 1..63 are never contained.</summary>
    public bool Contains(int week) => week is >= 1 and <= MaxWeeks && (Bits & (1UL << (week - 1))) != 0;

    /// <summary>Weeks in both masks.</summary>
    public WeekMask And(WeekMask other) => new(Bits & other.Bits);

    /// <summary>Weeks in either mask.</summary>
    public WeekMask Or(WeekMask other) => new(Bits | other.Bits);

    /// <summary>Complement within the 63 legal weeks.</summary>
    public WeekMask Not() => new(~Bits & AllWeeks);

    /// <summary>This mask restricted to <paramref name="universe"/> (this &amp; universe).</summary>
    public WeekMask Within(WeekMask universe) => And(universe);

    /// <summary>Weeks of this mask that are not in <paramref name="other"/> (this &amp; ~other).</summary>
    public WeekMask Except(WeekMask other) => new(Bits & ~other.Bits);

    /// <summary>Intersection.</summary>
    public static WeekMask operator &(WeekMask left, WeekMask right) => left.And(right);

    /// <summary>Union.</summary>
    public static WeekMask operator |(WeekMask left, WeekMask right) => left.Or(right);

    /// <summary>Complement within the 63 legal weeks.</summary>
    public static WeekMask operator ~(WeekMask value) => value.Not();

    /// <summary>The week numbers in ascending order, 1-based.</summary>
    public IEnumerable<int> Weeks()
    {
        var remaining = Bits;
        while (remaining != 0)
        {
            yield return BitOperations.TrailingZeroCount(remaining) + 1;
            remaining &= remaining - 1;
        }
    }

    /// <summary>Canonical text: "0x" and upper-case hex without padding; "0x0" when empty.</summary>
    public string ToHex() => "0x" + Bits.ToString("X", CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public override string ToString() => ToHex();
}
