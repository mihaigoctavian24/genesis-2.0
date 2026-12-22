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

    private static int IndexOf(byte[] haystack, byte[] needle, int start)
    {
        var index = haystack.AsSpan(start).IndexOf(needle);
        return index < 0 ? -1 : start + index;
    }
}
