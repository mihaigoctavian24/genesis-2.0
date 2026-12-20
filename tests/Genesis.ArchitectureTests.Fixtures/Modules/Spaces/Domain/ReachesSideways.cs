using Genesis.ArchitectureTests.Fixtures.Modules.Bookings.Domain;

namespace Genesis.ArchitectureTests.Fixtures.Modules.Spaces.Domain;

/// <summary>Planted violation: a level-1 module using a non-Public type of a same-level module that it may not call.</summary>
public class ReachesSideways
{
    public BookingInternal? Target { get; set; }
}
