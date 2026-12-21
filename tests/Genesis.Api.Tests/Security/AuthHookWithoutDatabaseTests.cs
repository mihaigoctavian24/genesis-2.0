using System.Net;
using System.Security.Cryptography;
using System.Text;
using Genesis.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Genesis.Api.Tests.Security;

/// <summary>SRS-IAM-01: on a host without a database the signed sign-up hook refuses with its JSON answer, not a 500.</summary>
public sealed class AuthHookWithoutDatabaseTests : IDisposable
{
    private static readonly string Secret = "v1,whsec_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));

    private readonly HookFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task ASignedCallIsRefusedWithTheJsonAnswerBecauseThereIsNoInstitution()
    {
        const string Body = """{"user":{"email":"ana@ura.example"}}""";
        var id = "msg_" + Guid.CreateVersion7().ToString("N");
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var key = Convert.FromBase64String(Secret["v1,whsec_".Length..]);
        var signature = "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{id}.{timestamp}.{Body}")));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/hooks/before-user-created")
        {
            Content = new StringContent(Body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("webhook-id", id);
        request.Headers.Add("webhook-timestamp", timestamp);
        request.Headers.Add("webhook-signature", signature);

        var response = await _factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("\"http_code\":400");
    }

    private sealed class HookFactory : GenesisApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:HookSecret"] = Secret }));
        }
    }
}
