using Genesis.Api.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Tests.Configuration;

public sealed class ConfigurationTests
{
    public static TheoryData<string, string> InvalidSettings() => new()
    {
        { "Auth:Issuer", "" },
        { "Auth:JwksUrl", "not-a-url" },
        { "Auth:Audience", "" },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public void HostRefusesToStartWithInvalidAuthSettings(string key, string value)
    {
        using var factory = new GenesisApiFactory();
        using var broken = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value })));

        var start = () => broken.CreateClient();

        // The deferred test host can surface the validation failure either directly or as a
        // disposed-provider error when its entry-point thread loses the race; both mean the host refused to start.
        var thrown = start.Should().Throw<Exception>().Which;
        Flatten(thrown).Should().Contain(e => e is OptionsValidationException || e is ObjectDisposedException);
    }

    [Fact]
    public void HostStartsWithValidAuthSettings()
    {
        using var factory = new GenesisApiFactory();

        var start = () => factory.CreateClient();

        start.Should().NotThrow();
    }

    private static IEnumerable<Exception> Flatten(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            yield return current;
            if (current.InnerException is null)
            {
                yield break;
            }
        }
    }
}
