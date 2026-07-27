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
