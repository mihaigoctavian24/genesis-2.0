using System.Net;
using System.Text;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>Serves a <see cref="TestIssuer"/>'s JWKS in place of the network and counts the fetches.</summary>
public sealed class JwksHandler(TestIssuer issuer) : HttpMessageHandler
{
    private int _requestCount;

    private volatile bool _failing;

    public int RequestCount => Volatile.Read(ref _requestCount);

    /// <summary>When true the key set endpoint answers 500, as during a provider outage.</summary>
    public bool Failing
    {
        get => _failing;
        set => _failing = value;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);

        if (Failing)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        }

        if (request.RequestUri?.ToString() != issuer.JwksUrl)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(issuer.Jwks, Encoding.UTF8, "application/json"),
        });
    }
}
