using System.IO.Compression;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Exchange.Readers;

namespace Genesis.Api.Tests.Exchange;

public sealed class XlsxPackageGuardTests
{
    private static MemoryStream Normal() => ExchangeFiles.Workbook("rooms", ExchangeFiles.RoomHeader, [["A", "101", "1", "seminar"]]);

    private static (string Name, byte[] Content) Part(string name, string xml = "<a/>") => (name, ExchangeFiles.Utf8(xml));

    [Fact]
    public void AGeneratedWorkbookIsAccepted() =>
        XlsxPackageGuard.Check(Normal()).Should().BeNull();

    [Fact]
    public void TheStreamIsRewoundAfterTheCheck()
    {
        using var stream = Normal();
        XlsxPackageGuard.Check(stream);
        stream.Position.Should().Be(0);
    }

    [Fact]
    public void BytesWithoutTheZipSignatureAreRefused()
    {
        var error = XlsxPackageGuard.Check(new MemoryStream("not a workbook, just text"u8.ToArray()));
        error!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
        error.Message.Should().Contain("signature");
    }

    [Fact]
    public void AnEmptyStreamIsRefused() =>
        XlsxPackageGuard.Check(new MemoryStream()).Should().NotBeNull();

    [Fact]
    public void ATruncatedPackageIsRefusedNotThrown()
    {
        var bytes = Normal().ToArray();
        XlsxPackageGuard.Check(new MemoryStream(bytes[..(bytes.Length / 2)])).Should().NotBeNull();
    }

    [Fact]
    public void AZipThatIsNotAWorkbookIsRefused()
    {
        var stream = ExchangeFiles.Zip([Part("readme.txt", "hello")]);
        XlsxPackageGuard.Check(stream)!.Message.Should().Contain("not an .xlsx");
    }

    [Fact]
    public void MoreThanOneHundredEntriesAreRefused()
    {
        var stream = ExchangeFiles.WithEntries(Normal(), Enumerable.Range(0, 101).Select(i => Part($"xl/extra/{i}.txt", "x")).ToArray());
        XlsxPackageGuard.Check(stream)!.Message.Should().Contain("more than 100 parts");
    }

    [Fact]
    public void AnUnpackedSizeAboveTheLimitIsRefused()
    {
        var random = new Random(42);
        var block = new byte[600 * 1024];
        random.NextBytes(block);
        var stream = ExchangeFiles.WithEntries(Normal(), ("xl/media/a.bin", block), ("xl/media/b.bin", block));

        XlsxPackageGuard.Check(stream, new XlsxGuardLimits(MaxUncompressedBytes: 1024 * 1024))!.Message.Should().Contain("more than the allowed size");
    }

    [Fact]
    public void ACompressionRatioAboveTheLimitIsRefused()
    {
        var stream = ExchangeFiles.WithEntries(Normal(), ("xl/media/zeros.bin", new byte[5 * 1024 * 1024]));
        XlsxPackageGuard.Check(stream)!.Message.Should().Contain("compression ratio");
    }

    [Theory]
    [InlineData("../evil.xml")]
    [InlineData("xl/../../evil.xml")]
    [InlineData("/etc/passwd")]
    [InlineData("xl\\worksheets\\sheet9.xml")]
    public void AnEntryNameThatLeavesThePackageIsRefused(string name)
    {
        var stream = ExchangeFiles.WithEntries(Normal(), Part(name));
        XlsxPackageGuard.Check(stream)!.Message.Should().Contain("leaves the package");
    }

    [Fact]
    public void AnExternalLinkPartIsRefused()
    {
        var stream = ExchangeFiles.WithEntries(Normal(), Part("xl/externalLinks/externalLink1.xml"));
        XlsxPackageGuard.Check(stream)!.Message.Should().Contain("external workbooks");
    }

    [Fact]
    public void XxeEntityDeclarationInASheetPartIsRefused()
    {
        const string xxe = """
            <?xml version="1.0"?>
            <!DOCTYPE worksheet [<!ENTITY x SYSTEM "file:///etc/passwd">]>
            <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>&x;</t></is></c></row></sheetData></worksheet>
            """;
        var stream = ExchangeFiles.WithEntries(Normal(), Part("xl/worksheets/sheet1.xml", xxe));

        var error = XlsxPackageGuard.Check(stream);

        error!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
        error.Message.Should().Contain("DTD");
    }

    [Fact]
    public void ADtdWithoutEntitiesIsAlsoRefused()
    {
        const string dtd = """<?xml version="1.0"?><!DOCTYPE worksheet><worksheet/>""";
        var stream = ExchangeFiles.WithEntries(Normal(), Part("xl/worksheets/sheet1.xml", dtd));
        XlsxPackageGuard.Check(stream).Should().NotBeNull();
    }

    [Fact]
    public void ADtdInARelationshipsPartIsRefused()
    {
        const string dtd = """<?xml version="1.0"?><!DOCTYPE Relationships [<!ENTITY x SYSTEM "http://127.0.0.1:9/x">]><Relationships/>""";
        var stream = ExchangeFiles.WithEntries(Normal(), Part("xl/_rels/workbook.xml.rels", dtd));
        XlsxPackageGuard.Check(stream).Should().NotBeNull();
    }

    [Fact]
    public void MalformedXmlInAPartIsRefused()
    {
        var stream = ExchangeFiles.WithEntries(Normal(), Part("xl/worksheets/sheet1.xml", "<worksheet><unclosed></worksheet>"));
        XlsxPackageGuard.Check(stream).Should().NotBeNull();
    }

    [Fact]
    public void ASizeThatUnderstatesTheRealContentIsRefused()
    {
        // Patch the stored (uncompressed) length of a part in the central directory and the local header to 1 byte.
        using var source = ExchangeFiles.Zip([Part("[Content_Types].xml", "<Types/>"), Part("xl/workbook.xml", "<workbook>" + new string('x', 5000) + "</workbook>")], CompressionLevel.NoCompression);
        var bytes = source.ToArray();
        var marker = System.Text.Encoding.ASCII.GetBytes("xl/workbook.xml");
        var central = IndexOf(bytes, [0x50, 0x4B, 0x01, 0x02], 0);
        while (central >= 0 && !bytes.AsSpan(central + 46, marker.Length).SequenceEqual(marker))
        {
            central = IndexOf(bytes, [0x50, 0x4B, 0x01, 0x02], central + 4);
        }

        central.Should().BeGreaterThan(0);
        BitConverter.GetBytes(1u).CopyTo(bytes, central + 24);

        XlsxPackageGuard.Check(new MemoryStream(bytes)).Should().NotBeNull();
    }

    [Fact]
    public void ASheetWithMoreCellsThanAnImportAcceptsIsRefusedBeforeTheWorkbookLibraryLoadsIt()
    {
        // 5,002 rows of 64 cells: more than the 5,001 rows and 64 columns an import reads, stored uncompressed so no ratio check fires.
        var sheet = new System.Text.StringBuilder("""<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
        for (var r = 1; r <= ImportLimits.MaxDataRows + 2; r++)
        {
            sheet.Append("<row>");
            for (var c = 0; c < ImportLimits.MaxColumns; c++)
            {
                sheet.Append("<c><v>1</v></c>");
            }

            sheet.Append("</row>");
        }

        sheet.Append("</sheetData></worksheet>");
        var stream = ExchangeFiles.WithEntries(Normal(), CompressionLevel.NoCompression, Part("xl/worksheets/sheet1.xml", sheet.ToString()));

        var error = XlsxPackageGuard.Check(stream);

        error!.Code.Should().Be(ErrorCodes.ExchangeImportInvalidFormat);
        error.Message.Should().Contain("cells");
    }

    [Fact]
    public void TooManySharedTextsAreRefused()
    {
        var strings = string.Concat(Enumerable.Repeat("<si><t>x</t></si>", 11));
        var xml = $"""<sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">{strings}</sst>""";
        var stream = ExchangeFiles.WithEntries(Normal(), Part("xl/sharedStrings.xml", xml));

        XlsxPackageGuard.Check(stream, new XlsxGuardLimits(MaxCellsPerPart: 10))!.Message.Should().Contain("shared texts");
    }

    [Fact]
    public void ADtdInAnXmlPartStoredUnderAnotherExtensionIsRefused()
    {
        // OPC takes the content type from [Content_Types].xml, so a worksheet may be stored as a .dat part.
        const string dtd = """<?xml version="1.0"?><!DOCTYPE worksheet [<!ENTITY x "boom">]><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"/>""";
        using var normal = Normal();
        var types = ExchangeFiles.ContentTypesWith(
            normal, """<Override PartName="/xl/worksheets/sheet9.dat" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        var stream = ExchangeFiles.WithEntries(normal, ("[Content_Types].xml", types), Part("xl/worksheets/sheet9.dat", dtd));

        XlsxPackageGuard.Check(stream)!.Message.Should().Contain("DTD");
    }

    [Fact]
    public void ADtdInAPartWithoutAnyContentTypeIsRefused()
    {
        const string dtd = """<?xml version="1.0"?><!DOCTYPE x [<!ENTITY y "boom">]><x/>""";
        var stream = ExchangeFiles.WithEntries(Normal(), Part("xl/custom/data.unknown", dtd));

        XlsxPackageGuard.Check(stream)!.Message.Should().Contain("DTD");
    }

    [Fact]
    public void ABinaryPartDeclaredAsAnImageIsNotParsed()
    {
        using var normal = Normal();
        var types = ExchangeFiles.ContentTypesWith(normal, """<Default Extension="png" ContentType="image/png"/>""");
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x3C, 0x21, 0x44 };
        var stream = ExchangeFiles.WithEntries(normal, ("[Content_Types].xml", types), ("xl/media/image1.png", png));

        XlsxPackageGuard.Check(stream).Should().BeNull();
    }

    private static int IndexOf(byte[] haystack, byte[] needle, int start)
    {
        var index = haystack.AsSpan(start).IndexOf(needle);
        return index < 0 ? -1 : start + index;
    }
}
