using ClosedXML.Excel;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;

namespace Genesis.Api.Tests.Exchange;

public sealed class TemplateRoundTripTests
{
    public static TheoryData<string> Kinds => [.. ImportKinds.All];

    [Fact]
    public void TheSixKindsAreDefinedAndCurriculaAndCoursesShareTheirColumns()
    {
        TemplateDefinitions.All.Select(d => d.Kind).Should().Equal(ImportKinds.All);
        ImportKinds.All.Should().HaveCount(6);
        TemplateDefinitions.Get(ImportKinds.Courses).Columns.Should().BeSameAs(TemplateDefinitions.Get(ImportKinds.Curricula).Columns);
    }

    [Fact]
    public void ColumnKeysAreUniqueSnakeCaseAndChoiceColumnsHaveValues()
    {
        foreach (var definition in TemplateDefinitions.All)
        {
            definition.Columns.Select(c => c.Key).Should().OnlyHaveUniqueItems().And.OnlyContain(k => System.Text.RegularExpressions.Regex.IsMatch(k, "^[a-z][a-z_]*$"));
            definition.Columns.Where(c => c.Type is ColumnType.Choice or ColumnType.Flag).Should().OnlyContain(c => c.AllowedValues.Count > 0);
            definition.Columns.Any(c => c.Required).Should().BeTrue();
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ATemplateReadsBackWithItsHeaderRecognisedAndNoRows(string kind)
    {
        var definition = TemplateDefinitions.Get(kind);

        var table = XlsxReader.Read(new MemoryStream(TemplateWriter.Write(definition)), definition);

        table.FileError.Should().BeNull();
        table.Issues.Should().BeEmpty();
        table.Rows.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheEnglishAndTheRomanianHeaderAloneAreRecognisedToo(string kind)
    {
        var definition = TemplateDefinitions.Get(kind);
        foreach (var pick in new Func<ColumnDefinition, string>[] { c => c.HeaderEn, c => c.HeaderRo, c => c.Key })
        {
            using var stream = ExchangeFiles.Workbook(kind, definition.Columns.Select(pick).ToArray(), []);

            var table = XlsxReader.Read(stream, definition);

            table.FileError.Should().BeNull();
            table.Issues.Should().BeEmpty();
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheTemplateHasTheDataSheetFirstThenInstructionsInBothLanguages(string kind)
    {
        var definition = TemplateDefinitions.Get(kind);
        using var workbook = new XLWorkbook(new MemoryStream(TemplateWriter.Write(definition)));

        workbook.Worksheets.Select(s => s.Name).Should().Equal(kind, "Instructions");
        var instructions = workbook.Worksheet("Instructions");
        instructions.Cell(1, 1).GetString().Should().Be($"{definition.TitleRo} / {definition.TitleEn}");
        instructions.CellsUsed().Select(c => c.GetString()).Should().Contain(definition.Columns[0].BilingualHeader);
        workbook.Worksheet(kind).Row(1).CellsUsed().Select(c => c.GetString()).Should().Equal(definition.Columns.Select(c => c.BilingualHeader));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ColumnWidthsAreFixed(string kind)
    {
        using var workbook = new XLWorkbook(new MemoryStream(TemplateWriter.Write(TemplateDefinitions.Get(kind))));

        var sheet = workbook.Worksheet(kind);
        for (var c = 1; c <= TemplateDefinitions.Get(kind).Columns.Count; c++)
        {
            sheet.Column(c).Width.Should().BeInRange(14, 42);
        }
    }

    [Fact]
    public void ClosedSetColumnsCarryExcelValidationLists()
    {
        foreach (var (kind, key) in new[] { (ImportKinds.Rooms, "room_type"), (ImportKinds.Teachers, "employment"), (ImportKinds.Groups, "kind"), (ImportKinds.Users, "role") })
        {
            var definition = TemplateDefinitions.Get(kind);
            using var workbook = new XLWorkbook(new MemoryStream(TemplateWriter.Write(definition)));
            var sheet = workbook.Worksheet(kind);
            var index = definition.Columns.Select((c, i) => (c, i)).First(x => x.c.Key == key).i + 1;

            var validation = sheet.Cell(2, index).GetDataValidation();

            validation.Should().NotBeNull();
            validation!.AllowedValues.Should().Be(XLAllowedValues.List);
            definition.Columns[index - 1].AllowedValues.Should().OnlyContain(v => validation.MinValue.Contains(v));
        }
    }

    [Fact]
    public void ValuesTypedLikeFormulasAreStoredAsTextAndReadBackUnchanged()
    {
        var definition = TemplateDefinitions.Get(ImportKinds.Rooms);
        var bytes = TemplateWriter.Write(definition, [["=1+1", "@SUM(A1)", "-5", "lab", "+cmd"]]);

        using (var workbook = new XLWorkbook(new MemoryStream(bytes)))
        {
            var cell = workbook.Worksheet("rooms").Cell(2, 1);
            cell.HasFormula.Should().BeFalse();
            cell.DataType.Should().Be(XLDataType.Text);
        }

        var row = XlsxReader.Read(new MemoryStream(bytes), definition).Rows.Single();
        row["building_code"].Should().Be("=1+1");
        row["number"].Should().Be("@SUM(A1)");
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+cmd")]
    [InlineData("-5")]
    [InlineData("@SUM(A1)")]
    [InlineData("\tcmd")]
    [InlineData("\rcmd")]
    public void EveryTextThatASpreadsheetCouldTakeForAFormulaCarriesTheQuotePrefix(string value)
    {
        var definition = TemplateDefinitions.Get(ImportKinds.Rooms);
        var bytes = TemplateWriter.Write(definition, [[value, "1", null, "lab", value]]);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("rooms");
        sheet.Cell(2, 1).Style.IncludeQuotePrefix.Should().BeTrue();
        sheet.Cell(2, 2).Style.IncludeQuotePrefix.Should().BeFalse();
    }

    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "'=HYPERLINK(\"x\")")]
    [InlineData("\t1", "'\t1")]
    [InlineData("Sala 1", "Sala 1")]
    public void ATextExportPrefixesAValueThatLooksLikeAFormula(string value, string expected) =>
        SpreadsheetText.ForCsv(value).Should().Be(expected);

    public static TheoryData<string> Fillings => [.. ImportKinds.All];

    [Theory]
    [MemberData(nameof(Fillings))]
    public void AFilledTemplateReadsTheSameRowsFromXlsxAndFromCsvWithBothSeparators(string kind)
    {
        var definition = TemplateDefinitions.Get(kind);
        var rows = Enumerable.Range(1, 3).Select(r => Fill(definition, r)).ToList();

        var fromXlsx = XlsxReader.Read(new MemoryStream(TemplateWriter.Write(definition, rows)), definition);
        fromXlsx.FileError.Should().BeNull();
        fromXlsx.Issues.Should().BeEmpty();
        fromXlsx.Rows.Should().HaveCount(3);

        foreach (var separator in new[] { ';', ',' })
        {
            var csv = ToCsv(definition, rows, separator);

            var fromCsv = CsvReader.Read(ExchangeFiles.Csv(csv, bom: true), definition);

            fromCsv.FileError.Should().BeNull();
            fromCsv.Rows.Select(r => (r.RowNumber, string.Join('|', definition.Columns.Select(c => r[c.Key]))))
                .Should().Equal(fromXlsx.Rows.Select(r => (r.RowNumber, string.Join('|', definition.Columns.Select(c => r[c.Key])))));
        }
    }

    private static string?[] Fill(TemplateDefinition definition, int row) =>
        definition.Columns.Select(c => c.Type switch
        {
            ColumnType.Integer => (c.Min ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ColumnType.Choice or ColumnType.Flag => c.AllowedValues[(row - 1) % c.AllowedValues.Count],
            ColumnType.Email => $"person{row}@ura.example",
            _ => $"{c.Key} {row}, \"quoted\"; x",
        }).ToArray();

    private static string ToCsv(TemplateDefinition definition, IEnumerable<string?[]> rows, char separator)
    {
        static string Quote(string? value) => "\"" + (value ?? string.Empty).Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        var lines = new List<string> { string.Join(separator, definition.Columns.Select(c => Quote(c.BilingualHeader))) };
        lines.AddRange(rows.Select(r => string.Join(separator, r.Select(Quote))));
        return string.Join("\r\n", lines) + "\r\n";
    }
}
