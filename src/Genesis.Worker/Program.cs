using Genesis.Worker;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

// The slim web host keeps the worker small while still serving /health/live and /health/ready.
var builder = WebApplication.CreateSlimBuilder(args);

// The container image sets ASPNETCORE_HTTP_PORTS=8081 and the Aspire AppHost assigns a port through
// ASPNETCORE_URLS. Anything else (a bare `dotnet run`) listens on loopback only, never on every interface.
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"])
    && string.IsNullOrWhiteSpace(builder.Configuration["http_ports"])
    && string.IsNullOrWhiteSpace(builder.Configuration["https_ports"]))
{
    builder.WebHost.UseUrls("http://localhost:8081");
}

builder.AddServiceDefaults();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<HeartbeatService>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();
