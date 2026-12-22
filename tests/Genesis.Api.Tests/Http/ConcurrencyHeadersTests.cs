using Genesis.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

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

    private static DefaultHttpContext RequestWithIfNoneMatch(string? ifNoneMatch)
    {
        var context = new DefaultHttpContext();
        if (ifNoneMatch is not null)
        {
            context.Request.Headers.IfNoneMatch = ifNoneMatch;
        }

        return context;
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("\"v1\"", true)]
    [InlineData("W/\"v1\"", true)]
    [InlineData("*", true)]
    [InlineData("\"v0\", \"v1\"", true)]
    [InlineData("\"v0\"", false)]
    [InlineData("v1", false)]
    [InlineData("\"v1", false)]
    public void NotModifiedComparesIfNoneMatchWeaklyAndIgnoresMalformedHeaders(string? header, bool expected)
    {
        ConcurrencyHeaders.NotModified(RequestWithIfNoneMatch(header).Request, "\"v1\"").Should().Be(expected);
    }

    [Fact]
    public async Task NotModifiedResultIsA304WithTheTagAndNoBody()
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();

        await ConcurrencyHeaders.NotModifiedResult(context.Response, "\"v1\"").ExecuteAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status304NotModified);
        context.Response.Headers.ETag.ToString().Should().Be("\"v1\"");
        context.Response.Headers.CacheControl.ToString().Should().Be("private, no-cache");
        context.Response.Body.Length.Should().Be(0);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    public void ATaggedReadIsPrivateAndRevalidatedLikeItsNotModifiedAnswer(string method)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;

        ConcurrencyHeaders.SetETag(context.Response, "\"v1\"");

        context.Response.Headers.ETag.ToString().Should().Be("\"v1\"");
        context.Response.Headers.CacheControl.ToString().Should().Be("private, no-cache");
        context.Response.Headers.Vary.ToString().Should().Be("Authorization");
    }

    [Fact]
    public void ATaggedWriteLeavesTheCachingToTheApiDefault()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "PATCH";

        ConcurrencyHeaders.SetETag(context.Response, "\"v2\"");

        context.Response.Headers.ETag.ToString().Should().Be("\"v2\"");
        context.Response.Headers.CacheControl.ToString().Should().BeEmpty();
    }
}
