namespace GridQuill.Core;

public enum Alignment
{
    None = 0,
    Left = 1,
    Center = 2,
    Right = 3
}

public sealed class TableModel
{
    public List<string> Headers { get; }

    public List<Alignment> Alignments { get; }

    public List<List<string>> Rows { get; }

    public int ColumnCount
    {
        get
        {
            var count = Math.Max(Headers.Count, Alignments.Count);

            foreach (var row in Rows)
            {
                count = Math.Max(count, row.Count);
            }

            return count;
        }
    }

    public TableModel(
        IEnumerable<string>? headers = null,
        IEnumerable<Alignment>? alignments = null,
        IEnumerable<IEnumerable<string>>? rows = null)
    {
        Headers = headers?.Select(v => v ?? string.Empty).ToList() ?? [];
        Alignments = alignments?.ToList() ?? [];
        Rows = rows?.Select(r => r.Select(v => v ?? string.Empty).ToList()).ToList() ?? [];
    }

    public TableModel Clone()
    {
        return new TableModel(Headers, Alignments, Rows);
    }

    public bool ContentEquals(TableModel? other)
    {
        if (other is null)
        {
            return false;
        }

        var left = Clone();
        var right = other.Clone();

        left.NormalizeInPlace();
        right.NormalizeInPlace();

        if (!left.Headers.SequenceEqual(right.Headers) ||
            !left.Alignments.SequenceEqual(right.Alignments) ||
            left.Rows.Count != right.Rows.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Rows.Count; i++)
        {
            if (!left.Rows[i].SequenceEqual(right.Rows[i]))
            {
                return false;
            }
        }

        return true;
    }

    public void SetCell(int rowIndex, int columnIndex, string? value)
    {
        if (rowIndex < 0 || rowIndex >= Rows.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(rowIndex));
        }

        EnsureColumnExists(columnIndex);
        Rows[rowIndex][columnIndex] = value ?? string.Empty;
    }

    public void InsertRow(int index)
    {
        NormalizeInPlace();

        var bounded = Math.Clamp(index, 0, Rows.Count);
        Rows.Insert(bounded, Enumerable.Repeat(string.Empty, ColumnCount).ToList());
    }

    public void DeleteRow(int index)
    {
        if (index < 0 || index >= Rows.Count)
        {
            return;
        }

        Rows.RemoveAt(index);
    }

    public void MoveRow(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= Rows.Count || toIndex < 0 || toIndex >= Rows.Count || fromIndex == toIndex)
        {
            return;
        }

        var row = Rows[fromIndex];
        Rows.RemoveAt(fromIndex);
        Rows.Insert(toIndex, row);
    }

    public void InsertColumn(int index, string? header = null, Alignment alignment = Alignment.None)
    {
        NormalizeInPlace();

        var bounded = Math.Clamp(index, 0, ColumnCount);
        Headers.Insert(bounded, header ?? string.Empty);
        Alignments.Insert(bounded, alignment);

        foreach (var row in Rows)
        {
            row.Insert(bounded, string.Empty);
        }

        NormalizeInPlace();
    }

    public void DeleteColumn(int index)
    {
        NormalizeInPlace();

        if (index < 0 || index >= ColumnCount)
        {
            return;
        }

        Headers.RemoveAt(index);
        Alignments.RemoveAt(index);

        foreach (var row in Rows)
        {
            row.RemoveAt(index);
        }

        NormalizeInPlace();
    }

    public void MoveColumn(int fromIndex, int toIndex)
    {
        NormalizeInPlace();

        if (fromIndex < 0 || fromIndex >= ColumnCount || toIndex < 0 || toIndex >= ColumnCount || fromIndex == toIndex)
        {
            return;
        }

        MoveAt(Headers, fromIndex, toIndex);
        MoveAt(Alignments, fromIndex, toIndex);

        foreach (var row in Rows)
        {
            MoveAt(row, fromIndex, toIndex);
        }
    }

    public void RenameHeader(int columnIndex, string? value)
    {
        EnsureColumnExists(columnIndex);
        Headers[columnIndex] = value ?? string.Empty;
    }

    public void SetAlignment(int columnIndex, Alignment alignment)
    {
        EnsureColumnExists(columnIndex);
        Alignments[columnIndex] = alignment;
    }

    public void NormalizeInPlace(int? forcedColumnCount = null)
    {
        var width = forcedColumnCount ?? ColumnCount;
        if (width < 0)
        {
            width = 0;
        }

        PadList(Headers, width, string.Empty);
        PadList(Alignments, width, Alignment.None);

        foreach (var row in Rows)
        {
            PadList(row, width, string.Empty);
        }
    }

    private void EnsureColumnExists(int columnIndex)
    {
        if (columnIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(columnIndex));
        }

        NormalizeInPlace(Math.Max(ColumnCount, columnIndex + 1));
    }

    private static void MoveAt<T>(List<T> list, int fromIndex, int toIndex)
    {
        var value = list[fromIndex];
        list.RemoveAt(fromIndex);
        list.Insert(toIndex, value);
    }

    private static void PadList<T>(List<T> list, int targetCount, T defaultValue)
    {
        if (list.Count > targetCount)
        {
            list.RemoveRange(targetCount, list.Count - targetCount);
            return;
        }

        while (list.Count < targetCount)
        {
            list.Add(defaultValue);
        }
    }
}
