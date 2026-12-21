var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("pg");
var database = postgres.AddDatabase("genesis");
var redis = builder.AddRedis("redis");

var authIssuer = builder.AddParameter("auth-issuer");
var authJwksUrl = builder.AddParameter("auth-jwks-url");
var authAudience = builder.AddParameter("auth-audience");

var web = builder.AddNextJsApp("web", "../../web");

var api = builder.AddDotnetProject("api", "../Genesis.Api/Genesis.Api.csproj")
    .WithReference(database)
    .WithReference(redis)
    .WaitFor(database)
    .WaitFor(redis)
    .WithEnvironment("Auth__Issuer", authIssuer)
    .WithEnvironment("Auth__JwksUrl", authJwksUrl)
    .WithEnvironment("Auth__Audience", authAudience)
    .WithEnvironment("Cors__AllowedOrigins__0", web.GetEndpoint("http"));

// No fixed port: Aspire assigns one on loopback, so two local topologies never collide, and the dashboard
// reports the worker Healthy from its readiness endpoint.
builder.AddDotnetProject("worker", "../Genesis.Worker/Genesis.Worker.csproj")
    .WithHttpEndpoint()
    .WithHttpHealthCheck("/health/ready")
    .WithReference(database)
    .WithReference(redis)
    .WaitFor(database)
    .WaitFor(redis);

web.WithReference(api)
    .WithEnvironment("NEXT_PUBLIC_API_BASE_URL", api.GetEndpoint("http"));

builder.Build().Run();
