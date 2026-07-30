using System.Text;

namespace GridQuill.Core;

public enum ClipboardTableFormat
{
    Unknown = 0,
    Markdown = 1,
    Tsv = 2,
    Csv = 3
}

public static class DelimitedTableInterop
{
    public static ClipboardTableFormat DetectClipboardFormat(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ClipboardTableFormat.Unknown;
        }

        if (GfmTableParser.TryParse(text, out _))
        {
            return ClipboardTableFormat.Markdown;
        }

        var hasTab = ContainsUnquotedDelimiter(text, '\t');
        if (hasTab)
        {
            return ClipboardTableFormat.Tsv;
        }

        var hasComma = ContainsUnquotedDelimiter(text, ',');
        if (hasComma)
        {
            return ClipboardTableFormat.Csv;
        }

        return ClipboardTableFormat.Unknown;
    }

    public static bool TryParseClipboardTable(string text, out TableModel model, out ClipboardTableFormat detectedFormat)
    {
        model = new TableModel();
        detectedFormat = DetectClipboardFormat(text);

        return detectedFormat switch
        {
            ClipboardTableFormat.Markdown => GfmTableParser.TryParse(text, out model),
            ClipboardTableFormat.Tsv => TryParseDelimited(text, '\t', out model),
            ClipboardTableFormat.Csv => TryParseDelimited(text, ',', out model),
            _ => false
        };
    }

    public static bool TryParseDelimited(string text, char delimiter, out TableModel model, bool firstRowIsHeader = true)
    {
        model = new TableModel();

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var records = ParseSeparatedValues(text, delimiter);
        if (records.Count == 0)
        {
            return false;
        }

        model = CreateModelFromRecords(records, firstRowIsHeader);
        return true;
    }

    public static TableModel ParseDelimited(string text, char delimiter, bool firstRowIsHeader = true)
    {
        if (TryParseDelimited(text, delimiter, out var model, firstRowIsHeader))
        {
            return model;
        }

        throw new FormatException("No delimited table content found in input.");
    }

    public static string SerializeCsv(TableModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var working = model.Clone();
        working.NormalizeInPlace();

        if (working.ColumnCount == 0)
        {
            return string.Empty;
        }

        var lines = new List<string>
        {
            JoinRecord(working.Headers, ',')
        };

        foreach (var row in working.Rows)
        {
            lines.Add(JoinRecord(row, ','));
        }

        return string.Join("\r\n", lines);
    }

    private static bool ContainsUnquotedDelimiter(string text, char delimiter)
    {
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];

            if (ch == '"')
            {
                if (inQuotes && i + 1 < text.Length && text[i + 1] == '"')
                {
                    i++;
                    continue;
                }

                inQuotes = !inQuotes;
                continue;
            }

            if (!inQuotes && ch == delimiter)
            {
                return true;
            }
        }

        return false;
    }

    private static TableModel CreateModelFromRecords(IReadOnlyList<List<string>> records, bool firstRowIsHeader)
    {
        var width = records.Max(r => r.Count);
        if (width <= 0)
        {
            return new TableModel();
        }

        List<string> headers;
        IEnumerable<IEnumerable<string>> bodyRows;

        if (firstRowIsHeader && records.Count > 0)
        {
            headers = NormalizeWidth(records[0], width);
            bodyRows = records.Skip(1).Select(r => NormalizeWidth(r, width));
        }
        else
        {
            headers = Enumerable.Range(1, width).Select(i => $"Column {i}").ToList();
            bodyRows = records.Select(r => NormalizeWidth(r, width));
        }

        var alignments = Enumerable.Repeat(Alignment.None, width).ToList();
        var model = new TableModel(headers, alignments, bodyRows);
        model.NormalizeInPlace(width);
        return model;
    }

    private static List<string> NormalizeWidth(IReadOnlyList<string> row, int width)
    {
        var normalized = new List<string>(width);
        for (var i = 0; i < width; i++)
        {
            normalized.Add(i < row.Count ? row[i] : string.Empty);
        }

        return normalized;
    }

    private static List<List<string>> ParseSeparatedValues(string text, char delimiter)
    {
        var normalized = text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < normalized.Length; i++)
        {
            var ch = normalized[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < normalized.Length && normalized[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }

                continue;
            }

            if (ch == '"' && field.Length == 0)
            {
                inQuotes = true;
                continue;
            }

            if (ch == delimiter)
            {
                row.Add(field.ToString());
                field.Clear();
                continue;
            }

            if (ch == '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = new List<string>();
                continue;
            }

            field.Append(ch);
        }

        row.Add(field.ToString());
        rows.Add(row);

        while (rows.Count > 0 && rows[^1].All(string.IsNullOrEmpty))
        {
            rows.RemoveAt(rows.Count - 1);
        }

        return rows;
    }

    private static string JoinRecord(IReadOnlyList<string> fields, char delimiter)
    {
        return string.Join(delimiter, fields.Select(f => EscapeField(f, delimiter)));
    }

    private static string EscapeField(string? value, char delimiter)
    {
        var field = value ?? string.Empty;
        var mustQuote = field.Contains(delimiter) || field.Contains('"') || field.Contains('\n') || field.Contains('\r');

        if (!mustQuote)
        {
            return field;
        }

        return $"\"{field.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
