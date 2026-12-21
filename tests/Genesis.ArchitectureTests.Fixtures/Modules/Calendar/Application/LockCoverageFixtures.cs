namespace Genesis.ArchitectureTests.Fixtures.Modules.Calendar.Application;

/// <summary>Stand-in for the unit-of-work scope: the coverage rule recognises a commit by the type and method name.</summary>
public interface IUnitOfWorkScope
{
    Task CommitAsync(CancellationToken ct);
}

/// <summary>Stand-in for the semester lock helper: the coverage rule recognises it by the type and method name.</summary>
public static class SemesterLock
{
    public static Task AcquireAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Takes the lock through a helper before it commits: not reported.</summary>
public static class GuardedWriter
{
    public static async Task WriteAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        await GuardAsync(scope, semesterId, ct);
        await scope.CommitAsync(ct);
    }

    private static Task GuardAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct) => SemesterLock.AcquireAsync(scope, semesterId, ct);
}

/// <summary>Planted violation: a write to a semester that commits without ever taking the semester lock.</summary>
public static class ForgetsTheSemesterLock
{
    public static async Task WriteAsync(IUnitOfWorkScope scope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        await scope.CommitAsync(ct);
    }
}
