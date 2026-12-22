using Genesis.Api.Modules.Spaces.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Spaces.Public;

/// <summary>Registration of the Spaces module: buildings, the room-feature catalog, rooms and divisible rooms.</summary>
public static class SpacesModule
{
    public const string Name = "Spaces";

    /// <summary>Registers the Spaces services; idempotent.</summary>
    public static IServiceCollection AddSpacesModule(this IServiceCollection services)
    {
        services.TryAddScoped<SpacesReadScope>();
        services.TryAddScoped<SpacesRowsCache>();
        services.TryAddScoped<RoomService>();
        services.TryAddScoped<IRoomService>(provider => provider.GetRequiredService<RoomService>());
        services.TryAddScoped<Buildings>();
        services.TryAddScoped<RoomFeatures>();
        services.TryAddScoped<Rooms>();
        return services;
    }
}
