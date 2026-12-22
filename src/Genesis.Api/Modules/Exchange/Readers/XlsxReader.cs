using System.Globalization;
using ClosedXML.Excel;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Templates;

namespace Genesis.Api.Modules.Exchange.Readers;

/// <summary>
/// Reads the data sheet of an .xlsx file into an <see cref="ImportTable"/>. The package passes <see cref="XlsxPackageGuard"/> before the
/// workbook library opens it, cells are read as values only (formula cells are refused per cell, nothing is evaluated), and the sheet
/// is the one named like the template, otherwise the first one. Row 1 is the header.
/// </summary>
internal static class XlsxReader
{
    public static ImportTable Read(Stream stream, TemplateDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(definition);

        var guard = XlsxPackageGuard.Check(stream);
        if (guard is not null)
        {
            return ImportTable.Failed(guard);
        }

        try
        {
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheets.TryGetWorksheet(definition.SheetName, out var named) ? named : workbook.Worksheets.FirstOrDefault();
            return sheet is null ? ImportTable.Failed(ImportTable.InvalidFormat("The workbook has no sheets.")) : ReadSheet(sheet, definition);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // ClosedXML and the OpenXml SDK under it report malformed packages with a wide range of exception types.
            return ImportTable.Failed(ImportTable.InvalidFormat("The workbook could not be read."));
        }
    }

    private static ImportTable ReadSheet(IXLWorksheet sheet, TemplateDefinition definition)
    {
        var builder = new ImportTableBuilder(definition);
        var lastRow = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 0;
        var lastColumn = sheet.LastColumnUsed(XLCellsUsedOptions.Contents)?.ColumnNumber() ?? 0;

        if (lastRow == 0 || lastColumn == 0)
        {
            return ImportTable.Failed(ImportTable.InvalidFormat("The sheet is empty.", 1));
        }

        if (lastColumn > ImportLimits.MaxColumns)
        {
            return ImportTable.Failed(ImportTable.InvalidFormat($"The sheet has more than {ImportLimits.MaxColumns} columns.", 1));
        }

        var header = new string?[lastColumn];
        for (var c = 1; c <= lastColumn; c++)
        {
            var cell = sheet.Cell(1, c);
            header[c - 1] = cell.HasFormula ? null : Render(cell.Value);
        }

        if (!builder.MapHeader(header))
        {
            return builder.Build();
        }

        var cells = new string?[lastColumn];
        foreach (var row in sheet.RowsUsed(XLCellsUsedOptions.Contents))
        {
            var r = row.RowNumber();
            if (r < 2)
            {
                continue;
            }

            var rowHasError = false;
            for (var c = 1; c <= lastColumn; c++)
            {
                var cell = row.Cell(c);
                if (cell.HasFormula)
                {
                    cells[c - 1] = null;
                    rowHasError = true;
                    builder.AddIssue(new ImportIssue(r, builder.ColumnKeyAt(c - 1), ImportSeverity.Error,
                        ErrorCodes.ExchangeImportFormulaNotAllowed, "The cell holds a formula; formulas are not accepted, enter the value instead."));
                    continue;
                }

                var value = cell.Value;
                if (value.IsError)
                {
                    cells[c - 1] = null;
                    rowHasError = true;
                    builder.AddIssue(new ImportIssue(r, builder.ColumnKeyAt(c - 1), ImportSeverity.Error,
                        ErrorCodes.ExchangeImportInvalidFormat, "The cell holds an error value."));
                    continue;
                }

                var text = Render(value);
                if (text is { Length: > ImportLimits.MaxFieldLength })
                {
                    cells[c - 1] = null;
                    rowHasError = true;
                    builder.AddIssue(new ImportIssue(r, builder.ColumnKeyAt(c - 1), ImportSeverity.Error,
                        ErrorCodes.ExchangeImportInvalidFormat, $"The cell is longer than {ImportLimits.MaxFieldLength} characters."));
                    continue;
                }

                cells[c - 1] = text;
            }

            if (!builder.AddRow(r, cells, rowHasError))
            {
                break;
            }
        }

        return builder.Build();
    }

    /// <summary>The cell value as text, independent of the server culture.</summary>
    private static string? Render(XLCellValue value) => value.Type switch
    {
        XLDataType.Blank => null,
        XLDataType.Text => value.GetText(),
        XLDataType.Number => value.GetNumber().ToString("R", CultureInfo.InvariantCulture),
        XLDataType.Boolean => value.GetBoolean() ? "true" : "false",
        XLDataType.DateTime => RenderDate(value.GetDateTime()),
        XLDataType.TimeSpan => value.GetTimeSpan().ToString("c", CultureInfo.InvariantCulture),
        _ => null,
    };

    private static string RenderDate(DateTime date) =>
        date.TimeOfDay == TimeSpan.Zero
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : date.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
}
