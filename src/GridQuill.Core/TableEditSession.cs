namespace GridQuill.Core;

public sealed class TableEditSession
{
    private readonly int _maxHistory;
    private readonly List<TableModel> _undoHistory = [];
    private readonly List<TableModel> _redoHistory = [];

    public TableModel Current { get; private set; }

    public bool CanUndo => _undoHistory.Count > 0;

    public bool CanRedo => _redoHistory.Count > 0;

    public int UndoCount => _undoHistory.Count;

    public int RedoCount => _redoHistory.Count;

    public TableEditSession(TableModel initial, int maxHistory = 20)
    {
        ArgumentNullException.ThrowIfNull(initial);

        _maxHistory = Math.Max(1, maxHistory);
        Current = initial.Clone();
        Current.NormalizeInPlace();
    }

    public void ReplaceCurrent(TableModel model, bool recordHistory)
    {
        ArgumentNullException.ThrowIfNull(model);

        var clone = model.Clone();
        clone.NormalizeInPlace();

        if (!Current.ContentEquals(clone))
        {
            if (recordHistory)
            {
                PushUndo(Current);
                _redoHistory.Clear();
            }

            Current = clone;
        }
    }

    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        PushRedo(Current);
        Current = PopLast(_undoHistory);
        return true;
    }

    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        PushUndo(Current);
        Current = PopLast(_redoHistory);
        return true;
    }

    public void SetCell(int rowIndex, int columnIndex, string? value)
    {
        Mutate(table => table.SetCell(rowIndex, columnIndex, value));
    }

    public void InsertRow(int index)
    {
        Mutate(table => table.InsertRow(index));
    }

    public void DeleteRow(int index)
    {
        Mutate(table => table.DeleteRow(index));
    }

    public void MoveRow(int fromIndex, int toIndex)
    {
        Mutate(table => table.MoveRow(fromIndex, toIndex));
    }

    public void InsertColumn(int index, string? header = null)
    {
        Mutate(table => table.InsertColumn(index, header, Alignment.None));
    }

    public void DeleteColumn(int index)
    {
        Mutate(table => table.DeleteColumn(index));
    }

    public void MoveColumn(int fromIndex, int toIndex)
    {
        Mutate(table => table.MoveColumn(fromIndex, toIndex));
    }

    public void RenameHeader(int columnIndex, string? value)
    {
        Mutate(table => table.RenameHeader(columnIndex, value));
    }

    public void SetAlignment(int columnIndex, Alignment alignment)
    {
        Mutate(table => table.SetAlignment(columnIndex, alignment));
    }

    private void Mutate(Action<TableModel> operation)
    {
        var before = Current.Clone();
        operation(Current);
        Current.NormalizeInPlace();

        if (!before.ContentEquals(Current))
        {
            PushUndo(before);
            _redoHistory.Clear();
        }
    }

    private void PushUndo(TableModel model)
    {
        PushSnapshot(_undoHistory, model);
    }

    private void PushRedo(TableModel model)
    {
        PushSnapshot(_redoHistory, model);
    }

    private void PushSnapshot(List<TableModel> history, TableModel model)
    {
        history.Add(model.Clone());
        while (history.Count > _maxHistory)
        {
            history.RemoveAt(0);
        }
    }

    private static TableModel PopLast(List<TableModel> history)
    {
        var lastIndex = history.Count - 1;
        var item = history[lastIndex];
        history.RemoveAt(lastIndex);
        return item;
    }
}
