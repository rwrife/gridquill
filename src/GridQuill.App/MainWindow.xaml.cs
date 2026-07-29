using System.ComponentModel;
using System.Data;
using GridQuill.Core;
using Microsoft.Win32;

namespace GridQuill.App;

public partial class MainWindow : System.Windows.Window
{
    private const string AppName = "GridQuill";

    private readonly DataTable _tableData = new();
    private TableModel _model = new(
        headers: ["Column 1"],
        alignments: [Alignment.None],
        rows: [[string.Empty]]);

    private string? _currentFilePath;
    private bool _isDirty;
    private bool _suppressDirtyTracking;

    public MainWindow()
    {
        InitializeComponent();
        InitializeCommands();
        BindModelToGrid(_model);
        UpdateUiState();
    }

    private void InitializeCommands()
    {
        CommandBindings.Add(new System.Windows.Input.CommandBinding(
            System.Windows.Input.ApplicationCommands.Open,
            (_, _) => OpenFromDialog()));

        CommandBindings.Add(new System.Windows.Input.CommandBinding(
            System.Windows.Input.ApplicationCommands.Save,
            (_, _) => SaveToCurrentPathOrPrompt(),
            (_, e) => e.CanExecute = _tableData.Columns.Count > 0));

        InputBindings.Add(new System.Windows.Input.KeyBinding(
            System.Windows.Input.ApplicationCommands.Open,
            new System.Windows.Input.KeyGesture(System.Windows.Input.Key.O, System.Windows.Input.ModifierKeys.Control)));

        InputBindings.Add(new System.Windows.Input.KeyBinding(
            System.Windows.Input.ApplicationCommands.Save,
            new System.Windows.Input.KeyGesture(System.Windows.Input.Key.S, System.Windows.Input.ModifierKeys.Control)));
    }

    private void OpenFromDialog()
    {
        if (!PromptToSaveUnsavedChanges())
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Open Markdown File",
            Filter = "Markdown files (*.md)|*.md|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var markdown = File.ReadAllText(dialog.FileName);
            if (!GfmTableParser.TryParse(markdown, out var parsed))
            {
                System.Windows.MessageBox.Show(
                    this,
                    "No valid GitHub-Flavored Markdown table was found in this file.",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            LoadModel(parsed, dialog.FileName);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to open file:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private bool SaveToCurrentPathOrPrompt()
    {
        var path = _currentFilePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save Markdown File",
                Filter = "Markdown files (*.md)|*.md|All files (*.*)|*.*",
                AddExtension = true,
                DefaultExt = ".md"
            };

            if (dialog.ShowDialog(this) != true)
            {
                return false;
            }

            path = dialog.FileName;
        }

        try
        {
            CommitPendingEdit();
            var updated = BuildModelFromGrid();
            var markdown = GfmTableSerializer.Serialize(updated);
            File.WriteAllText(path, markdown);

            _model = updated;
            _currentFilePath = path;
            _isDirty = false;
            UpdateUiState();
            return true;
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to save file:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            return false;
        }
    }

    private void LoadModel(TableModel parsed, string path)
    {
        _model = CloneAndNormalize(parsed);
        _currentFilePath = path;
        _isDirty = false;

        BindModelToGrid(_model);
        UpdateUiState();
    }

    private static TableModel CloneAndNormalize(TableModel source)
    {
        var clone = new TableModel(source.Headers, source.Alignments, source.Rows);
        clone.NormalizeInPlace();
        return clone;
    }

    private void BindModelToGrid(TableModel model)
    {
        _suppressDirtyTracking = true;
        try
        {
            _tableData.Clear();
            _tableData.Columns.Clear();

            model.NormalizeInPlace();
            var columnCount = Math.Max(1, model.ColumnCount);

            var namesInUse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < columnCount; i++)
            {
                var preferred = i < model.Headers.Count && !string.IsNullOrWhiteSpace(model.Headers[i])
                    ? model.Headers[i]
                    : $"Column {i + 1}";

                var name = MakeUniqueColumnName(preferred, namesInUse);
                _tableData.Columns.Add(name, typeof(string));
            }

            foreach (var row in model.Rows)
            {
                var record = _tableData.NewRow();
                for (var c = 0; c < columnCount; c++)
                {
                    record[c] = c < row.Count ? row[c] : string.Empty;
                }

                _tableData.Rows.Add(record);
            }

            if (_tableData.Rows.Count == 0)
            {
                var record = _tableData.NewRow();
                for (var c = 0; c < columnCount; c++)
                {
                    record[c] = string.Empty;
                }

                _tableData.Rows.Add(record);
            }

            TableGrid.ItemsSource = _tableData.DefaultView;
        }
        finally
        {
            _suppressDirtyTracking = false;
        }
    }

    private static string MakeUniqueColumnName(string preferredName, ISet<string> namesInUse)
    {
        var candidate = preferredName.Trim();
        if (candidate.Length == 0)
        {
            candidate = "Column";
        }

        if (namesInUse.Add(candidate))
        {
            return candidate;
        }

        var suffix = 2;
        while (true)
        {
            var withSuffix = $"{candidate} ({suffix})";
            if (namesInUse.Add(withSuffix))
            {
                return withSuffix;
            }

            suffix++;
        }
    }

    private TableModel BuildModelFromGrid()
    {
        var columnCount = _tableData.Columns.Count;

        var headers = new List<string>(capacity: columnCount);
        var alignments = new List<Alignment>(capacity: columnCount);

        for (var i = 0; i < columnCount; i++)
        {
            if (i < _model.Headers.Count)
            {
                headers.Add(_model.Headers[i]);
            }
            else
            {
                headers.Add(_tableData.Columns[i].ColumnName);
            }

            alignments.Add(i < _model.Alignments.Count ? _model.Alignments[i] : Alignment.None);
        }

        var rows = new List<List<string>>(capacity: _tableData.Rows.Count);
        foreach (DataRow row in _tableData.Rows)
        {
            var values = new List<string>(capacity: columnCount);
            for (var i = 0; i < columnCount; i++)
            {
                values.Add(row[i]?.ToString() ?? string.Empty);
            }

            rows.Add(values);
        }

        var model = new TableModel(headers, alignments, rows);
        model.NormalizeInPlace(columnCount);
        return model;
    }

    private void CommitPendingEdit()
    {
        TableGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Cell, true);
        TableGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);
    }

    private bool PromptToSaveUnsavedChanges()
    {
        if (!_isDirty)
        {
            return true;
        }

        var result = System.Windows.MessageBox.Show(
            this,
            "You have unsaved changes. Save before continuing?",
            AppName,
            System.Windows.MessageBoxButton.YesNoCancel,
            System.Windows.MessageBoxImage.Warning);

        return result switch
        {
            System.Windows.MessageBoxResult.Cancel => false,
            System.Windows.MessageBoxResult.Yes => SaveToCurrentPathOrPrompt(),
            _ => true
        };
    }

    private void MarkDirty()
    {
        if (_suppressDirtyTracking || _isDirty)
        {
            return;
        }

        _isDirty = true;
        UpdateUiState();
    }

    private void UpdateUiState()
    {
        var fileLabel = _currentFilePath is null
            ? "Untitled"
            : Path.GetFileName(_currentFilePath);

        Title = $"{(_isDirty ? "*" : string.Empty)}{fileLabel} - {AppName}";

        var location = _currentFilePath ?? "No file loaded";
        var sizeLabel = $"{_tableData.Rows.Count} rows × {_tableData.Columns.Count} columns";
        var dirtyLabel = _isDirty ? " · Unsaved changes" : string.Empty;

        StatusTextBlock.Text = $"{location} · {sizeLabel}{dirtyLabel}";
    }

    private void TableGrid_CellEditEnding(
        object sender,
        System.Windows.Controls.DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == System.Windows.Controls.DataGridEditAction.Commit)
        {
            MarkDirty();
        }
    }

    private void TableGrid_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter ||
            System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None)
        {
            return;
        }

        var currentColumn = TableGrid.CurrentCell.Column;
        var currentItem = TableGrid.CurrentItem;

        if (currentColumn is null || currentItem is null)
        {
            return;
        }

        CommitPendingEdit();

        var orderedColumns = TableGrid.Columns.OrderBy(c => c.DisplayIndex).ToList();
        var columnIndex = orderedColumns.IndexOf(currentColumn);
        var rowIndex = TableGrid.Items.IndexOf(currentItem);

        if (columnIndex < 0 || rowIndex < 0)
        {
            return;
        }

        var nextRowIndex = Math.Min(rowIndex + 1, TableGrid.Items.Count - 1);
        if (nextRowIndex == rowIndex)
        {
            return;
        }

        if (TableGrid.Items[nextRowIndex] == System.Windows.Data.CollectionView.NewItemPlaceholder)
        {
            return;
        }

        e.Handled = true;

        var nextItem = TableGrid.Items[nextRowIndex];
        var nextColumn = orderedColumns[columnIndex];
        var nextCell = new System.Windows.Controls.DataGridCellInfo(nextItem, nextColumn);

        TableGrid.CurrentCell = nextCell;
        TableGrid.SelectedCells.Clear();
        TableGrid.SelectedCells.Add(nextCell);
        TableGrid.ScrollIntoView(nextItem, nextColumn);
        TableGrid.Focus();
        TableGrid.BeginEdit();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!PromptToSaveUnsavedChanges())
        {
            e.Cancel = true;
        }
    }

    private void ExitMenuItem_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        Close();
    }
}
