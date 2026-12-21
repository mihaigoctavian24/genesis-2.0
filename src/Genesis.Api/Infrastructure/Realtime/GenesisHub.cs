using System.Security.Claims;
using Genesis.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Genesis.Api.Infrastructure.Realtime;

/// <summary>
/// The authenticated real-time hub. Each connection joins the group of its user; further groups arrive with the features
/// that publish to them. A connection ends when the user's access changes (<see cref="AccessChangeSubscriber"/>).
/// </summary>
[Authorize]
internal sealed class GenesisHub(HubConnectionRegistry registry, IFacultyScopeAuthorizer faculties, IHostEnvironment environment) : Hub
{
    /// <summary>The group every connection of one user belongs to.</summary>
    public static string UserGroup(Guid userId) => $"user:{userId:D}";

    /// <summary>The group the test-only faculty join uses.</summary>
    public static string FacultyTestGroup(Guid facultyId) => $"test-faculty:{facultyId:D}";

    public override async Task OnConnectedAsync()
    {
        var userId = CallerId();
        if (userId is null || !registry.TryAdd(userId.Value, Context))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId.Value));
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (CallerId() is { } userId)
        {
            registry.Remove(userId, Context.ConnectionId);
        }

        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>Joins a faculty group; only in the Testing environment, and only for a caller who may read that faculty.</summary>
    public async Task JoinFacultyTestGroup(Guid facultyId)
    {
        if (!environment.IsEnvironment("Testing"))
        {
            throw new HubException("Not available.");
        }

        if (!await faculties.CanReadAsync(facultyId, Context.ConnectionAborted))
        {
            throw new HubException("Not allowed.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, FacultyTestGroup(facultyId));
    }

    private Guid? CallerId() =>
        Guid.TryParse(Context.User?.FindFirstValue("sub"), out var id) ? id : null;
}
