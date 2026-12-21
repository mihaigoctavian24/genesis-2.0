using System.Text.Json;
using System.Text.RegularExpressions;

namespace Genesis.Auth.Tests.Infrastructure;

/// <summary>The local stack's mail catcher: finds the 6-digit code an Auth e-mail carries.</summary>
public sealed partial class Mailpit(HttpClient http)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Removes every message addressed to <paramref name="address"/>, so the next code found is a new one.</summary>
    public async Task ClearAsync(string address, CancellationToken ct)
    {
        using var response = await http.DeleteAsync($"{LocalSupabase.MailpitUrl}/api/v1/search?query={Uri.EscapeDataString($"to:\"{address}\"")}", ct);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Waits for a message to <paramref name="address"/> and returns the 6-digit code in the newest one. A newest message
    /// without a code is read again until a newer one replaces it or the wait ends.
    /// </summary>
    public async Task<string> WaitForCodeAsync(string address, CancellationToken ct) =>
        await TryWaitForCodeAsync(address, Patience, ct) is { } code
            ? code
            : throw new TimeoutException($"No e-mail with a 6-digit code reached {address} within {Patience.TotalSeconds:0} s.");

    /// <summary>The 6-digit code of the newest message to <paramref name="address"/> within <paramref name="patience"/>, or null.</summary>
    public async Task<string?> TryWaitForCodeAsync(string address, TimeSpan patience, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + patience;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if ((await FindCodeAsync(address, ct)).Code is { } code)
            {
                return code;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(400), ct);
        }

        return null;
    }

    /// <summary>The text of the newest message to <paramref name="address"/>, waiting for one to arrive.</summary>
    public async Task<string> WaitForTextAsync(string address, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if ((await FindCodeAsync(address, ct)).Full is { } text)
            {
                return text;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(400), ct);
        }

        throw new TimeoutException($"No e-mail reached {address} within {Patience.TotalSeconds:0} s.");
    }

    /// <summary>How many messages are addressed to <paramref name="address"/>.</summary>
    public async Task<int> CountAsync(string address, CancellationToken ct)
    {
        using var document = await GetJsonAsync($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{address}\"")}", ct);
        return document.RootElement.GetProperty("messages").GetArrayLength();
    }

    private async Task<(string? Code, string? Full)> FindCodeAsync(string address, CancellationToken ct)
    {
        using var search = await GetJsonAsync($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{address}\"")}", ct);
        var messages = search.RootElement.GetProperty("messages");
        if (messages.GetArrayLength() == 0)
        {
            return (null, null);
        }

        var id = messages[0].GetProperty("ID").GetString();
        using var message = await GetJsonAsync($"/api/v1/message/{id}", ct);
        var text = message.RootElement.GetProperty("Text").GetString() ?? string.Empty;
        var html = message.RootElement.TryGetProperty("HTML", out var body) ? body.GetString() ?? string.Empty : string.Empty;
        var match = SixDigits().Match(text);
        return (match.Success ? match.Groups[1].Value : null, text + "\n" + html);
    }

    private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken ct)
    {
        using var response = await http.GetAsync(LocalSupabase.MailpitUrl + path, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonDocument>(ct)
            ?? throw new InvalidOperationException("Mailpit answered an empty body.");
    }

    [GeneratedRegex(@"(?<!\d)(\d{6})(?!\d)")]
    private static partial Regex SixDigits();
}
