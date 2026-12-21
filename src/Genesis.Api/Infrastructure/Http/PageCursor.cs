using System.Buffers.Text;
using System.Text.Json;

namespace Genesis.Api.Infrastructure.Http;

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

    private sealed record Payload(long K, Guid Id);

    public static string Encode(DateTimeOffset key, Guid id) =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new Payload(key.UtcTicks, id)));

    /// <summary>Reads a cursor; false when it is not one this API issued.</summary>
    public static bool TryDecode(string cursor, out DateTimeOffset key, out Guid id)
    {
        key = default;
        id = default;
        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(Base64Url.DecodeFromChars(cursor));
            if (payload is null || payload.K < DateTime.MinValue.Ticks || payload.K > DateTime.MaxValue.Ticks)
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
}
