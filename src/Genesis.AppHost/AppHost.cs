var builder = DistributedApplication.CreateBuilder(args);

// Major 17 is the staging and Supabase major; the unpinned image resolves to 18.
var postgres = builder.AddPostgres("pg").WithImageTag("17");
var database = postgres.AddDatabase("genesis");

// Role passwords are generated once per machine (user secrets) and never written to a tracked file.
var migratorPassword = AddRolePassword(builder, "pg-migrator-password");
var apiPassword = AddRolePassword(builder, "pg-api-password");
var workerPassword = AddRolePassword(builder, "pg-worker-password");

ReferenceExpression RoleConnection(string role, IResourceBuilder<ParameterResource> password) =>
    ReferenceExpression.Create(
        $"Host={postgres.Resource.PrimaryEndpoint.Property(EndpointProperty.Host)};Port={postgres.Resource.PrimaryEndpoint.Property(EndpointProperty.Port)};Database=genesis;Username={role};Password={password}");

var initFile = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", "deploy", "init", "development.json"));

// Bootstrap runs as the Aspire superuser (the local administrative role); migrate and init run as genesis_migrator.
var migratorBootstrap = builder.AddDotnetProject("migrator-bootstrap", "../Genesis.Migrator/Genesis.Migrator.csproj")
    .WithArgs("bootstrap")
    .WithEnvironment("GENESIS_DB_CONNECTION", database)
    .WithEnvironment("GENESIS_MIGRATOR_PASSWORD", migratorPassword)
    .WithEnvironment("GENESIS_API_PASSWORD", apiPassword)
    .WithEnvironment("GENESIS_WORKER_PASSWORD", workerPassword)
    .WaitFor(database);

var migratorMigrate = builder.AddDotnetProject("migrator-migrate", "../Genesis.Migrator/Genesis.Migrator.csproj")
    .WithArgs("migrate")
    .WithEnvironment("GENESIS_DB_CONNECTION", RoleConnection("genesis_migrator", migratorPassword))
    .WaitForCompletion(migratorBootstrap);

var migratorInit = builder.AddDotnetProject("migrator-init", "../Genesis.Migrator/Genesis.Migrator.csproj")
    .WithArgs("init", "--file", initFile)
    .WithEnvironment("GENESIS_DB_CONNECTION", RoleConnection("genesis_migrator", migratorPassword))
    .WaitForCompletion(migratorMigrate);

var redis = builder.AddRedis("redis");

var authIssuer = builder.AddParameter("auth-issuer");
var authJwksUrl = builder.AddParameter("auth-jwks-url");
var authAudience = builder.AddParameter("auth-audience");

var web = builder.AddNextJsApp("web", "../../web");

var api = builder.AddDotnetProject("api", "../Genesis.Api/Genesis.Api.csproj")
    .WithReference(redis)
    .WithEnvironment("ConnectionStrings__genesis", RoleConnection("genesis_api", apiPassword))
    .WaitForCompletion(migratorInit)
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
    .WithReference(redis)
    .WithEnvironment("ConnectionStrings__genesis", RoleConnection("genesis_worker", workerPassword))
    .WaitForCompletion(migratorInit)
    .WaitFor(redis);

web.WithReference(api)
    .WithEnvironment("NEXT_PUBLIC_API_BASE_URL", api.GetEndpoint("http"));

builder.Build().Run();

static IResourceBuilder<ParameterResource> AddRolePassword(IDistributedApplicationBuilder builder, string name) =>
    builder.AddParameter(name, new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true);
