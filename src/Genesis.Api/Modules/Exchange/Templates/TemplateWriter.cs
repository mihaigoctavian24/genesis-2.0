using ClosedXML.Excel;
using Genesis.Api.Modules.Exchange.Readers;

namespace Genesis.Api.Modules.Exchange.Templates;

/// <summary>
/// Writes the .xlsx template of an import kind from its <see cref="TemplateDefinition"/>.
/// </summary>
/// <remarks>
/// The first sheet, named like the kind, is the data sheet: row 1 holds one header cell per column, written as
/// <c>Romanian header / English header</c> (one text when both are equal), and the readers accept that text, either language alone,
/// or the column key. The second sheet holds the instructions in Romanian and English. Columns that hold text are formatted as text, so
/// a typed value such as <c>=1+1</c> stays a value; values the writer is given are always stored as text for the same reason. Closed
/// sets and whole numbers get Excel validation. Column widths are fixed: the container image has no fonts to measure with.
/// </remarks>
internal static class TemplateWriter
{
    private const string InstructionSheetName = "Instructions";
    private const int InlineListLimit = 255;
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#E8EEF7");

    /// <summary>Builds the template bytes. <paramref name="sampleRows"/> optionally fills the data sheet (one list of cell texts per row, in column order).</summary>
    public static byte[] Write(TemplateDefinition definition, IEnumerable<IReadOnlyList<string?>>? sampleRows = null)
    {
        ArgumentNullException.ThrowIfNull(definition);

        using var workbook = new XLWorkbook();
        var data = workbook.Worksheets.Add(definition.SheetName);
        WriteDataSheet(data, definition, sampleRows);
        WriteInstructionSheet(workbook.Worksheets.Add(InstructionSheetName), definition);

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static void WriteDataSheet(IXLWorksheet sheet, TemplateDefinition definition, IEnumerable<IReadOnlyList<string?>>? sampleRows)
    {
        var lastDataRow = ImportLimits.MaxDataRows + 1;

        for (var i = 0; i < definition.Columns.Count; i++)
        {
            var column = definition.Columns[i];
            var number = i + 1;

            sheet.Column(number).Width = WidthOf(column);

            var header = sheet.Cell(1, number);
            SetText(header, column.BilingualHeader);
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = HeaderFill;
            header.Style.Alignment.WrapText = true;
            header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;

            var cells = sheet.Range(2, number, lastDataRow, number);
            if (column.Type is ColumnType.Text or ColumnType.Email or ColumnType.Choice or ColumnType.Flag)
            {
                cells.Style.NumberFormat.Format = "@";
            }

            AddValidation(cells, column);
        }

        sheet.Row(1).Height = 32;
        sheet.SheetView.FreezeRows(1);

        if (sampleRows is not null)
        {
            var rowNumber = 2;
            foreach (var row in sampleRows)
            {
                for (var c = 0; c < definition.Columns.Count && c < row.Count; c++)
                {
                    WriteText(sheet.Cell(rowNumber, c + 1), row[c], definition.Columns[c].Type);
                }

                rowNumber++;
            }
        }
    }

    /// <summary>Stores user-supplied text as text, never as a formula or a guessed number or date.</summary>
    private static void WriteText(IXLCell cell, string? value, ColumnType type)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        if (type == ColumnType.Integer && int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            cell.Value = number;
            return;
        }

        cell.Style.NumberFormat.Format = "@";
        SetText(cell, value);
    }

    /// <summary>Writes text that a spreadsheet must never take for a formula (<see cref="SpreadsheetText"/>).</summary>
    private static void SetText(IXLCell cell, string value)
    {
        cell.Value = value;
        cell.Style.IncludeQuotePrefix = SpreadsheetText.LooksLikeFormula(value);
    }

    private static void AddValidation(IXLRange cells, ColumnDefinition column)
    {
        if (column.AllowedValues.Count > 0)
        {
            var list = string.Join(',', column.AllowedValues);
            if (list.Length > InlineListLimit)
            {
                throw new InvalidOperationException($"The allowed values of column '{column.Key}' exceed the inline list limit of Excel.");
            }

            var validation = cells.CreateDataValidation();
            validation.List(list, inCellDropdown: true);
            Configure(validation, column, "Alege o valoare din listă.", "Pick a value from the list.");
        }
        else if (column.Type == ColumnType.Integer)
        {
            var validation = cells.CreateDataValidation();
            validation.WholeNumber.Between(column.Min ?? int.MinValue, column.Max ?? int.MaxValue);
            Configure(validation, column, "Introdu un număr întreg.", "Enter a whole number.");
        }
        else if (column.MaxLength is { } maxLength)
        {
            var validation = cells.CreateDataValidation();
            validation.TextLength.EqualOrLessThan(maxLength);
            Configure(validation, column, $"Cel mult {maxLength} de caractere.", $"At most {maxLength} characters.");
        }
    }

    private static void Configure(IXLDataValidation validation, ColumnDefinition column, string messageRo, string messageEn)
    {
        validation.IgnoreBlanks = true;
        validation.ShowErrorMessage = true;
        validation.ErrorStyle = XLErrorStyle.Stop;
        validation.ErrorTitle = column.BilingualHeader.Length <= 32 ? column.BilingualHeader : column.HeaderEn;
        validation.ErrorMessage = $"{messageRo} / {messageEn}";
    }

    /// <summary>A fixed width from the header length and the longest accepted text, without measuring fonts.</summary>
    private static double WidthOf(ColumnDefinition column)
    {
        var longest = Math.Max(column.BilingualHeader.Length / 2.0 + 2, column.AllowedValues.Select(v => v.Length).DefaultIfEmpty(0).Max() + 2);
        return Math.Clamp(Math.Max(longest, Math.Min(column.MaxLength ?? 0, 40) / 2.0 + 4), 14, 42);
    }

    private static void WriteInstructionSheet(IXLWorksheet sheet, TemplateDefinition definition)
    {
        sheet.Column(1).Width = 26;
        sheet.Column(2).Width = 12;
        sheet.Column(3).Width = 34;
        sheet.Column(4).Width = 60;

        var row = 1;
        Title(sheet, row++, $"{definition.TitleRo} / {definition.TitleEn}");
        Paragraph(sheet, row++, "Completează foaia „" + definition.SheetName + "”, începând cu rândul 2. Nu schimba rândul de antet. Formulele nu sunt acceptate.");
        Paragraph(sheet, row++, "Fill in the \"" + definition.SheetName + "\" sheet, starting at row 2. Do not change the header row. Formulas are not accepted.");
        Paragraph(sheet, row++, "Cel mult " + ImportLimits.MaxDataRows + " de rânduri pe fișier. CSV: UTF-8, separator ; , sau tab, aceleași coloane. / At most " + ImportLimits.MaxDataRows + " rows per file. CSV: UTF-8, separator ; , or tab, same columns.");
        row++;

        string[] heads = ["Coloană / Column", "Obligatoriu / Required", "Valori / Values", "Observații / Notes"];
        for (var i = 0; i < heads.Length; i++)
        {
            var cell = sheet.Cell(row, i + 1);
            SetText(cell, heads[i]);
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = HeaderFill;
        }

        row++;
        foreach (var column in definition.Columns)
        {
            SetText(sheet.Cell(row, 1), column.BilingualHeader);
            SetText(sheet.Cell(row, 2), column.Required ? "da / yes" : "nu / no");
            SetText(sheet.Cell(row, 3), Describe(column));
            SetText(sheet.Cell(row, 4), string.Join(" / ", new[] { column.NoteRo, column.NoteEn }.Where(n => n is not null)));
            sheet.Range(row, 1, row, 4).Style.Alignment.WrapText = true;
            sheet.Range(row, 1, row, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            row++;
        }
    }

    private static string Describe(ColumnDefinition column)
    {
        if (column.AllowedValues.Count > 0)
        {
            return string.Join(", ", column.AllowedValues);
        }

        return column.Type switch
        {
            ColumnType.Integer => (column.Min, column.Max) switch
            {
                ({ } min, { } max) => $"număr întreg {min}–{max} / whole number {min}–{max}",
                ({ } min, null) => $"număr întreg ≥ {min} / whole number ≥ {min}",
                _ => "număr întreg / whole number",
            },
            ColumnType.Email => "adresă de email / email address",
            _ => column.MaxLength is { } max ? $"text, cel mult {max} caractere / text, at most {max} characters" : "text",
        };
    }

    private static void Title(IXLWorksheet sheet, int row, string text)
    {
        var cell = sheet.Cell(row, 1);
        SetText(cell, text);
        cell.Style.Font.Bold = true;
        cell.Style.Font.FontSize = 14;
    }

    private static void Paragraph(IXLWorksheet sheet, int row, string text)
    {
        var range = sheet.Range(row, 1, row, 4).Merge();
        range.Value = text;
        range.Style.Alignment.WrapText = true;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        sheet.Row(row).Height = 32;
    }
}
