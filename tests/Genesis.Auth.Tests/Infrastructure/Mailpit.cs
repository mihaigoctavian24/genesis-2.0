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
    /// Waits for a message to <paramref name="address"/> and returns the 6-digit code in its text. GoTrue reloads the custom
    /// templates a few seconds after the stack starts, so a message without a code is skipped and the wait continues.
    /// </summary>
    public async Task<string> WaitForCodeAsync(string address, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        var lastText = "no message arrived";
        while (DateTimeOffset.UtcNow < deadline)
        {
            var found = await FindCodeAsync(address, ct);
            if (found.Code is not null)
            {
                return found.Code;
            }

            lastText = found.Text ?? lastText;
            await Task.Delay(TimeSpan.FromMilliseconds(400), ct);
        }

        throw new TimeoutException($"No e-mail with a 6-digit code reached {address} within {Patience.TotalSeconds:0} s ({lastText}).");
    }

    /// <summary>How many messages are addressed to <paramref name="address"/>.</summary>
    public async Task<int> CountAsync(string address, CancellationToken ct)
    {
        using var document = await GetJsonAsync($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{address}\"")}", ct);
        return document.RootElement.GetProperty("messages").GetArrayLength();
    }

    private async Task<(string? Code, string? Text)> FindCodeAsync(string address, CancellationToken ct)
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
        var match = SixDigits().Match(text);
        return (match.Success ? match.Groups[1].Value : null, text.Length > 80 ? text[..80] : text);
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
