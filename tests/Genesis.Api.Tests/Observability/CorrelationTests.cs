using System.Diagnostics;
using System.Text.Json;
using Genesis.Api.Tests.Infrastructure;

namespace Genesis.Api.Tests.Observability;

public sealed class CorrelationTests : IDisposable
{
    private readonly GenesisApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task CorrelationHeaderEqualsTheRequestTraceId()
    {
        var client = _factory.Client(_factory.Issuer.CreateToken());

        var response = await client.GetAsync("/api/v1/me", TestContext.Current.CancellationToken);

        var correlation = response.Headers.GetValues("X-Correlation-Id").Single();
        correlation.Should().MatchRegex("^[0-9a-f]{32}$");
        var activity = await WaitForActivity(correlation);
        activity.TraceId.ToHexString().Should().Be(correlation);
    }

    [Fact]
    public async Task ProblemTraceIdEqualsTheCorrelationHeader()
    {
        var response = await _factory.Client(null).GetAsync("/api/v1/me", TestContext.Current.CancellationToken);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("traceId").GetString().Should().Be(response.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task ServerErrorsCarryTheCorrelationHeader()
    {
        var client = _factory.Client(_factory.Issuer.CreateToken());

        var response = await client.GetAsync("/api/v1/__test/throw", TestContext.Current.CancellationToken);

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        problem.GetProperty("traceId").GetString().Should().Be(response.Headers.GetValues("X-Correlation-Id").Single());
    }

    [Fact]
    public async Task LogRecordsOfTheRequestCarryTheSameTraceId()
    {
        var client = _factory.Client(_factory.Issuer.CreateToken());

        var response = await client.GetAsync("/api/v1/__test/log", TestContext.Current.CancellationToken);

        var correlation = response.Headers.GetValues("X-Correlation-Id").Single();
        _factory.Logs.Events
            .Where(e => e.MessageTemplate.Text == "test log record")
            .Should().ContainSingle()
            .Which.TraceId.ToString().Should().Be(correlation);
    }

    [Fact]
    public async Task InboundCorrelationHeaderIsNotTrusted()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-Id", "attacker-chosen-id");

        var response = await _factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.Headers.GetValues("X-Correlation-Id").Single().Should().NotBe("attacker-chosen-id").And.MatchRegex("^[0-9a-f]{32}$");
    }

    [Fact]
    public async Task InboundTraceparentDoesNotChooseTheTraceId()
    {
        const string clientTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Add("traceparent", $"00-{clientTraceId}-00f067aa0ba902b7-01");
        request.Headers.Add("tracestate", "vendor=attacker");
        request.Headers.Add("baggage", "user=attacker");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _factory.Issuer.CreateToken());

        var response = await _factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        var correlation = response.Headers.GetValues("X-Correlation-Id").Single();
        correlation.Should().MatchRegex("^[0-9a-f]{32}$").And.NotBe(clientTraceId);
        var activity = await WaitForActivity(correlation);
        activity.ParentSpanId.Should().Be(default(ActivitySpanId));
    }

    private async Task<Activity> WaitForActivity(string traceId)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            Activity[] snapshot;
            lock (_factory.Activities)
            {
                snapshot = [.. _factory.Activities];
            }

            var match = snapshot.FirstOrDefault(a => a.TraceId.ToHexString() == traceId);
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        throw new InvalidOperationException($"No exported activity with trace id {traceId}.");
    }
}
