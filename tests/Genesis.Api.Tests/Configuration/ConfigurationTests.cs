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

        var thrown = start.Should().Throw<Exception>().Which;
        Flatten(thrown).Should().Contain(e => e is OptionsValidationException);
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
