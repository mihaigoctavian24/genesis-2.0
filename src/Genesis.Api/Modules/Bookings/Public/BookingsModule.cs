using Genesis.Api.Modules.Bookings.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>Registration of the Bookings module, the owner of the commitment registry.</summary>
public static class BookingsModule
{
    public const string Name = "Bookings";

    /// <summary>Registers the commitment ledger and the free-room query.</summary>
    public static IServiceCollection AddBookingsModule(this IServiceCollection services)
    {
        services.TryAddScoped<ICommitmentLedger, CommitmentLedger>();
        services.TryAddScoped<RoomAvailability>();
        return services;
    }
}
