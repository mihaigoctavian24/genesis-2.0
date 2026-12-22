using System.Globalization;
using System.Text;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Templates;

namespace Genesis.Api.Modules.Exchange.Readers;

/// <summary>Limits every reader applies to an uploaded file.</summary>
internal static class ImportLimits
{
    /// <summary>The most data rows one file may carry.</summary>
    public const int MaxDataRows = 5_000;

    /// <summary>The most columns a CSV header may have.</summary>
    public const int MaxColumns = 64;

    /// <summary>The longest field or cell, in characters.</summary>
    public const int MaxFieldLength = 4_096;
}

/// <summary>The severity of a reader issue, spelled as in the validation report.</summary>
internal static class ImportSeverity
{
    public const string Error = "error";

    public const string Warning = "warning";
}

/// <summary>A problem found at one row or cell of the file while it was read.</summary>
/// <param name="Row">The row as numbered in the file; the header is row 1.</param>
/// <param name="Column">The key of the template column, or null when the cell has no column.</param>
/// <param name="Severity">One of <see cref="ImportSeverity"/>.</param>
/// <param name="Code">The stable problem code.</param>
/// <param name="Message">An English description, for logs; clients compose their own text from the code.</param>
internal sealed record ImportIssue(int Row, string? Column, string Severity, string Code, string Message);

/// <summary>A problem that makes the whole file unusable.</summary>
/// <param name="Code">The stable problem code.</param>
/// <param name="Message">An English description, for logs.</param>
/// <param name="Row">The file row the problem starts at, when it has one.</param>
/// <param name="Column">The template column key the problem concerns, when it has one.</param>
internal sealed record ImportFileError(string Code, string Message, int? Row = null, string? Column = null);

/// <summary>One data row: its position in the file and the cell texts under their template column keys.</summary>
internal sealed class ImportRow
{
    public ImportRow(int rowNumber, IReadOnlyDictionary<string, string?> values)
    {
        RowNumber = rowNumber;
        Values = values;
    }

    /// <summary>The row as numbered in the file; the header is row 1.</summary>
    public int RowNumber { get; }

    /// <summary>Every column key of the template; a cell that is empty or absent from the file is null.</summary>
    public IReadOnlyDictionary<string, string?> Values { get; }

    public string? this[string key] => Values.TryGetValue(key, out var value) ? value : null;
}

/// <summary>The data rows of an uploaded file, with the problems found while reading it.</summary>
internal sealed class ImportTable
{
    public ImportTable(IReadOnlyList<ImportRow> rows, IReadOnlyList<ImportIssue> issues, ImportFileError? fileError)
    {
        Rows = rows;
        Issues = issues;
        FileError = fileError;
    }

    /// <summary>The non-blank data rows read so far, in file order.</summary>
    public IReadOnlyList<ImportRow> Rows { get; }

    /// <summary>Row-level problems found while reading.</summary>
    public IReadOnlyList<ImportIssue> Issues { get; }

    /// <summary>Set when the file as a whole is unusable; <see cref="Rows"/> then holds what was read before the problem.</summary>
    public ImportFileError? FileError { get; }

    public static ImportTable Failed(ImportFileError error) => new([], [], error);

    public static ImportFileError InvalidFormat(string message, int? row = null) =>
        new(ErrorCodes.ExchangeImportInvalidFormat, message, row);
}

/// <summary>
/// Maps the header cells of a file to the columns of a template and collects the data rows both readers produce. A header cell matches a
/// column when it equals, ignoring case, diacritics and the difference between underscores and spaces, the column key, the Romanian
/// header, the English header or the bilingual form <c>ro / en</c> (or just one side of it).
/// </summary>
internal sealed class ImportTableBuilder
{
    private readonly TemplateDefinition _definition;
    private readonly List<ImportRow> _rows = [];
    private readonly List<ImportIssue> _issues = [];
    private int[] _columnIndexes = [];
    private string?[] _columnKeys = [];
    private bool[] _blankHeader = [];
    private ImportFileError? _fileError;

    public ImportTableBuilder(TemplateDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _definition = definition;
    }

    /// <summary>True once the file is known to be unusable; the reader stops.</summary>
    public bool Failed => _fileError is not null;

    /// <summary>Records a problem that makes the whole file unusable. The first one wins.</summary>
    public void Fail(ImportFileError error) => _fileError ??= error;

    public void AddIssue(ImportIssue issue) => _issues.Add(issue);

    /// <summary>The template column key of the file column at <paramref name="index"/>, or null when it matches none.</summary>
    public string? ColumnKeyAt(int index) => index >= 0 && index < _columnKeys.Length ? _columnKeys[index] : null;

    /// <summary>Matches the header cells to the template columns; returns false (with a file error set) when the header is unusable.</summary>
    public bool MapHeader(IReadOnlyList<string?> headerCells)
    {
        _columnKeys = new string?[headerCells.Count];
        _blankHeader = new bool[headerCells.Count];
        var indexByKey = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < headerCells.Count; i++)
        {
            var text = Normalize(headerCells[i]);
            if (text.Length == 0)
            {
                _blankHeader[i] = true;
                continue;
            }

            var column = _definition.Columns.FirstOrDefault(c => Candidates(c).Contains(text));
            if (column is null)
            {
                AddIssue(new ImportIssue(1, null, ImportSeverity.Warning, ErrorCodes.ExchangeImportUnknownColumn,
                    $"The column '{headerCells[i]!.Trim()}' is not part of the template and is ignored."));
                continue;
            }

            if (!indexByKey.TryAdd(column.Key, i))
            {
                Fail(ImportTable.InvalidFormat($"The column '{column.Key}' appears more than once in the header.", 1));
                return false;
            }

            _columnKeys[i] = column.Key;
        }

        var missing = _definition.Columns.FirstOrDefault(c => c.Required && !indexByKey.ContainsKey(c.Key));
        if (missing is not null)
        {
            Fail(new ImportFileError(ErrorCodes.ExchangeImportMissingColumn, $"The header lacks the required column '{missing.Key}'.", 1, missing.Key));
            return false;
        }

        _columnIndexes = _definition.Columns.Select(c => indexByKey.TryGetValue(c.Key, out var index) ? index : -1).ToArray();
        return true;
    }

    /// <summary>
    /// Adds a data row. Cells are trimmed and empty ones become null; a row without any value is skipped, unless the reader already
    /// reported an error on it (<paramref name="hasReaderError"/>, for example a formula cell), so every error belongs to a counted row.
    /// A value under a blank header cell or past the header is an error, the same in every format; a value under a header the
    /// template does not know is ignored, as the header warning says. Returns false when the row limit is exceeded (a file error is
    /// then set and the reader stops).
    /// </summary>
    public bool AddRow(int rowNumber, IReadOnlyList<string?> cells, bool hasReaderError = false)
    {
        var values = new Dictionary<string, string?>(_definition.Columns.Count, StringComparer.Ordinal);
        var any = hasReaderError;

        for (var c = 0; c < _definition.Columns.Count; c++)
        {
            var index = _columnIndexes[c];
            var text = index >= 0 && index < cells.Count ? cells[index]?.Trim() : null;
            if (string.IsNullOrEmpty(text))
            {
                text = null;
            }
            else
            {
                any = true;
            }

            values[_definition.Columns[c].Key] = text;
        }

        for (var i = 0; i < cells.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(cells[i]) && (i >= _columnKeys.Length || _blankHeader[i]))
            {
                AddIssue(new ImportIssue(rowNumber, null, ImportSeverity.Error, ErrorCodes.ExchangeImportInvalidFormat,
                    "The row holds a value in a column that has no header."));
                any = true;
            }
        }

        if (!any)
        {
            return true;
        }

        if (_rows.Count >= ImportLimits.MaxDataRows)
        {
            Fail(new ImportFileError(ErrorCodes.ExchangeImportTooManyRows,
                $"The file holds more than {ImportLimits.MaxDataRows} data rows.", rowNumber));
            return false;
        }

        _rows.Add(new ImportRow(rowNumber, values));
        return true;
    }

    public ImportTable Build() => new(_rows, _issues, _fileError);

    /// <summary>The normalised texts a header cell may carry for <paramref name="column"/>.</summary>
    private static HashSet<string> Candidates(ColumnDefinition column) =>
    [
        Normalize(column.Key),
        Normalize(column.HeaderRo),
        Normalize(column.HeaderEn),
        Normalize(column.BilingualHeader),
        Normalize($"{column.HeaderRo} / {column.HeaderEn}"),
    ];

    /// <summary>Case-, diacritic- and underscore-insensitive form used to compare header texts.</summary>
    internal static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(ch == '_' ? ' ' : char.ToLowerInvariant(ch));
        }

        return string.Join(' ', builder.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
