using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Spaces.Application;
using Genesis.Api.Modules.Spaces.Domain;
using Genesis.Api.Modules.Spaces.Public;

namespace Genesis.Api.Tests.Spaces;

public sealed class FeatureFilterTests
{
    private static readonly IReadOnlyDictionary<string, FeatureDefinition> Catalog = new FeatureDefinition[]
    {
        new("projector", FeatureTypes.Boolean, []),
        new("pcs", FeatureTypes.Integer, []),
        new("os", FeatureTypes.Enum, ["windows", "linux", "macos"]),
        new("note", FeatureTypes.Text, []),
        new("video_conf", FeatureTypes.Boolean, []),
        new("hidden", FeatureTypes.Boolean, [], IsFilterable: false),
    }.ToDictionary(d => d.Key, StringComparer.Ordinal);

    private static FeatureFilterResult Parse(params string[] expressions) => FeatureFilter.Parse(expressions, Catalog);

    [Fact]
    public void ABareKeyOfABooleanFeatureMeansTrue()
    {
        var result = Parse("projector");

        result.IsValid.Should().BeTrue();
        result.Clauses.Should().ContainSingle().Which.Should().Be(new FeatureClause("projector", FeatureComparison.IsTrue));
    }

    [Theory]
    [InlineData("pcs>=20", FeatureComparison.AtLeast, 20)]
    [InlineData("pcs<=30", FeatureComparison.AtMost, 30)]
    [InlineData("pcs=24", FeatureComparison.NumberEquals, 24)]
    [InlineData("pcs>=0", FeatureComparison.AtLeast, 0)]
    [InlineData("pcs<=100000", FeatureComparison.AtMost, 100_000)]
    public void ACountedFeatureTakesAComparisonAndAWholeNumber(string expression, FeatureComparison comparison, int number)
    {
        var result = Parse(expression);

        result.IsValid.Should().BeTrue();
        result.Clauses.Should().ContainSingle().Which.Should().Be(new FeatureClause("pcs", comparison, Number: number));
    }

    [Theory]
    [InlineData("os:linux", "os", "linux")]
    [InlineData("note:north wing", "note", "north wing")]
    [InlineData("note:a:b>=c", "note", "a:b>=c")]
    public void AnEnumOrTextFeatureTakesAColonAndAValue(string expression, string key, string value)
    {
        var result = Parse(expression);

        result.IsValid.Should().BeTrue();
        result.Clauses.Should().ContainSingle().Which.Should().Be(new FeatureClause(key, FeatureComparison.ValueEquals, Value: value));
    }

    [Fact]
    public void SeveralExpressionsKeepTheirOrder()
    {
        var result = Parse("projector", "pcs>=24", "os:macos");

        result.Clauses.Select(c => c.Key).Should().Equal("projector", "pcs", "os");
    }

    [Fact]
    public void NoExpressionsIsAValidEmptyFilter()
    {
        var result = Parse();

        result.IsValid.Should().BeTrue();
        result.Clauses.Should().BeEmpty();
    }

    [Fact]
    public void AKeyOutsideTheCatalogIsUnknownWithSuggestions()
    {
        var result = Parse("projectr");

        result.Failure.Should().NotBeNull();
        result.Failure!.Status.Should().Be(400);
        result.Failure.Code.Should().Be(ErrorCodes.SpacesRoomUnknownFeature);
        result.Failure.Detail.Should().Contain("projector");
    }

    [Fact]
    public void AnUnknownKeyWithAnOperatorIsStillUnknown()
    {
        var result = Parse("nonexistent>=3");

        result.Failure!.Code.Should().Be(ErrorCodes.SpacesRoomUnknownFeature);
    }

    [Theory]
    [InlineData("Projector")]
    [InlineData("pcs>=x")]
    [InlineData("pcs>>2")]
    [InlineData("a;drop")]
    [InlineData("pcs>=")]
    [InlineData("")]
    [InlineData(">=2")]
    [InlineData("pcs>=-1")]
    [InlineData("pcs>=+1")]
    [InlineData("pcs>= 1")]
    [InlineData("pcs>=100001")]
    [InlineData("pcs>=99999999999")]
    [InlineData("pcs>=1.5")]
    [InlineData("1pcs")]
    [InlineData("pcs=1\n")]
    public void AnExpressionThatDoesNotParseIsMalformed(string expression)
    {
        var result = Parse(expression);

        result.Failure.Should().NotBeNull();
        result.Failure!.Status.Should().Be(400);
        result.Failure.Code.Should().Be(ErrorCodes.MalformedRequest);
    }

    [Theory]
    [InlineData("projector>=2")]
    [InlineData("projector:true")]
    [InlineData("pcs")]
    [InlineData("pcs:abc")]
    [InlineData("os")]
    [InlineData("os>=2")]
    [InlineData("os:plan9")]
    [InlineData("note=3")]
    [InlineData("hidden")]
    public void AnOperatorThatDoesNotFitTheTypeOfTheKeyIsMalformed(string expression)
    {
        var result = Parse(expression);

        result.Failure!.Code.Should().Be(ErrorCodes.MalformedRequest);
    }

    [Fact]
    public void MoreThanSixteenExpressionsAreRefused()
    {
        var result = FeatureFilter.Parse([.. Enumerable.Repeat("projector", FeatureFilter.MaxExpressions + 1)], Catalog);

        result.Failure!.Code.Should().Be(ErrorCodes.MalformedRequest);
        FeatureFilter.Parse([.. Enumerable.Repeat("projector", FeatureFilter.MaxExpressions)], Catalog).IsValid.Should().BeTrue();
    }

    [Fact]
    public void ARefusedExpressionIsEchoedShortAndWithoutControlCharacters()
    {
        var result = Parse("a\u0007" + new string('b', 200) + ";");

        result.Failure!.Detail.Should().NotContain("\u0007");
        result.Failure.Detail.Length.Should().BeLessThan(300);
    }
}
