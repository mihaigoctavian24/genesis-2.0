using System.Globalization;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Contracts.Exchange;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>The result of one run of the pipeline.</summary>
/// <param name="Report">The report of the run, with its fingerprint.</param>
/// <param name="Scope">The scope the rows were applied in; open, never committed by the pipeline.</param>
internal sealed record ImportRun(ImportReportDto Report, IUnitOfWorkScope Scope) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Scope.DisposeAsync();
}

/// <summary>
/// The one path that applies an import. A preview and a commit both run <see cref="RunAsync"/>: every row goes through the handler of
/// the kind (the owner module's port) behind its own savepoint, so a refused row leaves nothing behind. The preview disposes the
/// scope it gets back without committing it, which rolls every row back; the commit checks the report and commits the same scope.
/// </summary>
internal sealed class ImportPipeline(IUnitOfWork unitOfWork)
{
    /// <summary>The most issues a report lists.</summary>
    public const int MaxIssues = 1_000;

    /// <summary>
    /// Opens a scope with the caller's context and applies every row of <paramref name="table"/> in it. The caller owns the
    /// returned scope: dispose it to roll everything back, or commit it.
    /// </summary>
    public async Task<ImportRun> RunAsync(RlsContext context, IRowHandler handler, ImportTable table, ImportContext importContext, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(importContext);

        var scope = await unitOfWork.BeginAsync(context, ct);
        try
        {
            return new ImportRun(await ApplyAsync(scope, handler, table, importContext, ct), scope);
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    private static async Task<ImportReportDto> ApplyAsync(IUnitOfWorkScope scope, IRowHandler handler, ImportTable table, ImportContext context, CancellationToken ct)
    {
        var readerErrors = table.Issues
            .Where(i => i.Severity == ImportSeverity.Error)
            .GroupBy(i => i.Row)
            .ToDictionary(g => g.Key, g => g.Select(ToRowIssue).ToList());

        var outcomes = new List<(ImportRow Row, string Key, RowOutcome Outcome)>(table.Rows.Count);
        var firstRowOfKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var errorRowOfKey = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var row in table.Rows)
        {
            var key = handler.NaturalKey(row);
            var outcome = readerErrors.TryGetValue(row.RowNumber, out var cellErrors)
                ? RowOutcome.Error(cellErrors)
                : Precheck(row, key, handler, firstRowOfKey, errorRowOfKey)
                  ?? await ApplyRowAsync(scope, handler, row, context, ct);

            if (key.Length > 0)
            {
                firstRowOfKey.TryAdd(key, row.RowNumber);
                if (outcome.Class == RowClass.Error)
                {
                    errorRowOfKey.TryAdd(key, row.RowNumber);
                }
            }

            outcomes.Add((row, key, outcome));
        }

        return Report(table, outcomes);
    }

    // A row that repeats the key of an earlier row, or needs a row that failed, is an error without calling the handler.
    private static RowOutcome? Precheck(
        ImportRow row,
        string key,
        IRowHandler handler,
        Dictionary<string, int> firstRowOfKey,
        Dictionary<string, int> errorRowOfKey)
    {
        if (key.Length > 0 && firstRowOfKey.TryGetValue(key, out var first))
        {
            return RowOutcome.Error(new RowIssue(
                null, ImportSeverity.Error, ErrorCodes.ExchangeImportDuplicateInFile, $"The row repeats row {first} of the file.", Value: first.ToString(CultureInfo.InvariantCulture)));
        }

        foreach (var dependency in handler.DependsOn(row))
        {
            if (errorRowOfKey.TryGetValue(dependency, out var failed))
            {
                return RowOutcome.Error(new RowIssue(
                    null, ImportSeverity.Error, ErrorCodes.ExchangeImportDependsOnRow, $"The row depends on row {failed}, which has an error.", Value: failed.ToString(CultureInfo.InvariantCulture)));
            }
        }

        return null;
    }

    private static async Task<RowOutcome> ApplyRowAsync(IUnitOfWorkScope scope, IRowHandler handler, ImportRow row, ImportContext context, CancellationToken ct)
    {
        var savepoint = $"r{row.RowNumber}";
        await scope.Transaction.SaveAsync(savepoint, ct);

        // An exception leaves the scope to the caller, which disposes it and so rolls everything back.
        var outcome = await handler.ApplyAsync(scope, row, context, ct);
        if (outcome.Class == RowClass.Error)
        {
            await scope.Transaction.RollbackAsync(savepoint, ct);
        }

        await scope.Transaction.ReleaseAsync(savepoint, ct);
        return outcome;
    }

    private static ImportReportDto Report(ImportTable table, List<(ImportRow Row, string Key, RowOutcome Outcome)> outcomes)
    {
        var issues = new List<ImportIssueDto>();
        var rowNumbers = table.Rows.Select(r => r.RowNumber).ToHashSet();
        issues.AddRange(table.Issues
            .Where(i => i.Severity == ImportSeverity.Warning || !rowNumbers.Contains(i.Row))
            .Select(i => new ImportIssueDto(i.Row, i.Column, i.Severity, i.Code, i.Message, null, null)));
        var changes = new List<ImportChangeDto>();
        List<ImportMappedRowDto> created = [], updated = [], unchanged = [], skipped = [];

        foreach (var (row, key, outcome) in outcomes)
        {
            issues.AddRange(outcome.Issues.Select(i => new ImportIssueDto(row.RowNumber, i.Column, i.Severity, i.Code, i.Message, i.Suggestion, i.Value)));
            switch (outcome.Class)
            {
                case RowClass.Created:
                    created.Add(new ImportMappedRowDto(row.RowNumber, outcome.EntityId));
                    changes.Add(Change(row, "created", key, outcome));
                    break;
                case RowClass.Updated:
                    updated.Add(new ImportMappedRowDto(row.RowNumber, outcome.EntityId));
                    changes.Add(Change(row, "updated", key, outcome));
                    break;
                case RowClass.Unchanged:
                    unchanged.Add(new ImportMappedRowDto(row.RowNumber, outcome.EntityId));
                    break;
                default:
                    skipped.Add(new ImportMappedRowDto(row.RowNumber, null));
                    break;
            }
        }

        var ordered = issues.OrderBy(i => i.Row).ThenBy(i => i.Severity, StringComparer.Ordinal).ToList();
        var errors = skipped.Count;
        var warnings = ordered.Count(i => i.Severity == ImportSeverity.Warning);
        return new ImportReportDto(
            outcomes.Count,
            outcomes.Count - errors,
            errors,
            warnings,
            unchanged.Count,
            ordered.Take(MaxIssues).ToList(),
            ordered.Count > MaxIssues,
            changes,
            new ImportMappingDto(created, updated, unchanged, skipped),
            ImportFingerprint.Compute(outcomes.Select(o => (o.Row.RowNumber, o.Key, o.Outcome))),
            null);
    }

    private static ImportChangeDto Change(ImportRow row, string kind, string key, RowOutcome outcome) =>
        new(row.RowNumber, kind, key, [.. outcome.Changes.Select(c => new ImportColumnChangeDto(c.Column, c.Old, c.New))]);

    private static RowIssue ToRowIssue(ImportIssue issue) => new(issue.Column, issue.Severity, issue.Code, issue.Message);
}
