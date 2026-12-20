using Genesis.Worker;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

// The slim web host keeps the worker small while still serving /health/live and /health/ready.
var builder = WebApplication.CreateSlimBuilder(args);

if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
{
    builder.WebHost.UseUrls("http://0.0.0.0:8081");
}

builder.AddServiceDefaults();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<HeartbeatService>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.Run();
