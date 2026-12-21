using System.Text.Json;
using Genesis.Api.Modules.Spaces.Domain;

namespace Genesis.Api.Tests.Spaces;

public sealed class RoomFeatureValidatorTests
{
    private static readonly FeatureDefinition[] Catalog =
    [
        new("projector", FeatureTypes.Boolean, []),
        new("pcs", FeatureTypes.Integer, []),
        new("os", FeatureTypes.Enum, ["windows", "linux", "macos"]),
        new("note", FeatureTypes.Text, []),
        new("video_conf", FeatureTypes.Boolean, []),
    ];

    private static FeatureValidation Validate(string json, bool isVirtual = false)
    {
        using var document = JsonDocument.Parse(json);
        return RoomFeatureValidator.Validate(document.RootElement.Clone(), Catalog, isVirtual);
    }

    [Fact]
    public void AValueOfTheDeclaredTypeForAKnownKeyIsValidAndComesBackCanonical()
    {
        var result = Validate("""{ "projector": true, "pcs": 24, "os": "linux", "note": "north wing" }""");

        result.IsValid.Should().BeTrue();
        result.Json.Should().Be("""{"projector":true,"pcs":24,"os":"linux","note":"north wing"}""");
    }

    [Fact]
    public void AnEmptyObjectIsValid()
    {
        var result = Validate("{}");

        result.IsValid.Should().BeTrue();
        result.Json.Should().Be("{}");
    }

    [Fact]
    public void AnUnknownKeyIsRefusedWithTheCloseCatalogKeysAsSuggestion()
    {
        var result = Validate("""{ "pcz": 1 }""");

        var issue = result.Issues.Should().ContainSingle().Subject;
        issue.Unknown.Should().BeTrue();
        issue.Key.Should().Be("pcz");
        issue.Suggestions.Should().Equal("pcs");
    }

    [Fact]
    public void AKeySharingAThreeLetterPrefixIsSuggestedAndAtMostThreeAre()
    {
        RoomFeatureValidator.Suggest("video", Catalog.Select(d => d.Key)).Should().Equal("video_conf");
        RoomFeatureValidator.Suggest("p", ["pa", "pb", "pc", "pd"]).Should().HaveCount(3);
        RoomFeatureValidator.Suggest("zzzzzz", Catalog.Select(d => d.Key)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{ "pcs": "24" }""")]
    [InlineData("""{ "pcs": -1 }""")]
    [InlineData("""{ "pcs": 1.5 }""")]
    [InlineData("""{ "pcs": 3000000000 }""")]
    [InlineData("""{ "projector": "yes" }""")]
    [InlineData("""{ "projector": 1 }""")]
    [InlineData("""{ "os": "beos" }""")]
    [InlineData("""{ "os": 3 }""")]
    [InlineData("""{ "note": "" }""")]
    [InlineData("""{ "note": 5 }""")]
    [InlineData("""{ "projector": null }""")]
    [InlineData("""{ "projector": { "a": 1 } }""")]
    [InlineData("""{ "projector": [true] }""")]
    public void AValueOfTheWrongTypeIsRefusedForTheKey(string json)
    {
        var result = Validate(json);

        var issue = result.Issues.Should().ContainSingle().Subject;
        issue.Unknown.Should().BeFalse();
        issue.Key.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"projector\"")]
    [InlineData("null")]
    [InlineData("3")]
    public void AnythingButAnObjectIsRefused(string json)
    {
        var result = Validate(json);

        result.IsValid.Should().BeFalse();
        result.Issues.Should().ContainSingle().Which.Key.Should().BeEmpty();
    }

    [Fact]
    public void AKeyGivenTwiceIsRefused()
    {
        Validate("""{ "projector": true, "projector": false }""").Issues.Should().ContainSingle().Which.Key.Should().Be("projector");
    }

    [Fact]
    public void EveryProblemIsReportedNotOnlyTheFirst()
    {
        var result = Validate("""{ "pcz": 1, "pcs": "x", "projector": true }""");

        result.Issues.Select(i => i.Key).Should().BeEquivalentTo(["pcz", "pcs"]);
    }

    [Fact]
    public void AVirtualRoomTakesNoCountedFeatureButTakesTheOthers()
    {
        Validate("""{ "pcs": 4 }""", isVirtual: true).Issues.Should().ContainSingle().Which.Key.Should().Be("pcs");
        Validate("""{ "video_conf": true, "os": "linux" }""", isVirtual: true).IsValid.Should().BeTrue();
    }
}
