using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Application;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Database.Tests.Spaces;
using Microsoft.Extensions.DependencyInjection;

namespace Genesis.Database.Tests.Exchange;

/// <summary>
/// The apply path every import shares (SRS-DAT-06, D-38, D-58): each row sits behind its own savepoint, so a refused row leaves
/// nothing behind while its neighbours stay; a row that repeats a key or needs a failed row is an error without being applied; a
/// scope that is not committed rolls every row back.
/// </summary>
public sealed class SRS_DAT_06_ImportPipelineTests(PostgresFixture fixture) : IAsyncLifetime
{
    private SpacesTestData _data = null!;

    public async ValueTask InitializeAsync() => _data = await SpacesTestData.CreateAsync(fixture, nameof(SRS_DAT_06_ImportPipelineTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static ImportTable Table(params (string Key, string Action, string? Parent)[] rows) =>
        new(
            [.. rows.Select((r, i) => new ImportRow(i + 2, new Dictionary<string, string?> { ["key"] = r.Key, ["action"] = r.Action, ["parent"] = r.Parent }))],
            [],
            null);

    private async Task<(ImportRun Run, IServiceScope Services)> RunAsync(ImportTable table)
    {
        var services = _data.Factory.Services.CreateScope();
        var handler = new ScriptedHandler(services.ServiceProvider.GetRequiredService<IRoomService>());
        var context = new RlsContext(_data.Actor, [], ["general_secretariat"], "api");
        var run = await services.ServiceProvider.GetRequiredService<ImportPipeline>()
            .RunAsync(context, handler, table, new ImportContext(null, null, false), TestContext.Current.CancellationToken);
        return (run, services);
    }

    private async Task<string[]> BuildingsAsync()
    {
        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        return [.. (await s.RowsAsync("SELECT code FROM building ORDER BY code")).Select(r => (string)r[0]!)];
    }

    [Fact]
    public async Task SRS_DAT_06_a_refused_row_leaves_nothing_behind_and_its_neighbours_are_kept()
    {
        var (run, services) = await RunAsync(Table(("A1", "ok", null), ("B1", "write-then-fail", null), ("C1", "ok", null)));
        using (services)
        await using (run)
        {
            run.Report.Mapping.Created.Select(r => r.Row).Should().Equal(2, 4);
            run.Report.Mapping.Skipped.Select(r => r.Row).Should().Equal(3);
            await run.Scope.CommitAsync(TestContext.Current.CancellationToken);
        }

        (await BuildingsAsync()).Should().Equal("A1", "C1");
    }

    [Fact]
    public async Task SRS_DAT_06_a_scope_that_is_not_committed_rolls_every_row_back()
    {
        var (run, services) = await RunAsync(Table(("A1", "ok", null), ("C1", "ok", null)));
        using (services)
        {
            run.Report.Valid.Should().Be(2);
            await run.DisposeAsync();
        }

        (await BuildingsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_DAT_06_a_row_that_needs_a_failed_row_or_repeats_a_key_is_an_error_without_being_applied()
    {
        var (run, services) = await RunAsync(Table(("A1", "fail", null), ("A2", "ok", "A1"), ("A3", "ok", "A2"), ("A1", "ok", null), ("B1", "ok", "A2")));
        using (services)
        await using (run)
        {
            var issues = run.Report.Issues.ToDictionary(i => i.Row);
            issues[3].Code.Should().Be(ErrorCodes.ExchangeImportDependsOnRow);
            issues[3].Value.Should().Be("2");
            issues[4].Code.Should().Be(ErrorCodes.ExchangeImportDependsOnRow);
            issues[4].Value.Should().Be("3");
            issues[5].Code.Should().Be(ErrorCodes.ExchangeImportDuplicateInFile);
            issues[6].Code.Should().Be(ErrorCodes.ExchangeImportDependsOnRow);
            (run.Report.Rows, run.Report.Valid, run.Report.Errors).Should().Be((5, 0, 5));
            await run.Scope.CommitAsync(TestContext.Current.CancellationToken);
        }

        (await BuildingsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_DAT_06_the_fingerprint_depends_on_what_the_rows_do_and_not_on_the_run()
    {
        // One run at a time: an open scope holds its uncommitted rows, which the next run would wait for.
        async Task<string?> FingerprintAsync(string second)
        {
            var (run, services) = await RunAsync(Table(("A1", "ok", null), ("B1", second, null)));
            using (services)
            await using (run)
            {
                return run.Report.Fingerprint;
            }
        }

        var first = await FingerprintAsync("fail");

        (await FingerprintAsync("fail")).Should().Be(first);
        (await FingerprintAsync("ok")).Should().NotBe(first);
    }

    // Row action "ok" creates a building named by the key; "write-then-fail" creates it and then refuses the row; "fail" refuses it.
    private sealed class ScriptedHandler(IRoomService rooms) : IRowHandler
    {
        public string Kind => "scripted";

        public string NaturalKey(ImportRow row) => row["key"] ?? string.Empty;

        public IEnumerable<string> DependsOn(ImportRow row) => row["parent"] is { } parent ? [parent] : [];

        public async Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct)
        {
            var action = row["action"];
            if (action == "fail")
            {
                return RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, ErrorCodes.ValidationFailed, "Refused."));
            }

            var created = await rooms.CreateBuildingAsync(scope, new BuildingCreate(row["key"]!, "Scripted"), ct);
            if (!created.IsSuccess)
            {
                return RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, created.Failure.Code, created.Failure.Detail));
            }

            return action == "write-then-fail"
                ? RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, ErrorCodes.ValidationFailed, "Refused after writing."))
                : RowOutcome.Created(created.Value.Building.Id, []);
        }
    }
}
