using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Identity.Persistence;
using Genesis.Database.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Database.Tests.Persistence;

/// <summary>
/// Optimistic concurrency through <c>xmin</c> (SRS-DAT-10, SRS-NFR-REL-08, D-08): of concurrent updates from the same
/// version each either commits or raises <see cref="DbUpdateConcurrencyException"/>; none is lost.
/// </summary>
public sealed class XminConcurrencyTests(PostgresFixture fixture)
{
    private const int Writers = 10;

    private static readonly RlsContext Admin = TestRlsContextProvider.Admin(Guid.CreateVersion7());

    private static async Task<string> NameAsync(NpgsqlDataSource dataSource)
    {
        await using var scope = await new UnitOfWork(dataSource, []).BeginAsync(Admin, ct: TestContext.Current.CancellationToken);
        await using var context = scope.CreateDbContext<IdentityDbContext>();
        return (await context.Institutions.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken)).Name;
    }

    private static async Task<string> UpdateAsync(NpgsqlDataSource dataSource, string name, Task start, CountdownEvent loaded)
    {
        await using var scope = await new UnitOfWork(dataSource, []).BeginAsync(Admin, ct: TestContext.Current.CancellationToken);
        await using var context = scope.CreateDbContext<IdentityDbContext>();
        var institution = await context.Institutions.SingleAsync(TestContext.Current.CancellationToken);
        loaded.Signal();
        await start;
        institution.Name = name;
        try
        {
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            await scope.CommitAsync(TestContext.Current.CancellationToken);
            return "committed";
        }
        catch (DbUpdateConcurrencyException)
        {
            return "conflict";
        }
    }

    [Fact]
    public async Task Ten_concurrent_updates_from_the_same_version_commit_exactly_one_and_conflict_the_rest()
    {
        await using var database = await fixture.CloneAsync(nameof(XminConcurrencyTests));
        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString(DatabaseRoles.Api));

        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var loaded = new CountdownEvent(Writers);
        var names = Enumerable.Range(0, Writers).Select(i => $"Concurrent {i}").ToArray();
        var tasks = names.Select(name => Task.Run(() => UpdateAsync(dataSource, name, start.Task, loaded), TestContext.Current.CancellationToken)).ToArray();

        // Every writer has read the same row version before any of them writes.
        await Task.Run(() => loaded.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        start.SetResult();
        var outcomes = await Task.WhenAll(tasks);

        outcomes.Should().OnlyContain(o => o == "committed" || o == "conflict");
        outcomes.Count(o => o == "committed").Should().Be(1, because: "all writers started from the same version, so exactly one wins");
        var winner = names[Array.IndexOf(outcomes, "committed")];
        (await NameAsync(dataSource)).Should().Be(winner, because: "the stored row is the one successful update, with no lost or merged write");
    }

    [Fact]
    public async Task A_stale_entity_update_after_a_successful_one_raises_a_concurrency_exception()
    {
        await using var database = await fixture.CloneAsync(nameof(XminConcurrencyTests) + "_stale");
        await using var dataSource = NpgsqlDataSource.Create(database.ConnectionString(DatabaseRoles.Api));
        var uow = new UnitOfWork(dataSource, []);

        await using var first = await uow.BeginAsync(Admin, ct: TestContext.Current.CancellationToken);
        await using var second = await uow.BeginAsync(Admin, ct: TestContext.Current.CancellationToken);
        await using var firstContext = first.CreateDbContext<IdentityDbContext>();
        await using var secondContext = second.CreateDbContext<IdentityDbContext>();
        var a = await firstContext.Institutions.SingleAsync(TestContext.Current.CancellationToken);
        var b = await secondContext.Institutions.SingleAsync(TestContext.Current.CancellationToken);
        var versionBefore = a.Version;

        a.Name = "First writer";
        await firstContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        await first.CommitAsync(TestContext.Current.CancellationToken);

        b.Name = "Stale writer";
        var act = () => secondContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<DbUpdateConcurrencyException>();

        await using var check = await uow.BeginAsync(Admin, ct: TestContext.Current.CancellationToken);
        await using var checkContext = check.CreateDbContext<IdentityDbContext>();
        var stored = await checkContext.Institutions.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        stored.Name.Should().Be("First writer");
        stored.Version.Should().NotBe(versionBefore, because: "xmin changes with every committed update");
    }
}
