using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Genesis.Scheduling.Model;

namespace Genesis.Scheduling.Tests.Display;

/// <summary>One entry of the shared display vectors file.</summary>
internal sealed record DisplayVector(
    string Id,
    string MaskText,
    string? PeriodCode,
    string PeriodMaskText,
    int Meeting,
    int Weeks,
    string Kind,
    string? Parity,
    string? BadgePeriod,
    int WeekCount,
    int? SingleWeek,
    bool Doubled,
    ImmutableArray<int> Cells,
    int? ModuleSeparatorAfter)
{
    public WeekMask Mask => DisplayVectors.ParseMask(MaskText);

    public WeekMask PeriodMask => DisplayVectors.ParseMask(PeriodMaskText);
}

/// <summary>Loads <c>contracts/week-masks/display-vectors.json</c>, linked into the test output (never copied into the source tree).</summary>
internal static class DisplayVectors
{
    private static readonly Lazy<ImmutableArray<DisplayVector>> Loaded = new(Load);

    public static ImmutableArray<DisplayVector> All => Loaded.Value;

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "Vectors", "display-vectors.json");

    public static IEnumerable<TheoryDataRow<string>> Ids() => All.Select(v => new TheoryDataRow<string>(v.Id));

    public static DisplayVector ById(string id) => All.Single(v => v.Id == id);

    /// <summary>
    /// Reads a canonical mask (the exact output of <see cref="WeekMask.ToHex"/>: "0x", upper case, no leading zeros),
    /// refusing anything else exactly like <c>maskFromHex</c> in the web mirror.
    /// </summary>
    public static WeekMask ParseMask(string text)
    {
        if (!text.StartsWith("0x", StringComparison.Ordinal)
            || !ulong.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var bits)
            || bits > WeekMask.AllWeeks
            || new WeekMask(bits).ToHex() != text)
        {
            throw new FormatException($"Non-canonical week mask hex: {text}");
        }

        return new WeekMask(bits);
    }

    private static ImmutableArray<DisplayVector> Load()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FilePath));
        var root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != 1)
        {
            throw new InvalidOperationException("Unsupported display vectors version.");
        }

        var builder = ImmutableArray.CreateBuilder<DisplayVector>();
        foreach (var v in root.GetProperty("vectors").EnumerateArray())
        {
            var period = v.GetProperty("period");
            var badge = v.GetProperty("badge");
            var strip = v.GetProperty("strip");
            builder.Add(new DisplayVector(
                v.GetProperty("id").GetString()!,
                v.GetProperty("mask").GetString()!,
                Text(period, "code"),
                period.GetProperty("mask").GetString()!,
                v.GetProperty("meeting").GetInt32(),
                v.GetProperty("weeks").GetInt32(),
                badge.GetProperty("kind").GetString()!,
                Text(badge, "parity"),
                Text(badge, "period"),
                badge.GetProperty("weekCount").GetInt32(),
                Number(badge, "singleWeek"),
                badge.GetProperty("doubled").GetBoolean(),
                [.. strip.GetProperty("cells").EnumerateArray().Select(c => c.GetInt32())],
                Number(strip, "moduleSeparatorAfter")));
        }

        return builder.ToImmutable();
    }

    private static string? Text(JsonElement parent, string name) => parent.GetProperty(name).GetString();

    private static int? Number(JsonElement parent, string name) =>
        parent.GetProperty(name) is { ValueKind: JsonValueKind.Number } n ? n.GetInt32() : null;
}
