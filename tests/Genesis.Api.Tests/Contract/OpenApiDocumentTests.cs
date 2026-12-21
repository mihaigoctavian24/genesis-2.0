using System.Net;
using System.Text.Json.Nodes;
using Genesis.Api.Tests.Infrastructure;

using Microsoft.AspNetCore.Hosting;

namespace Genesis.Api.Tests.Contract;

public sealed class OpenApiDocumentTests
{
    private static readonly JsonNode Document = JsonNode.Parse(File.ReadAllText(ContractPath()))!;

    [Fact]
    public void DocumentIsOpenApi31()
    {
        Document["openapi"]!.GetValue<string>().Should().StartWith("3.1");
    }

    [Fact]
    public void MeOperationIsDescribed()
    {
        var get = Document["paths"]!["/api/v1/me"]!["get"]!;

        get["operationId"]!.GetValue<string>().Should().Be("getMe");
        get["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["$ref"]!.GetValue<string>()
            .Should().EndWith("/MeDto");

        var id = Document["components"]!["schemas"]!["MeDto"]!["properties"]!["id"]!;
        id["format"]!.GetValue<string>().Should().Be("uuid");
    }

    [Fact]
    public void ErrorResponsesUseTheProblemSchema()
    {
        var schema = Document["paths"]!["/api/v1/me"]!["get"]!["responses"]!["401"]!["content"]!["application/problem+json"]!["schema"]!;
        schema["$ref"]!.GetValue<string>().Should().EndWith("/GenesisProblem");

        var problem = Document["components"]!["schemas"]!["GenesisProblem"]!;
        var properties = problem["properties"]!.AsObject().Select(p => p.Key).ToList();
        properties.Should().Contain(["type", "title", "status", "detail", "instance", "code", "traceId"]);
        problem["required"]!.AsArray().Select(n => n!.GetValue<string>()).Should().Contain(["code", "traceId"]);
    }

    [Fact]
    public void BearerSchemeIsDeclared()
    {
        var bearer = Document["components"]!["securitySchemes"]!["Bearer"]!;

        bearer["type"]!.GetValue<string>().Should().Be("http");
        bearer["scheme"]!.GetValue<string>().Should().Be("bearer");
        bearer["bearerFormat"]!.GetValue<string>().Should().Be("JWT");
    }

    [Fact]
    public void OnlyTheAnonymousOperationHasAnEmptySecurityRequirement()
    {
        var institution = Document["paths"]!["/api/v1/institution"]!;

        institution["get"]!["security"]!.AsArray().Should().BeEmpty();
        institution["put"]!["security"]!.AsArray().Should().ContainSingle();
        Document["paths"]!["/api/v1/me"]!["get"]!["security"]!.AsArray().Should().ContainSingle();
    }

    [Fact]
    public void HealthEndpointsAreNotPartOfTheContract()
    {
        Document["paths"]!.AsObject().Select(p => p.Key).Should().NotContain(p => p.StartsWith("/health", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DevelopmentServesTheSameDocument()
    {
        using var development = new DevelopmentFactory();
        var response = await development.CreateClient().GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var served = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;

        // The runtime document must match the build-time contract, apart from the server list the host adds.
        served.AsObject().Remove("servers");
        var contract = Document.DeepClone().AsObject();
        contract.Remove("servers");
        JsonNode.DeepEquals(served, contract).Should().BeTrue("the served document must equal contracts/openapi.json");
    }

    [Fact]
    public async Task OutsideDevelopmentTheDocumentIsNotServed()
    {
        using var factory = new GenesisApiFactory();
        var response = await factory.Client(factory.Issuer.CreateToken()).GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static string ContractPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "contracts", "openapi.json")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new FileNotFoundException("contracts/openapi.json was not found above the test output directory.")
            : Path.Combine(directory.FullName, "contracts", "openapi.json");
    }

    private sealed class DevelopmentFactory : GenesisApiFactory
    {
        protected override bool IncludeTestEndpoints => false;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment("Development");
        }
    }
}
