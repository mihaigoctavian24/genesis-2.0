var builder = WebApplication.CreateBuilder(args);

if (!ServiceDefaultsExtensions.IsOpenApiDocumentGeneration)
{
    builder.AddServiceDefaults();
}

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();

/// <summary>Entry-point marker so integration tests can host the API with <c>WebApplicationFactory</c>.</summary>
public partial class Program;
