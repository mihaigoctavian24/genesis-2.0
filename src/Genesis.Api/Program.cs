using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Modules.Identity.Endpoints;

var builder = WebApplication.CreateBuilder(args);

if (!ServiceDefaultsExtensions.IsOpenApiDocumentGeneration)
{
    builder.AddServiceDefaults();
}

builder.Services.AddProblemDetails();
builder.AddGenesisAuthentication();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultEndpoints();

var v1 = app.MapGroup("/api/v1").RequireAuthorization();
v1.MapIdentityEndpoints();

app.Run();

/// <summary>Entry-point marker so integration tests can host the API with <c>WebApplicationFactory</c>.</summary>
public partial class Program;
