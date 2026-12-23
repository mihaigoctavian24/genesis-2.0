using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.OpenApi;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Infrastructure.RateLimiting;
using Genesis.Api.Infrastructure.Realtime;
using Genesis.Api.Infrastructure.Redis;
using Genesis.Api.Modules.Academic.Endpoints;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Availability.Endpoints;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Api.Modules.Bookings.Endpoints;
using Genesis.Api.Modules.Bookings.Public;
using Genesis.Api.Modules.Calendar.Endpoints;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Exchange.Endpoints;
using Genesis.Api.Modules.Exchange.Public;
using Genesis.Api.Modules.Identity.Endpoints;
using Genesis.Api.Modules.Identity.Public;
using Genesis.Api.Modules.Rules.Endpoints;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Api.Modules.Spaces.Endpoints;
using Genesis.Api.Modules.Spaces.Public;

var builder = WebApplication.CreateBuilder(args);

if (!ServiceDefaultsExtensions.IsOpenApiDocumentGeneration)
{
    builder.AddServiceDefaults();
}

builder.IgnoreInboundTraceContext();
builder.Services.AddGenesisProblemDetails();
builder.Services.AddGenesisJson();
builder.AddGenesisForwardedHeaders();
builder.AddGenesisCors();
builder.AddGenesisAuthentication();
builder.AddGenesisAuthorization();
builder.AddGenesisRateLimiting();
builder.Services.AddOptions<AuthHookOptions>().BindConfiguration(AuthOptions.SectionName);
builder.Services.AddSingleton<StandardWebhookVerifier>();
builder.AddGenesisRedis();
builder.AddGenesisReferenceCache();
builder.AddGenesisRealtime();
builder.AddGenesisPersistence();
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(PersistenceSetup.ConnectionStringName)))
{
    builder.Services.AddGenesisIdempotency();
    builder.Services.AddAuditModule();
    builder.Services.AddAvailabilityModule();
    builder.Services.AddBookingsModule();
    builder.Services.AddCalendarModule();
    builder.Services.AddIdentityModule();
    builder.Services.AddSpacesModule();
    builder.Services.AddAcademicModule();
    builder.Services.AddRulesModule();
    builder.Services.AddExchangeModule();
}

builder.Services.AddGenesisOpenApi();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseCorrelationId();
app.UseApiResponseHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseActiveCallerGate();
app.UseAuthorization();
app.UseGenesisIdempotency();

if (!ServiceDefaultsExtensions.IsOpenApiDocumentGeneration)
{
    app.MapDefaultEndpoints();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();
}

app.MapAuthHook();
app.MapGenesisHub();

var v1 = app.MapGroup("/api/v1").RequireAuthorization().RequireCors(CorsSetup.PolicyName);
v1.RequireRateLimiting(RateLimitSetup.Default);
v1.MapIdentityEndpoints();
v1.MapCalendarEndpoints();
v1.MapSpacesEndpoints();
v1.MapAcademicEndpoints();
v1.MapAvailabilityEndpoints();
v1.MapRuleEndpoints();
v1.MapBookingsEndpoints();
v1.MapImportEndpoints();
v1.MapChecklistEndpoints();
v1.MapDashboardEndpoints();

// No catch-all: an unknown path answers 404 and a known path with the wrong method 405, both as problems
// (UseStatusCodePages); the fallback authorization policy still answers 401 to anonymous callers first.

app.Run();

/// <summary>Entry-point marker so integration tests can host the API with <c>WebApplicationFactory</c>.</summary>
public partial class Program;
