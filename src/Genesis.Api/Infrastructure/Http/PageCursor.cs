using System.Buffers.Text;
using System.Text.Json;

namespace Genesis.Api.Infrastructure.Http;

/// <summary>The kind of one value of a compound cursor key.</summary>
internal enum CursorKind
{
    /// <summary>No value: the sort key is null, which sorts last.</summary>
    Null,

    /// <summary>Text, compared ordinally.</summary>
    Text,

    /// <summary>A whole number.</summary>
    Number,

    /// <summary>A GUID.</summary>
    Id,
}

/// <summary>One typed value of a compound keyset cursor.</summary>
internal readonly record struct CursorKey(CursorKind Kind, string? Text = null, long Number = 0, Guid Id = default)
{
    /// <summary>The key of a missing value.</summary>
    public static CursorKey None => new(CursorKind.Null);

    /// <summary>A text key.</summary>
    public static CursorKey OfText(string value) => new(CursorKind.Text, Text: value);

    /// <summary>A whole-number key, or <see cref="None"/> for a missing number.</summary>
    public static CursorKey OfNumber(long? value) => value is { } number ? new(CursorKind.Number, Number: number) : None;

    /// <summary>A GUID key.</summary>
    public static CursorKey OfId(Guid value) => new(CursorKind.Id, Id: value);
}

/// <summary>
/// The opaque keyset cursor of a paginated list (P09 §1): a base64url string that carries the sort key (a timestamp) and
/// the id of the last item of the previous page, so pages stay stable while rows are inserted and need no <c>OFFSET</c>.
/// </summary>
internal static class PageCursor
{
    /// <summary>Items per page when the request names no limit.</summary>
    public const int DefaultLimit = 50;

    /// <summary>The largest page a request may ask for.</summary>
    public const int MaxLimit = 200;

    /// <summary>The longest cursor string either kind of cursor decodes; a longer one was not issued by this API.</summary>
    public const int MaxKeysCursorLength = 1024;

    private const int KeysVersion = 2;
    private const int MaxKeys = 8;
    private const int MaxKeyTextLength = 200;

    private sealed record Payload(long K, Guid Id);

    // A timestamp cursor carries exactly K and Id; a missing or an extra member means another shape (or a forgery), not a restart.
    private static readonly JsonSerializerOptions StrictPayload = new()
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
    };

    private sealed record KeysPayload(int V, List<KeyPart>? Keys);

    private sealed record KeyPart(string T, string? S = null, long? N = null, Guid? G = null);

    public static string Encode(DateTimeOffset key, Guid id) =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new Payload(key.UtcTicks, id)));

    /// <summary>Reads a cursor; false when it is not one this API issued (another shape, a missing or extra member, an empty key, too long).</summary>
    public static bool TryDecode(string cursor, out DateTimeOffset key, out Guid id)
    {
        key = default;
        id = default;
        if (cursor is null || cursor.Length is 0 or > MaxKeysCursorLength)
        {
            return false;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(Base64Url.DecodeFromChars(cursor), StrictPayload);
            if (payload is null
                || payload.K < DateTime.MinValue.Ticks
                || payload.K > DateTime.MaxValue.Ticks
                || (payload.K == 0 && payload.Id == Guid.Empty))
            {
                return false;
            }

            key = new DateTimeOffset(payload.K, TimeSpan.Zero);
            id = payload.Id;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// A compound keyset cursor: the typed sort keys of the last item of a page, in sort order, with a version tag so a cursor of
    /// another shape (the timestamp and id one) is never read as this one.
    /// </summary>
    public static string EncodeKeys(IReadOnlyList<CursorKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count is 0 or > MaxKeys)
        {
            throw new ArgumentException($"A cursor has 1 to {MaxKeys} keys.", nameof(keys));
        }

        var parts = keys.Select(key => key.Kind switch
        {
            CursorKind.Null => new KeyPart("z"),
            CursorKind.Text => new KeyPart("t", S: key.Text),
            CursorKind.Number => new KeyPart("n", N: key.Number),
            _ => new KeyPart("g", G: key.Id),
        }).ToList();
        return Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new KeysPayload(KeysVersion, parts)));
    }

    /// <summary>Reads a compound cursor; false when it is not one this API issued (wrong shape, version, kind or size).</summary>
    public static bool TryDecodeKeys(string cursor, out IReadOnlyList<CursorKey> keys)
    {
        keys = [];
        if (cursor is null || cursor.Length is 0 or > MaxKeysCursorLength)
        {
            return false;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<KeysPayload>(Base64Url.DecodeFromChars(cursor));
            if (payload is not { V: KeysVersion, Keys.Count: > 0 and <= MaxKeys })
            {
                return false;
            }

            var decoded = new List<CursorKey>(payload.Keys.Count);
            foreach (var part in payload.Keys)
            {
                if (ReadKey(part) is not { } key)
                {
                    return false;
                }

                decoded.Add(key);
            }

            keys = decoded;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    private static CursorKey? ReadKey(KeyPart? part) => part switch
    {
        { T: "z", S: null, N: null, G: null } => CursorKey.None,
        { T: "t", S: { Length: <= MaxKeyTextLength } text, N: null, G: null } => CursorKey.OfText(text),
        { T: "n", S: null, N: { } number, G: null } => CursorKey.OfNumber(number),
        { T: "g", S: null, N: null, G: { } id } => CursorKey.OfId(id),
        _ => null,
    };
}
