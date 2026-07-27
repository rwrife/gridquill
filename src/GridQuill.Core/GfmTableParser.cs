using System.Text;
using System.Text.RegularExpressions;

namespace GridQuill.Core;

public static class GfmTableParser
{
    private static readonly Regex DelimiterCellPattern = new("^:?-{3,}:?$", RegexOptions.Compiled);

    public static TableModel Parse(string markdown)
    {
        if (TryParse(markdown, out var model))
        {
            return model;
        }

        throw new FormatException("No valid GFM table found in input.");
    }

    public static bool TryParse(string markdown, out TableModel model)
    {
        model = new TableModel();

        if (string.IsNullOrWhiteSpace(markdown))
        {
            return false;
        }

        var lines = SplitLines(markdown);

        for (var i = 1; i < lines.Count; i++)
        {
            var delimiterLine = lines[i];
            if (!LooksLikeDelimiterLine(delimiterLine))
            {
                continue;
            }

            var headerLine = lines[i - 1];
            if (!LooksLikeTableRow(headerLine))
            {
                continue;
            }

            var headerCells = SplitRow(headerLine);
            var delimiterCells = SplitRow(delimiterLine);

            if (headerCells.Count == 0 || delimiterCells.Count == 0)
            {
                continue;
            }

            if (!delimiterCells.All(IsDelimiterCell))
            {
                continue;
            }

            var bodyRows = new List<List<string>>();
            var rowIndex = i + 1;

            while (rowIndex < lines.Count)
            {
                var bodyLine = lines[rowIndex];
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
            model = new TableModel(headerCells, alignments, bodyRows);
            model.NormalizeInPlace(columnCount);
            return true;
        }

        return false;
    }

    private static List<string> SplitLines(string markdown)
    {
        return markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .ToList();
    }

    private static bool LooksLikeDelimiterLine(string line)
    {
        if (!LooksLikeTableRow(line))
        {
            return false;
        }

        var cells = SplitRow(line);
        if (cells.Count == 0)
        {
            return false;
        }

        return cells.All(IsDelimiterCell);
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
}
