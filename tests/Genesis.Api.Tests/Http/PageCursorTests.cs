using System.Buffers.Text;
using System.Text;
using Genesis.Api.Infrastructure.Http;

namespace Genesis.Api.Tests.Http;

public sealed class PageCursorTests
{
    private static string Raw(string json) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void ATimestampAndIdCursorRoundTrips()
    {
        var id = Guid.CreateVersion7();
        var key = new DateTimeOffset(2027, 3, 1, 9, 30, 0, TimeSpan.Zero);

        var decoded = PageCursor.TryDecode(PageCursor.Encode(key, id), out var decodedKey, out var decodedId);

        decoded.Should().BeTrue();
        decodedKey.Should().Be(key);
        decodedId.Should().Be(id);
    }

    [Theory]
    [InlineData("not base64 !!")]
    [InlineData("e30")]
    public void AGarbageTimestampCursorIsNotDecodedAsACompoundOne(string cursor) =>
        PageCursor.TryDecodeKeys(cursor, out _).Should().BeFalse();

    [Fact]
    public void ACompoundCursorRoundTripsEveryKind()
    {
        var id = Guid.CreateVersion7();
        CursorKey[] keys = [CursorKey.OfNumber(32), CursorKey.OfText("A1"), CursorKey.OfText("101"), CursorKey.OfId(id), CursorKey.None];

        var decoded = PageCursor.TryDecodeKeys(PageCursor.EncodeKeys(keys), out var read);

        decoded.Should().BeTrue();
        read.Should().Equal(keys);
    }

    [Fact]
    public void ACompoundCursorKeepsACapacityThatIsMissing()
    {
        PageCursor.TryDecodeKeys(PageCursor.EncodeKeys([CursorKey.OfNumber(null), CursorKey.OfText("A")]), out var read).Should().BeTrue();

        read[0].Kind.Should().Be(CursorKind.Null);
        read[1].Text.Should().Be("A");
    }

    [Fact]
    public void ATimestampAndIdCursorIsNotReadAsACompoundOne() =>
        PageCursor.TryDecodeKeys(PageCursor.Encode(DateTimeOffset.UtcNow, Guid.NewGuid()), out _).Should().BeFalse();

    [Theory]
    [InlineData("""{"V":1,"Keys":[{"T":"t","S":"a"}]}""")]
    [InlineData("""{"V":2,"Keys":[]}""")]
    [InlineData("""{"V":2,"Keys":null}""")]
    [InlineData("""{"V":2,"Keys":[{"T":"x"}]}""")]
    [InlineData("""{"V":2,"Keys":[{"T":"t"}]}""")]
    [InlineData("""{"V":2,"Keys":[{"T":"n","S":"1"}]}""")]
    [InlineData("""{"V":2,"Keys":[{"T":"g","G":"not-a-guid"}]}""")]
    [InlineData("""{"V":2,"Keys":[{"T":"z","S":"a"}]}""")]
    public void ATamperedCompoundCursorIsRefused(string json) =>
        PageCursor.TryDecodeKeys(Raw(json), out _).Should().BeFalse();

    [Fact]
    public void ACompoundCursorWithTooManyKeysOrTooMuchTextIsRefused()
    {
        var many = string.Join(',', Enumerable.Repeat("""{"T":"z"}""", 9));
        PageCursor.TryDecodeKeys(Raw($$"""{"V":2,"Keys":[{{many}}]}"""), out _).Should().BeFalse();

        var longText = new string('a', 201);
        PageCursor.TryDecodeKeys(Raw($$"""{"V":2,"Keys":[{"T":"t","S":"{{longText}}"}]}"""), out _).Should().BeFalse();

        PageCursor.TryDecodeKeys(new string('A', PageCursor.MaxKeysCursorLength + 1), out _).Should().BeFalse();
    }

    [Fact]
    public void EncodingNoKeysIsAProgrammingError()
    {
        var encode = () => PageCursor.EncodeKeys([]);

        encode.Should().Throw<ArgumentException>();
    }
}
