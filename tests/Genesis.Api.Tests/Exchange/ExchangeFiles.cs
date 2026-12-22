using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;

namespace Genesis.Api.Tests.Exchange;

/// <summary>Builds workbook and archive fixtures for the Exchange file tests.</summary>
internal static class ExchangeFiles
{
    public static readonly string[] RoomHeader = ["building_code", "number", "floor", "room_type"];

    /// <summary>A workbook with one sheet; <paramref name="rows"/> are written below the header as text.</summary>
    public static MemoryStream Workbook(string sheetName, string[] header, IEnumerable<string?[]> rows, Action<IXLWorksheet>? customise = null)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);
        for (var c = 0; c < header.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = header[c];
        }

        var r = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Length; c++)
            {
                if (row[c] is { } value)
                {
                    sheet.Cell(r, c + 1).Value = value;
                }
            }

            r++;
        }

        customise?.Invoke(sheet);
        var output = new MemoryStream();
        workbook.SaveAs(output);
        output.Position = 0;
        return output;
    }

    /// <summary>Builds a ZIP archive from named entries.</summary>
    public static MemoryStream Zip(IEnumerable<(string Name, byte[] Content)> entries, CompressionLevel level = CompressionLevel.Optimal)
    {
        var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name, level);
                using var stream = entry.Open();
                stream.Write(content);
            }
        }

        output.Position = 0;
        return output;
    }

    /// <summary>Copies a workbook package, replacing or adding the given entries.</summary>
    public static MemoryStream WithEntries(Stream workbook, params (string Name, byte[] Content)[] replacements) =>
        WithEntries(workbook, CompressionLevel.Optimal, replacements);

    /// <summary>Copies a workbook package with the given compression, replacing or adding the given entries.</summary>
    public static MemoryStream WithEntries(Stream workbook, CompressionLevel level, params (string Name, byte[] Content)[] replacements)
    {
        var entries = new List<(string Name, byte[] Content)>();
        using (var archive = new ZipArchive(workbook, ZipArchiveMode.Read, leaveOpen: true))
        {
            foreach (var entry in archive.Entries)
            {
                if (replacements.Any(r => r.Name == entry.FullName))
                {
                    continue;
                }

                using var stream = entry.Open();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                entries.Add((entry.FullName, buffer.ToArray()));
            }
        }

        entries.AddRange(replacements);
        return Zip(entries, level);
    }

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>The <c>[Content_Types].xml</c> of <paramref name="workbook"/> with <paramref name="declarations"/> added before its end.</summary>
    public static byte[] ContentTypesWith(Stream workbook, string declarations)
    {
        string text;
        using (var archive = new ZipArchive(workbook, ZipArchiveMode.Read, leaveOpen: true))
        using (var reader = new StreamReader(archive.GetEntry("[Content_Types].xml")!.Open()))
        {
            text = reader.ReadToEnd();
        }

        workbook.Position = 0;
        return Utf8(text.Replace("</Types>", declarations + "</Types>", StringComparison.Ordinal));
    }

    public static MemoryStream Csv(string text, bool bom = false)
    {
        var bytes = Utf8(text);
        return new MemoryStream(bom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes);
    }
}
