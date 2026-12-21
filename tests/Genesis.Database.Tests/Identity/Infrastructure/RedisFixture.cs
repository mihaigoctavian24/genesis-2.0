using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Genesis.Database.Tests.Identity.Infrastructure;

/// <summary>
/// One Redis container per test run, the same image (by digest) as the staging compose file. Shared as an assembly fixture;
/// tests that need to stop Redis start their own with <see cref="StartContainerAsync"/>.
/// </summary>
public sealed class RedisFixture : IAsyncLifetime
{
    private const string Image = "redis:8@sha256:f0f308ce3b9a22a57e11df9e8d7fdfc48daf4351c3ca3d2c017a2fb0e9df071a";
    private const int Port = 6379;

    private IContainer? _container;

    /// <summary>The connection string of the shared container, as <c>ConnectionStrings:redis</c> carries it.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        _container = await StartContainerAsync();
        ConnectionString = ConnectionStringOf(_container);
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>Starts a separate Redis container; the caller disposes it.</summary>
    public static async Task<IContainer> StartContainerAsync()
    {
        var container = new ContainerBuilder(Image)
            .WithPortBinding(Port, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted("redis-cli", "ping"))
            .Build();
        await container.StartAsync();
        return container;
    }

    public static string ConnectionStringOf(IContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return $"{container.Hostname}:{container.GetMappedPublicPort(Port)}";
    }
}
