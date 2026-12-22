using System.Security.Cryptography;
using System.Text;
using Genesis.Api.Infrastructure.Idempotency;

namespace Genesis.Api.Tests.Idempotency;

/// <summary>SRS-INT-COM-05 (D-43, D-57e): the fingerprint of a request depends on its content, not on how it was framed.</summary>
public sealed class RequestHasherTests
{
    private static byte[] Json(string text) => Encoding.UTF8.GetBytes(text);

    private static byte[] FileHash(string content) => SHA256.HashData(Encoding.UTF8.GetBytes(content));

    [Fact]
    public void TheSameJsonBodyOnTheSameOperationHasTheSameHash()
    {
        var first = RequestHasher.HashJson("POST", "/api/v1/offerings/generate", Json("""{"semesterId":"a"}"""));
        var second = RequestHasher.HashJson("post", "/api/v1/offerings/generate", Json("""{"semesterId":"a"}"""));

        second.Should().Equal(first);
    }

    [Fact]
    public void ADifferentBodyHasAnotherHash()
    {
        var first = RequestHasher.HashJson("POST", "/api/v1/x", Json("""{"a":1}"""));
        var second = RequestHasher.HashJson("POST", "/api/v1/x", Json("""{"a":2}"""));

        second.Should().NotEqual(first);
    }

    [Fact]
    public void TheSameBodyOnAnotherRouteOrMethodHasAnotherHash()
    {
        var body = Json("""{"a":1}""");
        var baseline = RequestHasher.HashJson("POST", "/api/v1/x", body);

        RequestHasher.HashJson("POST", "/api/v1/y", body).Should().NotEqual(baseline);
        RequestHasher.HashJson("PUT", "/api/v1/x", body).Should().NotEqual(baseline);
    }

    [Fact]
    public void MultipartFieldsInAnotherOrderHaveTheSameHash()
    {
        var file = FileHash("a,b\n1,2\n");
        var first = RequestHasher.HashMultipart("POST", "/api/v1/imports", file, [new("kind", "teachers"), new("mode", "dry-run")]);
        var second = RequestHasher.HashMultipart("POST", "/api/v1/imports", file, [new("mode", "dry-run"), new("kind", "teachers")]);

        second.Should().Equal(first);
    }

    [Fact]
    public void AnotherFileOrAnotherFieldValueHasAnotherHash()
    {
        var fields = new KeyValuePair<string, string>[] { new("kind", "teachers") };
        var baseline = RequestHasher.HashMultipart("POST", "/api/v1/imports", FileHash("one"), fields);

        RequestHasher.HashMultipart("POST", "/api/v1/imports", FileHash("two"), fields).Should().NotEqual(baseline);
        RequestHasher.HashMultipart("POST", "/api/v1/imports", FileHash("one"), [new("kind", "rooms")]).Should().NotEqual(baseline);
    }

    [Fact]
    public void AJsonAndAMultipartRequestNeverShareAHash()
    {
        var file = FileHash("same");
        var multipart = RequestHasher.HashMultipart("POST", "/api/v1/x", file, []);
        var json = RequestHasher.HashJson("POST", "/api/v1/x", file);

        json.Should().NotEqual(multipart);
    }
}
