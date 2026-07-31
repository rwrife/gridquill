namespace GridQuill.Core;

public static class TableFindReplace
{
    public static int ReplaceAllCells(
        TableModel model,
        string find,
        string replace,
        StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(replace);

        if (find.Length == 0)
        {
            return 0;
        }

        var replacements = 0;

        foreach (var row in model.Rows)
        {
            for (var i = 0; i < row.Count; i++)
            {
                var (updated, count) = ReplaceWithCount(row[i], find, replace, comparison);
                if (count == 0)
                {
                    continue;
                }

                row[i] = updated;
                replacements += count;
            }
        }

        return replacements;
    }

    private static (string Value, int Count) ReplaceWithCount(
        string input,
        string find,
        string replace,
        StringComparison comparison)
    {
        if (string.IsNullOrEmpty(input))
        {
            return (input, 0);
        }

        var startIndex = 0;
        var count = 0;
        var segments = new List<(int Start, int Length)>();

        while (true)
        {
            var index = input.IndexOf(find, startIndex, comparison);
            if (index < 0)
            {
                break;
            }

            segments.Add((index, find.Length));
            startIndex = index + find.Length;
            count++;
        }

        if (count == 0)
        {
            return (input, 0);
        }

        var result = input;
        for (var i = segments.Count - 1; i >= 0; i--)
        {
            var segment = segments[i];
            result = result.Remove(segment.Start, segment.Length).Insert(segment.Start, replace);
        }

        return (result, count);
    }
}

public static class TableSortView
{
    public static IReadOnlyList<int> CreateRowOrder(
        TableModel model,
        int columnIndex,
        bool ascending,
        StringComparer? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        var normalized = model.Clone();
        normalized.NormalizeInPlace();

        if (columnIndex < 0 || columnIndex >= normalized.ColumnCount)
        {
            throw new ArgumentOutOfRangeException(nameof(columnIndex));
        }

        comparer ??= StringComparer.OrdinalIgnoreCase;

        var indexedRows = normalized.Rows
            .Select((row, index) => new { Index = index, Key = row[columnIndex] ?? string.Empty });

        var ordered = ascending
            ? indexedRows.OrderBy(row => row.Key, comparer).ThenBy(row => row.Index)
            : indexedRows.OrderByDescending(row => row.Key, comparer).ThenBy(row => row.Index);

        return ordered.Select(row => row.Index).ToList();
    }

    public static TableModel CreateSorted(
        TableModel model,
        int columnIndex,
        bool ascending,
        StringComparer? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        var sorted = model.Clone();
        sorted.NormalizeInPlace();

        var order = CreateRowOrder(sorted, columnIndex, ascending, comparer);
        sorted.Rows.Clear();

        foreach (var rowIndex in order)
        {
            sorted.Rows.Add(model.Rows[rowIndex].ToList());
        }

        sorted.NormalizeInPlace();
        return sorted;
    }
}
