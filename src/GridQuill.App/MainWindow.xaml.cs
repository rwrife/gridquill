using System.ComponentModel;
using System.Data;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using GridQuill.Core;
using Microsoft.Win32;

namespace GridQuill.App;

public partial class MainWindow : System.Windows.Window
{
    private const string AppName = "GridQuill";

    private readonly DataTable _tableData = new();
    private readonly TableEditSession _editSession = new(
        new TableModel(
            headers: ["Column 1"],
            alignments: [Alignment.None],
            rows: [[string.Empty]]),
        maxHistory: 20);

    private string? _currentFilePath;
    private bool _isDirty;
    private bool _suppressDirtyTracking;
    private int _contextColumnDisplayIndex = -1;

    private TableModel? _pendingCellEditSnapshot;
    private TableModel? _pendingColumnReorderSnapshot;

    private MarkdownDocument? _loadedDocument;
    private int _selectedTableIndex = -1;

    private string? _activeSortColumnName;
    private bool _activeSortAscending = true;

    private readonly LocalAiClient _localAiClient = new();
    private LocalAiAppSettings _localAiSettings = LocalAiAppSettings.Disabled;
    private bool _isLocalAiAvailable;

    public MainWindow()
    {
        InitializeComponent();
        InitializeCommands();
        BindModelToGrid(_editSession.Current);
        UpdateUiState();
    }

    private void InitializeCommands()
    {
        CommandBindings.Add(new CommandBinding(
            ApplicationCommands.Open,
            (_, _) => OpenFromDialog()));

        CommandBindings.Add(new CommandBinding(
            ApplicationCommands.Save,
            (_, _) => SaveToCurrentPathOrPrompt(),
            (_, e) => e.CanExecute = _tableData.Columns.Count > 0));

        CommandBindings.Add(new CommandBinding(
            ApplicationCommands.Undo,
            (_, _) => UndoEdit(),
            (_, e) => e.CanExecute = _editSession.CanUndo));

        CommandBindings.Add(new CommandBinding(
            ApplicationCommands.Redo,
            (_, _) => RedoEdit(),
            (_, e) => e.CanExecute = _editSession.CanRedo));

        InputBindings.Add(new KeyBinding(
            ApplicationCommands.Open,
            new KeyGesture(Key.O, ModifierKeys.Control)));

        InputBindings.Add(new KeyBinding(
            ApplicationCommands.Save,
            new KeyGesture(Key.S, ModifierKeys.Control)));

        InputBindings.Add(new KeyBinding(
            ApplicationCommands.Undo,
            new KeyGesture(Key.Z, ModifierKeys.Control)));

        InputBindings.Add(new KeyBinding(
            ApplicationCommands.Redo,
            new KeyGesture(Key.Y, ModifierKeys.Control)));

        InputBindings.Add(new KeyBinding(
            ApplicationCommands.Redo,
            new KeyGesture(Key.Z, ModifierKeys.Control | ModifierKeys.Shift)));
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _localAiSettings = LoadLocalAiSettings();
        await RefreshLocalAiAvailabilityAsync(reportUnavailable: false);
    }

    private LocalAiAppSettings LoadLocalAiSettings()
    {
        try
        {
            var path = GetLocalAiSettingsPath();
            if (!File.Exists(path))
            {
                return LocalAiAppSettings.Disabled;
            }

            var json = File.ReadAllText(path);
            var payload = JsonSerializer.Deserialize<LocalAiSettingsFile>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            return new LocalAiAppSettings(payload?.Endpoint ?? string.Empty, payload?.Model ?? string.Empty);
        }
        catch
        {
            return LocalAiAppSettings.Disabled;
        }
    }

    private void SaveLocalAiSettings(LocalAiAppSettings settings)
    {
        var path = GetLocalAiSettingsPath();
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var payload = new LocalAiSettingsFile
        {
            Endpoint = settings.Endpoint,
            Model = settings.Model
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true
        });

        File.WriteAllText(path, json);
    }

    private static string GetLocalAiSettingsPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var root = string.IsNullOrWhiteSpace(appData)
            ? AppContext.BaseDirectory
            : Path.Combine(appData, AppName);

        return Path.Combine(root, "local-ai.json");
    }

    private async Task RefreshLocalAiAvailabilityAsync(bool reportUnavailable)
    {
        if (!_localAiSettings.IsConfigured)
        {
            _isLocalAiAvailable = false;
            ApplyLocalAiMenuVisibility();
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            _isLocalAiAvailable = await _localAiClient.IsAvailableAsync(_localAiSettings.ToCoreConfiguration(), cts.Token);
        }
        catch
        {
            _isLocalAiAvailable = false;
        }

        ApplyLocalAiMenuVisibility();

        if (reportUnavailable && !_isLocalAiAvailable)
        {
            StatusTextBlock.Text = "Local AI is configured but currently unavailable; AI actions are hidden.";
        }
    }

    private void ApplyLocalAiMenuVisibility()
    {
        AiMenuItem.Visibility = _isLocalAiAvailable ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task<bool> EnsureLocalAiReadyAsync()
    {
        if (_isLocalAiAvailable)
        {
            return true;
        }

        await RefreshLocalAiAvailabilityAsync(reportUnavailable: true);
        if (_isLocalAiAvailable)
        {
            return true;
        }

        System.Windows.MessageBox.Show(
            this,
            "Local AI is not available. Configure a localhost endpoint and model in File → Local AI Settings.",
            AppName,
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Information);

        return false;
    }

    private async Task GenerateTableFromLocalAiAsync()
    {
        if (!await EnsureLocalAiReadyAsync())
        {
            return;
        }

        var prompt = PromptForText(
            "Generate Table",
            "Describe the table to generate (local AI, localhost only):",
            string.Empty);

        if (string.IsNullOrWhiteSpace(prompt))
        {
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var generated = await _localAiClient.GenerateTableAsync(_localAiSettings.ToCoreConfiguration(), prompt, cts.Token);
            ReplaceTableWithModel(generated, "Generated table using local AI");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to generate table with local AI:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private async Task CleanCurrentColumnWithLocalAiAsync()
    {
        if (!await EnsureLocalAiReadyAsync())
        {
            return;
        }

        var displayIndex = GetCurrentColumnDisplayIndex();
        if (displayIndex < 0 || !TryGetColumnNameByDisplayIndex(displayIndex, out var columnName))
        {
            System.Windows.MessageBox.Show(
                this,
                "Select a column first, then run Clean Up Current Column.",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Information);
            return;
        }

        try
        {
            CommitPendingEdit();
            var before = BuildModelFromGrid();
            var values = before.Rows
                .Select(row => displayIndex < row.Count ? row[displayIndex] : string.Empty)
                .ToList();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var cleaned = await _localAiClient.CleanColumnAsync(
                _localAiSettings.ToCoreConfiguration(),
                columnName,
                values,
                cts.Token);

            var updated = before.Clone();
            for (var i = 0; i < updated.Rows.Count && i < cleaned.Count; i++)
            {
                updated.Rows[i][displayIndex] = cleaned[i];
            }

            ReplaceTableWithModel(updated, $"Cleaned column '{columnName}' using local AI");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to clean column with local AI:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private async Task SuggestHeadersWithLocalAiAsync()
    {
        if (!await EnsureLocalAiReadyAsync())
        {
            return;
        }

        try
        {
            CommitPendingEdit();
            var before = BuildModelFromGrid();
            var columnCount = before.ColumnCount;
            if (columnCount == 0)
            {
                return;
            }

            var sampleRows = before.Rows
                .Select(static row => (IReadOnlyList<string>)row)
                .ToList();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var suggested = await _localAiClient.SuggestHeadersAsync(
                _localAiSettings.ToCoreConfiguration(),
                sampleRows,
                columnCount,
                cts.Token);

            var updated = before.Clone();
            for (var i = 0; i < columnCount && i < suggested.Count; i++)
            {
                updated.Headers[i] = suggested[i];
            }

            ReplaceTableWithModel(updated, "Suggested headers using local AI");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to suggest headers with local AI:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private void ReplaceTableWithModel(TableModel updated, string successStatus)
    {
        CommitPendingEdit();

        var before = BuildModelFromGrid();
        updated.NormalizeInPlace();

        if (before.ContentEquals(updated))
        {
            StatusTextBlock.Text = "Local AI completed, but no table changes were needed.";
            return;
        }

        _editSession.ReplaceCurrent(before, recordHistory: false);
        _editSession.ReplaceCurrent(updated, recordHistory: true);

        ClearSortViewInternal();
        BindModelToGrid(_editSession.Current);
        MarkDirty();
        StatusTextBlock.Text = successStatus;
    }

    private void OpenLocalAiSettingsDialog()
    {
        var updated = PromptForLocalAiSettings(_localAiSettings);
        if (updated is null)
        {
            return;
        }

        _localAiSettings = updated;
        SaveLocalAiSettings(_localAiSettings);
        _ = RefreshLocalAiAvailabilityAsync(reportUnavailable: _localAiSettings.IsConfigured);
    }

    private LocalAiAppSettings? PromptForLocalAiSettings(LocalAiAppSettings current)
    {
        var dialog = new System.Windows.Window
        {
            Title = "Local AI Settings",
            Owner = this,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            SizeToContent = System.Windows.SizeToContent.WidthAndHeight,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            ShowInTaskbar = false
        };

        var panel = new StackPanel
        {
            Margin = new System.Windows.Thickness(14),
            Orientation = Orientation.Vertical,
            MinWidth = 480
        };

        panel.Children.Add(new TextBlock
        {
            Text = "All AI requests stay local. Endpoint host must be localhost / 127.0.0.1 / ::1.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new System.Windows.Thickness(0, 0, 0, 10)
        });

        panel.Children.Add(new TextBlock { Text = "Endpoint:" });
        var endpointTextBox = new TextBox
        {
            Text = current.Endpoint,
            Margin = new System.Windows.Thickness(0, 4, 0, 10)
        };
        panel.Children.Add(endpointTextBox);

        panel.Children.Add(new TextBlock { Text = "Model:" });
        var modelTextBox = new TextBox
        {
            Text = current.Model,
            Margin = new System.Windows.Thickness(0, 4, 0, 12)
        };
        panel.Children.Add(modelTextBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };

        var saveButton = new Button
        {
            Content = "Save",
            IsDefault = true,
            MinWidth = 84,
            Margin = new System.Windows.Thickness(0, 0, 8, 0)
        };

        var disableButton = new Button
        {
            Content = "Disable AI",
            MinWidth = 96,
            Margin = new System.Windows.Thickness(0, 0, 8, 0)
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            IsCancel = true,
            MinWidth = 84
        };

        LocalAiAppSettings? result = null;

        saveButton.Click += (_, _) =>
        {
            var endpoint = endpointTextBox.Text.Trim();
            var model = modelTextBox.Text.Trim();

            if (endpoint.Length == 0 && model.Length == 0)
            {
                result = LocalAiAppSettings.Disabled;
                dialog.DialogResult = true;
                return;
            }

            if (endpoint.Length == 0 || model.Length == 0)
            {
                System.Windows.MessageBox.Show(
                    dialog,
                    "Provide both endpoint and model (or leave both blank to disable AI).",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Information);
                return;
            }

            if (!LocalAiEndpoint.TryBuildChatCompletionsUri(endpoint, out _, out var error))
            {
                System.Windows.MessageBox.Show(
                    dialog,
                    error ?? "Invalid local endpoint.",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            result = new LocalAiAppSettings(endpoint, model);
            dialog.DialogResult = true;
        };

        disableButton.Click += (_, _) =>
        {
            result = LocalAiAppSettings.Disabled;
            dialog.DialogResult = true;
        };

        buttons.Children.Add(saveButton);
        buttons.Children.Add(disableButton);
        buttons.Children.Add(cancelButton);
        panel.Children.Add(buttons);

        dialog.Content = panel;
        dialog.Loaded += (_, _) => endpointTextBox.Focus();

        return dialog.ShowDialog() == true ? result : null;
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
            var document = MarkdownDocument.Parse(markdown);

            if (document.Tables.Count == 0)
            {
                System.Windows.MessageBox.Show(
                    this,
                    "No valid GitHub-Flavored Markdown table was found in this file.",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            var selectedIndex = PromptForTableSelection(document.Tables);
            if (selectedIndex < 0)
            {
                return;
            }

            var selectedTable = document.Tables[selectedIndex].CreateTableModel();
            LoadModel(selectedTable, dialog.FileName, isDirty: false, loadedDocument: document, selectedTableIndex: selectedIndex);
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

    private void ImportCsvTsvFromDialog()
    {
        if (!PromptToSaveUnsavedChanges())
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Import CSV/TSV",
            Filter = "Delimited files (*.csv;*.tsv;*.txt)|*.csv;*.tsv;*.txt|CSV files (*.csv)|*.csv|TSV files (*.tsv)|*.tsv|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var input = File.ReadAllText(dialog.FileName);
            if (!TryParseImportedTable(input, dialog.FileName, out var parsed))
            {
                System.Windows.MessageBox.Show(
                    this,
                    "No delimited table was detected. Expected CSV, TSV, or Markdown table text.",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            LoadModel(parsed, path: null, isDirty: true);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to import file:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private void ExportCsvToDialog()
    {
        try
        {
            CommitPendingEdit();
            var model = BuildModelFromGrid();

            var dialog = new SaveFileDialog
            {
                Title = "Export CSV",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                AddExtension = true,
                DefaultExt = ".csv",
                FileName = string.IsNullOrWhiteSpace(_currentFilePath)
                    ? "table.csv"
                    : $"{Path.GetFileNameWithoutExtension(_currentFilePath)}.csv"
            };

            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            var csv = DelimitedTableInterop.SerializeCsv(model);
            File.WriteAllText(dialog.FileName, csv);

            StatusTextBlock.Text = $"Exported CSV: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to export CSV:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private void PasteAsTableFromClipboard()
    {
        if (!PromptToSaveUnsavedChanges())
        {
            return;
        }

        try
        {
            if (!Clipboard.ContainsText())
            {
                System.Windows.MessageBox.Show(
                    this,
                    "Clipboard does not contain text.",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Information);
                return;
            }

            var input = Clipboard.GetText();
            if (!DelimitedTableInterop.TryParseClipboardTable(input, out var parsed, out var format))
            {
                System.Windows.MessageBox.Show(
                    this,
                    "Clipboard text is not a detected TSV, CSV, or Markdown table.",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
                return;
            }

            LoadModel(parsed, path: null, isDirty: true);
            StatusTextBlock.Text = $"Pasted {format} table from clipboard";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to paste table:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private void CopyAsMarkdownToClipboard()
    {
        try
        {
            CommitPendingEdit();
            var model = BuildModelFromGrid();
            var markdown = GfmTableSerializer.Serialize(model);
            Clipboard.SetText(markdown);
            StatusTextBlock.Text = "Copied table as Markdown to clipboard";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                $"Failed to copy Markdown:\n{ex.Message}",
                AppName,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }

    private static bool TryParseImportedTable(string input, string fileName, out TableModel parsed)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        return extension switch
        {
            ".tsv" => DelimitedTableInterop.TryParseDelimited(input, '\t', out parsed),
            ".csv" => DelimitedTableInterop.TryParseDelimited(input, ',', out parsed),
            _ => DelimitedTableInterop.TryParseClipboardTable(input, out parsed, out _)
        };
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
            _editSession.ReplaceCurrent(updated, recordHistory: false);

            var markdown = _loadedDocument is not null && _selectedTableIndex >= 0
                ? _loadedDocument.ReplaceTable(_selectedTableIndex, _editSession.Current)
                : GfmTableSerializer.Serialize(_editSession.Current);

            File.WriteAllText(path, markdown);

            _currentFilePath = path;
            _loadedDocument = MarkdownDocument.Parse(markdown);
            _selectedTableIndex =
                _loadedDocument.Tables.Count == 0
                    ? -1
                    : Math.Clamp(_selectedTableIndex, 0, _loadedDocument.Tables.Count - 1);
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

    private void LoadModel(
        TableModel parsed,
        string? path,
        bool isDirty = false,
        MarkdownDocument? loadedDocument = null,
        int selectedTableIndex = -1)
    {
        var normalized = CloneAndNormalize(parsed);
        _editSession.ReplaceCurrent(normalized, recordHistory: false);

        _currentFilePath = path;
        _isDirty = isDirty;

        _loadedDocument = loadedDocument;
        _selectedTableIndex = selectedTableIndex;

        ClearSortViewInternal();
        BindModelToGrid(_editSession.Current);
        UpdateUiState();
    }

    private static TableModel CloneAndNormalize(TableModel source)
    {
        var clone = source.Clone();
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

            var working = model.Clone();
            working.NormalizeInPlace();

            var columnCount = Math.Max(1, working.ColumnCount);

            var namesInUse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < columnCount; i++)
            {
                var preferred = i < working.Headers.Count && !string.IsNullOrWhiteSpace(working.Headers[i])
                    ? working.Headers[i]
                    : $"Column {i + 1}";

                var columnName = MakeUniqueColumnName(preferred, namesInUse);
                var column = _tableData.Columns.Add(columnName, typeof(string));
                column.Caption = columnName;
                column.ExtendedProperties["Alignment"] = i < working.Alignments.Count
                    ? working.Alignments[i]
                    : Alignment.None;
            }

            foreach (var row in working.Rows)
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
                var blankRow = _tableData.NewRow();
                for (var c = 0; c < columnCount; c++)
                {
                    blankRow[c] = string.Empty;
                }

                _tableData.Rows.Add(blankRow);
            }

            TableGrid.ItemsSource = _tableData.DefaultView;

            foreach (var column in TableGrid.Columns)
            {
                column.DisplayIndex = Math.Clamp(column.DisplayIndex, 0, TableGrid.Columns.Count - 1);
            }

            ApplySortViewToGrid();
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
        var orderedColumnNames = GetOrderedColumnNames();
        var columnCount = orderedColumnNames.Count;

        var headers = new List<string>(capacity: columnCount);
        var alignments = new List<Alignment>(capacity: columnCount);

        foreach (var columnName in orderedColumnNames)
        {
            var gridColumn = FindGridColumnByName(columnName);
            var header = gridColumn?.Header?.ToString();

            headers.Add(string.IsNullOrWhiteSpace(header) ? columnName : header);
            alignments.Add(GetAlignmentForColumn(columnName));
        }

        var rows = new List<List<string>>(capacity: _tableData.Rows.Count);
        foreach (DataRow row in _tableData.Rows)
        {
            var values = new List<string>(capacity: columnCount);
            foreach (var columnName in orderedColumnNames)
            {
                values.Add(row[columnName]?.ToString() ?? string.Empty);
            }

            rows.Add(values);
        }

        var model = new TableModel(headers, alignments, rows);
        model.NormalizeInPlace(columnCount);
        return model;
    }

    private List<string> GetOrderedColumnNames()
    {
        var names = new List<string>();

        foreach (var column in TableGrid.Columns.OrderBy(c => c.DisplayIndex))
        {
            var name = ResolveColumnName(column);
            if (!string.IsNullOrWhiteSpace(name) && _tableData.Columns.Contains(name))
            {
                names.Add(name);
            }
        }

        if (names.Count == 0)
        {
            names.AddRange(_tableData.Columns.Cast<DataColumn>().Select(c => c.ColumnName));
        }

        return names;
    }

    private static string? ResolveColumnName(DataGridColumn column)
    {
        if (column is DataGridBoundColumn boundColumn &&
            boundColumn.Binding is Binding binding &&
            !string.IsNullOrWhiteSpace(binding.Path?.Path))
        {
            return binding.Path.Path;
        }

        if (!string.IsNullOrWhiteSpace(column.SortMemberPath))
        {
            return column.SortMemberPath;
        }

        return column.Header?.ToString();
    }

    private DataGridColumn? FindGridColumnByName(string columnName)
    {
        return TableGrid.Columns.FirstOrDefault(
            column => string.Equals(ResolveColumnName(column), columnName, StringComparison.Ordinal));
    }

    private Alignment GetAlignmentForColumn(string columnName)
    {
        if (!_tableData.Columns.Contains(columnName))
        {
            return Alignment.None;
        }

        var value = _tableData.Columns[columnName].ExtendedProperties["Alignment"];
        return value is Alignment alignment ? alignment : Alignment.None;
    }

    private void ApplySortViewToGrid()
    {
        if (string.IsNullOrWhiteSpace(_activeSortColumnName) || !_tableData.Columns.Contains(_activeSortColumnName))
        {
            _tableData.DefaultView.Sort = string.Empty;
            return;
        }

        var escapedColumn = _activeSortColumnName.Replace("]", "]]", StringComparison.Ordinal);
        var direction = _activeSortAscending ? "ASC" : "DESC";
        _tableData.DefaultView.Sort = $"[{escapedColumn}] {direction}";
    }

    private void ClearSortViewInternal()
    {
        _activeSortColumnName = null;
        _activeSortAscending = true;
        _tableData.DefaultView.Sort = string.Empty;
    }

    private void ClearSortView()
    {
        ClearSortViewInternal();
        UpdateUiState();
    }

    private void SetSortViewOnCurrentColumn(bool ascending)
    {
        var displayIndex = GetCurrentColumnDisplayIndex();
        if (displayIndex < 0)
        {
            return;
        }

        if (!TryGetColumnNameByDisplayIndex(displayIndex, out var columnName))
        {
            return;
        }

        _activeSortColumnName = columnName;
        _activeSortAscending = ascending;
        ApplySortViewToGrid();
        UpdateUiState();
    }

    private void ApplySortViewToTable()
    {
        if (string.IsNullOrWhiteSpace(_activeSortColumnName) || _tableData.DefaultView.Count == 0)
        {
            return;
        }

        var before = BuildModelFromGrid();
        var sorted = BuildModelFromCurrentViewOrder();

        if (before.ContentEquals(sorted))
        {
            return;
        }

        _editSession.ReplaceCurrent(before, recordHistory: false);
        _editSession.ReplaceCurrent(sorted, recordHistory: true);

        ClearSortViewInternal();
        BindModelToGrid(_editSession.Current);
        MarkDirty();
    }

    private TableModel BuildModelFromCurrentViewOrder()
    {
        var orderedColumnNames = GetOrderedColumnNames();
        var columnCount = orderedColumnNames.Count;

        var headers = new List<string>(capacity: columnCount);
        var alignments = new List<Alignment>(capacity: columnCount);

        foreach (var columnName in orderedColumnNames)
        {
            var gridColumn = FindGridColumnByName(columnName);
            var header = gridColumn?.Header?.ToString();

            headers.Add(string.IsNullOrWhiteSpace(header) ? columnName : header);
            alignments.Add(GetAlignmentForColumn(columnName));
        }

        var rows = new List<List<string>>(capacity: _tableData.DefaultView.Count);
        foreach (DataRowView rowView in _tableData.DefaultView)
        {
            var values = new List<string>(capacity: columnCount);
            foreach (var columnName in orderedColumnNames)
            {
                values.Add(rowView.Row[columnName]?.ToString() ?? string.Empty);
            }

            rows.Add(values);
        }

        var model = new TableModel(headers, alignments, rows);
        model.NormalizeInPlace(columnCount);
        return model;
    }

    private void CommitPendingEdit()
    {
        TableGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        TableGrid.CommitEdit(DataGridEditingUnit.Row, true);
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
        var tableLabel = _loadedDocument is not null && _selectedTableIndex >= 0
            ? $" · Table {_selectedTableIndex + 1} of {_loadedDocument.Tables.Count}"
            : string.Empty;
        var sizeLabel = $"{_tableData.Rows.Count} rows × {_tableData.Columns.Count} columns";
        var sortLabel = !string.IsNullOrWhiteSpace(_activeSortColumnName)
            ? $" · Sort view: {_activeSortColumnName} {(_activeSortAscending ? "↑" : "↓")}"
            : string.Empty;
        var dirtyLabel = _isDirty ? " · Unsaved changes" : string.Empty;

        StatusTextBlock.Text = $"{location}{tableLabel} · {sizeLabel}{sortLabel}{dirtyLabel}";
        CommandManager.InvalidateRequerySuggested();
    }

    private void ApplyModelMutation(Action<TableEditSession> mutation)
    {
        CommitPendingEdit();

        var currentGridModel = BuildModelFromGrid();
        _editSession.ReplaceCurrent(currentGridModel, recordHistory: false);

        var before = _editSession.Current.Clone();
        mutation(_editSession);

        if (before.ContentEquals(_editSession.Current))
        {
            return;
        }

        BindModelToGrid(_editSession.Current);
        MarkDirty();
    }

    private void CommitGridChangeToHistory(TableModel before)
    {
        var after = BuildModelFromGrid();
        if (before.ContentEquals(after))
        {
            return;
        }

        _editSession.ReplaceCurrent(before, recordHistory: false);
        _editSession.ReplaceCurrent(after, recordHistory: true);
        MarkDirty();
    }

    private int GetCurrentRowIndex()
    {
        var item = TableGrid.CurrentItem;
        if (item is null && TableGrid.SelectedCells.Count > 0)
        {
            item = TableGrid.SelectedCells[0].Item;
        }

        if (item is null)
        {
            return -1;
        }

        return TableGrid.Items.IndexOf(item);
    }

    private int GetCurrentColumnDisplayIndex()
    {
        if (_contextColumnDisplayIndex >= 0)
        {
            return _contextColumnDisplayIndex;
        }

        return TableGrid.CurrentCell.Column?.DisplayIndex ?? -1;
    }

    private bool TryGetColumnNameByDisplayIndex(int displayIndex, out string columnName)
    {
        columnName = string.Empty;

        var column = TableGrid.Columns.FirstOrDefault(c => c.DisplayIndex == displayIndex);
        if (column is null)
        {
            return false;
        }

        var name = ResolveColumnName(column);
        if (string.IsNullOrWhiteSpace(name) || !_tableData.Columns.Contains(name))
        {
            return false;
        }

        columnName = name;
        return true;
    }

    private void UndoEdit()
    {
        CommitPendingEdit();
        if (!_editSession.Undo())
        {
            return;
        }

        BindModelToGrid(_editSession.Current);
        MarkDirty();
    }

    private void RedoEdit()
    {
        CommitPendingEdit();
        if (!_editSession.Redo())
        {
            return;
        }

        BindModelToGrid(_editSession.Current);
        MarkDirty();
    }

    private void InsertRowAbove()
    {
        var index = GetCurrentRowIndex();
        if (index < 0)
        {
            index = 0;
        }

        ApplyModelMutation(session => session.InsertRow(index));
    }

    private void InsertRowBelow()
    {
        var index = GetCurrentRowIndex();
        if (index < 0)
        {
            index = _tableData.Rows.Count;
        }
        else
        {
            index += 1;
        }

        ApplyModelMutation(session => session.InsertRow(index));
    }

    private void DeleteCurrentRow()
    {
        var rowIndex = GetCurrentRowIndex();
        if (rowIndex < 0 || rowIndex >= _tableData.Rows.Count)
        {
            return;
        }

        ApplyModelMutation(session => session.DeleteRow(rowIndex));
    }

    private void MoveCurrentRowUp()
    {
        var rowIndex = GetCurrentRowIndex();
        if (rowIndex <= 0)
        {
            return;
        }

        ApplyModelMutation(session => session.MoveRow(rowIndex, rowIndex - 1));
    }

    private void MoveCurrentRowDown()
    {
        var rowIndex = GetCurrentRowIndex();
        if (rowIndex < 0 || rowIndex >= _tableData.Rows.Count - 1)
        {
            return;
        }

        ApplyModelMutation(session => session.MoveRow(rowIndex, rowIndex + 1));
    }

    private void InsertColumnLeft()
    {
        var index = GetCurrentColumnDisplayIndex();
        if (index < 0)
        {
            index = 0;
        }

        ApplyModelMutation(session => session.InsertColumn(index));
    }

    private void InsertColumnRight()
    {
        var index = GetCurrentColumnDisplayIndex();
        if (index < 0)
        {
            index = _tableData.Columns.Count;
        }
        else
        {
            index += 1;
        }

        ApplyModelMutation(session => session.InsertColumn(index));
    }

    private void DeleteCurrentColumn()
    {
        var index = GetCurrentColumnDisplayIndex();
        if (index < 0)
        {
            return;
        }

        ApplyModelMutation(session => session.DeleteColumn(index));
    }

    private void MoveCurrentColumnLeft()
    {
        var index = GetCurrentColumnDisplayIndex();
        if (index <= 0)
        {
            return;
        }

        ApplyModelMutation(session => session.MoveColumn(index, index - 1));
    }

    private void MoveCurrentColumnRight()
    {
        var index = GetCurrentColumnDisplayIndex();
        if (index < 0 || index >= _tableData.Columns.Count - 1)
        {
            return;
        }

        ApplyModelMutation(session => session.MoveColumn(index, index + 1));
    }

    private void RenameCurrentColumnHeader()
    {
        var displayIndex = GetCurrentColumnDisplayIndex();
        if (displayIndex < 0)
        {
            return;
        }

        if (!TryGetColumnNameByDisplayIndex(displayIndex, out var columnName))
        {
            return;
        }

        var current = FindGridColumnByName(columnName)?.Header?.ToString() ?? columnName;
        var renamed = PromptForText("Rename Header", "Column header:", current);
        if (renamed is null)
        {
            return;
        }

        var trimmed = renamed.Trim();
        if (trimmed.Length == 0)
        {
            trimmed = "Column";
        }

        ApplyModelMutation(session => session.RenameHeader(displayIndex, trimmed));
    }

    private void SetCurrentColumnAlignment(Alignment alignment)
    {
        var displayIndex = GetCurrentColumnDisplayIndex();
        if (displayIndex < 0)
        {
            return;
        }

        ApplyModelMutation(session => session.SetAlignment(displayIndex, alignment));
    }

    private string? PromptForText(string title, string prompt, string initialValue)
    {
        var dialog = new System.Windows.Window
        {
            Title = title,
            Owner = this,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            SizeToContent = System.Windows.SizeToContent.WidthAndHeight,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            WindowStyle = System.Windows.WindowStyle.ToolWindow,
            ShowInTaskbar = false
        };

        var panel = new StackPanel
        {
            Margin = new System.Windows.Thickness(14),
            Orientation = Orientation.Vertical
        };

        panel.Children.Add(new TextBlock
        {
            Text = prompt,
            Margin = new System.Windows.Thickness(0, 0, 0, 8)
        });

        var textBox = new TextBox
        {
            MinWidth = 320,
            Text = initialValue,
            Margin = new System.Windows.Thickness(0, 0, 0, 12)
        };
        panel.Children.Add(textBox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };

        var okButton = new Button
        {
            Content = "OK",
            IsDefault = true,
            MinWidth = 84,
            Margin = new System.Windows.Thickness(0, 0, 8, 0)
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            IsCancel = true,
            MinWidth = 84
        };

        okButton.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(okButton);
        buttons.Children.Add(cancelButton);
        panel.Children.Add(buttons);

        dialog.Content = panel;

        dialog.Loaded += (_, _) =>
        {
            textBox.Focus();
            textBox.SelectAll();
        };

        return dialog.ShowDialog() == true ? textBox.Text : null;
    }

    private int PromptForTableSelection(IReadOnlyList<MarkdownTableBlock> tables)
    {
        if (tables.Count <= 1)
        {
            return tables.Count == 1 ? 0 : -1;
        }

        var dialog = new System.Windows.Window
        {
            Title = "Select Table to Edit",
            Owner = this,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            SizeToContent = System.Windows.SizeToContent.WidthAndHeight,
            ResizeMode = System.Windows.ResizeMode.CanResize,
            MinWidth = 520,
            MinHeight = 320,
            ShowInTaskbar = false
        };

        var root = new DockPanel
        {
            Margin = new System.Windows.Thickness(14)
        };

        var helpText = new TextBlock
        {
            Text = "This file contains multiple tables. Choose one to edit:",
            Margin = new System.Windows.Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(helpText, Dock.Top);
        root.Children.Add(helpText);

        var listBox = new ListBox
        {
            MinHeight = 180,
            ItemsSource = tables.Select(t => t.Preview).ToList()
        };
        listBox.SelectedIndex = 0;
        root.Children.Add(listBox);

        var previewBlock = new TextBlock
        {
            Margin = new System.Windows.Thickness(0, 8, 0, 12),
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.DimGray
        };

        void RefreshPreview()
        {
            var selected = listBox.SelectedIndex;
            if (selected < 0 || selected >= tables.Count)
            {
                previewBlock.Text = string.Empty;
                return;
            }

            var rawLines = tables[selected].RawText
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n')
                .Split('\n', StringSplitOptions.None)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Take(4)
                .ToList();

            previewBlock.Text = rawLines.Count == 0
                ? "Preview unavailable"
                : $"Preview:\n{string.Join("\n", rawLines)}";
        }

        listBox.SelectionChanged += (_, _) => RefreshPreview();
        RefreshPreview();

        DockPanel.SetDock(previewBlock, Dock.Bottom);
        root.Children.Add(previewBlock);

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };

        var openButton = new Button
        {
            Content = "Open",
            IsDefault = true,
            MinWidth = 84,
            Margin = new System.Windows.Thickness(0, 0, 8, 0)
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            IsCancel = true,
            MinWidth = 84
        };

        openButton.Click += (_, _) => dialog.DialogResult = true;
        buttonRow.Children.Add(openButton);
        buttonRow.Children.Add(cancelButton);

        DockPanel.SetDock(buttonRow, Dock.Bottom);
        root.Children.Add(buttonRow);

        dialog.Content = root;

        if (dialog.ShowDialog() != true)
        {
            return -1;
        }

        return listBox.SelectedIndex;
    }

    private sealed record FindReplaceRequest(string Find, string Replace, bool MatchCase);

    private FindReplaceRequest? PromptForFindReplace()
    {
        var dialog = new System.Windows.Window
        {
            Title = "Find / Replace",
            Owner = this,
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            SizeToContent = System.Windows.SizeToContent.WidthAndHeight,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            WindowStyle = System.Windows.WindowStyle.ToolWindow,
            ShowInTaskbar = false
        };

        var panel = new StackPanel
        {
            Margin = new System.Windows.Thickness(14),
            Orientation = Orientation.Vertical,
            MinWidth = 360
        };

        panel.Children.Add(new TextBlock { Text = "Find:" });
        var findTextBox = new TextBox
        {
            Margin = new System.Windows.Thickness(0, 4, 0, 10)
        };
        panel.Children.Add(findTextBox);

        panel.Children.Add(new TextBlock { Text = "Replace with:" });
        var replaceTextBox = new TextBox
        {
            Margin = new System.Windows.Thickness(0, 4, 0, 10)
        };
        panel.Children.Add(replaceTextBox);

        var matchCaseCheckbox = new CheckBox
        {
            Content = "Match case",
            Margin = new System.Windows.Thickness(0, 0, 0, 12)
        };
        panel.Children.Add(matchCaseCheckbox);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };

        var replaceAllButton = new Button
        {
            Content = "Replace All",
            IsDefault = true,
            MinWidth = 96,
            Margin = new System.Windows.Thickness(0, 0, 8, 0)
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            IsCancel = true,
            MinWidth = 84
        };

        replaceAllButton.Click += (_, _) =>
        {
            if (string.IsNullOrEmpty(findTextBox.Text))
            {
                System.Windows.MessageBox.Show(
                    dialog,
                    "Find text cannot be empty.",
                    AppName,
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Information);
                return;
            }

            dialog.DialogResult = true;
        };

        buttons.Children.Add(replaceAllButton);
        buttons.Children.Add(cancelButton);
        panel.Children.Add(buttons);

        dialog.Content = panel;

        dialog.Loaded += (_, _) => findTextBox.Focus();

        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        return new FindReplaceRequest(
            findTextBox.Text,
            replaceTextBox.Text,
            matchCaseCheckbox.IsChecked == true);
    }

    private void FindReplaceAllInCurrentTable()
    {
        var request = PromptForFindReplace();
        if (request is null)
        {
            return;
        }

        CommitPendingEdit();

        var before = BuildModelFromGrid();
        var updated = before.Clone();
        var comparison = request.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        var replacements = TableFindReplace.ReplaceAllCells(updated, request.Find, request.Replace, comparison);
        if (replacements == 0)
        {
            StatusTextBlock.Text = "Find/replace: no matches found";
            return;
        }

        _editSession.ReplaceCurrent(before, recordHistory: false);
        _editSession.ReplaceCurrent(updated, recordHistory: true);

        BindModelToGrid(_editSession.Current);
        MarkDirty();
        StatusTextBlock.Text = $"Replaced {replacements} occurrence(s)";
    }

    private void TableGrid_AutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (_tableData.Columns.Contains(e.PropertyName))
        {
            var column = _tableData.Columns[e.PropertyName];
            e.Column.Header = column.Caption;
        }
    }

    private void TableGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
    {
        if (_suppressDirtyTracking)
        {
            return;
        }

        _pendingCellEditSnapshot = BuildModelFromGrid();
    }

    private void TableGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit)
        {
            _pendingCellEditSnapshot = null;
            return;
        }

        var before = _pendingCellEditSnapshot;
        _pendingCellEditSnapshot = null;
        if (before is null)
        {
            return;
        }

        Dispatcher.BeginInvoke(() => CommitGridChangeToHistory(before));
    }

    private void TableGrid_ColumnReordering(object sender, DataGridColumnReorderingEventArgs e)
    {
        if (_suppressDirtyTracking)
        {
            return;
        }

        _pendingColumnReorderSnapshot = BuildModelFromGrid();
    }

    private void TableGrid_ColumnReordered(object sender, DataGridColumnEventArgs e)
    {
        var before = _pendingColumnReorderSnapshot;
        _pendingColumnReorderSnapshot = null;

        if (before is null)
        {
            return;
        }

        CommitGridChangeToHistory(before);
    }

    private void TableGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.V)
        {
            PasteAsTableFromClipboard();
            e.Handled = true;
            return;
        }

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.C)
        {
            CopyAsMarkdownToClipboard();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Control && e.Key == Key.H)
        {
            FindReplaceAllInCurrentTable();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Control && IsPlusKey(e.Key))
        {
            InsertRowBelow();
            e.Handled = true;
            return;
        }

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && IsPlusKey(e.Key))
        {
            InsertColumnRight();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Control && IsMinusKey(e.Key))
        {
            DeleteCurrentRow();
            e.Handled = true;
            return;
        }

        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && IsMinusKey(e.Key))
        {
            DeleteCurrentColumn();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.Key == Key.Up)
        {
            MoveCurrentRowUp();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.Key == Key.Down)
        {
            MoveCurrentRowDown();
            e.Handled = true;
            return;
        }

        if (e.Key != Key.Enter || modifiers != ModifierKeys.None)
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
        var nextCell = new DataGridCellInfo(nextItem, nextColumn);

        TableGrid.CurrentCell = nextCell;
        TableGrid.SelectedCells.Clear();
        TableGrid.SelectedCells.Add(nextCell);
        TableGrid.ScrollIntoView(nextItem, nextColumn);
        TableGrid.Focus();
        TableGrid.BeginEdit();
    }

    private static bool IsPlusKey(Key key)
    {
        return key is Key.OemPlus or Key.Add;
    }

    private static bool IsMinusKey(Key key)
    {
        return key is Key.OemMinus or Key.Subtract;
    }

    private void ColumnHeaderContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        _contextColumnDisplayIndex = -1;

        if (sender is ContextMenu { PlacementTarget: DataGridColumnHeader header })
        {
            _contextColumnDisplayIndex = header.Column.DisplayIndex;
        }
    }

    private void ImportCsvTsvMenuItem_Click(object sender, RoutedEventArgs e) => ImportCsvTsvFromDialog();

    private void ExportCsvMenuItem_Click(object sender, RoutedEventArgs e) => ExportCsvToDialog();

    private void PasteAsTableMenuItem_Click(object sender, RoutedEventArgs e) => PasteAsTableFromClipboard();

    private void CopyAsMarkdownMenuItem_Click(object sender, RoutedEventArgs e) => CopyAsMarkdownToClipboard();

    private void FindReplaceMenuItem_Click(object sender, RoutedEventArgs e) => FindReplaceAllInCurrentTable();

    private void LocalAiSettingsMenuItem_Click(object sender, RoutedEventArgs e) => OpenLocalAiSettingsDialog();

    private async void GenerateTableMenuItem_Click(object sender, RoutedEventArgs e) => await GenerateTableFromLocalAiAsync();

    private async void CleanColumnMenuItem_Click(object sender, RoutedEventArgs e) => await CleanCurrentColumnWithLocalAiAsync();

    private async void SuggestHeadersMenuItem_Click(object sender, RoutedEventArgs e) => await SuggestHeadersWithLocalAiAsync();

    private void InsertRowAboveMenuItem_Click(object sender, RoutedEventArgs e) => InsertRowAbove();

    private void InsertRowBelowMenuItem_Click(object sender, RoutedEventArgs e) => InsertRowBelow();

    private void DeleteRowMenuItem_Click(object sender, RoutedEventArgs e) => DeleteCurrentRow();

    private void MoveRowUpMenuItem_Click(object sender, RoutedEventArgs e) => MoveCurrentRowUp();

    private void MoveRowDownMenuItem_Click(object sender, RoutedEventArgs e) => MoveCurrentRowDown();

    private void InsertColumnLeftMenuItem_Click(object sender, RoutedEventArgs e) => InsertColumnLeft();

    private void InsertColumnRightMenuItem_Click(object sender, RoutedEventArgs e) => InsertColumnRight();

    private void DeleteColumnMenuItem_Click(object sender, RoutedEventArgs e) => DeleteCurrentColumn();

    private void MoveColumnLeftMenuItem_Click(object sender, RoutedEventArgs e) => MoveCurrentColumnLeft();

    private void MoveColumnRightMenuItem_Click(object sender, RoutedEventArgs e) => MoveCurrentColumnRight();

    private void RenameHeaderMenuItem_Click(object sender, RoutedEventArgs e) => RenameCurrentColumnHeader();

    private void AlignLeftMenuItem_Click(object sender, RoutedEventArgs e) => SetCurrentColumnAlignment(Alignment.Left);

    private void AlignCenterMenuItem_Click(object sender, RoutedEventArgs e) => SetCurrentColumnAlignment(Alignment.Center);

    private void AlignRightMenuItem_Click(object sender, RoutedEventArgs e) => SetCurrentColumnAlignment(Alignment.Right);

    private void AlignNoneMenuItem_Click(object sender, RoutedEventArgs e) => SetCurrentColumnAlignment(Alignment.None);

    private void SortViewAscendingMenuItem_Click(object sender, RoutedEventArgs e) => SetSortViewOnCurrentColumn(ascending: true);

    private void SortViewDescendingMenuItem_Click(object sender, RoutedEventArgs e) => SetSortViewOnCurrentColumn(ascending: false);

    private void ApplySortViewMenuItem_Click(object sender, RoutedEventArgs e) => ApplySortViewToTable();

    private void ClearSortViewMenuItem_Click(object sender, RoutedEventArgs e) => ClearSortView();

    private sealed record LocalAiAppSettings(string Endpoint, string Model)
    {
        public static LocalAiAppSettings Disabled { get; } = new(string.Empty, string.Empty);

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(Model);

        public LocalAiConfiguration ToCoreConfiguration() => new(Endpoint.Trim(), Model.Trim());
    }

    private sealed class LocalAiSettingsFile
    {
        public string Endpoint { get; init; } = string.Empty;

        public string Model { get; init; } = string.Empty;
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
