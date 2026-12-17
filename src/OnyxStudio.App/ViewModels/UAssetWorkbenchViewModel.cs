using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Controls;
using OnyxStudio.App.Theme;
using OnyxStudio.AppLogic;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.App.ViewModels;

/// <summary>
/// UAsset workbench view model: the UAssetGUI feature set inside Onyx Studio. It keeps the central
/// number highlighting metadata (editable, numeric, read-only) on every tree row, reloads the
/// recursive tree and JSON after every edit, and never writes the source file.
/// </summary>
public sealed class UAssetWorkbenchViewModel : ObservableObject
{
    private const int JsonPreviewLimit = 100_000;
    private const int UndoLimit = 20;

    private UAssetWorkbench? _workbench;
    private UAssetEngineOption _selectedEngine;
    private UAssetExportEntry? _selectedExport;
    private UAssetTreeRow? _selectedRow;
    private string _mappingsPath = string.Empty;
    private string _searchText = string.Empty;
    private string _editValue = string.Empty;
    private string _activeTab = "TREE";
    private string _statusText = "Open a .uasset or .uexp file to inspect it.";
    private string _lastOperationText = "Ready. Sources are opened read-only; every save writes and verifies a new copy.";
    private string _jsonDisplayText = string.Empty;
    private string _jsonSummary = "No asset open.";
    private string _treeEmptyText = "Open an asset to show its properties.";
    private bool _statusIsError;
    private bool _splitExports = true;
    private string _fullJson = string.Empty;
    private UAssetTreeNode[] _rootNodes = [];
    private readonly UAssetExpansionMemory _expansionMemory = new();
    private readonly UAssetUndoHistory<UAssetUndoSnapshot> _history = new(UndoLimit, snapshot => snapshot.Description);
    private readonly Dictionary<string, string> _mapOverrides = new(StringComparer.Ordinal);
    private UAssetDiffResult? _lastDiff;
    private string _diffFilter = string.Empty;
    private bool _diffChangedOnly;
    private string _diffSummary = "Compare the open asset with another .uasset/.uexp file to see changed values.";
    private string _tableValidationSummary = string.Empty;
    private string _usmapSummary = string.Empty;
    private bool _hideReadOnly;
    private string _tableHelpText = string.Empty;
    private string? _clipboardText;

    public UAssetWorkbenchViewModel()
    {
        EngineOptions = new ObservableCollection<UAssetEngineOption>(UAssetEngineVersions.Options);
        _selectedEngine = EngineOptions[0];
        RefreshTabVisibility();
    }

    public ObservableCollection<UAssetEngineOption> EngineOptions { get; }
    public ObservableCollection<UAssetHeaderField> HeaderFields { get; } = [];
    public ObservableCollection<UAssetNameEntry> NameMapEntries { get; } = [];
    public ObservableCollection<UAssetImportEntry> Imports { get; } = [];
    public ObservableCollection<UAssetExportEntry> Exports { get; } = [];
    public ObservableCollection<UAssetTreeRow> TreeRows { get; } = [];
    public ObservableCollection<UAssetContainerRow> ContainerRows { get; } = [];
    public ObservableCollection<string> Logs { get; } = [];
    public string PropertyKindsLine => string.Join(" · ", UAssetWorkbench.AddPropertyKinds);
    public string ReadOnlyKindsLine => "Read-only here (kept unchanged on save; use UAssetGUI or JSON): format/transform Text histories (SourceFmt, Arguments, FormatOptions), unknown/raw exports and raw property types without a structured editor. RawStruct writes hex bytes; keep the byte layout of the named struct type.";

    /// <summary>Applies UI settings from Settings (expand mode, remembered expansion, hide read-only rows).</summary>
    public void Configure(UiSettings settings)
    {
        if (settings is null)
        {
            return;
        }

        if (_workbench is not null)
        {
            _expansionMemory.SaveForAsset(AssetKey);
        }

        _expansionMemory.SetPreferences(settings.UAssetExpandOnOpen, settings.UAssetRememberExpansion);
        _hideReadOnly = settings.UAssetHideReadOnly;
        Raise(nameof(HideReadOnly));
        Raise(nameof(RememberExpansion));
        Raise(nameof(ExpandPreference));
        if (_workbench is not null)
        {
            _expansionMemory.RestoreForAsset(AssetKey);
            RefreshFromPlan(UAssetRefreshCoordinator.ForSettingsChange());
        }
    }

    public bool HideReadOnly
    {
        get => _hideReadOnly;
        set
        {
            if (Set(ref _hideReadOnly, value))
            {
                RefreshFromPlan(UAssetRefreshCoordinator.ForTreeOnly());
            }
        }
    }

    public bool RememberExpansion => _expansionMemory.Remember;
    public string ExpandPreference => UAssetExpansionMemory.ModeName(_expansionMemory.PreferenceMode);
    public string ClipboardSummary => string.IsNullOrEmpty(_clipboardText) ? "Clipboard empty" : "Entry copied (same or another asset)";

    public void SetMapOverrides(IReadOnlyDictionary<string, string> overrides)
    {
        _mapOverrides.Clear();
        if (overrides is not null)
        {
            foreach (var pair in overrides)
            {
                _mapOverrides[pair.Key] = pair.Value;
            }
        }

        Raise(nameof(MapOverridesSummary));
        Raise(nameof(MapOverridesText));
    }

    public string MapOverridesSummary => _mapOverrides.Count == 0
        ? "No map struct type overrides saved"
        : $"{_mapOverrides.Count} map struct type override(s): {string.Join(", ", _mapOverrides.Keys.OrderBy(key => key, StringComparer.Ordinal))}";

    public string MapOverridesText => UAssetWorkbench.FormatMapStructOverrides(_mapOverrides);


    public UAssetEngineOption SelectedEngine
    {
        get => _selectedEngine;
        set
        {
            if (value is not null && Set(ref _selectedEngine, value))
            {
                Raise(nameof(EngineChoiceHint));
            }
        }
    }

    public string EngineChoiceHint => _workbench is null
        ? "Used for the next OPEN / REOPEN. Auto reads the package header; choose UE 4.26 or 5.x for unversioned assets."
        : $"Open: requested {UAssetEngineVersions.Label(_workbench.RequestedEngineVersion)}, detected {UAssetEngineVersions.Label(_workbench.DetectedEngineVersion)}. Change the choice and press REOPEN to apply.";

    public string MappingsPath
    {
        get => _mappingsPath;
        set => Set(ref _mappingsPath, value ?? string.Empty);
    }

    public bool SplitExports
    {
        get => _splitExports;
        set => Set(ref _splitExports, value);
    }

    public bool HasAsset => _workbench is not null;

    public string PendingChangesSummary
    {
        get
        {
            if (_workbench is null)
            {
                return "No asset open.";
            }

            var pending = _workbench.GetPendingChanges();
            if (pending.Count == 0)
            {
                return "No pending changes since open/last save.";
            }

            var preview = string.Join("; ", pending.Take(4).Select(change => $"{change.Name}: {change.OldValue} → {change.NewValue}"));
            return $"Pending diff before save ({pending.Count}): {preview}" + (pending.Count > 4 ? " …" : string.Empty);
        }
    }
    public Visibility EmptyVisibility => HasAsset ? Visibility.Collapsed : Visibility.Visible;
    public Visibility ContentVisibility => HasAsset ? Visibility.Visible : Visibility.Collapsed;
    public Visibility HeaderTabVisibility => TabIs("HEADER") ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NamesTabVisibility => TabIs("NAMES") ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ImportsTabVisibility => TabIs("IMPORTS") ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ExportsTabVisibility => TabIs("EXPORTS") ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ContainerTabVisibility => TabIs("CONTAINER") ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ContainerListVisibility => HasAsset && ContainerRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ContainerEmptyVisibility => HasAsset && ContainerRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ReadOnlyFilterVisibility => HasAsset ? Visibility.Visible : Visibility.Collapsed;
    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;
    public bool CanPaste => !string.IsNullOrEmpty(_clipboardText);

    public string SourceFileName => _workbench?.SourceFileName ?? "No asset open";
    public string SourcePathText => _workbench?.SourceAssetPath ?? "Choose a .uasset or .uexp file.";
    public string LayoutLabel => _workbench is null
        ? "—"
        : _workbench.HasSeparateUexp
            ? $"Split (.uasset + .uexp, {_workbench.UexpBytes} bytes payload)"
            : $"Single or header-only .uasset ({_workbench.AssetBytes} bytes)";
    public string EngineLabel => _workbench is null
        ? "—"
        : $"{UAssetEngineVersions.Label(_workbench.DetectedEngineVersion)} detected  ·  requested {UAssetEngineVersions.Label(_workbench.RequestedEngineVersion)}";
    public string CountsSummary => _workbench is null
        ? "No asset loaded"
        : $"{_workbench.NameCount} names  ·  {_workbench.ImportCount} imports  ·  {_workbench.ExportCount} exports";
    public string DirtyState => _workbench is null ? "IDLE" : _workbench.IsDirty ? "UNSAVED EDITS IN MEMORY" : "SOURCE UNTOUCHED";
    public string SourceHashLine => _workbench is null ? "—" : $"SHA-256 {_workbench.SourceSha256[..16]}…  ·  source stays untouched";

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public Brush StatusBrush => StatusIsError ? StudioPalette.DangerBrush() : StudioPalette.PrimaryBrush();
    public bool StatusIsError => _statusIsError;
    public string LastOperationText
    {
        get => _lastOperationText;
        private set => Set(ref _lastOperationText, value);
    }

    public NumberTextTone StatusTone => _statusIsError ? NumberTextTone.Error : NumberTextTone.Editable;

    public UAssetExportEntry? SelectedExport
    {
        get => _selectedExport;
        set
        {
            if (Set(ref _selectedExport, value))
            {
                UpdateTableHelp();
                Raise(nameof(CanAddRow));
                Raise(nameof(AddRowVisibility));
                Raise(nameof(AddColumnVisibility));
                Raise(nameof(LinkTableVisibility));
                Raise(nameof(DataTableToolsVisibility));
                Raise(nameof(TableHelpText));
                Raise(nameof(TableHelpVisibility));
                ReloadTree(keepSelection: false);
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            var next = value ?? string.Empty;
            if (Set(ref _searchText, next))
            {
                RefreshFromPlan(UAssetRefreshCoordinator.ForTreeOnly());
            }
        }
    }

    public bool CanAddRow => string.Equals(_selectedExport?.Kind, "DataTableExport", StringComparison.Ordinal);
    public Visibility AddRowVisibility => CanAddRow ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AddColumnVisibility => CanAddRow ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LinkTableVisibility => HasAsset && string.Equals(_selectedExport?.Kind, "NormalExport", StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    public string TableHelpText => _tableHelpText;

    private void UpdateTableHelp()
    {
        _tableHelpText = string.Empty;
        if (_workbench is null || _selectedExport is not { Kind: "DataTableExport" } export)
        {
            return;
        }

        try
        {
            var shape = _workbench.GetDataTableShape(export.Index);
            var names = shape.ColumnNames.Where(name => !string.IsNullOrWhiteSpace(name)).Take(6).ToList();
            var fields = names.Count > 0
                ? $" Columns here: {string.Join(", ", names)}{(shape.ColumnCount > names.Count ? ", …" : string.Empty)}."
                : string.Empty;
            _tableHelpText = $"{StudioDescriptions.ConceptDescription("datatable")} This table has {shape.RowCount} row(s) and up to {shape.ColumnCount} column(s).{fields} Use + ROW for a new record, + COLUMN to add a field to every row, or ADD FIELD on one row.";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _tableHelpText = string.Empty;
            _ = exception;
        }
    }

    public Visibility TableHelpVisibility => string.IsNullOrEmpty(TableHelpText) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility TreeTabVisibility => TabIs("TREE") ? Visibility.Visible : Visibility.Collapsed;
    public Visibility JsonTabVisibility => TabIs("JSON") ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DiffTabVisibility => TabIs("DIFF") ? Visibility.Visible : Visibility.Collapsed;
    public ObservableCollection<UAssetDiffEntry> DiffEntries { get; } = [];
    public Visibility DiffListVisibility => DiffEntries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DiffEmptyVisibility => DiffEntries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public string DiffEmptyText => _lastDiff is null
        ? "No comparison yet. Use COMPARE WITH… to compare the open asset with another .uasset/.uexp file."
        : "No differences match the current filter.";
    public string DiffSummary
    {
        get => _diffSummary;
        private set => Set(ref _diffSummary, value);
    }

    public string DiffFilter
    {
        get => _diffFilter;
        set
        {
            if (Set(ref _diffFilter, value ?? string.Empty))
            {
                ApplyDiffView();
            }
        }
    }

    public bool DiffChangedOnly
    {
        get => _diffChangedOnly;
        set
        {
            if (Set(ref _diffChangedOnly, value))
            {
                ApplyDiffView();
            }
        }
    }

    public bool HasDiff => _lastDiff is not null;
    public string TableValidationSummary => _tableValidationSummary;
    public string UsmapSummary => _usmapSummary;

    public Visibility TreeListVisibility => HasAsset && TreeRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TreeEmptyVisibility => HasAsset && TreeRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    public string TreeEmptyText
    {
        get => _treeEmptyText;
        private set => Set(ref _treeEmptyText, value);
    }

    public UAssetTreeRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (Set(ref _selectedRow, value))
            {
                Set(ref _editValue, value?.RawValue ?? string.Empty, nameof(EditValue));
                RaiseSelectedRowState();
            }
        }
    }

    private void SetSelectedRowSilently(UAssetTreeRow? row)
    {
        _selectedRow = row;
        _editValue = row?.RawValue ?? string.Empty;
        Raise(nameof(SelectedRow));
        Raise(nameof(EditValue));
        RaiseSelectedRowState();
    }

    private void RaiseSelectedRowState()
    {
        Raise(nameof(SelectedHeader));
        Raise(nameof(SelectedPathText));
        Raise(nameof(SelectedHint));
        Raise(nameof(SelectedValueText));
        Raise(nameof(SelectedValueTone));
        Raise(nameof(CanEditSelected));
        Raise(nameof(CanAddChild));
        Raise(nameof(AddChildLabel));
        Raise(nameof(CanDuplicateSelected));
        Raise(nameof(CanDeleteSelected));
        Raise(nameof(EditNumericVisibility));
        Raise(nameof(EditTextVisibility));
        Raise(nameof(EditEnabled));
        Raise(nameof(EditHint));
        Raise(nameof(LinkTableVisibility));
    }

    public string SelectedHeader => SelectedRow is null ? "No row selected" : $"{SelectedRow.Name}  ·  {SelectedRow.Type}";
    public string SelectedPathText => SelectedRow is null ? "—" : $"path: {SelectedRow.Path}";
    public string SelectedHint
    {
        get
        {
            if (SelectedRow is null)
            {
                return "Select a property, struct field, array element, map entry or DataTable row in the middle panel. Property notes explain what a value changes in game.";
            }

            var hint = SelectedRow.Hint;
            var description = StudioDescriptions.PropertyDescription(SelectedRow.Name);
            if (string.IsNullOrWhiteSpace(description) && SelectedRow.Name is "DataTable" or "RowName")
            {
                description = StudioDescriptions.ConceptDescription("itemlink");
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                description = StudioDescriptions.TypeDescription(SelectedRow.Type);
            }

            return string.IsNullOrWhiteSpace(description) || hint.Contains(description, StringComparison.Ordinal)
                ? hint
                : $"{hint} {description}";
        }
    }
    public string SelectedValueText => SelectedRow?.Value ?? "—";
    public NumberTextTone SelectedValueTone => SelectedRow?.Editable == true ? NumberTextTone.Editable : NumberTextTone.ReadOnly;
    public bool CanEditSelected => SelectedRow?.Editable == true;
    public bool CanAddChild => SelectedRow?.CanAdd == true;
    public string AddChildLabel => SelectedRow?.AddLabel ?? "ADD CHILD";
    public bool CanDuplicateSelected => SelectedRow?.CanDuplicate == true;
    public bool CanDeleteSelected => SelectedRow?.CanDelete == true;

    public string EditValue
    {
        get => _editValue;
        set => Set(ref _editValue, value ?? string.Empty);
    }

    public bool EditEnabled => CanEditSelected;
    public Visibility EditNumericVisibility => SelectedRow?.IsNumeric == true ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EditTextVisibility => SelectedRow?.IsNumeric == true ? Visibility.Collapsed : Visibility.Visible;
    public string EditHint => SelectedRow is null
        ? "Select a row first."
        : SelectedRow.Editable
            ? $"Enter a new {SelectedRow.Type} value and press APPLY VALUE. The Source file is never overwritten."
            : "This row is read-only in Onyx Studio. It stays unchanged on save; use UAssetGUI or edit the JSON export for it.";

    public string JsonDisplayText
    {
        get => _jsonDisplayText;
        private set => Set(ref _jsonDisplayText, value);
    }

    public string JsonSummary
    {
        get => _jsonSummary;
        private set => Set(ref _jsonSummary, value);
    }

    public string SelectedStructTypeHint => TypeSuffix("Struct · ") ?? TypeSuffix("Row · ") ?? string.Empty;

    public string SelectedElementTypeHint => TypeSuffix("Array · ") ?? TypeSuffix("Set · ") ?? "IntProperty";

    public string SelectedMapKeyTypeHint => MapTypes().Key;

    public string SelectedMapValueTypeHint => MapTypes().Value;

    public async Task<bool> OpenAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            SetStatus("ERROR: choose a .uasset or .uexp file.", error: true);
            return false;
        }

        SetStatus($"Reading {Path.GetFileName(path.Trim().Trim('"'))}…", error: false);
        try
        {
            var engine = UAssetEngineVersions.Parse(SelectedEngine?.EnumName);
            var mappings = string.IsNullOrWhiteSpace(MappingsPath) ? null : MappingsPath.Trim().Trim('"');
            var overrides = new Dictionary<string, string>(_mapOverrides, StringComparer.Ordinal);
            var workbench = await Task.Run(() => UAssetWorkbench.Open(path, engine, mappings, overrides));
            Attach(workbench);
            var message = $"Opened {workbench.SourceFileName}: {workbench.ExportCount} export(s), {workbench.ImportCount} import(s), {workbench.NameCount} name(s), engine {UAssetEngineVersions.Label(workbench.DetectedEngineVersion)}.";
            LastOperationText = message;
            Log(message);
            SetStatus(message, error: false);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public Task<bool> ReopenAsync() =>
        _workbench is null ? Task.FromResult(false) : OpenAsync(_workbench.SourceAssetPath);

    private void Attach(UAssetWorkbench workbench)
    {
        if (_workbench is not null)
        {
            SaveExpansionMemory();
        }

        _workbench = workbench;
        _history.Clear();
        _activeTab = "TREE";
        _lastDiff = null;
        DiffEntries.Clear();
        DiffSummary = "Compare the open asset with another .uasset/.uexp file to see changed values.";
        _tableValidationSummary = string.Empty;
        FillCollectionsFromWorkbench();
        _expansionMemory.RestoreForAsset(AssetKey);
        _fullJson = string.Empty;
        SetSelectedRowSilently(null);
        Raise(nameof(SelectedExport));
        RefreshFromPlan(UAssetRefreshCoordinator.ForOpen());
    }

    private void FillCollectionsFromWorkbench()
    {
        if (_workbench is null)
        {
            return;
        }

        var exportIndex = _selectedExport?.Index;
        HeaderFields.Clear();
        NameMapEntries.Clear();
        Imports.Clear();
        Exports.Clear();
        foreach (var field in _workbench.ReadHeaderFields())
        {
            HeaderFields.Add(field);
        }

        foreach (var entry in _workbench.ReadNameMap())
        {
            NameMapEntries.Add(entry);
        }

        foreach (var entry in _workbench.ReadImports())
        {
            Imports.Add(entry);
        }

        foreach (var entry in _workbench.ReadExports())
        {
            Exports.Add(entry);
        }

        _selectedExport = Exports.FirstOrDefault(entry => entry.Index == exportIndex) ?? Exports.FirstOrDefault();
    }

    private string? AssetKey => _workbench is null ? null : _workbench.SourceAssetPath;

    private void SaveExpansionMemory() => _expansionMemory.SaveForAsset(AssetKey);

    private void ReloadContainer()
    {
        ContainerRows.Clear();
        if (_workbench is not null)
        {
            try
            {
                foreach (var row in _workbench.BuildContainerTree())
                {
                    ContainerRows.Add(row);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _ = exception;
            }
        }

        Raise(nameof(ContainerListVisibility));
        Raise(nameof(ContainerEmptyVisibility));
    }

    private void RaiseUndoState()
    {
        Raise(nameof(CanUndo));
        Raise(nameof(CanRedo));
        Raise(nameof(CanPaste));
        Raise(nameof(ClipboardSummary));
    }

    private void RaiseAssetState()
    {
        Raise(nameof(HasAsset));
        Raise(nameof(EmptyVisibility));
        Raise(nameof(ContentVisibility));
        Raise(nameof(SourceFileName));
        Raise(nameof(SourcePathText));
        Raise(nameof(LayoutLabel));
        Raise(nameof(EngineLabel));
        Raise(nameof(CountsSummary));
        Raise(nameof(DirtyState));
        Raise(nameof(SourceHashLine));
        Raise(nameof(EngineChoiceHint));
        Raise(nameof(TreeListVisibility));
        Raise(nameof(TreeEmptyVisibility));
        Raise(nameof(StatusBrush));
        Raise(nameof(StatusIsError));
        Raise(nameof(CanAddRow));
        Raise(nameof(AddRowVisibility));
        Raise(nameof(AddColumnVisibility));
        Raise(nameof(LinkTableVisibility));
        Raise(nameof(TableHelpText));
        Raise(nameof(TableHelpVisibility));
        Raise(nameof(DataTableToolsVisibility));
        Raise(nameof(ContainerListVisibility));
        Raise(nameof(ContainerEmptyVisibility));
        Raise(nameof(ReadOnlyFilterVisibility));
        Raise(nameof(CanUndo));
        Raise(nameof(CanRedo));
        Raise(nameof(CanPaste));
        Raise(nameof(ClipboardSummary));
    }

    public void SelectTab(string tab)
    {
        _activeTab = (tab ?? string.Empty).Trim().ToUpperInvariant();
        RefreshTabVisibility();
    }

    public bool IsTabActive(string tab) => TabIs((tab ?? string.Empty).Trim().ToUpperInvariant());

    private bool TabIs(string tab) => string.Equals(_activeTab, tab, StringComparison.OrdinalIgnoreCase);

    private void RefreshTabVisibility()
    {
        Raise(nameof(TreeTabVisibility));
        Raise(nameof(DiffTabVisibility));
        Raise(nameof(JsonTabVisibility));
        Raise(nameof(HeaderTabVisibility));
        Raise(nameof(NamesTabVisibility));
        Raise(nameof(ImportsTabVisibility));
        Raise(nameof(ExportsTabVisibility));
        Raise(nameof(ContainerTabVisibility));
        Raise(nameof(DiffTabVisibility));
    }

    private void ReloadTree(bool keepSelection)
    {
        var previousPath = keepSelection ? SelectedRow?.Path : null;
        var rows = new List<UAssetTreeRow>();
        var filter = SearchText.Trim();
        var filterActive = filter.Length > 0;

        if (_workbench is not null && _selectedExport is not null)
        {
            var exportIndex = _selectedExport.Index;
            _rootNodes = _workbench.BuildExportTree(exportIndex, filterActive ? filter : null, HideReadOnly).ToArray();
            _expansionMemory.ApplyFilterExpansion(filterActive);
            if (filterActive)
            {
                foreach (var (node, depth) in UAssetTreeFilter.FlattenWithDepth(_rootNodes))
                {
                    var hasChildren = node.Children.Count > 0;
                    var expanded = _expansionMemory.IsRowExpanded(exportIndex, node.Path, depth, hasChildren, filterActive: true);
                    rows.Add(new UAssetTreeRow(node, exportIndex, depth, hasChildren, hasChildren && expanded));
                }
            }
            else
            {
                void Walk(UAssetTreeNode node, int depth)
                {
                    var hasChildren = node.Children.Count > 0;
                    var expanded = _expansionMemory.IsRowExpanded(exportIndex, node.Path, depth, hasChildren, filterActive: false);
                    rows.Add(new UAssetTreeRow(node, exportIndex, depth, hasChildren, hasChildren && expanded));
                    if (hasChildren && expanded)
                    {
                        foreach (var child in node.Children)
                        {
                            Walk(child, depth + 1);
                        }
                    }
                }

                foreach (var root in _rootNodes)
                {
                    Walk(root, 0);
                }
            }
        }

        TreeRows.Clear();
        foreach (var row in rows)
        {
            TreeRows.Add(row);
        }

        UAssetTreeRow? nextSelection = null;
        if (previousPath is not null)
        {
            nextSelection = UAssetSelectionLogic.FindRow(TreeRows, _selectedExport?.Index ?? 0, previousPath, row => row.ExportIndex, row => row.Path);
        }

        SetSelectedRowSilently(nextSelection);
        TreeEmptyText = _workbench is null
            ? "Open an asset to show its properties."
            : filterActive
                ? $"No rows match \"{filter}\" in export {_selectedExport?.Index}."
                : _selectedExport is null
                    ? "Select an export."
                    : "This export has no structured property rows. Raw exports are shown in the export list and JSON.";
        Raise(nameof(TreeListVisibility));
        Raise(nameof(TreeEmptyVisibility));
    }

    public void ToggleRow(UAssetTreeRow? row)
    {
        if (row is null || !_expansionMemory.ToggleRow(row.ExportIndex, row.Path, row.IsExpanded, row.HasChildren, !string.IsNullOrWhiteSpace(SearchText)))
        {
            return;
        }

        SaveExpansionMemory();
        RefreshFromPlan(UAssetRefreshCoordinator.ForTreeOnly());
    }

    public void ExpandAll()
    {
        _expansionMemory.ExpandAll();
        SaveExpansionMemory();
        RefreshFromPlan(UAssetRefreshCoordinator.ForTreeOnly());
    }

    public void CollapseAll()
    {
        _expansionMemory.CollapseAll();
        SaveExpansionMemory();
        RefreshFromPlan(UAssetRefreshCoordinator.ForTreeOnly());
    }

    public void RefreshView()
    {
        RefreshFromPlan(UAssetRefreshCoordinator.ForViewRefresh());
        ReportInfo("View refreshed from the in-memory asset.");
    }

    private void ReloadJson()
    {
        if (_workbench is null)
        {
            _fullJson = string.Empty;
            JsonDisplayText = string.Empty;
            JsonSummary = "No asset open.";
            return;
        }

        try
        {
            _fullJson = _workbench.GetJson(formatted: true);
            JsonDisplayText = _fullJson.Length <= JsonPreviewLimit
                ? _fullJson
                : _fullJson[..JsonPreviewLimit] + $"\n\n… preview truncated ({_fullJson.Length - JsonPreviewLimit} more characters). Use COPY JSON or EXPORT JSON for the full document.";
            JsonSummary = $"{_fullJson.Length} characters  ·  {_workbench.ExportCount} export(s)  ·  UAssetAPI JSON (UAssetGUI export/import compatible)";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _fullJson = string.Empty;
            JsonDisplayText = $"JSON error: {exception.Message}";
            JsonSummary = "JSON serialization failed.";
        }
    }

    public string GetJsonForClipboard() => _fullJson;

    public void ReportInfo(string message)
    {
        LastOperationText = message;
        Log(message);
        SetStatus(message, error: false);
    }

    // ----------------------------------------------------------------- edits

    public bool ApplyEditValue()
    {
        if (_workbench is null || SelectedRow is null)
        {
            return false;
        }

        var row = SelectedRow;
        var workbench = _workbench;
        return RunMutation(
            () => workbench.SetValue(row.ExportIndex, row.Path, EditValue),
            captureSnapshot: () => workbench.CaptureEditUndoSnapshot(row.ExportIndex, row.Path, string.Empty));
    }

    public bool AddProperty(string name, string kind, string? value, string? structType)
    {
        if (_workbench is null || _selectedExport is null)
        {
            return false;
        }

        var exportIndex = _selectedExport.Index;
        return RunMutation(() => _workbench.AddProperty(exportIndex, name, kind, value, structType));
    }

    public bool AddStructField(string name, string kind, string? value, string? structType)
    {
        if (_workbench is null || SelectedRow is null)
        {
            return false;
        }

        var row = SelectedRow;
        return RunMutation(() => _workbench.AddStructField(row.ExportIndex, row.Path, name, kind, value, structType));
    }

    public bool AddArrayElement(string? value, string? structType)
    {
        if (_workbench is null || SelectedRow is null)
        {
            return false;
        }

        var row = SelectedRow;
        return RunMutation(() => _workbench.AddArrayElement(row.ExportIndex, row.Path, value, structType));
    }

    public bool AddMapEntry(string? keyValue, string? valueValue, string? keyType, string? valueType, string? keyStructType, string? valueStructType)
    {
        if (_workbench is null || SelectedRow is null)
        {
            return false;
        }

        var row = SelectedRow;
        return RunMutation(() => _workbench.AddMapEntry(row.ExportIndex, row.Path, keyValue, valueValue, keyType, valueType, keyStructType, valueStructType));
    }

    public bool AddTableRow(string rowName, bool copySelectedFields)
    {
        if (_workbench is null || _selectedExport is null)
        {
            return false;
        }

        var exportIndex = _selectedExport.Index;
        var copyFrom = copySelectedFields && SelectedRow is { Node.ValueKind: UAssetValueKinds.Row } ? SelectedRow.Path : null;
        return RunMutation(() => _workbench.AddTableRow(exportIndex, rowName, copyFrom));
    }

    public bool AddTableColumn(string name, string kind, string? value, string? structType)
    {
        if (_workbench is null || _selectedExport is null)
        {
            return false;
        }

        var exportIndex = _selectedExport.Index;
        return RunMutation(() => _workbench.AddTableColumn(exportIndex, name, kind, value, structType));
    }

    public IReadOnlyList<string> GetTableRowHandleNames()
    {
        if (_workbench is null || _selectedExport is null)
        {
            return [];
        }

        return _workbench.BuildExportTree(_selectedExport.Index)
            .Where(node => node.Type == "Struct · DataTableRowHandle")
            .Select(node => node.Name)
            .ToList();
    }

    public bool LinkDataTableRow(string tablePath, string rowName, string? handleName, string? packagePath, bool forceNewHandle = false)
    {
        if (_workbench is null || _selectedExport is null)
        {
            return false;
        }

        var exportIndex = _selectedExport.Index;
        return RunMutation(() => _workbench.LinkDataTableRow(exportIndex, tablePath, rowName, handleName, packagePath, forceNewHandle));
    }

    public async Task<bool> CreateDataTableAsync(string outputPath, string tableName, string rowStructName, string firstRowName, bool splitExports, bool overwrite = false, IReadOnlyList<DataTableColumnTemplate>? columns = null)
    {
        try
        {
            SetStatus($"Creating DataTable {Path.GetFileName(outputPath)}…", error: false);
            var result = await Task.Run(() => UAssetWorkbench.CreateDataTable(outputPath, tableName, rowStructName, firstRowName, splitExports, overwrite, columns));
            LastOperationText = result.Summary;
            Log(result.Summary);
            var opened = await OpenAsync(result.OutputAssetPath);
            if (opened)
            {
                ReportInfo(result.Summary);
            }

            return opened;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public bool DuplicateSelected()
    {
        if (_workbench is null || SelectedRow is null)
        {
            return false;
        }

        var row = SelectedRow;
        return RunMutation(() => _workbench.DuplicateNode(row.ExportIndex, row.Path));
    }

    public bool DeleteSelected()
    {
        if (_workbench is null || SelectedRow is null)
        {
            return false;
        }

        var row = SelectedRow;
        return RunMutation(() => _workbench.DeleteNode(row.ExportIndex, row.Path), selectFromMessage: false);
    }

    private bool RunMutation(Func<string> action, bool selectFromMessage = true, Func<UAssetUndoSnapshot>? captureSnapshot = null)
    {
        if (_workbench is null)
        {
            return false;
        }

        var previousExport = SelectedRow?.ExportIndex ?? _selectedExport?.Index ?? 0;
        var previousPath = SelectedRow?.Path;
        UAssetUndoSnapshot? snapshot = null;
        try
        {
            snapshot = captureSnapshot is not null ? captureSnapshot() : _workbench.CaptureUndoSnapshot(string.Empty);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log($"NOTE: undo snapshot could not be created ({exception.Message}); this edit cannot be undone.");
        }

        try
        {
            var message = action();
            if (snapshot is not null)
            {
                _history.PushEdit(snapshot with { Description = message });
            }

            RefreshAfterStateChange();
            UAssetTreeRow? next = null;
            if (selectFromMessage)
            {
                var path = UAssetSelectionLogic.ResolveNextSelectionPath(message, previousPath);
                next = UAssetSelectionLogic.FindRow(TreeRows, previousExport, path, row => row.ExportIndex, row => row.Path);
            }

            if (next is not null)
            {
                SelectedRow = next;
            }

            Raise(nameof(DirtyState));
            Raise(nameof(CountsSummary));
            Raise(nameof(TableHelpText));
            Raise(nameof(TableHelpVisibility));
            RaiseUndoState();
            LastOperationText = message;
            Log(message);
            SetStatus(message, error: false);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    private void RefreshNameMapOnly()
    {
        if (_workbench is null)
        {
            return;
        }

        NameMapEntries.Clear();
        foreach (var entry in _workbench.ReadNameMap())
        {
            NameMapEntries.Add(entry);
        }

        Raise(nameof(CountsSummary));
    }

    private void RefreshAfterStateChange()
    {
        RefreshFromPlan(UAssetRefreshCoordinator.ForMutation());
    }

    /// <summary>Single refresh path for every view-model action; the coordinator decides what to reload.</summary>
    private void RefreshFromPlan(UAssetRefreshPlan plan)
    {
        if (_workbench is null)
        {
            Raise(nameof(PendingChangesSummary));
            return;
        }

        Raise(nameof(PendingChangesSummary));

        if (plan.Includes(UAssetRefreshCoordinator.Collections))
        {
            FillCollectionsFromWorkbench();
        }

        if (plan.Includes(UAssetRefreshPart.SelectedExport))
        {
            Raise(nameof(SelectedExport));
        }

        if (plan.Includes(UAssetRefreshPart.TableHelp))
        {
            UpdateTableHelp();
        }

        if (plan.Includes(UAssetRefreshPart.Tree))
        {
            ReloadTree(plan.KeepSelection);
        }

        if (plan.Includes(UAssetRefreshPart.Json))
        {
            ReloadJson();
        }

        if (plan.Includes(UAssetRefreshPart.Container))
        {
            ReloadContainer();
        }

        if (plan.Includes(UAssetRefreshPart.TableHelp))
        {
            Raise(nameof(TableHelpText));
            Raise(nameof(TableHelpVisibility));
            Raise(nameof(DataTableToolsVisibility));
            Raise(nameof(CanAddRow));
            Raise(nameof(AddRowVisibility));
            Raise(nameof(AddColumnVisibility));
        }

        if (plan.Includes(UAssetRefreshPart.AssetState))
        {
            RaiseAssetState();
        }

        if (plan.Includes(UAssetRefreshPart.UndoState))
        {
            RaiseUndoState();
        }

        if (plan.Includes(UAssetRefreshPart.Tabs))
        {
            RefreshTabVisibility();
        }
    }

    // ----------------------------------------------------------------- undo / redo / clipboard / references

    public bool Undo()
    {
        if (_workbench is null)
        {
            SetStatus("ERROR: no asset open. Open a .uasset or .uexp file first.", error: true);
            return false;
        }

        if (!_history.TryBeginUndo(out var target))
        {
            SetStatus("Nothing to undo. Make an edit first; undo history keeps up to 20 edits per open asset.", error: true);
            return false;
        }

        try
        {
            var current = _workbench.CaptureUndoSnapshot(target.Description);
            var message = _workbench.RestoreUndoSnapshot(target);
            _history.CompleteUndo(current);
            RefreshFromPlan(UAssetRefreshCoordinator.ForUndoRedo());
            var label = _history.Label(target);
            var text = $"Undid: {label}. {message}";
            LastOperationText = text;
            Log(text);
            SetStatus(text, error: false);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _history.CancelUndo(target);
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public bool Redo()
    {
        if (_workbench is null)
        {
            SetStatus("ERROR: no asset open. Open a .uasset or .uexp file first.", error: true);
            return false;
        }

        if (!_history.TryBeginRedo(out var target))
        {
            SetStatus("Nothing to redo. Several edits were undone; press REDO to restore the next one (a new edit clears redo).", error: true);
            return false;
        }

        try
        {
            var current = _workbench.CaptureUndoSnapshot(target.Description);
            var message = _workbench.RestoreUndoSnapshot(target);
            _history.CompleteRedo(current);
            RefreshFromPlan(UAssetRefreshCoordinator.ForUndoRedo());
            var label = _history.Label(target);
            var text = $"Redid: {label}. {message}";
            LastOperationText = text;
            Log(text);
            SetStatus(text, error: false);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _history.CancelRedo(target);
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public bool CopySelectedNode()
    {
        if (_workbench is null || SelectedRow is null)
        {
            SetStatus("ERROR: select a property, DataTable row, struct field, array/set element or map entry to copy.", error: true);
            return false;
        }

        var row = SelectedRow;
        try
        {
            var payload = _workbench.CopyNodeToClipboard(row.ExportIndex, row.Path);
            _clipboardText = UAssetWorkbench.SerializeClipboard(payload);
            RaiseUndoState();
            var message = $"Copied {payload.Summary} from {payload.SourcePath} ({_clipboardText.Length} characters). Open another asset or select a target container and press PASTE.";
            LastOperationText = message;
            Log(message);
            SetStatus(message, error: false);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public string ClipboardText => _clipboardText ?? string.Empty;

    public bool PasteClipboard(string? clipboardText = null)
    {
        if (_workbench is null || _selectedExport is null)
        {
            SetStatus("ERROR: open an asset before pasting.", error: true);
            return false;
        }

        var text = !string.IsNullOrWhiteSpace(clipboardText) ? clipboardText : _clipboardText;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetStatus("ERROR: the asset clipboard is empty. Select a property, DataTable row, element or map entry in any asset and press COPY.", error: true);
            return false;
        }

        UAssetClipboardPayload payload;
        try
        {
            payload = UAssetWorkbench.ParseClipboard(text);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }

        if (clipboardText is not null)
        {
            _clipboardText = clipboardText;
            RaiseUndoState();
        }

        var exportIndex = SelectedRow?.ExportIndex ?? _selectedExport.Index;
        var target = UAssetSelectionLogic.ResolveClipboardTarget(
            exportIndex,
            SelectedRow?.Path,
            SelectedRow?.Node.ValueKind,
            payload,
            hasAsset: _workbench is not null);
        if (!target.IsValid)
        {
            LastOperationText = $"ERROR: {target.Error}";
            Log($"ERROR: {target.Error}");
            SetStatus($"ERROR: {target.Error}", error: true);
            return false;
        }

        return RunMutation(() => _workbench.PasteClipboard(exportIndex, target.TargetPath, payload));
    }

    public bool ReplaceReferences(string oldName, string newName)
    {
        if (_workbench is null)
        {
            SetStatus("ERROR: no asset open. Open a .uasset or .uexp file first.", error: true);
            return false;
        }

        UAssetUndoSnapshot? snapshot = null;
        try
        {
            snapshot = _workbench.CaptureUndoSnapshot(string.Empty);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log($"NOTE: undo snapshot could not be created ({exception.Message}); this edit cannot be undone.");
        }

        try
        {
            var result = _workbench.ReplaceAllReferences(oldName, newName);
            if (result.ReplacedCount > 0)
            {
                if (snapshot is not null)
                {
                    _history.PushEdit(snapshot with { Description = result.Summary });
                }

                RefreshAfterStateChange();
                Raise(nameof(DirtyState));
                Raise(nameof(TableHelpText));
                Raise(nameof(TableHelpVisibility));
                RaiseUndoState();
            }

            LastOperationText = result.Summary;
            Log(result.Summary);
            SetStatus(result.Summary, error: false);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    // ----------------------------------------------------------------- bulk DataTable, diff, batch and .usmap tools

    public bool CanUseDataTableTools => _workbench is not null && _selectedExport is { Kind: "DataTableExport" };
    public Visibility DataTableToolsVisibility => CanUseDataTableTools ? Visibility.Visible : Visibility.Collapsed;
    public ObservableCollection<UAssetDataTableIssue> TableValidationIssues { get; } = [];

    private bool ReportFailure(Exception exception)
    {
        LastOperationText = $"ERROR: {exception.Message}";
        Log($"ERROR: {exception.Message}");
        SetStatus($"ERROR: {exception.Message}", error: true);
        return false;
    }

    private bool RunTableMutation(Func<UAssetWorkbench, int, string> action)
    {
        if (!CanUseDataTableTools || _workbench is null || _selectedExport is null)
        {
            SetStatus("ERROR: select a DataTable export in the EXPORTS list first.", error: true);
            return false;
        }

        var exportIndex = _selectedExport.Index;
        var workbench = _workbench;
        return RunMutation(() => action(workbench, exportIndex));
    }

    public async Task<bool> ExportTableCsvAsync(string outputPath, bool overwrite = false)
    {
        if (!CanUseDataTableTools || _workbench is null || _selectedExport is null)
        {
            SetStatus("ERROR: select a DataTable export in the EXPORTS list first.", error: true);
            return false;
        }

        try
        {
            var exportIndex = _selectedExport.Index;
            var workbench = _workbench;
            var result = await Task.Run(() => workbench.ExportDataTableCsv(exportIndex, outputPath, overwrite));
            ReportInfo(result.Summary);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return ReportFailure(exception);
        }
    }

    public async Task<bool> ExportTableJsonAsync(string outputPath, bool overwrite = false)
    {
        if (!CanUseDataTableTools || _workbench is null || _selectedExport is null)
        {
            SetStatus("ERROR: select a DataTable export in the EXPORTS list first.", error: true);
            return false;
        }

        try
        {
            var exportIndex = _selectedExport.Index;
            var workbench = _workbench;
            var result = await Task.Run(() => workbench.ExportDataTableJson(exportIndex, outputPath, overwrite));
            ReportInfo(result.Summary);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return ReportFailure(exception);
        }
    }

    public bool ImportTableCsvFile(string inputPath, bool addColumns = false, bool createRows = false)
    {
        var options = new UAssetDataTableImportOptions(addColumns, createRows);
        return RunTableMutation((workbench, index) => workbench.ImportDataTableCsvFile(index, inputPath, options).Summary);
    }

    public bool ImportTableJsonFile(string inputPath, bool addColumns = false, bool createRows = false)
    {
        var options = new UAssetDataTableImportOptions(addColumns, createRows);
        return RunTableMutation((workbench, index) => workbench.ImportDataTableJsonFile(index, inputPath, options).Summary);
    }

    public bool ValidateTable()
    {
        if (!CanUseDataTableTools || _workbench is null || _selectedExport is null)
        {
            SetStatus("ERROR: select a DataTable export in the EXPORTS list first.", error: true);
            return false;
        }

        try
        {
            var result = _workbench.ValidateDataTable(_selectedExport.Index);
            _tableValidationSummary = result.Summary;
            TableValidationIssues.Clear();
            foreach (var issue in result.Issues)
            {
                TableValidationIssues.Add(issue);
                Log($"{(string.Equals(issue.Severity, "Error", StringComparison.OrdinalIgnoreCase) ? "ERROR" : "WARN")}: {issue.Message}");
            }

            Raise(nameof(TableValidationSummary));
            LastOperationText = result.Summary;
            Log(result.Summary);
            SetStatus(result.Summary, error: !result.IsValid);
            return result.IsValid;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return ReportFailure(exception);
        }
    }

    public bool RenameTableColumn(string oldName, string newName) =>
        RunTableMutation((workbench, index) => workbench.RenameDataTableColumn(index, oldName, newName));

    public bool DeleteTableColumn(string name) =>
        RunTableMutation((workbench, index) => workbench.DeleteDataTableColumn(index, name));

    public bool RenameTableRow(string oldRowName, string newRowName) =>
        RunTableMutation((workbench, index) => workbench.RenameDataTableRow(index, oldRowName, newRowName));

    public bool DuplicateTableRow(string rowName, string? newRowName = null) =>
        RunTableMutation((workbench, index) => workbench.DuplicateDataTableRow(index, rowName, newRowName));

    public async Task<bool> CompareWithAsync(string otherPath, bool changedOnly = false, string? filter = null)
    {
        if (_workbench is null)
        {
            SetStatus("ERROR: open an asset before comparing it with another asset.", error: true);
            return false;
        }

        if (string.IsNullOrWhiteSpace(otherPath))
        {
            SetStatus("ERROR: choose the right-hand .uasset/.uexp file for the comparison.", error: true);
            return false;
        }

        try
        {
            SetStatus($"Comparing with {Path.GetFileName(otherPath.Trim().Trim('"'))}…", error: false);
            var left = _workbench;
            var engine = UAssetEngineVersions.Parse(SelectedEngine?.EnumName);
            var mappings = string.IsNullOrWhiteSpace(MappingsPath) ? null : MappingsPath.Trim().Trim('"');
            var overrides = new Dictionary<string, string>(_mapOverrides, StringComparer.Ordinal);
            var result = await Task.Run(() =>
            {
                var right = UAssetWorkbench.Open(otherPath, engine, mappings, overrides);
                return left.CompareWith(right);
            });
            _lastDiff = result;
            _diffChangedOnly = changedOnly;
            _diffFilter = filter ?? string.Empty;
            Raise(nameof(DiffChangedOnly));
            Raise(nameof(DiffFilter));
            Raise(nameof(HasDiff));
            ApplyDiffView();
            SelectTab("DIFF");
            ReportInfo(result.Summary);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return ReportFailure(exception);
        }
    }

    public void ClearDiff()
    {
        _lastDiff = null;
        _diffFilter = string.Empty;
        Raise(nameof(DiffFilter));
        Raise(nameof(HasDiff));
        ApplyDiffView();
        DiffSummary = "Compare the open asset with another .uasset/.uexp file to see changed values.";
    }

    private void ApplyDiffView()
    {
        IReadOnlyList<UAssetDiffEntry> source = _lastDiff?.Entries ?? Array.Empty<UAssetDiffEntry>();
        var visible = UAssetTreeFilter.FilterEntries(
            source,
            _diffFilter,
            entry => $"{entry.DisplayPath} {entry.Group} {entry.Name} {entry.Type} {entry.LeftValue} {entry.RightValue} {entry.ChangeLabel} {entry.Summary}",
            entry => entry.IsChanged,
            _diffChangedOnly);
        DiffEntries.Clear();
        foreach (var entry in visible)
        {
            DiffEntries.Add(entry);
        }

        if (_lastDiff is not null)
        {
            var filterNote = string.IsNullOrWhiteSpace(_diffFilter) ? string.Empty : $"  ·  filter: '{_diffFilter.Trim()}'";
            var changedNote = _diffChangedOnly ? "  ·  only changed" : string.Empty;
            DiffSummary = $"{_lastDiff.Summary} Showing {visible.Count} of {source.Count} entries{changedNote}{filterNote}.";
        }

        Raise(nameof(DiffListVisibility));
        Raise(nameof(DiffEmptyVisibility));
        Raise(nameof(DiffEmptyText));
    }

    public async Task<UAssetBatchReplaceResult?> ReplaceReferencesInFolderAsync(
        string folder,
        string oldName,
        string newName,
        string outputFolder,
        bool recursive,
        bool overwrite)
    {
        try
        {
            SetStatus($"Replacing '{oldName}' with '{newName}' in {Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))}…", error: false);
            var engine = UAssetEngineVersions.Parse(SelectedEngine?.EnumName);
            var mappings = string.IsNullOrWhiteSpace(MappingsPath) ? null : MappingsPath.Trim().Trim('"');
            var overrides = new Dictionary<string, string>(_mapOverrides, StringComparer.Ordinal);
            var options = new UAssetBatchReplaceOptions
            {
                EngineVersion = engine,
                MappingsPath = mappings,
                MapStructTypeOverrides = overrides,
                Recursive = recursive,
                Overwrite = overwrite,
            };
            var result = await Task.Run(() => UAssetDiffService.ReplaceReferencesInFolder(folder, oldName, newName, outputFolder, options));
            foreach (var item in result.FailedItems)
            {
                Log($"ERROR: {item.RelativePath}: {item.Message}");
            }

            var message = result.Summary;
            LastOperationText = message;
            Log(message);
            SetStatus(message, error: result.FailedCount > 0);
            return result;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportFailure(exception);
            return null;
        }
    }

    public async Task<UsmapComparisonResult?> CompareUsmapAsync(string leftPath, string rightPath)
    {
        try
        {
            SetStatus("Comparing .usmap mappings…", error: false);
            var result = await Task.Run(() => UsmapTools.Compare(leftPath, rightPath));
            _usmapSummary = result.Summary;
            Raise(nameof(UsmapSummary));
            ReportInfo(result.Summary);
            return result;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportFailure(exception);
            return null;
        }
    }

    public async Task<UsmapAssetCheckResult?> CheckUsmapAgainstAssetAsync(string mappingsPath, string? assetPath = null)
    {
        var target = string.IsNullOrWhiteSpace(assetPath) ? _workbench?.SourceAssetPath : assetPath;
        if (string.IsNullOrWhiteSpace(target))
        {
            SetStatus("ERROR: open an asset or choose an asset file to check against the .usmap mappings.", error: true);
            return null;
        }

        try
        {
            SetStatus("Checking .usmap mappings against the asset header…", error: false);
            var engine = UAssetEngineVersions.Parse(SelectedEngine?.EnumName);
            var result = await Task.Run(() => UsmapTools.CheckAsset(mappingsPath, target, engine));
            _usmapSummary = result.Summary;
            Raise(nameof(UsmapSummary));
            foreach (var issue in result.Issues)
            {
                Log($"USMAP: {issue}");
            }

            LastOperationText = result.Summary;
            Log(result.Summary);
            SetStatus(result.Summary, error: !result.Compatible);
            return result;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportFailure(exception);
            return null;
        }
    }

    // ----------------------------------------------------------------- file actions

    public async Task<bool> SaveBinaryAsync(string outputPath, bool splitExports, bool overwrite = true)
    {
        if (_workbench is null)
        {
            SetStatus("ERROR: no asset open.", error: true);
            return false;
        }

        var workbench = _workbench;
        SetStatus($"Saving {Path.GetFileName(outputPath)}…", error: false);
        try
        {
            var result = await Task.Run(() => workbench.SaveBinary(outputPath, splitExports, overwrite));
            LastOperationText = result.Summary;
            Log(result.Summary);
            SetStatus(result.Summary, error: false);
            RefreshFromPlan(UAssetRefreshCoordinator.ForSave());
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public async Task<bool> ExportJsonAsync(string outputPath, bool formatted = true)
    {
        if (_workbench is null)
        {
            SetStatus("ERROR: no asset open.", error: true);
            return false;
        }

        var workbench = _workbench;
        try
        {
            var result = await Task.Run(() => workbench.ExportJson(outputPath, formatted));
            LastOperationText = result.Summary;
            Log(result.Summary);
            SetStatus(result.Summary, error: false);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public async Task<bool> ImportJsonAsync(string jsonPath, string outputPath, bool splitExports, bool overwrite = true)
    {
        try
        {
            SetStatus($"Importing {Path.GetFileName(jsonPath)}…", error: false);
            var result = await Task.Run(() => UAssetWorkbench.ImportJson(jsonPath, outputPath, splitExports, overwrite));
            await OpenAsync(result.OutputAssetPath);
            ReportInfo(result.Summary);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
            return false;
        }
    }

    public async Task OpenInUAssetGuiAsync()
    {
        if (_workbench is null)
        {
            SetStatus("ERROR: no asset open.", error: true);
            return;
        }

        var path = _workbench.SourceAssetPath;
        try
        {
            await Task.Run(() => StudioToolLauncher.OpenInUAssetGui(path));
            ReportInfo($"Opened {Path.GetFileName(path)} in the external UAssetGUI. Onyx Studio stays open on the same source.");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LastOperationText = $"ERROR: {exception.Message}";
            Log($"ERROR: {exception.Message}");
            SetStatus($"ERROR: {exception.Message}", error: true);
        }
    }

    private void SetStatus(string message, bool error)
    {
        if (_statusIsError != error)
        {
            _statusIsError = error;
            Raise(nameof(StatusIsError));
            Raise(nameof(StatusBrush));
            Raise(nameof(StatusTone));
        }

        StatusText = message;
    }

    private void Log(string message) =>
        Logs.Insert(0, $"{DateTime.Now:HH:mm:ss}  {message}");

    private string? TypeSuffix(string prefix)
    {
        var type = SelectedRow?.Type;
        return type is not null && type.StartsWith(prefix, StringComparison.Ordinal) ? type[prefix.Length..].Trim() : null;
    }

    private (string Key, string Value) MapTypes()
    {
        var type = SelectedRow?.Type ?? string.Empty;
        const string prefix = "Map · ";
        if (!type.StartsWith(prefix, StringComparison.Ordinal))
        {
            return ("NameProperty", "IntProperty");
        }

        var parts = type[prefix.Length..].Split('→', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 ? (parts[0], parts[1]) : ("NameProperty", "IntProperty");
    }
}
