namespace Genesis.ArchitectureTests.Fixtures.Modules.Availability.Application;

/// <summary>Stand-in for the unit-of-work scope: the rule recognises it by type name.</summary>
public interface IUnitOfWorkScope;

/// <summary>Stand-in for the unit of work factory: the rule recognises it by type name.</summary>
public interface IUnitOfWork
{
    Task<IUnitOfWorkScope> BeginAsync(CancellationToken ct);
}

/// <summary>A port whose method receives the caller's scope.</summary>
public interface IProvisioningPort
{
    Task RunAsync(IUnitOfWorkScope scope, CancellationToken ct);
}

/// <summary>Works inside the caller's scope and holds no unit of work: not reported.</summary>
public sealed class UsesTheCallersScope : IProvisioningPort
{
    public Task RunAsync(IUnitOfWorkScope scope, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Holds a unit of work but implements no scope-taking port: not reported.</summary>
public sealed class OpensAUnitOfWorkAsAnEntryPoint(IUnitOfWork unitOfWork)
{
    public Task RunAsync(CancellationToken ct) => unitOfWork.BeginAsync(ct);
}

/// <summary>Planted violation: implements a scope-taking port yet injects a unit of work, so it could open a nested one.</summary>
public sealed class OpensItsOwnUnitOfWork(IUnitOfWork unitOfWork) : IProvisioningPort
{
    public async Task RunAsync(IUnitOfWorkScope scope, CancellationToken ct) => await unitOfWork.BeginAsync(ct);
}
