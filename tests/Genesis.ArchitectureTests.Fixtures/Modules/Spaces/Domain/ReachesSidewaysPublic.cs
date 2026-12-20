using Genesis.ArchitectureTests.Fixtures.Modules.Bookings.Public;

namespace Genesis.ArchitectureTests.Fixtures.Modules.Spaces.Domain;

/// <summary>Planted violation: a Public type of a same-level module, along an edge that is not allowed.</summary>
public class ReachesSidewaysPublic
{
    public BookingInfo? Target { get; set; }
}
