namespace Genesis.Api.Modules.Spaces.Endpoints;

/// <summary>Routes of the Spaces module under <c>/api/v1</c>.</summary>
public static class SpacesEndpoints
{
    internal const string Tag = "Spaces";

    /// <summary>Largest body a Spaces write accepts: 64 KB.</summary>
    internal const long MaxBodyBytes = 64 * 1024;

    /// <summary>Maps the Spaces routes onto the version group.</summary>
    public static RouteGroupBuilder MapSpacesEndpoints(this RouteGroupBuilder v1)
    {
        v1.MapBuildingEndpoints();
        v1.MapRoomFeatureEndpoints();
        v1.MapRoomEndpoints();
        return v1;
    }
}
