namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>
/// Told by each branch of the semester dashboard once it holds its own database scope. The production host does nothing; a test
/// replaces it with a barrier that releases only when every branch has arrived, which proves the branches run at the same time.
/// </summary>
internal interface IDashboardBranchProbe
{
    /// <summary>Called by a branch right after it opened its scope.</summary>
    Task ReachedAsync(string branch, CancellationToken ct);
}

/// <summary>The probe of the production host: it lets every branch go on at once.</summary>
internal sealed class NoDashboardBranchProbe : IDashboardBranchProbe
{
    /// <inheritdoc />
    public Task ReachedAsync(string branch, CancellationToken ct) => Task.CompletedTask;
}
