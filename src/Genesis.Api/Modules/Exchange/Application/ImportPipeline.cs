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

/// <summary>An unexpected failure while a row was applied, with the row; the inner exception is the failure itself.</summary>
internal sealed class ImportRowException(int row, Exception inner)
    : Exception($"Applying row {row} of the import failed.", inner)
{
    /// <summary>The file row that was being applied.</summary>
    public int Row { get; } = row;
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

    /// <summary>
    /// Applies every row of <paramref name="table"/> in <paramref name="scope"/>, which the caller opened and owns. An unexpected
    /// failure of a row surfaces as <see cref="ImportRowException"/> naming the row; the scope must then be rolled back.
    /// </summary>
    public static async Task<ImportReportDto> ApplyAsync(IUnitOfWorkScope scope, IRowHandler handler, ImportTable table, ImportContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(context);

        var readerErrors = table.Issues
            .Where(i => i.Severity == ImportSeverity.Error)
            .GroupBy(i => i.Row)
            .ToDictionary(g => g.Key, g => g.Select(ToRowIssue).ToList());

        // The first row of a file that has a key is the one that applies; a later row with the same key is a duplicate.
        var keyOfRow = table.Rows.ToDictionary(r => r.RowNumber, handler.NaturalKey);
        var firstRowOfKey = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in table.Rows)
        {
            if (keyOfRow[row.RowNumber] is { Length: > 0 } key)
            {
                firstRowOfKey.TryAdd(key, row.RowNumber);
            }
        }

        var errorRowOfKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var results = new Dictionary<int, RowOutcome>(table.Rows.Count);
        foreach (var row in InDependencyOrder(table.Rows, handler, keyOfRow, firstRowOfKey))
        {
            var key = keyOfRow[row.RowNumber];
            var outcome = readerErrors.TryGetValue(row.RowNumber, out var cellErrors)
                ? RowOutcome.Error(cellErrors)
                : Precheck(row, key, handler, firstRowOfKey, errorRowOfKey)
                  ?? await ApplyRowAsync(scope, handler, row, context, ct);

            if (outcome.Class == RowClass.Error && key.Length > 0 && firstRowOfKey[key] == row.RowNumber)
            {
                errorRowOfKey.TryAdd(key, row.RowNumber);
            }

            results[row.RowNumber] = outcome;
        }

        var outcomes = table.Rows.Select(r => (r, keyOfRow[r.RowNumber], results[r.RowNumber])).ToList();

        return Report(table, outcomes);
    }

    // The rows in the order they are applied: a row after the rows whose keys it depends on, otherwise in file order. A dependency on
    // a key that is not in the file, or a cycle, leaves the order of the file; the handler then finds the missing entity itself.
    private static List<ImportRow> InDependencyOrder(
        IReadOnlyList<ImportRow> rows,
        IRowHandler handler,
        Dictionary<int, string> keyOfRow,
        Dictionary<string, int> firstRowOfKey)
    {
        var byNumber = rows.ToDictionary(r => r.RowNumber);
        var dependencies = new Dictionary<int, List<int>>(rows.Count);
        var anyDependency = false;
        foreach (var row in rows)
        {
            var own = keyOfRow[row.RowNumber];
            var needed = new List<int>();
            foreach (var dependency in handler.DependsOn(row))
            {
                if (dependency != own && firstRowOfKey.TryGetValue(dependency, out var number) && number != row.RowNumber)
                {
                    needed.Add(number);
                }
            }

            dependencies[row.RowNumber] = needed;
            anyDependency |= needed.Count > 0;
        }

        if (!anyDependency)
        {
            return [.. rows];
        }

        var ordered = new List<ImportRow>(rows.Count);
        var state = new Dictionary<int, bool>(rows.Count); // false: on the stack, true: emitted
        foreach (var row in rows)
        {
            var stack = new Stack<(int Number, int Next)>();
            stack.Push((row.RowNumber, 0));
            while (stack.Count > 0)
            {
                var (number, next) = stack.Pop();
                if (next == 0)
                {
                    if (state.ContainsKey(number))
                    {
                        continue;
                    }

                    state[number] = false;
                }

                var needed = dependencies[number];
                var pushed = false;
                for (var i = next; i < needed.Count; i++)
                {
                    if (!state.ContainsKey(needed[i]))
                    {
                        stack.Push((number, i + 1));
                        stack.Push((needed[i], 0));
                        pushed = true;
                        break;
                    }
                }

                if (!pushed)
                {
                    state[number] = true;
                    ordered.Add(byNumber[number]);
                }
            }
        }

        return ordered;
    }

    // A row that repeats the key of an earlier row, or needs a row that failed, is an error without calling the handler.
    private static RowOutcome? Precheck(
        ImportRow row,
        string key,
        IRowHandler handler,
        Dictionary<string, int> firstRowOfKey,
        Dictionary<string, int> errorRowOfKey)
    {
        if (key.Length > 0 && firstRowOfKey.TryGetValue(key, out var first) && first != row.RowNumber)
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

        // An exception leaves the scope to the caller, which disposes it and so rolls everything back; it names the row.
        try
        {
            await scope.Transaction.SaveAsync(savepoint, ct);
            var outcome = await handler.ApplyAsync(scope, row, context, ct);
            if (outcome.Class == RowClass.Error)
            {
                await scope.Transaction.RollbackAsync(savepoint, ct);
            }

            await scope.Transaction.ReleaseAsync(savepoint, ct);
            return outcome;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new ImportRowException(row.RowNumber, exception);
        }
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
