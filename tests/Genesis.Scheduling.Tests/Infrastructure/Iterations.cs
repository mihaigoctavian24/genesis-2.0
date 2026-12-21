using System.Globalization;

namespace Genesis.Scheduling.Tests.Infrastructure;

/// <summary>Resolves how many cases each property runs: 1 000 by default, GENESIS_PROPERTY_ITERATIONS to override.</summary>
internal static class Iterations
{
    public const string VariableName = "GENESIS_PROPERTY_ITERATIONS";
    public const int Default = 1_000;
    public const int Maximum = 1_000_000;

    public static int Resolve() => Resolve(Environment.GetEnvironmentVariable(VariableName));

    public static int Resolve(string? raw)
    {
        if (raw is null)
        {
            return Default;
        }

        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and <= Maximum
            ? n
            : throw new InvalidOperationException($"{VariableName}='{raw}' is not an integer between 1 and {Maximum}.");
    }
}
