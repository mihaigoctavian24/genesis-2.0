using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Tests.Infrastructure;
using Genesis.TestSupport;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Tests.Configuration;

/// <summary>Settings are validated by the startup validator, so a bad value refuses the start instead of failing requests.</summary>
public sealed class ConfigurationTests
{
    private static readonly Dictionary<string, string?> ValidSettings = new()
    {
        ["Auth:Issuer"] = TestIssuer.DefaultIssuer,
        ["Auth:JwksUrl"] = $"{TestIssuer.DefaultIssuer}/.well-known/jwks.json",
        ["Auth:Audience"] = TestIssuer.DefaultAudience,
        ["Cors:AllowedOrigins:0"] = "https://web.test",
    };

    public static TheoryData<string, string, string> InvalidSettings() => new()
    {
        { "Auth:Issuer", "", "Issuer" },
        { "Auth:JwksUrl", "not-a-url", "JwksUrl" },
        { "Auth:Audience", "", "Audience" },
        { "Auth:JwksUrl", "http://idp.test/.well-known/jwks.json", "JwksUrl must be an https://" },
        { "Auth:Issuer", "http://idp.test/auth/v1", "Issuer must be an https://" },
        { "Cors:AllowedOrigins:0", "ftp://web.test", "ftp://web.test" },
        { "Cors:AllowedOrigins:0", "http://web.test", "http://web.test" },
        { "Cors:AllowedOrigins:0", "https://web.test?x=1", "https://web.test?x=1" },
        { "Cors:AllowedOrigins:0", "https://web.test/app", "https://web.test/app" },
        { "Cors:AllowedOrigins:0", "https://*.web.test", "https://*.web.test" },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public async Task StartupValidationRejectsTheInvalidSetting(string key, string value, string expectedInFailure)
    {
        await using var services = BuildServices("Testing", new() { [key] = value });

        Func<Task> validate = () => services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);

        (await validate.Should().ThrowAsync<OptionsValidationException>())
            .Which.Failures.Should().Contain(failure => failure.Contains(expectedInFailure, StringComparison.Ordinal));
    }

    [Fact]
    public async Task StartupValidationAcceptsValidSettings()
    {
        await using var services = BuildServices("Testing", []);

        Func<Task> validate = () => services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);

        await validate.Should().NotThrowAsync();
    }

    [Fact]
    public async Task DevelopmentAcceptsPlainHttpForLocalServices()
    {
        await using var services = BuildServices("Development", new()
        {
            ["Auth:Issuer"] = "http://127.0.0.1:54321/auth/v1",
            ["Auth:JwksUrl"] = "http://127.0.0.1:54321/auth/v1/.well-known/jwks.json",
            ["Cors:AllowedOrigins:0"] = "http://localhost:3000",
        });

        Func<Task> validate = () => services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);

        await validate.Should().NotThrowAsync();
    }

    [Fact]
    public void HostStartsWithValidAuthSettings()
    {
        using var factory = new GenesisApiFactory();

        var start = () => factory.CreateClient();

        start.Should().NotThrow();
    }

    private static ServiceProvider BuildServices(string environment, Dictionary<string, string?> overrides)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(ValidSettings).AddInMemoryCollection(overrides);
        builder.AddGenesisCors();
        builder.AddGenesisAuthentication();
        return builder.Services.BuildServiceProvider();
    }
}
