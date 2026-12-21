using Genesis.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Http;

namespace Genesis.Api.Tests.Http;

public sealed class ConcurrencyHeadersTests
{
    private static DefaultHttpContext Request(string? ifMatch)
    {
        var context = new DefaultHttpContext();
        if (ifMatch is not null)
        {
            context.Request.Headers.IfMatch = ifMatch;
        }

        return context;
    }

    [Fact]
    public void ForRowQuotesTheIdAndTheVersion()
    {
        var id = Guid.Parse("019b3c00-0000-7000-8000-000000000001");

        ConcurrencyHeaders.ForRow(id, 42).Should().Be("\"019b3c00000070008000000000000001.42\"");
        ConcurrencyHeaders.ForRow(Guid.Parse("019b3c00-0000-7000-8000-000000000002"), 42).Should().NotBe(ConcurrencyHeaders.ForRow(id, 42), "rows saved together share the xmin");
    }

    [Fact]
    public void ForCollectionIgnoresOrderAndTracksMembersAndVersions()
    {
        var tag = ConcurrencyHeaders.ForCollection("s1", [("a", 1u), ("b", 2u)]);

        ConcurrencyHeaders.ForCollection("s1", [("b", 2u), ("a", 1u)]).Should().Be(tag);
        ConcurrencyHeaders.ForCollection("s1", [("a", 1u), ("b", 3u)]).Should().NotBe(tag);
        ConcurrencyHeaders.ForCollection("s1", [("a", 1u)]).Should().NotBe(tag);
        ConcurrencyHeaders.ForCollection("s1", [("a", 1u), ("b", 2u), ("c", 1u)]).Should().NotBe(tag);
        tag.Should().MatchRegex("^\"[A-Za-z0-9_-]{43}\"$");
    }

    [Fact]
    public void ForCollectionIsScopedToItsOwner()
    {
        ConcurrencyHeaders.ForCollection("s2", [("a", 1u), ("b", 2u)]).Should().NotBe(ConcurrencyHeaders.ForCollection("s1", [("a", 1u), ("b", 2u)]));
        ConcurrencyHeaders.ForCollection("s2", []).Should().NotBe(ConcurrencyHeaders.ForCollection("s1", []), "two semesters without phases do not share a tag");
    }

    [Theory]
    [InlineData(null, "Missing")]
    [InlineData("*", "Match")]
    [InlineData("W/\"42\"", "Mismatch")]
    [InlineData("\"41\"", "Mismatch")]
    [InlineData("\"42\"", "Match")]
    [InlineData("\"1\", \"42\"", "Match")]
    [InlineData("42", "Malformed")]
    [InlineData("\"42", "Malformed")]
    [InlineData("\"1\", 42", "Malformed")]
    [InlineData("", "Malformed")]
    public void EvaluateComparesIfMatchWithTheCurrentTag(string? header, string expected) =>
        ConcurrencyHeaders.Evaluate(Request(header).Request, "\"42\"").ToString().Should().Be(expected);

    [Fact]
    public void SetETagWritesTheHeader()
    {
        var context = new DefaultHttpContext();

        ConcurrencyHeaders.SetETag(context.Response, "\"7\"");

        context.Response.Headers.ETag.ToString().Should().Be("\"7\"");
    }
}
