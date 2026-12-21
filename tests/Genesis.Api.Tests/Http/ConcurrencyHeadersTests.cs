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
    public void ForRowQuotesTheVersion() => ConcurrencyHeaders.ForRow(42).Should().Be("\"42\"");

    [Fact]
    public void ForCollectionIgnoresOrderAndTracksMembersAndVersions()
    {
        var tag = ConcurrencyHeaders.ForCollection([("a", 1u), ("b", 2u)]);

        ConcurrencyHeaders.ForCollection([("b", 2u), ("a", 1u)]).Should().Be(tag);
        ConcurrencyHeaders.ForCollection([("a", 1u), ("b", 3u)]).Should().NotBe(tag);
        ConcurrencyHeaders.ForCollection([("a", 1u)]).Should().NotBe(tag);
        ConcurrencyHeaders.ForCollection([("a", 1u), ("b", 2u), ("c", 1u)]).Should().NotBe(tag);
        tag.Should().MatchRegex("^\"[A-Za-z0-9_-]{43}\"$");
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
