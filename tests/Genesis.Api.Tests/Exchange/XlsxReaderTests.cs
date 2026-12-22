using System.Globalization;
using ClosedXML.Excel;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;

namespace Genesis.Api.Tests.Exchange;

public sealed class XlsxReaderTests
{
    private static readonly TemplateDefinition Rooms = TemplateDefinitions.Get(ImportKinds.Rooms);

    [Fact]
    public void ReadsTheSheetNamedLikeTheTemplate()
    {
        using var workbook = new XLWorkbook();
        workbook.Worksheets.Add("notes").Cell(1, 1).Value = "nothing";
        var rooms = workbook.Worksheets.Add("rooms");
        WriteRoomRows(rooms, ["A", "101", "2", "lab"]);
        using var file = new MemoryStream();
        workbook.SaveAs(file);

        var table = XlsxReader.Read(file, Rooms);

        table.FileError.Should().BeNull();
        table.Rows.Should().ContainSingle().Which["building_code"].Should().Be("A");
    }

    [Fact]
    public void FallsBackToTheFirstSheetWhenNoneHasTheTemplateName()
    {
        using var stream = ExchangeFiles.Workbook("Sheet1", ExchangeFiles.RoomHeader, [["B", "7", "0", "sport"]]);

        var table = XlsxReader.Read(stream, Rooms);

        table.FileError.Should().BeNull();
        table.Rows.Should().ContainSingle().Which["number"].Should().Be("7");
    }

    [Fact]
    public void RowNumbersFollowTheFileAndTheHeaderIsRowOne()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader,
            [["A", "1", "1", "lab"], [null, null, null, null], ["A", "2", "1", "lab"]]);

        var table = XlsxReader.Read(stream, Rooms);

        table.Rows.Select(r => r.RowNumber).Should().Equal(2, 4);
    }

    [Fact]
    public void AFormulaCellIsAnIssueWithRowAndColumnAndNeverEvaluated()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["A", "101", "1", "lab"]],
            sheet => sheet.Cell(2, 3).FormulaA1 = "1+1");

        var table = XlsxReader.Read(stream, Rooms);

        var issue = table.Issues.Should().ContainSingle().Which;
        issue.Row.Should().Be(2);
        issue.Column.Should().Be("floor");
        issue.Code.Should().Be(ErrorCodes.ExchangeImportFormulaNotAllowed);
        issue.Severity.Should().Be(ImportSeverity.Error);
        table.Rows.Single()["floor"].Should().BeNull();
    }

    [Fact]
    public void TextThatLooksLikeAFormulaIsAValueNotAFormula()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["=1+1", "101", "1", "lab"]]);

        var table = XlsxReader.Read(stream, Rooms);

        table.Issues.Should().BeEmpty();
        table.Rows.Single()["building_code"].Should().Be("=1+1");
    }

    [Fact]
    public void NumbersAndDatesAreRenderedWithTheInvariantCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("ro-RO");
        try
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("rooms");
            string[] header = ["building_code", "number", "floor", "room_type", "capacity", "name"];
            for (var c = 0; c < header.Length; c++)
            {
                sheet.Cell(1, c + 1).Value = header[c];
            }

            sheet.Cell(2, 1).Value = "A";
            sheet.Cell(2, 2).Value = 101;
            sheet.Cell(2, 3).Value = 2.5;
            sheet.Cell(2, 4).Value = "lab";
            sheet.Cell(2, 5).Value = 1234567.25;
            sheet.Cell(2, 6).Value = new DateTime(2026, 9, 28, 0, 0, 0, DateTimeKind.Unspecified);
            using var file = new MemoryStream();
            workbook.SaveAs(file);

            var row = XlsxReader.Read(file, Rooms).Rows.Single();

            row["number"].Should().Be("101");
            row["floor"].Should().Be("2.5");
            row["capacity"].Should().Be("1234567.25");
            row["name"].Should().Be("2026-09-28");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void HeadersMatchByKeyRomanianEnglishOrBilingualTextIgnoringCaseAndDiacritics()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ["CLADIRE (COD)", "Number", "Etaj / Floor", "room_type"], [["A", "9", "3", "lab"]]);

        var table = XlsxReader.Read(stream, Rooms);

        table.FileError.Should().BeNull();
        table.Rows.Single().Values["building_code"].Should().Be("A");
        table.Rows.Single()["floor"].Should().Be("3");
    }

    [Fact]
    public void AMissingRequiredColumnFailsTheFile()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ["building_code", "number", "floor"], [["A", "1", "1"]]);

        var table = XlsxReader.Read(stream, Rooms);

        table.FileError!.Code.Should().Be(ErrorCodes.ExchangeImportMissingColumn);
        table.FileError.Column.Should().Be("room_type");
    }

    [Fact]
    public void AnUnknownColumnIsAWarningAndItsValuesAreIgnored()
    {
        using var stream = ExchangeFiles.Workbook("rooms", [.. ExchangeFiles.RoomHeader, "colour"], [["A", "1", "1", "lab", "red"]]);

        var table = XlsxReader.Read(stream, Rooms);

        table.FileError.Should().BeNull();
        table.Issues.Should().ContainSingle().Which.Should().Match<ImportIssue>(i =>
            i.Severity == ImportSeverity.Warning && i.Code == ErrorCodes.ExchangeImportUnknownColumn && i.Row == 1);
        table.Rows.Should().ContainSingle();
    }

    [Fact]
    public void MoreThanFiveThousandDataRowsStopTheReading()
    {
        var rows = Enumerable.Range(0, ImportLimits.MaxDataRows + 5).Select(i => new string?[] { "A", i.ToString(CultureInfo.InvariantCulture), "1", "lab" });
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, rows);

        var table = XlsxReader.Read(stream, Rooms);

        table.FileError!.Code.Should().Be(ErrorCodes.ExchangeImportTooManyRows);
        table.Rows.Should().HaveCount(ImportLimits.MaxDataRows);
    }

    [Fact]
    public void ExactlyFiveThousandDataRowsAreAccepted()
    {
        var rows = Enumerable.Range(0, ImportLimits.MaxDataRows).Select(i => new string?[] { "A", i.ToString(CultureInfo.InvariantCulture), "1", "lab" });
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, rows);

        var table = XlsxReader.Read(stream, Rooms);

        table.FileError.Should().BeNull();
        table.Rows.Should().HaveCount(ImportLimits.MaxDataRows);
    }

    [Fact]
    public void AnEmptySheetFailsTheFile()
    {
        using var workbook = new XLWorkbook();
        workbook.Worksheets.Add("rooms");
        using var file = new MemoryStream();
        workbook.SaveAs(file);

        XlsxReader.Read(file, Rooms).FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
    }

    [Fact]
    public void GarbageFailsTheFileWithoutThrowing()
    {
        var table = XlsxReader.Read(new MemoryStream(new byte[2048]), Rooms);
        table.FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
    }

    [Fact]
    public void ARefusedPackageNeverReachesTheWorkbookLibrary()
    {
        using var source = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["A", "1", "1", "lab"]]);
        var xxe = ExchangeFiles.Utf8("""<?xml version="1.0"?><!DOCTYPE s [<!ENTITY x SYSTEM "file:///etc/passwd">]><worksheet/>""");
        using var stream = ExchangeFiles.WithEntries(source, ("xl/worksheets/sheet1.xml", xxe));

        var table = XlsxReader.Read(stream, Rooms);

        table.FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
        table.Rows.Should().BeEmpty();
    }

    [Fact]
    public void AValueUnderABlankHeaderCellIsAnIssueAsInACsv()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ["building_code", "number", "", "floor", "room_type"], [["A", "1", "stray", "1", "lab"]]);

        var table = XlsxReader.Read(stream, Rooms);

        var issue = table.Issues.Should().ContainSingle().Which;
        (issue.Row, issue.Column, issue.Severity, issue.Code).Should().Be((2, null, ImportSeverity.Error, ErrorCodes.ExchangeImportInvalidFormat));
    }

    [Fact]
    public void AValueBeyondTheHeaderIsAnIssue()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["A", "1", "1", "lab", "stray"]]);

        var table = XlsxReader.Read(stream, Rooms);

        table.Issues.Should().ContainSingle().Which.Row.Should().Be(2);
    }

    [Fact]
    public void ARowWithOnlyAFormulaIsACountedRowSoItsErrorIsCounted()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["A", "1", "1", "lab"]],
            sheet => sheet.Cell(3, 3).FormulaA1 = "1+1");

        var table = XlsxReader.Read(stream, Rooms);

        table.Rows.Select(r => r.RowNumber).Should().Equal(2, 3);
        table.Issues.Should().ContainSingle().Which.Should().Match<ImportIssue>(i => i.Row == 3 && i.Code == ErrorCodes.ExchangeImportFormulaNotAllowed);
    }

    [Fact]
    public void ACellLongerThanTheFieldLimitIsAnIssueOnItsCell()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["A", "1", "1", new string('x', ImportLimits.MaxFieldLength + 1)]]);

        var table = XlsxReader.Read(stream, Rooms);

        var issue = table.Issues.Should().ContainSingle().Which;
        (issue.Row, issue.Column, issue.Code).Should().Be((2, "room_type", ErrorCodes.ExchangeImportInvalidFormat));
        table.Rows.Single()["room_type"].Should().BeNull();
    }

    [Fact]
    public void ACellOfExactlyTheFieldLimitIsAccepted()
    {
        using var stream = ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["A", "1", "1", new string('x', ImportLimits.MaxFieldLength)]]);

        XlsxReader.Read(stream, Rooms).Issues.Should().BeEmpty();
    }

    private static void WriteRoomRows(IXLWorksheet sheet, params string[] row)
    {
        for (var c = 0; c < ExchangeFiles.RoomHeader.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = ExchangeFiles.RoomHeader[c];
            sheet.Cell(2, c + 1).Value = row[c];
        }
    }
}
