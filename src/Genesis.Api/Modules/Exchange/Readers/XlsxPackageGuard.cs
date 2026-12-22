using System.IO.Compression;
using System.Xml;

namespace Genesis.Api.Modules.Exchange.Readers;

/// <summary>The size and shape limits <see cref="XlsxPackageGuard"/> applies to a workbook package.</summary>
/// <param name="MaxEntries">The most entries the package may hold.</param>
/// <param name="MaxUncompressedBytes">The most bytes all entries may hold together once unpacked.</param>
/// <param name="MaxCompressionRatio">The highest unpacked-to-packed size ratio of an entry.</param>
/// <param name="RatioCheckThresholdBytes">Entries smaller than this are exempt from the ratio check, because they cannot be a bomb on their own.</param>
/// <param name="MaxCellsPerPart">
/// The most cells (<c>c</c> elements) and the most shared strings (<c>si</c> elements) one part may hold: the row limit and the column
/// limit of an import, header included. The workbook library loads every cell of a sheet before the row limit can apply, so this
/// keeps a small, compressible file from filling the memory.
/// </param>
internal sealed record XlsxGuardLimits(
    int MaxEntries = 100,
    long MaxUncompressedBytes = 50L * 1024 * 1024,
    int MaxCompressionRatio = 100,
    long RatioCheckThresholdBytes = 64 * 1024,
    int MaxCellsPerPart = (ImportLimits.MaxDataRows + 1) * ImportLimits.MaxColumns);

/// <summary>
/// Checks an uploaded .xlsx package before any workbook library opens it: the ZIP magic bytes, the entry count, the unpacked size, the
/// compression ratio, entry names that escape the package, external-link parts, the number of cells and shared strings of a part, and
/// every XML part for DTDs and external entities. A part is XML when its name ends in <c>.xml</c> or <c>.rels</c>, when
/// <c>[Content_Types].xml</c> gives it an XML content type, or when it has no content type at all; only parts declared with another
/// content type (images, printer settings) are skipped. Every entry is read once through a counter, so the sizes stored in the package
/// cannot understate what the libraries would unpack.
/// </summary>
internal static class XlsxPackageGuard
{
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];

    private const string ContentTypesPart = "[Content_Types].xml";
    private const string SpreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>Returns null when the package is acceptable, otherwise the reason it is refused. The stream is rewound afterwards.</summary>
    public static ImportFileError? Check(Stream stream, XlsxGuardLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        limits ??= new XlsxGuardLimits();

        try
        {
            stream.Position = 0;
            return CheckPackage(stream, limits);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or IOException or NotSupportedException or ArgumentException)
        {
            return ImportTable.InvalidFormat("The file is not a valid .xlsx workbook.");
        }
        finally
        {
            stream.Position = 0;
        }
    }

    private static ImportFileError? CheckPackage(Stream stream, XlsxGuardLimits limits)
    {
        var magic = new byte[ZipMagic.Length];
        if (stream.Read(magic, 0, magic.Length) != magic.Length || !magic.AsSpan().SequenceEqual(ZipMagic))
        {
            return ImportTable.InvalidFormat("The file is not an .xlsx workbook (missing ZIP signature).");
        }

        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

        if (archive.Entries.Count > limits.MaxEntries)
        {
            return ImportTable.InvalidFormat($"The workbook holds more than {limits.MaxEntries} parts.");
        }

        long declaredTotal = 0;
        foreach (var entry in archive.Entries)
        {
            var nameError = CheckName(entry.FullName);
            if (nameError is not null)
            {
                return nameError;
            }

            declaredTotal += entry.Length;
            if (declaredTotal > limits.MaxUncompressedBytes)
            {
                return ImportTable.InvalidFormat("The workbook unpacks to more than the allowed size.");
            }

            if (entry.Length >= limits.RatioCheckThresholdBytes
                && entry.Length > (long)limits.MaxCompressionRatio * Math.Max(entry.CompressedLength, 1))
            {
                return ImportTable.InvalidFormat("A workbook part has a compression ratio above the allowed limit.");
            }
        }

        if (archive.GetEntry(ContentTypesPart) is not { } contentTypesEntry || archive.GetEntry("xl/workbook.xml") is null)
        {
            return ImportTable.InvalidFormat("The file is a ZIP archive but not an .xlsx workbook.");
        }

        var contentTypes = new ContentTypes();
        long actualTotal = 0;
        foreach (var entry in archive.Entries.OrderBy(e => e == contentTypesEntry ? 0 : 1))
        {
            using var raw = entry.Open();
            using var counted = new CountingLimitStream(raw, entry.Length, limits.MaxUncompressedBytes - actualTotal);

            if (entry == contentTypesEntry || IsXmlPart(entry.FullName, contentTypes))
            {
                var error = ReadXml(counted, limits, entry == contentTypesEntry ? contentTypes : null);
                if (error is not null)
                {
                    return error;
                }
            }

            counted.Drain();
            actualTotal += counted.BytesRead;
        }

        return null;
    }

    private static ImportFileError? CheckName(string name)
    {
        if (name.Contains('\\', StringComparison.Ordinal)
            || name.StartsWith('/')
            || name.Split('/').Any(segment => segment == ".."))
        {
            return ImportTable.InvalidFormat("A workbook part has a name that leaves the package.");
        }

        if (name.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase))
        {
            return ImportTable.InvalidFormat("The workbook links to external workbooks, which imports do not accept.");
        }

        return null;
    }

    // The content type decides, not the extension: a worksheet may be stored as sheet1.dat with an XML content type. A part without
    // any content type is read as XML too, so only parts declared as something else are skipped.
    private static bool IsXmlPart(string name, ContentTypes types)
    {
        if (name.EndsWith('/'))
        {
            return false; // a directory entry has no content
        }

        if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var type = types.Of(name);
        return type is null || type.EndsWith("xml", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the part to its end with DTD processing prohibited and no resolver, so a DOCTYPE or an external entity is refused, and
    /// counts its cells and shared strings. When <paramref name="contentTypes"/> is given the part is <c>[Content_Types].xml</c> and
    /// its declarations are collected.
    /// </summary>
    private static ImportFileError? ReadXml(Stream part, XlsxGuardLimits limits, ContentTypes? contentTypes)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 0,
            MaxCharactersInDocument = 0,
            IgnoreProcessingInstructions = true,
            CloseInput = false,
        };

        try
        {
            using var reader = XmlReader.Create(part, settings);
            long cells = 0;
            long strings = 0;
            while (reader.Read())
            {
                // Reading to the end is the check: a DOCTYPE, a malformed document or an oversized part throws.
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.NamespaceURI == SpreadsheetNamespace)
                {
                    if (reader.LocalName == "c" && ++cells > limits.MaxCellsPerPart)
                    {
                        return ImportTable.InvalidFormat($"A sheet holds more than {limits.MaxCellsPerPart} cells, more than an import accepts.");
                    }

                    if (reader.LocalName == "si" && ++strings > limits.MaxCellsPerPart)
                    {
                        return ImportTable.InvalidFormat($"The workbook holds more than {limits.MaxCellsPerPart} shared texts, more than an import accepts.");
                    }
                }
                else if (contentTypes is not null && reader.NamespaceURI == ContentTypesNamespace)
                {
                    contentTypes.Add(reader.LocalName, reader.GetAttribute("Extension"), reader.GetAttribute("PartName"), reader.GetAttribute("ContentType"));
                }
            }
        }
        catch (XmlException)
        {
            return ImportTable.InvalidFormat("A workbook part is not well-formed XML or declares a DTD or an external entity.");
        }

        return null;
    }

    /// <summary>The content types <c>[Content_Types].xml</c> declares, by extension and by part name.</summary>
    private sealed class ContentTypes
    {
        private readonly Dictionary<string, string> _defaults = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _overrides = new(StringComparer.OrdinalIgnoreCase);

        public void Add(string element, string? extension, string? partName, string? contentType)
        {
            if (contentType is null)
            {
                return;
            }

            if (element == "Default" && extension is not null)
            {
                _defaults[extension] = contentType;
            }
            else if (element == "Override" && partName is not null)
            {
                _overrides[partName.TrimStart('/')] = contentType;
            }
        }

        public string? Of(string name)
        {
            if (_overrides.TryGetValue(name, out var type))
            {
                return type;
            }

            var dot = name.LastIndexOf('.');
            var slash = name.LastIndexOf('/');
            return dot > slash && _defaults.TryGetValue(name[(dot + 1)..], out type) ? type : null;
        }
    }

    /// <summary>Passes reads through and throws when more bytes come out than the entry declared or than the package budget allows.</summary>
    private sealed class CountingLimitStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _declared;
        private readonly long _budget;

        public CountingLimitStream(Stream inner, long declared, long budget)
        {
            _inner = inner;
            _declared = declared;
            _budget = budget;
        }

        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public void Drain()
        {
            var buffer = new byte[16 * 1024];
            while (Read(buffer, 0, buffer.Length) > 0)
            {
                // Counting happens in Read.
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(_inner.Read(buffer, offset, count));

        public override int Read(Span<byte> buffer) => Count(_inner.Read(buffer));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            BytesRead += read;
            if (BytesRead > _declared || BytesRead > _budget)
            {
                throw new InvalidDataException("A workbook part unpacks to more than it declares or than the package may hold.");
            }

            return read;
        }
    }
}
