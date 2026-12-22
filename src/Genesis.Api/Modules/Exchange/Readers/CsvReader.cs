using System.Text;
using Genesis.Api.Modules.Exchange.Templates;

namespace Genesis.Api.Modules.Exchange.Readers;

/// <summary>
/// Reads a CSV file (RFC 4180, UTF-8, byte-order mark tolerated) into an <see cref="ImportTable"/>. The separator is <c>;</c>, <c>,</c>
/// or a tab: the caller may fix it, otherwise it is detected from the header line. Fields may be quoted and may then hold separators,
/// line breaks and doubled quotes. Row numbers count records, blank ones included, so they match the rows a spreadsheet shows.
/// </summary>
internal static class CsvReader
{
    private static readonly char[] Separators = [';', ',', '\t'];

    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static ImportTable Read(Stream stream, TemplateDefinition definition, char? separator = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(definition);

        if (separator is { } fixedSeparator && Array.IndexOf(Separators, fixedSeparator) < 0)
        {
            return ImportTable.Failed(ImportTable.InvalidFormat("The separator must be a semicolon, a comma or a tab."));
        }

        string text;
        try
        {
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
            if (bytes.StartsWith(Utf8Bom))
            {
                bytes = bytes[Utf8Bom.Length..];
            }

            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return ImportTable.Failed(ImportTable.InvalidFormat("The file is not valid UTF-8."));
        }

        var separatorChar = separator ?? Detect(text);
        var builder = new ImportTableBuilder(definition);
        var records = new RecordParser(text, separatorChar);
        var rowNumber = 0;

        while (!builder.Failed && records.TryRead(out var record, out var error))
        {
            rowNumber++;
            if (error is not null)
            {
                builder.Fail(ImportTable.InvalidFormat(error, rowNumber));
                break;
            }

            if (rowNumber == 1)
            {
                if (record.Count > ImportLimits.MaxColumns)
                {
                    builder.Fail(ImportTable.InvalidFormat($"The header has more than {ImportLimits.MaxColumns} columns.", 1));
                    break;
                }

                if (!builder.MapHeader(record))
                {
                    break;
                }

                continue;
            }

            if (record.Count > ImportLimits.MaxColumns)
            {
                builder.Fail(ImportTable.InvalidFormat($"The row has more than {ImportLimits.MaxColumns} columns.", rowNumber));
                break;
            }

            builder.AddRow(rowNumber, record);
        }

        if (rowNumber == 0 && !builder.Failed)
        {
            builder.Fail(ImportTable.InvalidFormat("The file is empty.", 1));
        }

        return builder.Build();
    }

    /// <summary>The separator that occurs most often in the first line outside quotes; a semicolon when none occurs.</summary>
    private static char Detect(string text)
    {
        var counts = new int[Separators.Length];
        var quoted = false;

        foreach (var ch in text)
        {
            if (ch == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && (ch == '\n' || ch == '\r'))
            {
                break;
            }
            else if (!quoted)
            {
                var index = Array.IndexOf(Separators, ch);
                if (index >= 0)
                {
                    counts[index]++;
                }
            }
        }

        var best = 0;
        for (var i = 1; i < counts.Length; i++)
        {
            if (counts[i] > counts[best])
            {
                best = i;
            }
        }

        return Separators[best];
    }

    /// <summary>Splits the text into records one at a time, reporting the first malformed one.</summary>
    private sealed class RecordParser
    {
        private readonly string _text;
        private readonly char _separator;
        private int _position;

        public RecordParser(string text, char separator)
        {
            _text = text;
            _separator = separator;
        }

        /// <summary>Reads the next record; false at the end of the text. On a malformed record <paramref name="error"/> is set.</summary>
        public bool TryRead(out List<string?> record, out string? error)
        {
            record = [];
            error = null;

            if (_position >= _text.Length)
            {
                return false;
            }

            var field = new StringBuilder();
            while (true)
            {
                var fieldError = ReadField(field);
                if (fieldError is not null)
                {
                    error = fieldError;
                    SkipToEnd();
                    return true;
                }

                if (field.Length > ImportLimits.MaxFieldLength)
                {
                    error = $"A field is longer than {ImportLimits.MaxFieldLength} characters.";
                    SkipToEnd();
                    return true;
                }

                record.Add(field.ToString());
                field.Clear();

                if (record.Count > ImportLimits.MaxColumns)
                {
                    SkipLine();
                    return true;
                }

                if (_position >= _text.Length)
                {
                    return true;
                }

                var ch = _text[_position];
                _position++;
                if (ch == _separator)
                {
                    continue;
                }

                // Line break: swallow the second half of CRLF.
                if (ch == '\r' && _position < _text.Length && _text[_position] == '\n')
                {
                    _position++;
                }

                return true;
            }
        }

        private string? ReadField(StringBuilder field)
        {
            if (_position < _text.Length && _text[_position] == '"')
            {
                return ReadQuoted(field);
            }

            while (_position < _text.Length)
            {
                var ch = _text[_position];
                if (ch == _separator || ch == '\n' || ch == '\r')
                {
                    return null;
                }

                if (ch == '\0')
                {
                    return "The file contains a NUL character.";
                }

                if (field.Length <= ImportLimits.MaxFieldLength)
                {
                    field.Append(ch);
                }

                _position++;
            }

            return null;
        }

        private string? ReadQuoted(StringBuilder field)
        {
            _position++;
            while (_position < _text.Length)
            {
                var ch = _text[_position];
                if (ch == '\0')
                {
                    return "The file contains a NUL character.";
                }

                if (ch == '"')
                {
                    if (_position + 1 < _text.Length && _text[_position + 1] == '"')
                    {
                        AppendCapped(field, '"');
                        _position += 2;
                        continue;
                    }

                    _position++;
                    if (_position >= _text.Length)
                    {
                        return null;
                    }

                    var next = _text[_position];
                    return next == _separator || next == '\n' || next == '\r' ? null : "A quoted field is followed by text before the next separator.";
                }

                AppendCapped(field, ch);
                _position++;
            }

            return "A quoted field is not closed.";
        }

        private static void AppendCapped(StringBuilder field, char ch)
        {
            if (field.Length <= ImportLimits.MaxFieldLength)
            {
                field.Append(ch);
            }
        }

        private void SkipLine()
        {
            while (_position < _text.Length && _text[_position] != '\n' && _text[_position] != '\r')
            {
                _position++;
            }

            if (_position < _text.Length && _text[_position] == '\r' && _position + 1 < _text.Length && _text[_position + 1] == '\n')
            {
                _position++;
            }

            if (_position < _text.Length)
            {
                _position++;
            }
        }

        private void SkipToEnd() => _position = _text.Length;
    }
}
