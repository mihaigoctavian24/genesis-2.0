using Genesis.Api.Modules.Bookings.Application;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Genesis.Api.Modules.Bookings.Public;

/// <summary>Registration of the Bookings module, the owner of the commitment registry.</summary>
public static class BookingsModule
{
    public const string Name = "Bookings";

    /// <summary>Registers the commitment ledger, the free-room query, the occupancy of rooms, the booking counts and the bookings of the general secretariat.</summary>
    public static IServiceCollection AddBookingsModule(this IServiceCollection services)
    {
        services.TryAddScoped<ICommitmentLedger, CommitmentLedger>();
        services.TryAddScoped<RoomAvailability>();
        services.TryAddScoped<OccupancyWeek>();
        services.TryAddScoped<RoomOccupancy>();
        services.TryAddScoped<OccupancyHeatmap>();
        services.TryAddScoped<IBookingSummary, BookingSummary>();
        services.TryAddScoped<BookingService>();
        return services;
    }
}
