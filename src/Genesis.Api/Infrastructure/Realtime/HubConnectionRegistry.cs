using Microsoft.AspNetCore.SignalR;

namespace Genesis.Api.Infrastructure.Realtime;

/// <summary>
/// The real-time connections this instance holds, by user. It enforces the per-user cap and lets an access change close
/// every connection of one user at once. The cap is per instance: behind N API instances a user may hold up to
/// N × <see cref="MaxConnectionsPerUser"/> connections (one instance today; a shared count in Redis comes with the second).
/// </summary>
internal sealed class HubConnectionRegistry
{
    /// <summary>The most simultaneous connections one user may hold on one instance (P12.11).</summary>
    public const int MaxConnectionsPerUser = 5;

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, List<HubCallerContext>> _connections = [];

    /// <summary>Records the connection; false when the user already holds <see cref="MaxConnectionsPerUser"/> of them.</summary>
    public bool TryAdd(Guid userId, HubCallerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        lock (_gate)
        {
            if (!_connections.TryGetValue(userId, out var list))
            {
                list = [];
                _connections[userId] = list;
            }

            if (list.Count >= MaxConnectionsPerUser)
            {
                return false;
            }

            list.Add(context);
            return true;
        }
    }

    public void Remove(Guid userId, string connectionId)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(userId, out var list))
            {
                return;
            }

            list.RemoveAll(c => c.ConnectionId == connectionId);
            if (list.Count == 0)
            {
                _connections.Remove(userId);
            }
        }
    }

    /// <summary>Aborts every connection of the user on this instance; their removal follows from the disconnect callbacks.</summary>
    public void AbortAll(Guid userId)
    {
        List<HubCallerContext> targets;
        lock (_gate)
        {
            targets = _connections.TryGetValue(userId, out var list) ? [.. list] : [];
        }

        foreach (var context in targets)
        {
            context.Abort();
        }
    }
}
