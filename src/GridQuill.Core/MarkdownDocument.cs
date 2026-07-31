using System.Text;
using System.Text.RegularExpressions;

namespace GridQuill.Core;

public sealed class MarkdownDocument
{
    private static readonly Regex DelimiterCellPattern = new("^:?-{3,}:?$", RegexOptions.Compiled);

    private readonly string _source;

    private MarkdownDocument(string source, IReadOnlyList<MarkdownTableBlock> tables)
    {
        _source = source;
        Tables = tables;
    }

    public IReadOnlyList<MarkdownTableBlock> Tables { get; }

    public static MarkdownDocument Parse(string markdown)
    {
        markdown ??= string.Empty;

        var lines = ParseLines(markdown);
        if (lines.Count < 2)
        {
            return new MarkdownDocument(markdown, []);
        }

        var tables = new List<MarkdownTableBlock>();
        var documentNewline = DetectPreferredNewline(markdown);

        for (var i = 1; i < lines.Count; i++)
        {
            var delimiterLine = lines[i].Text;
            if (!LooksLikeDelimiterLine(delimiterLine))
            {
                continue;
            }

            var headerLine = lines[i - 1].Text;
            if (!LooksLikeTableRow(headerLine))
            {
                continue;
            }

            var headerCells = SplitRow(headerLine);
            var delimiterCells = SplitRow(delimiterLine);
            if (headerCells.Count == 0 || delimiterCells.Count == 0 || !delimiterCells.All(IsDelimiterCell))
            {
                continue;
            }

            var bodyRows = new List<List<string>>();
            var rowIndex = i + 1;

            while (rowIndex < lines.Count)
            {
                var bodyLine = lines[rowIndex].Text;
                if (string.IsNullOrWhiteSpace(bodyLine) || !LooksLikeTableRow(bodyLine))
                {
                    break;
                }

                bodyRows.Add(SplitRow(bodyLine));
                rowIndex++;
            }

            var columnCount = Math.Max(headerCells.Count, delimiterCells.Count);
            foreach (var row in bodyRows)
            {
                columnCount = Math.Max(columnCount, row.Count);
            }

            if (columnCount == 0)
            {
                continue;
            }

            var alignments = delimiterCells.Select(ParseAlignment).ToList();
            var model = new TableModel(headerCells, alignments, bodyRows);
            model.NormalizeInPlace(columnCount);

            var startLine = i - 1;
            var endLine = rowIndex - 1;
            var startIndex = lines[startLine].StartIndex;
            var endIndexExclusive = lines[endLine].EndIndexExclusive;
            var length = endIndexExclusive - startIndex;
            var rawText = length > 0 ? markdown.Substring(startIndex, length) : string.Empty;
            var blockNewline = ResolveBlockNewline(lines, startLine, endLine, documentNewline);
            var hasTrailingNewline = lines[endLine].LineEnding.Length > 0;
            var blockIndex = tables.Count;

            tables.Add(new MarkdownTableBlock(
                blockIndex,
                startLine,
                endLine,
                startIndex,
                length,
                rawText,
                blockNewline,
                hasTrailingNewline,
                model,
                BuildPreview(blockIndex, model)));

            i = endLine;
        }

        return new MarkdownDocument(markdown, tables);
    }

    public string ReplaceTable(int tableIndex, TableModel updatedTable)
    {
        ArgumentNullException.ThrowIfNull(updatedTable);

        if (tableIndex < 0 || tableIndex >= Tables.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(tableIndex));
        }

        var block = Tables[tableIndex];
        var newline = string.IsNullOrEmpty(block.Newline) ? DetectPreferredNewline(_source) : block.Newline;

        var serialized = GfmTableSerializer.Serialize(updatedTable);
        serialized = NormalizeLineEndings(serialized, newline);

        if (block.HasTrailingNewline && serialized.Length > 0 && !serialized.EndsWith(newline, StringComparison.Ordinal))
        {
            serialized += newline;
        }

        var prefix = _source[..block.StartIndex];
        var suffixStart = block.StartIndex + block.Length;
        var suffix = suffixStart < _source.Length ? _source[suffixStart..] : string.Empty;

        return prefix + serialized + suffix;
    }

    private static string BuildPreview(int blockIndex, TableModel model)
    {
        var visibleHeaders = model.Headers
            .Where(header => !string.IsNullOrWhiteSpace(header))
            .Take(3)
            .ToList();

        if (visibleHeaders.Count == 0)
        {
            visibleHeaders.Add("(untitled)");
        }

        var headerPreview = string.Join(" | ", visibleHeaders);
        if (model.Headers.Count > visibleHeaders.Count)
        {
            headerPreview += " | …";
        }

        return $"Table {blockIndex + 1}: {headerPreview} ({model.Rows.Count} rows)";
    }

    private static List<MarkdownLine> ParseLines(string text)
    {
        var lines = new List<MarkdownLine>();
        var index = 0;

        while (index < text.Length)
        {
            var start = index;
            while (index < text.Length && text[index] is not ('\r' or '\n'))
            {
                index++;
            }

            var lineText = text[start..index];
            var lineEnding = string.Empty;

            if (index < text.Length)
            {
                if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                {
                    lineEnding = "\r\n";
                    index += 2;
                }
                else
                {
                    lineEnding = text[index].ToString();
                    index++;
                }
            }

            lines.Add(new MarkdownLine(lineText, lineEnding, start));
        }

        if (text.Length == 0)
        {
            lines.Add(new MarkdownLine(string.Empty, string.Empty, 0));
        }

        return lines;
    }

    private static string ResolveBlockNewline(IReadOnlyList<MarkdownLine> lines, int startLine, int endLine, string fallback)
    {
        for (var i = startLine; i <= endLine; i++)
        {
            if (!string.IsNullOrEmpty(lines[i].LineEnding))
            {
                return lines[i].LineEnding;
            }
        }

        return fallback;
    }

    private static string NormalizeLineEndings(string value, string newline)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace("\n", newline, StringComparison.Ordinal);
    }

    private static string DetectPreferredNewline(string text)
    {
        var rnIndex = text.IndexOf("\r\n", StringComparison.Ordinal);
        if (rnIndex >= 0)
        {
            return "\r\n";
        }

        if (text.IndexOf('\n') >= 0)
        {
            return "\n";
        }

        if (text.IndexOf('\r') >= 0)
        {
            return "\r";
        }

        return "\n";
    }

    private static bool LooksLikeDelimiterLine(string line)
    {
        if (!LooksLikeTableRow(line))
        {
            return false;
        }

        var cells = SplitRow(line);
        return cells.Count > 0 && cells.All(IsDelimiterCell);
    }

    private static bool LooksLikeTableRow(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0 && trimmed.Contains("|", StringComparison.Ordinal);
    }

    private static bool IsDelimiterCell(string cell)
    {
        return DelimiterCellPattern.IsMatch(cell.Trim());
    }

    private static Alignment ParseAlignment(string delimiterCell)
    {
        var trimmed = delimiterCell.Trim();
        var startsColon = trimmed.StartsWith(':');
        var endsColon = trimmed.EndsWith(':');

        if (startsColon && endsColon)
        {
            return Alignment.Center;
        }

        if (startsColon)
        {
            return Alignment.Left;
        }

        if (endsColon)
        {
            return Alignment.Right;
        }

        return Alignment.None;
    }

    private static List<string> SplitRow(string row)
    {
        var trimmed = row.Trim();

        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        var cells = new List<string>();
        var cell = new StringBuilder();

        for (var i = 0; i < trimmed.Length; i++)
        {
            var ch = trimmed[i];

            if (ch == '\\' && i + 1 < trimmed.Length && trimmed[i + 1] == '|')
            {
                cell.Append('|');
                i++;
                continue;
            }

            if (ch == '|')
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
                continue;
            }

            cell.Append(ch);
        }

        cells.Add(cell.ToString().Trim());
        return cells;
    }

    private sealed record MarkdownLine(string Text, string LineEnding, int StartIndex)
    {
        public int EndIndexExclusive => StartIndex + Text.Length + LineEnding.Length;
    }
}

public sealed class MarkdownTableBlock
{
    public MarkdownTableBlock(
        int index,
        int startLine,
        int endLine,
        int startIndex,
        int length,
        string rawText,
        string newline,
        bool hasTrailingNewline,
        TableModel table,
        string preview)
    {
        Index = index;
        StartLine = startLine;
        EndLine = endLine;
        StartIndex = startIndex;
        Length = length;
        RawText = rawText;
        Newline = newline;
        HasTrailingNewline = hasTrailingNewline;
        Preview = preview;

        Table = table.Clone();
        Table.NormalizeInPlace();
    }

    public int Index { get; }

    public int StartLine { get; }

    public int EndLine { get; }

    public int StartIndex { get; }

    public int Length { get; }

    public string RawText { get; }

    public string Newline { get; }

    public bool HasTrailingNewline { get; }

    public TableModel Table { get; }

    public string Preview { get; }

    public TableModel CreateTableModel()
    {
        return Table.Clone();
    }
}
