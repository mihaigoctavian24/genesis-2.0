using Genesis.ArchitectureTests.Fixtures.Modules.Timetabling.Domain;

namespace Genesis.ArchitectureTests.Fixtures.Modules.Identity.Domain;

/// <summary>Planted violation: a level-0 module using a non-Public type of a level-3 module.</summary>
public class ReachesUp
{
    public TimetableInternal? Target { get; set; }
}
