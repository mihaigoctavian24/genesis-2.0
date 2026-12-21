using System.Text.RegularExpressions;

namespace Genesis.Scheduling.Tests.Display;

public sealed partial class DisplayVectorFileTests
{
    [GeneratedRegex("^0x(?:0|[1-9A-F][0-9A-F]*)$")]
    private static partial Regex CanonicalHex();

    [Fact]
    public void The_file_holds_at_least_sixty_vectors()
    {
        DisplayVectors.All.Length.Should().BeGreaterThanOrEqualTo(60);
    }

    [Fact]
    public void Vector_ids_are_unique()
    {
        DisplayVectors.All.Select(v => v.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Masks_are_canonical_upper_case_hex_without_padding()
    {
        foreach (var vector in DisplayVectors.All)
        {
            vector.MaskText.Should().MatchRegex(CanonicalHex(), vector.Id);
            vector.PeriodMaskText.Should().MatchRegex(CanonicalHex(), vector.Id);
            vector.MaskText.Should().Be(vector.Mask.ToHex(), vector.Id);
            vector.PeriodMaskText.Should().Be(vector.PeriodMask.ToHex(), vector.Id);
        }
    }

    [Theory]
    [InlineData("0x00FF")]
    [InlineData("0x00")]
    [InlineData("0x03FFF")]
    [InlineData("0x3fff")]
    [InlineData("3FFF")]
    [InlineData("0x")]
    [InlineData("0x8000000000000000")]
    [InlineData("0x+1")]
    public void The_loader_refuses_non_canonical_hex_like_the_web_mirror(string text)
    {
        var parse = () => DisplayVectors.ParseMask(text);

        parse.Should().Throw<FormatException>();
    }

    [Fact]
    public void Bit_63_is_clear_in_every_mask()
    {
        foreach (var vector in DisplayVectors.All)
        {
            (ulong.Parse(vector.MaskText[2..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture) >> 63)
                .Should().Be(0UL, vector.Id);
        }
    }

    [Fact]
    public void Strip_cells_count_equals_the_week_count()
    {
        foreach (var vector in DisplayVectors.All)
        {
            vector.Cells.Length.Should().Be(vector.Weeks, vector.Id);
        }
    }

    [Fact]
    public void Every_semester_length_from_one_to_sixty_three_is_covered()
    {
        DisplayVectors.All.Select(v => v.Weeks).Distinct().Order().Should().Equal(Enumerable.Range(1, 63));
    }

    [Fact]
    public void Masks_above_week_53_and_the_eight_table_rows_are_present()
    {
        DisplayVectors.All.Should().Contain(v => v.Mask.Contains(63));
        DisplayVectors.All.Count(v => v.Id.StartsWith("P11.41-", StringComparison.Ordinal)).Should().Be(8);
    }

    [Fact]
    public void The_vectors_are_read_from_the_linked_contract_not_a_copy_in_the_source_tree()
    {
        File.Exists(DisplayVectors.FilePath).Should().BeTrue();
        var projectDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        Directory.Exists(Path.Combine(projectDirectory, "Genesis.Scheduling.Tests", "Vectors")).Should().BeFalse();
    }
}
