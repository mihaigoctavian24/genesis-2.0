using Genesis.ArchitectureTests.Rules;
using Genesis.Contracts;
using Genesis.Engine;
using Genesis.Scheduling;

namespace Genesis.ArchitectureTests;

public class LayeringTests
{
    private static readonly System.Reflection.Assembly Api = typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly;
    private static readonly System.Reflection.Assembly Worker = typeof(Genesis.Worker.HeartbeatService).Assembly;

    private static string Csproj(string project) =>
        Path.Combine(SolutionPaths.Src(project), project + ".csproj");

    [Fact]
    public void LR1SchedulingHasNoInfrastructureOrOtherGenesisDependency()
    {
        var failing = InfrastructureFreeRule.Check(SchedulingAssembly.Assembly, "Genesis.Scheduling");
        failing.Should().BeEmpty("LR-1: Genesis.Scheduling is pure; offending types: {0}", string.Join(", ", failing));
        ProjectReferenceRule.References(Csproj("Genesis.Scheduling"))
            .Should().BeEmpty("LR-1: Genesis.Scheduling references no project");
    }

    [Fact]
    public void LR2EngineDependsOnlyOnSchedulingAndNoInfrastructure()
    {
        var failing = InfrastructureFreeRule.Check(EngineAssembly.Assembly, "Genesis.Engine", "Genesis.Scheduling");
        failing.Should().BeEmpty("LR-2: Genesis.Engine is pure; offending types: {0}", string.Join(", ", failing));
        ProjectReferenceRule.Check(Csproj("Genesis.Engine"), "Genesis.Scheduling")
            .Should().BeEmpty("LR-2: Genesis.Engine references only Genesis.Scheduling");
    }

    [Fact]
    public void LR3ContractsReferenceNothing()
    {
        ProjectReferenceRule.References(Csproj("Genesis.Contracts"))
            .Should().BeEmpty("LR-3: Genesis.Contracts has no ProjectReference");
        var failing = InfrastructureFreeRule.Check(ContractsAssembly.Assembly, banInfrastructure: false, "Genesis.Contracts");
        failing.Should().BeEmpty("LR-3: Contracts IL depends on no other Genesis namespace; offending types: {0}", string.Join(", ", failing));
    }

    [Fact]
    public void LR4ApiDoesNotReferenceEngineOrWorker()
    {
        ProjectReferenceRule.References(Csproj("Genesis.Api"))
            .Should().NotContain(["Genesis.Engine", "Genesis.Worker"], "LR-4: Api never references Engine or Worker");
        var failing = InfrastructureFreeRule.Check(Api, banInfrastructure: false, [.. InfrastructureFreeRule.GenesisAssemblies.Except(["Genesis.Engine", "Genesis.Worker"])]);
        failing.Should().BeEmpty("LR-4: Api IL does not use Engine or Worker; offending types: {0}", string.Join(", ", failing));
    }

    [Fact]
    public void LR5WorkerDoesNotReferenceApi()
    {
        ProjectReferenceRule.References(Csproj("Genesis.Worker"))
            .Should().NotContain("Genesis.Api", "LR-5: Worker never references Api");
        var failing = InfrastructureFreeRule.Check(Worker, banInfrastructure: false, [.. InfrastructureFreeRule.GenesisAssemblies.Except(["Genesis.Api"])]);
        failing.Should().BeEmpty("LR-5: Worker IL does not use Api; offending types: {0}", string.Join(", ", failing));
    }

    [Fact]
    public void LR6ContractsSignaturesDoNotExposeSchedulingOrEngineTypes()
    {
        var hits = SignatureRule.Check(ContractsAssembly.Assembly, "Genesis.Scheduling", "Genesis.Engine");
        hits.Should().BeEmpty("LR-6: Contracts must not leak core types; offenders: {0}", string.Join(", ", hits));
    }

    [Fact]
    public void LR7HostProjectReferencesStayInsideTheAllowedSet()
    {
        ProjectReferenceRule.Check(Csproj("Genesis.Api"), "Genesis.Contracts", "Genesis.Scheduling", "Genesis.ServiceDefaults")
            .Should().BeEmpty("LR-7: Api references only Contracts, Scheduling, ServiceDefaults");
        ProjectReferenceRule.Check(Csproj("Genesis.Worker"), "Genesis.Contracts", "Genesis.Scheduling", "Genesis.Engine", "Genesis.ServiceDefaults")
            .Should().BeEmpty("LR-7: Worker references only Contracts, Scheduling, Engine, ServiceDefaults");
    }

    [Fact]
    public void LR8MigratorIsAnIsolatedHost()
    {
        ProjectReferenceRule.Check(Csproj("Genesis.Migrator"))
            .Should().BeEmpty("LR-8: Genesis.Migrator references no Genesis project (D-02)");
        ProjectReferenceRule.References(Csproj("Genesis.Api"))
            .Should().NotContain("Genesis.Migrator", "LR-8: Api never references the migrator (D-02)");
        ProjectReferenceRule.References(Csproj("Genesis.Worker"))
            .Should().NotContain("Genesis.Migrator", "LR-8: Worker never references the migrator (D-02)");
    }
}
