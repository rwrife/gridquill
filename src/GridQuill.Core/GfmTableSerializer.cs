namespace GridQuill.Core;

public static class GfmTableSerializer
{
    public static string Serialize(TableModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var working = new TableModel(model.Headers, model.Alignments, model.Rows);
        working.NormalizeInPlace();

        if (working.ColumnCount == 0)
        {
            return string.Empty;
        }

        var widths = CalculateColumnWidths(working);

        var lines = new List<string>
        {
            FormatDataRow(working.Headers, widths),
            FormatDelimiterRow(working.Alignments, widths)
        };

        lines.AddRange(working.Rows.Select(row => FormatDataRow(row, widths)));
        return string.Join("\n", lines);
    }

    private static int[] CalculateColumnWidths(TableModel model)
    {
        var widths = new int[model.ColumnCount];

        for (var i = 0; i < model.ColumnCount; i++)
        {
            widths[i] = Math.Max(3, model.Headers[i].Length);
        }

        foreach (var row in model.Rows)
        {
            for (var i = 0; i < model.ColumnCount; i++)
            {
                widths[i] = Math.Max(widths[i], row[i].Length);
            }
        }

        return widths;
    }

    private static string FormatDataRow(IReadOnlyList<string> cells, IReadOnlyList<int> widths)
    {
        var formattedCells = new string[widths.Count];

        for (var i = 0; i < widths.Count; i++)
        {
            var value = cells[i] ?? string.Empty;
            formattedCells[i] = value.PadRight(widths[i]);
        }

        return $"| {string.Join(" | ", formattedCells)} |";
    }

    private static string FormatDelimiterRow(IReadOnlyList<Alignment> alignments, IReadOnlyList<int> widths)
    {
        var delimiterCells = new string[widths.Count];

        for (var i = 0; i < widths.Count; i++)
        {
            var width = Math.Max(3, widths[i]);
            delimiterCells[i] = alignments[i] switch
            {
                Alignment.Left => ":" + new string('-', Math.Max(2, width - 1)),
                Alignment.Center => ":" + new string('-', Math.Max(1, width - 2)) + ":",
                Alignment.Right => new string('-', Math.Max(2, width - 1)) + ":",
                _ => new string('-', width)
            };
        }

        return $"| {string.Join(" | ", delimiterCells)} |";
    }
}
