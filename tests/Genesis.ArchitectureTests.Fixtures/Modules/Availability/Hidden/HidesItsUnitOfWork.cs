namespace Genesis.ArchitectureTests.Fixtures.Modules.Availability.Hidden;

/// <summary>Stand-in for the unit-of-work scope: the rule recognises it by type name.</summary>
public interface IUnitOfWorkScope;

/// <summary>Stand-in for the unit of work factory: the rule recognises it by type name.</summary>
public interface IUnitOfWork;

/// <summary>Stand-in for the DI scope factory: the rule recognises it by type name.</summary>
public interface IServiceScopeFactory;

/// <summary>A port whose method receives the caller's scope.</summary>
public interface IHiddenPort
{
    Task RunAsync(IUnitOfWorkScope scope, CancellationToken ct);
}

/// <summary>A base class that holds the unit of work its derived types inherit.</summary>
public abstract class HoldsAUnitOfWork(IUnitOfWork unitOfWork)
{
    protected IUnitOfWork UnitOfWork { get; } = unitOfWork;
}

/// <summary>Planted violation: the unit of work comes from the base class.</summary>
public sealed class InheritsAUnitOfWork(IUnitOfWork unitOfWork) : HoldsAUnitOfWork(unitOfWork), IHiddenPort
{
    public Task RunAsync(IUnitOfWorkScope scope, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Planted violation: a service provider could resolve a unit of work later.</summary>
public sealed class ResolvesALaterUnitOfWork(IServiceProvider services) : IHiddenPort
{
    public Task RunAsync(IUnitOfWorkScope scope, CancellationToken ct) => Task.FromResult(services.GetService(typeof(IUnitOfWork)));
}

/// <summary>Planted violation: a scope factory could open a scope with its own unit of work.</summary>
public sealed class OpensALaterScope(IServiceScopeFactory scopes) : IHiddenPort
{
    public Task RunAsync(IUnitOfWorkScope scope, CancellationToken ct) => Task.FromResult(scopes);
}
