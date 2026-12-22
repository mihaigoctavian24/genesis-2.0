using System.Globalization;
using System.Text;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;

namespace Genesis.Api.Tests.Exchange;

public sealed class CsvReaderTests
{
    private static readonly TemplateDefinition Rooms = TemplateDefinitions.Get(ImportKinds.Rooms);

    private const string Header = "building_code;number;floor;room_type;name";

    private static ImportTable Read(string text, char? separator = null, bool bom = false) =>
        CsvReader.Read(ExchangeFiles.Csv(text, bom), Rooms, separator);

    [Theory]
    [InlineData(';')]
    [InlineData(',')]
    [InlineData('\t')]
    public void TheSeparatorIsDetectedFromTheHeader(char separator)
    {
        var text = string.Join(separator, "building_code", "number", "floor", "room_type") + "\n" + string.Join(separator, "A", "101", "2", "lab");

        var table = Read(text);

        table.FileError.Should().BeNull();
        table.Rows.Should().ContainSingle().Which["number"].Should().Be("101");
    }

    [Fact]
    public void AnExplicitSeparatorWinsOverDetection()
    {
        // The header holds more commas than semicolons, yet the caller says semicolon.
        var table = Read("building_code;number;floor;room_type;name\nA;1;1;lab;Sala 1, mare, nouă", ';');

        table.Rows.Single()["name"].Should().Be("Sala 1, mare, nouă");
    }

    [Fact]
    public void AnUnsupportedSeparatorFailsTheFile() =>
        Read(Header, '|').FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);

    [Fact]
    public void ABomIsStripped()
    {
        var table = Read(Header + "\nA;1;1;lab;x", bom: true);

        table.FileError.Should().BeNull();
        table.Rows.Single()["building_code"].Should().Be("A");
    }

    [Fact]
    public void AQuotedFieldKeepsItsSeparator() =>
        Read(Header + "\nA;1;1;lab;\"a;b\"").Rows.Single()["name"].Should().Be("a;b");

    [Fact]
    public void AQuotedFieldMaySpanLinesAndTheRowNumberCountsRecords()
    {
        var table = Read(Header + "\nA;1;1;lab;\"line one\nline two\"\nA;2;1;lab;next");

        table.Rows.Select(r => r.RowNumber).Should().Equal(2, 3);
        table.Rows[0]["name"].Should().Be("line one\nline two");
    }

    [Fact]
    public void ADoubledQuoteIsOneQuote() =>
        Read(Header + "\nA;1;1;lab;\"say \"\"hi\"\"\"").Rows.Single()["name"].Should().Be("say \"hi\"");

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void AllLineEndingsAreAccepted(string eol)
    {
        var table = Read(Header + eol + "A;1;1;lab;x" + eol + "A;2;1;lab;y" + eol);

        table.Rows.Select(r => r["number"]).Should().Equal("1", "2");
    }

    [Fact]
    public void AnUnclosedQuoteFailsWithTheStartingRow()
    {
        var table = Read(Header + "\nA;1;1;lab;ok\nA;2;1;lab;\"never closed\nA;3;1;lab;x");

        table.FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
        table.FileError.Row.Should().Be(3);
        table.Rows.Should().ContainSingle();
    }

    [Fact]
    public void TextAfterAClosingQuoteFails() =>
        Read(Header + "\nA;1;1;lab;\"x\"y").FileError!.Row.Should().Be(2);

    [Fact]
    public void ANulCharacterFails() =>
        Read(Header + "\nA;1;1;lab;a\0b").FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);

    [Fact]
    public void AFieldLongerThanTheLimitFails()
    {
        var table = Read(Header + "\nA;1;1;lab;" + new string('x', ImportLimits.MaxFieldLength + 1));

        table.FileError!.Row.Should().Be(2);
    }

    [Fact]
    public void AFieldOfExactlyTheLimitIsAccepted() =>
        Read(Header + "\nA;1;1;lab;" + new string('x', ImportLimits.MaxFieldLength)).FileError.Should().BeNull();

    [Fact]
    public void MoreThanSixtyFourColumnsFail()
    {
        var wide = string.Join(';', Enumerable.Range(0, 65).Select(i => "c" + i.ToString(CultureInfo.InvariantCulture)));

        Read(wide).FileError!.Row.Should().Be(1);
        Read(Header + "\nA;1;1;lab;x\n" + wide).FileError!.Row.Should().Be(3);
    }

    [Fact]
    public void MoreThanFiveThousandDataRowsStopTheReading()
    {
        var text = new StringBuilder(Header).Append('\n');
        for (var i = 0; i < ImportLimits.MaxDataRows + 3; i++)
        {
            text.Append("A;").Append(i.ToString(CultureInfo.InvariantCulture)).Append(";1;lab;x\n");
        }

        var table = Read(text.ToString());

        table.FileError!.Code.Should().Be(ErrorCodes.ExchangeImportTooManyRows);
        table.Rows.Should().HaveCount(ImportLimits.MaxDataRows);
    }

    [Fact]
    public void InvalidUtf8Fails()
    {
        var bytes = new byte[] { (byte)'a', 0xC3, 0x28 };
        CsvReader.Read(new MemoryStream(bytes), Rooms).FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
    }

    [Fact]
    public void AnEmptyFileFails() =>
        Read(string.Empty).FileError!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);

    [Fact]
    public void BlankLinesAreSkippedButStillCounted()
    {
        var table = Read(Header + "\nA;1;1;lab;x\n\n;;;;\nA;2;1;lab;y");

        table.Rows.Select(r => r.RowNumber).Should().Equal(2, 5);
    }

    [Fact]
    public void ValuesAreTrimmedAndEmptyCellsAreNull()
    {
        var row = Read(Header + "\n  A ; 1 ;1;lab;").Rows.Single();

        row["building_code"].Should().Be("A");
        row["number"].Should().Be("1");
        row["name"].Should().BeNull();
    }

    [Fact]
    public void AValueUnderNoHeaderIsAnIssue()
    {
        var table = Read(Header + "\nA;1;1;lab;x;surprise");

        table.Issues.Should().ContainSingle().Which.Row.Should().Be(2);
    }

    [Fact]
    public void AValueUnderABlankHeaderFieldIsAnIssue()
    {
        var table = Read("building_code;number;;floor;room_type\nA;1;stray;1;lab");

        table.Issues.Should().ContainSingle().Which.Should().Match<ImportIssue>(i => i.Row == 2 && i.Column == null && i.Severity == ImportSeverity.Error);
    }

    [Fact]
    public void AValueUnderAnUnknownHeaderIsIgnoredAfterTheHeaderWarning()
    {
        var table = Read(Header + ";colour\nA;1;1;lab;x;red");

        table.Issues.Should().ContainSingle().Which.Severity.Should().Be(ImportSeverity.Warning);
    }

    [Fact]
    public void AMissingRequiredColumnFailsTheFile() =>
        Read("building_code;number\nA;1").FileError!.Code.Should().Be(ErrorCodes.ExchangeImportMissingColumn);

    [Fact]
    public void RomanianHeadersAndDiacriticsAreRecognised()
    {
        var table = Read("Clădire (cod);Număr;Etaj;Tip\nA;7;1;lab");

        table.FileError.Should().BeNull();
        table.Rows.Single()["number"].Should().Be("7");
    }
}
