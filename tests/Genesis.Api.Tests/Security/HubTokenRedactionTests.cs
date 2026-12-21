using System.Diagnostics;
using System.Net;
using Genesis.Api.Infrastructure.Realtime;
using Genesis.Api.Tests.Infrastructure;
using Genesis.TestSupport;

namespace Genesis.Api.Tests.Security;

/// <summary>
/// P12 TH-10, T-04-50: the hub takes its access token from the query string because a browser cannot set a header on a
/// WebSocket, so nothing the host records about the request (spans, logs) may carry the query string.
/// </summary>
public sealed class HubTokenRedactionTests : IDisposable
{
    private const string Marker = "SECRET-MARKER-9f3a";

    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IEnumerable<string> Texts(Activity activity) =>
    [
        activity.DisplayName,
        activity.OperationName,
        .. activity.TagObjects.Select(t => $"{t.Key}={t.Value}"),
        .. activity.Events.SelectMany(e => e.Tags.Select(t => $"{t.Key}={t.Value}")),
    ];

    [Fact]
    public async Task ARejectedQueryTokenAppearsInNoSpanAndNoLogLine()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync($"{RealtimeSetup.HubPath}/negotiate?negotiateVersion=1&access_token={Marker}", null, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AssertNothingRecordedAsync(Marker);
    }

    [Fact]
    public async Task AnAcceptedQueryTokenAppearsInNoSpanAndNoLogLine()
    {
        var token = _factory.Issuer.CreateToken(Guid.NewGuid().ToString(), extraClaims: SupabaseClaims.For("teacher@ura.example"));
        using var client = _factory.CreateClient();

        var response = await client.PostAsync($"{RealtimeSetup.HubPath}/negotiate?negotiateVersion=1&access_token={token}", null, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        await AssertNothingRecordedAsync(token);
        await AssertNothingRecordedAsync("access_token");
    }

    private async Task AssertNothingRecordedAsync(string secret)
    {
        // The span ends after the response is written, so wait (with a deadline) until the exporter has seen it.
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(10);
        while (!_factory.Activities.Any(a => a.DisplayName.Contains("/hubs/", StringComparison.Ordinal)) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        }

        _factory.Activities.Where(a => a.DisplayName.Contains("/hubs/", StringComparison.Ordinal))
            .Should().NotBeEmpty()
            .And.OnlyContain(a => a.GetTagItem("url.query") == null, because: "the query of a hub request is not recorded at all");
        _factory.Activities
            .SelectMany(Texts)
            .Where(text => text.Contains(secret, StringComparison.Ordinal))
            .Should().BeEmpty(because: "the query string of a hub request is not recorded in spans");
        _factory.Logs.Events
            .Select(e => e.RenderMessage(System.Globalization.CultureInfo.InvariantCulture)
                + " " + string.Join(' ', e.Properties.Select(p => $"{p.Key}={p.Value}"))
                + " " + e.Exception)
            .Where(text => text.Contains(secret, StringComparison.Ordinal))
            .Should().BeEmpty(because: "the query string of a hub request is not logged");
    }
}
