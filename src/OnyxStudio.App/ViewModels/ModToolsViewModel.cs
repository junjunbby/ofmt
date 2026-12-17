using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Runtime.Cooking;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.App.ViewModels;

/// <summary>One editable stat table value row.</summary>
public sealed class StatEditRow : ObservableObject
{
    private string _newValue;

    public StatEditRow(WeaponStatValue value)
    {
        Name = value.Name;
        Label = value.Label;
        Unit = value.Unit;
        Type = value.Type;
        CurrentValue = value.Value;
        RawValue = value.RawValue;
        Editable = value.Editable;
        Hint = value.Hint;
        _newValue = value.RawValue;
    }

    public string Name { get; }
    public string Label { get; }
    public string Unit { get; }
    public string Type { get; }
    public string CurrentValue { get; }
    public string RawValue { get; }
    public bool Editable { get; }
    public string Hint { get; }
    public string DisplayLabel => string.IsNullOrWhiteSpace(Unit) ? $"{Name} · {Label}" : $"{Name} · {Label} ({Unit})";
    public string StateText => IsChanged ? "CHANGED" : "unchanged";

    public string NewValue
    {
        get => _newValue;
        set
        {
            if (Set(ref _newValue, value ?? string.Empty))
            {
                Raise(nameof(IsChanged));
                Raise(nameof(StateText));
            }
        }
    }

    public bool IsChanged => !string.Equals(_newValue.Trim(), RawValue.Trim(), StringComparison.Ordinal);
}

public sealed record BatchResultRow(string Asset, string Status, string Message, bool Success)
{
    public string StatusLine => $"{Asset}: {Status} — {Message}";
}

/// <summary>
/// View model behind the Mod Tools workspace: stat editor, presets, batch edit, asset registry
/// search, reference picker/swapper, one-click build + install and rollback.
/// </summary>
public sealed class ModToolsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private WeaponStatDocument? _statDocument;
    private string? _lastBaseName;
    private readonly List<(string BaseName, string? ManifestPath)> _batchInstalled = [];

    private string _weaponPath = string.Empty;
    private string _mappingsPath = string.Empty;
    private string _workspaceRoot;
    private string _paksFolder;
    private string _modName = "MeinMod";
    private string _loadOrderText = "99";
    private ModPreset? _selectedPreset;
    private string _rarityParameter = "Legendary";
    private string _statSummary = "Load a weapon .uasset to read WeaponStatHandle and its DataTable row.";
    private string _presetSummary = "Choose a preset and press APPLY PRESET to preview the changes.";
    private string _buildSummary = "No build yet. One click loads the item, applies the preset/edits, builds the package and installs it.";
    private string _installSummary = "No install yet.";
    private string _statusText = "Ready. Mod Tools: stat editor, presets, batch edit, registry search, reference picker, one-click install.";
    private bool _statusIsError;
    private string _logText = string.Empty;
    private string _batchPathsText = string.Empty;
    private string _batchSummary = "No batch run yet.";
    private string _registryPath = string.Empty;
    private string _registryQuery = string.Empty;
    private string _registrySummary = "Choose AssetRegistry.bin to search without extracting packages.";
    private string _referenceCategory = "Mesh";
    private AssetRegistryEntry? _selectedReference;
    private string _referenceSummary = "Search the registry and pick a Mesh, Material, Texture or Sound reference.";
    private string _swapAssetPath = string.Empty;
    private string _swapExportIndexText = "0";
    private string _swapPropertyPath = string.Empty;
    private string _swapSummary = "Choose an asset + reference property (or use the UAsset workbench selection) and pick a reference.";
    private string _pendingChangesText = "No pending changes.";

    public ModToolsViewModel(AppSettings settings)
    {
        _settings = settings;
        _workspaceRoot = string.IsNullOrWhiteSpace(settings.WorkspaceRoot)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OnyxStudio", "ModTools")
            : settings.WorkspaceRoot!;
        _paksFolder = settings.PaksFolder ?? string.Empty;
        _mappingsPath = settings.MappingsPath ?? string.Empty;
        Presets = new ObservableCollection<ModPreset>(ModPresetLibrary.All);
        _selectedPreset = Presets.FirstOrDefault();
        var oodle = ToolAutoLocator.FindOodle();
        if (oodle is not null)
        {
            _toolsSummary = $"repak and retoc are bundled; Oodle DLL found: {oodle}. UnrealPak, Blender and vgmstream are auto-detected.";
        }
    }

    public ObservableCollection<ModPreset> Presets { get; }
    public ObservableCollection<StatEditRow> StatRows { get; } = [];
    public ObservableCollection<AssetRegistryEntry> RegistryResults { get; } = [];
    public ObservableCollection<BatchResultRow> BatchResults { get; } = [];
    public IReadOnlyList<string> ReferenceCategories { get; } = ["Mesh", "Material", "Texture", "Sound", "Weapon"];

    public string WeaponPath { get => _weaponPath; set => Set(ref _weaponPath, value ?? string.Empty); }
    public string MappingsPath { get => _mappingsPath; set => Set(ref _mappingsPath, value ?? string.Empty); }
    public string WorkspaceRoot { get => _workspaceRoot; set => Set(ref _workspaceRoot, value ?? string.Empty); }
    public string PaksFolder { get => _paksFolder; set => Set(ref _paksFolder, value ?? string.Empty); }
    public string ModName { get => _modName; set => Set(ref _modName, value ?? string.Empty); }
    public string LoadOrderText { get => _loadOrderText; set => Set(ref _loadOrderText, value ?? string.Empty); }
    public string RarityParameter { get => _rarityParameter; set => Set(ref _rarityParameter, value ?? string.Empty); }

    public ModPreset? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (Set(ref _selectedPreset, value))
            {
                Raise(nameof(PresetHint));
            }
        }
    }

    public string PresetHint => SelectedPreset is null
        ? "No preset selected."
        : SelectedPreset.ParameterName is null
            ? $"{SelectedPreset.Name}: {SelectedPreset.Description}"
            : $"{SelectedPreset.Name}: {SelectedPreset.Description} Value for {SelectedPreset.ParameterName}: {string.Join(", ", SelectedPreset.ParameterOptions)}.";

    public string StatSummary { get => _statSummary; set => Set(ref _statSummary, value ?? string.Empty); }
    public string PresetSummary { get => _presetSummary; set => Set(ref _presetSummary, value ?? string.Empty); }
    public string BuildSummary { get => _buildSummary; set => Set(ref _buildSummary, value ?? string.Empty); }
    public string InstallSummary { get => _installSummary; set => Set(ref _installSummary, value ?? string.Empty); }
    public string PendingChangesText { get => _pendingChangesText; set => Set(ref _pendingChangesText, value ?? string.Empty); }
    public string BatchPathsText { get => _batchPathsText; set => Set(ref _batchPathsText, value ?? string.Empty); }
    public string BatchSummary { get => _batchSummary; set => Set(ref _batchSummary, value ?? string.Empty); }
    public string RegistryPath { get => _registryPath; set => Set(ref _registryPath, value ?? string.Empty); }
    public string RegistryQuery { get => _registryQuery; set => Set(ref _registryQuery, value ?? string.Empty); }
    public string RegistrySummary { get => _registrySummary; set => Set(ref _registrySummary, value ?? string.Empty); }
    public string ReferenceCategory { get => _referenceCategory; set => Set(ref _referenceCategory, value ?? string.Empty); }
    public string ReferenceSummary { get => _referenceSummary; set => Set(ref _referenceSummary, value ?? string.Empty); }
    public string SwapAssetPath { get => _swapAssetPath; set => Set(ref _swapAssetPath, value ?? string.Empty); }
    public string SwapExportIndexText { get => _swapExportIndexText; set => Set(ref _swapExportIndexText, value ?? string.Empty); }
    public string SwapPropertyPath { get => _swapPropertyPath; set => Set(ref _swapPropertyPath, value ?? string.Empty); }
    public string SwapSummary { get => _swapSummary; set => Set(ref _swapSummary, value ?? string.Empty); }

    public AssetRegistryEntry? SelectedReference
    {
        get => _selectedReference;
        set
        {
            if (Set(ref _selectedReference, value))
            {
                Raise(nameof(SelectedReferencePath));
            }
        }
    }

    public string SelectedReferencePath => SelectedReference?.PackagePath ?? "No reference selected";

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value ?? string.Empty);
    }

    public bool StatusIsError
    {
        get => _statusIsError;
        private set
        {
            if (Set(ref _statusIsError, value))
            {
                Raise(nameof(StatusIsSuccess));
            }
        }
    }

    public bool StatusIsSuccess => !_statusIsError;
    public string LogText { get => _logText; private set => Set(ref _logText, value ?? string.Empty); }
    public string? LastManifestPath { get; private set; }

    public void SetSwapFromUAsset(string assetPath, int exportIndex, string propertyPath)
    {
        SwapAssetPath = assetPath;
        SwapExportIndexText = exportIndex.ToString(CultureInfo.InvariantCulture);
        SwapPropertyPath = propertyPath;
        SwapSummary = $"Selected for swap: export +{exportIndex + 1}, path {propertyPath}. Pick a reference and press SWAP REFERENCE.";
    }

    public Task LoadWeaponAsync() => RunAsync("Loading weapon and stat table…", async () =>
    {
        var editor = new WeaponStatEditor();
        var document = await Task.Run(() => editor.Load(WeaponPath, MappingsPathOrNull()));
        _statDocument = document;
        StatRows.Clear();
        foreach (var value in document.Values)
        {
            StatRows.Add(new StatEditRow(value));
        }

        SwapAssetPath = WeaponPath;
        SwapExportIndexText = "0";
        StatSummary = document.Summary + (document.Warnings.Count == 0 ? string.Empty : " Warnings: " + string.Join(" ", document.Warnings));
        if (string.IsNullOrWhiteSpace(SwapAssetPath))
        {
            SwapAssetPath = document.WeaponPath;
        }

        Log($"Loaded stat table: {document.Summary} ({(string.IsNullOrWhiteSpace(document.MappingsPath) ? "versioned mode" : "usmap " + Path.GetFileName(document.MappingsPath))})");
        return document.Summary;
    });

    public Task ApplyPresetAsync() => RunAsync("Applying preset preview…", async () =>
    {
        if (SelectedPreset is null)
        {
            throw new InvalidOperationException("Choose a preset first.");
        }

        var preset = SelectedPreset;
        var parameter = RarityParameter;
        var result = await Task.Run(() =>
        {
            var record = WeaponAssetReader.ReadSingleForValidation(WeaponPath, MappingsPathOrNull());
            return ModPresetLibrary.Apply(record, preset.Id, parameter);
        });
        var text = new StringBuilder(result.Summary);
        foreach (var change in result.Changes)
        {
            text.AppendLine();
            text.Append($"  [{change.AssetRoleLabel}] {change.PropertyName}: {change.OldRaw} → {change.NewRaw}");
        }

        foreach (var skipped in result.Skipped)
        {
            text.AppendLine();
            text.Append($"  skipped {skipped}");
        }

        PresetSummary = text.ToString();
        Log(result.Summary);
        return result.Summary;
    });

    public Task SaveStatOverrideAsync() => RunAsync("Writing verified DataTable override…", async () =>
    {
        var document = _statDocument ?? throw new InvalidOperationException("Load a weapon and its stat table first.");
        var changes = StatRows
            .Where(row => row.IsChanged)
            .Select(row => new WeaponStatChange(row.Name, row.NewValue.Trim()))
            .ToList();
        if (changes.Count == 0)
        {
            throw new InvalidOperationException("No stat value changed. Edit at least one value first.");
        }

        if (string.IsNullOrWhiteSpace(WorkspaceRoot))
        {
            throw new InvalidOperationException("Choose a workspace folder for the override.");
        }

        var tableRelative = WeaponAssetReader.GetContentRelativePath(document.TablePath);
        var output = Path.Combine(WorkspaceRoot.Trim().Trim('"'), "StatOverrides", "FortniteGame", "Content", tableRelative.Replace('/', Path.DirectorySeparatorChar));
        var editor = new WeaponStatEditor();
        var mappings = string.IsNullOrWhiteSpace(document.MappingsPath) ? null : document.MappingsPath;
        var (result, reloaded) = await Task.Run(() =>
        {
            var write = editor.SaveOverride(document, output, changes, splitExports: true, overwrite: true);
            var again = editor.Load(document.WeaponPath, mappings, explicitTablePath: write.OutputTablePath);
            return (write, again);
        });
        _statDocument = reloaded;
        StatRows.Clear();
        foreach (var value in reloaded.Values)
        {
            StatRows.Add(new StatEditRow(value));
        }

        StatSummary = result.Summary + Environment.NewLine + string.Join(Environment.NewLine, result.Verification);
        PendingChangesText = "Saved. Values were read back from the override copy; no pending stat changes.";
        Log(result.Summary);
        return result.Summary;
    });

    public Task RunBatchAsync() => RunAsync("Running batch preset over several assets…", async () =>
    {
        if (SelectedPreset is null)
        {
            throw new InvalidOperationException("Choose a preset first.");
        }

        var paths = BatchPathsText
            .Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (paths.Count == 0)
        {
            throw new InvalidOperationException("Add one or more weapon .uasset paths (one per line).");
        }

        var preset = SelectedPreset;
        var parameter = RarityParameter;
        var mappings = MappingsPathOrNull();
        var result = await Task.Run(() => new BatchEditService().ApplyPreset(paths, preset.Id, parameter, mappings));
        BatchResults.Clear();
        foreach (var item in result.Items)
        {
            BatchResults.Add(new BatchResultRow(Path.GetFileName(item.WeaponPath), item.Success ? "OK" : "FAILED", item.Message, item.Success));
        }

        BatchSummary = result.Summary;
        Log(result.Summary);
        return result.Summary;
    });

    public Task RunBatchBuildAsync() => RunAsync("Batch: applying preset, building and installing packages…", async () =>
    {
        if (SelectedPreset is null)
        {
            throw new InvalidOperationException("Choose a preset first.");
        }

        var paths = BatchPathsText
            .Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (paths.Count == 0)
        {
            throw new InvalidOperationException("Add one or more weapon .uasset paths (one per line).");
        }

        if (string.IsNullOrWhiteSpace(WorkspaceRoot))
        {
            throw new InvalidOperationException("Choose a workspace folder for the batch build.");
        }

        var paks = PaksFolder.Trim().Trim('"');
        var request = new BatchBuildRequest
        {
            WeaponPaths = paths,
            ModNamePrefix = string.IsNullOrWhiteSpace(ModName) ? "BatchMod" : ModName,
            PresetId = SelectedPreset.Id,
            PresetParameter = RarityParameter,
            WorkspaceRoot = WorkspaceRoot,
            PaksFolder = paks.Length == 0 ? null : paks,
            Install = paks.Length > 0,
            AllowOverwriteExisting = true,
            MappingsPath = MappingsPathOrNull(),
            PakLoadOrder = ParseLoadOrder(),
            RepakPath = _settings.RepakPath,
            UnrealPakPath = _settings.UnrealPakPath,
            RetocPath = _settings.RetocPath,
            UseSeparateExportFiles = true,
        };
        var result = await Task.Run(() => new BatchModWorkflow().Run(request));
        BatchResults.Clear();
        foreach (var item in result.Items)
        {
            BatchResults.Add(new BatchResultRow(Path.GetFileName(item.WeaponPath), item.Success ? "OK" : "FAILED", item.Message, item.Success));
        }

        var installText = request.Install ? "installed into Paks folder" : "built only (no Paks folder set)";
        BatchSummary = $"{result.Summary} {installText}.";
        _batchInstalled.Clear();
        foreach (var item in result.Items)
        {
            if (item.Success && item.Result?.Install is { } installed)
            {
                _batchInstalled.Add((item.Result.Build.PakBaseName, installed.ManifestPath));
            }
        }

        if (result.Items.LastOrDefault(item => item.Success)?.Result is { Install: not null } lastInstall)
        {
            InstallSummary = lastInstall.Install!.Summary + Environment.NewLine + "Manifest: " + lastInstall.Install.ManifestPath +
                (_batchInstalled.Count > 1 ? Environment.NewLine + $"Batch: {_batchInstalled.Count} packages installed. UNINSTALL / ROLLBACK removes all of them." : string.Empty);
        }

        Log(BatchSummary);
        return BatchSummary;
    });

    public Task RunOneClickAsync() => RunAsync("One click: loading, changing, building, installing…", async () =>
    {
        var statEdits = new List<WeaponPropertyEdit>();
        if (_statDocument is not null && StatRows.Count > 0 && !string.IsNullOrWhiteSpace(WeaponPath))
        {
            try
            {
                if (Path.GetFullPath(_statDocument.WeaponPath).Equals(Path.GetFullPath(WeaponPath.Trim().Trim('"')), StringComparison.OrdinalIgnoreCase))
                {
                    statEdits = StatRows
                        .Where(row => row.IsChanged && row.Editable)
                        .Select(row => new WeaponPropertyEdit(WeaponRoles.Stats, row.Name, row.NewValue.Trim()))
                        .ToList();
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Invalid path is reported by the workflow below.
            }
        }

        if (SelectedPreset is null && statEdits.Count == 0)
        {
            throw new InvalidOperationException("Choose a preset or edit at least one stat value in the stat table first.");
        }

        var preset = SelectedPreset;
        var parameter = preset?.ParameterName is null ? null : RarityParameter;
        var loadOrder = ParseLoadOrder();
        var request = new OneClickModRequest
        {
            WeaponPath = WeaponPath,
            ModName = ModName,
            PakLoadOrder = loadOrder,
            PresetId = preset?.Id,
            PresetParameter = parameter,
            Edits = statEdits.Count == 0 ? null : statEdits,
            WorkspaceRoot = WorkspaceRoot,
            PaksFolder = PaksFolder,
            Install = true,
            AllowOverwriteExisting = true,
            MappingsPath = MappingsPathOrNull(),
            RepakPath = _settings.RepakPath,
            UnrealPakPath = _settings.UnrealPakPath,
            RetocPath = _settings.RetocPath,
            UseSeparateExportFiles = true,
        };
        var result = await Task.Run(() => new OneClickModWorkflow().Run(request));
        _lastBaseName = result.Build.PakBaseName;
        LastManifestPath = result.Install?.ManifestPath;
        var buildText = new StringBuilder();
        buildText.AppendLine($"Package: {result.Build.PakBaseName}");
        buildText.AppendLine($"Output: {result.Build.PakPath ?? result.Build.UtocPath ?? result.Build.OutputDirectory}");
        foreach (var line in result.Build.Verification.Take(12))
        {
            buildText.AppendLine("  " + line);
        }

        foreach (var warning in result.Build.Warnings)
        {
            buildText.AppendLine("  WARN: " + warning);
        }

        BuildSummary = buildText.ToString();
        InstallSummary = result.Install is null
            ? "Install skipped."
            : result.Install.Summary + Environment.NewLine +
              string.Join(Environment.NewLine, result.Install.InstalledFiles.Select(file => "  " + file)) +
              (result.Install.BackedUpFiles.Count == 0 ? string.Empty : Environment.NewLine + "Backed up: " + string.Join(", ", result.Install.BackedUpFiles)) +
              Environment.NewLine + "Manifest: " + result.Install.ManifestPath;
        PresetSummary = result.PresetSummary;
        Log(result.Summary);
        return result.Summary;
    });

    public Task UninstallAsync() => RunAsync("Uninstalling / rolling back last mod…", async () =>
    {
        if (_batchInstalled.Count > 0)
        {
            var paksFolder = PaksFolder;
            var entries = _batchInstalled.ToList();
            var removed = new List<string>();
            var errors = new List<string>();
            foreach (var entry in entries)
            {
                try
                {
                    var rollback = await Task.Run(() => new ModInstallerService().Rollback(paksFolder, entry.BaseName, entry.ManifestPath));
                    removed.Add(rollback.Summary);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
                {
                    errors.Add($"{entry.BaseName}: {exception.Message}");
                }
            }

            _batchInstalled.Clear();
            _lastBaseName = null;
            LastManifestPath = null;
            var summary = $"Batch rollback: {removed.Count} package(s) removed, {errors.Count} failed." +
                (errors.Count == 0 ? string.Empty : " Errors: " + string.Join(" | ", errors));
            InstallSummary = summary + Environment.NewLine + string.Join(Environment.NewLine, removed);
            Log(summary);
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(summary);
            }

            return summary;
        }

        var baseName = _lastBaseName;
        if (string.IsNullOrWhiteSpace(baseName))
        {
            if (string.IsNullOrWhiteSpace(ModName))
            {
                throw new InvalidOperationException("No mod installed in this session and Mod name is empty. Enter the mod name to uninstall or build it first.");
            }

            baseName = WeaponModBuilder.BuildPakBaseName(ModName, ParseLoadOrder());
        }

        var paks = PaksFolder;
        var manifest = string.IsNullOrWhiteSpace(LastManifestPath) ? null : LastManifestPath;
        var result = await Task.Run(() => new ModInstallerService().Rollback(paks, baseName!, manifest));
        InstallSummary = result.Summary + Environment.NewLine + string.Join(Environment.NewLine, result.Verification);
        _lastBaseName = null;
        LastManifestPath = null;
        Log(result.Summary);
        return result.Summary;
    });

    public Task SearchRegistryAsync() => RunAsync("Searching AssetRegistry.bin…", async () =>
    {
        var result = await Task.Run(() => AssetRegistrySearchService.Search(RegistryPath, RegistryQuery));
        RegistryResults.Clear();
        foreach (var entry in result.Entries)
        {
            RegistryResults.Add(entry);
        }

        RegistrySummary = result.Summary;
        Log(result.Summary);
        return result.Summary;
    });

    public Task PickReferencesAsync() => RunAsync("Picking references by type…", async () =>
    {
        var category = ReferenceCategory;
        var query = RegistryQuery;
        var registry = RegistryPath;
        var result = await Task.Run(() => ReferencePicker.Pick(registry, category, query));
        RegistryResults.Clear();
        foreach (var entry in result.Matches)
        {
            RegistryResults.Add(entry);
        }

        ReferenceSummary = result.Summary + " Select one entry to swap it into the target property.";
        Log(result.Summary);
        return result.Summary;
    });

    public Task SwapReferenceAsync() => RunAsync("Swapping reference with read-back…", async () =>
    {
        if (SelectedReference is null)
        {
            throw new InvalidOperationException("Pick a reference from the registry list first.");
        }

        if (string.IsNullOrWhiteSpace(SwapAssetPath) || string.IsNullOrWhiteSpace(SwapPropertyPath))
        {
            throw new InvalidOperationException("Choose the swap asset and reference property path (or select a property in the UAsset workbench and press USE UASSET SELECTION).");
        }

        if (!int.TryParse(SwapExportIndexText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var exportIndex) || exportIndex < 0)
        {
            throw new InvalidOperationException("Export index must be a number starting at 0 (0 = first export).");
        }

        var outputDirectory = Path.Combine(WorkspaceRoot.Trim().Trim('"'), "Swaps");
        var output = Path.Combine(outputDirectory, Path.GetFileName(SwapAssetPath));
        var referencePath = SelectedReference.PackagePath;
        var result = await Task.Run(() => ReferenceSwapService.Swap(
            SwapAssetPath,
            exportIndex,
            SwapPropertyPath.Trim(),
            referencePath,
            output,
            MappingsPathOrNull(),
            splitExports: true,
            overwrite: true));
        SwapSummary = result.Summary;
        PendingChangesText = $"Swap diff: {result.PropertyName}: {result.OldValue} → {result.NewValue}";
        Log(result.Summary);
        return result.Summary;
    });

    public string GetPendingChangesPreview()
    {
        var changed = StatRows.Where(row => row.IsChanged).ToList();
        if (changed.Count == 0)
        {
            return "No pending stat changes.";
        }

        return $"{changed.Count} pending stat change(s): " + string.Join("; ", changed.Select(row => $"{row.Name}: {row.RawValue} → {row.NewValue}"));
    }

    private bool _isRunningOperation;

    private async Task RunAsync(string startMessage, Func<Task<string>> action)
    {
        if (_isRunningOperation)
        {
            StatusIsError = true;
            StatusText = "ERROR: Another operation is still running. Wait for it to finish.";
            Log("Ignored overlapping operation: " + startMessage);
            return;
        }

        _isRunningOperation = true;
        StatusIsError = false;
        StatusText = startMessage;
        try
        {
            var summary = await action();
            StatusIsError = false;
            StatusText = summary;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            StatusIsError = true;
            StatusText = "ERROR: " + exception.Message;
            Log("ERROR: " + exception.Message);
        }
        finally
        {
            _isRunningOperation = false;
        }
    }

    private void Log(string message)
    {
        var stamp = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var builder = new StringBuilder(LogText);
        if (builder.Length > 0)
        {
            builder.AppendLine();
        }

        builder.Append($"[{stamp}] {message}");
        var text = builder.ToString();
        LogText = text.Length > 8000 ? text[^8000..] : text;
    }

    private LocresDocument? _locresDocument;
    private DataTableGridEditor? _tableEditor;
    private FortniteInstallation? _fortniteInstallation;

    private string _locresPath = string.Empty;
    private string _locresQuery = string.Empty;
    private string _locresNewValue = string.Empty;
    private string _locresSummary = "Choose a .locres file, search a key and save an edited copy.";
    private LocresEntry? _selectedLocresEntry;
    private string _tablePath = string.Empty;
    private string _tableRowName = string.Empty;
    private string _tableColumnName = string.Empty;
    private string _tableCellValue = string.Empty;
    private string _tableSummary = "Load a DataTable .uasset as a grid, edit a cell and save a verified copy.";
    private string _textureInputPath = string.Empty;
    private string _textureOutputPath = string.Empty;
    private bool _textureNormalFlip;
    private string _textureSummary = "PNG/TGA/JPG/BMP/DDS in and out, optional DirectX/OpenGL normal green flip.";
    private string _diffLeftPath = string.Empty;
    private string _diffRightPath = string.Empty;
    private string _diffSummary = "Compare two assets or two build folders.";
    private string _fortniteSummary = "Detect Fortnite/Retrac folders and use them as Paks folder.";
    private string _blenderPskPath = string.Empty;
    private string _blenderPsaPath = string.Empty;
    private string _blenderOutputPath = string.Empty;
    private string _blenderSummary = "Convert PSK (+ optional PSA) to FBX with Blender CLI (skinned, baked animation).";
    private string _physicsJsonPath = string.Empty;
    private string _physicsSummary = "Create a PhysicsAsset from JSON (bodies + constraints).";
    private string _toolsSummary = "repak and retoc are bundled; UnrealPak, Blender, vgmstream and Oodle are auto-detected.";

    public ObservableCollection<LocresEntry> LocresResults { get; } = [];
    public ObservableCollection<DataTableGridRow> TableRows { get; } = [];
    public string LocresPath { get => _locresPath; set => Set(ref _locresPath, value ?? string.Empty); }
    public string LocresQuery { get => _locresQuery; set => Set(ref _locresQuery, value ?? string.Empty); }
    public string LocresNewValue { get => _locresNewValue; set => Set(ref _locresNewValue, value ?? string.Empty); }
    public string LocresSummary { get => _locresSummary; private set => Set(ref _locresSummary, value ?? string.Empty); }
    public LocresEntry? SelectedLocresEntry { get => _selectedLocresEntry; set => Set(ref _selectedLocresEntry, value); }
    public string TablePath { get => _tablePath; set => Set(ref _tablePath, value ?? string.Empty); }
    public string TableRowName { get => _tableRowName; set => Set(ref _tableRowName, value ?? string.Empty); }
    public string TableColumnName { get => _tableColumnName; set => Set(ref _tableColumnName, value ?? string.Empty); }
    public string TableCellValue { get => _tableCellValue; set => Set(ref _tableCellValue, value ?? string.Empty); }
    public string TableSummary { get => _tableSummary; private set => Set(ref _tableSummary, value ?? string.Empty); }
    public string TextureInputPath { get => _textureInputPath; set => Set(ref _textureInputPath, value ?? string.Empty); }
    public string TextureOutputPath { get => _textureOutputPath; set => Set(ref _textureOutputPath, value ?? string.Empty); }
    public bool TextureNormalFlip { get => _textureNormalFlip; set => Set(ref _textureNormalFlip, value); }
    public string TextureSummary { get => _textureSummary; private set => Set(ref _textureSummary, value ?? string.Empty); }
    public string DiffLeftPath { get => _diffLeftPath; set => Set(ref _diffLeftPath, value ?? string.Empty); }
    public string DiffRightPath { get => _diffRightPath; set => Set(ref _diffRightPath, value ?? string.Empty); }
    public string DiffSummary { get => _diffSummary; private set => Set(ref _diffSummary, value ?? string.Empty); }
    public string FortniteSummary { get => _fortniteSummary; private set => Set(ref _fortniteSummary, value ?? string.Empty); }
    public string BlenderPskPath { get => _blenderPskPath; set => Set(ref _blenderPskPath, value ?? string.Empty); }
    public string BlenderPsaPath { get => _blenderPsaPath; set => Set(ref _blenderPsaPath, value ?? string.Empty); }
    public string BlenderOutputPath { get => _blenderOutputPath; set => Set(ref _blenderOutputPath, value ?? string.Empty); }
    public string BlenderSummary { get => _blenderSummary; private set => Set(ref _blenderSummary, value ?? string.Empty); }
    public string PhysicsJsonPath { get => _physicsJsonPath; set => Set(ref _physicsJsonPath, value ?? string.Empty); }
    public string PhysicsSummary { get => _physicsSummary; private set => Set(ref _physicsSummary, value ?? string.Empty); }
    public string ToolsSummary { get => _toolsSummary; private set => Set(ref _toolsSummary, value ?? string.Empty); }

    public Task LoadLocresAsync() => RunAsync("Loading Locres…", async () =>
    {
        var document = await Task.Run(() => LocresService.Load(LocresPath));
        _locresDocument = document;
        var matches = LocresService.Search(document, LocresQuery, 300);
        LocresResults.Clear();
        foreach (var entry in matches)
        {
            LocresResults.Add(entry);
        }

        SelectedLocresEntry = LocresResults.FirstOrDefault();
        LocresSummary = $"{document.Summary} {matches.Count} match(es).";
        Log(LocresSummary);
        return LocresSummary;
    });

    public Task SearchLocresAsync() => LoadLocresAsync();

    public Task SaveLocresEditAsync() => RunAsync("Saving edited Locres copy…", async () =>
    {
        if (_locresDocument is null)
        {
            throw new InvalidOperationException("Load a Locres file first.");
        }

        if (SelectedLocresEntry is null)
        {
            throw new InvalidOperationException("Select a Locres entry in the list.");
        }

        var updated = LocresService.WithValue(_locresDocument, $"{SelectedLocresEntry.Namespace}::{SelectedLocresEntry.Key}", LocresNewValue);
        var output = Path.Combine(WorkspaceRoot, "Research", Path.GetFileNameWithoutExtension(_locresDocument.SourcePath) + "_edited.locres");
        var result = await Task.Run(() => LocresService.Save(updated, output, overwrite: true));
        _locresDocument = updated;
        LocresSummary = result.Summary + " " + string.Join(" ", result.Verification);
        Log(LocresSummary);
        return LocresSummary;
    });

    public Task LoadTableAsync() => RunAsync("Loading DataTable grid…", async () =>
    {
        var editor = await Task.Run(() => DataTableGridEditor.Open(TablePath, MappingsPathOrNull()));
        _tableEditor = editor;
        TableRowName = string.IsNullOrWhiteSpace(TableRowName) ? editor.Grid.Rows.FirstOrDefault()?.Name ?? string.Empty : TableRowName;
        TableColumnName = string.IsNullOrWhiteSpace(TableColumnName) ? editor.Grid.Columns.FirstOrDefault() ?? string.Empty : TableColumnName;
        var row = editor.Grid.Rows.FirstOrDefault(candidate => candidate.Name.Equals(TableRowName, StringComparison.OrdinalIgnoreCase));
        if (row is not null && row.Cells.TryGetValue(TableColumnName, out var value))
        {
            TableCellValue = value;
        }

        FillTableRows(editor.Grid);
        TableSummary = editor.Grid.Summary + " Columns: " + string.Join(", ", editor.Grid.Columns);
        Log(TableSummary);
        return TableSummary;
    });

    private void FillTableRows(DataTableGrid grid)
    {
        TableRows.Clear();
        foreach (var row in grid.Rows)
        {
            TableRows.Add(row);
        }
    }

    public Task SaveTableCellAsync() => RunAsync("Saving DataTable cell…", async () =>
    {
        var editor = _tableEditor ?? throw new InvalidOperationException("Load a DataTable first.");
        var output = Path.Combine(WorkspaceRoot, "Research", Path.GetFileNameWithoutExtension(editor.Grid.SourcePath) + "_edited.uasset");
        await Task.Run(() => editor.SetCell(TableRowName, TableColumnName, TableCellValue));
        var result = await Task.Run(() => editor.Save(output, splitExports: true, overwrite: true));
        FillTableRows(editor.Grid);
        TableSummary = result.Summary + " " + string.Join(" ", result.Verification);
        Log(TableSummary);
        return TableSummary;
    });

    public Task ConvertTextureAsync() => RunAsync("Converting texture…", async () =>
    {
        var output = string.IsNullOrWhiteSpace(TextureOutputPath)
            ? Path.Combine(WorkspaceRoot, "Research", Path.GetFileNameWithoutExtension(TextureInputPath) + ".dds")
            : TextureOutputPath;
        var result = await Task.Run(() => TextureEditorService.Convert(TextureInputPath, output, TextureNormalFlip, overwrite: true));
        TextureSummary = result.Summary;
        Log(TextureSummary);
        return TextureSummary;
    });

    public Task CompareResearchAsync() => RunAsync("Comparing…", async () =>
    {
        string summary;
        if (File.Exists(DiffLeftPath) && File.Exists(DiffRightPath))
        {
            var result = await Task.Run(() => BuildDiffService.CompareAssets(DiffLeftPath, DiffRightPath, MappingsPathOrNull()));
            summary = result.Summary + (result.ChangedEntries.Count == 0 ? string.Empty : " " + string.Join("; ", result.ChangedEntries.Take(6).Select(entry => $"{entry.Path}: {entry.LeftValue} -> {entry.RightValue}")));
        }
        else
        {
            var result = await Task.Run(() => BuildDiffService.CompareBuilds(DiffLeftPath, DiffRightPath));
            summary = result.Summary + (result.Entries.Count == 0 ? string.Empty : " " + string.Join(", ", result.Entries.Take(8).Select(entry => $"[{entry.Change}] {entry.RelativePath}")));
        }

        DiffSummary = summary;
        Log(DiffSummary);
        return DiffSummary;
    });

    public Task DetectFortniteAsync() => RunAsync("Detecting Fortnite installation…", async () =>
    {
        var installation = await Task.Run(() => FortniteInstallationLocator.Detect());
        _fortniteInstallation = installation;
        if (installation is null)
        {
            FortniteSummary = "No Fortnite installation found. Set FORTNITE_PATH or choose the FortniteGame/Paks folder manually.";
        }
        else
        {
            FortniteSummary = installation.Summary + $" Executable: {installation.ExecutablePath ?? "not found"} · Oodle: {installation.OodlePath ?? "not found"} · Retrac mods: {installation.RetracModsFolder ?? "not found"}";
        }

        Log(FortniteSummary);
        return FortniteSummary;
    });

    public Task UseFortniteFolderAsync(bool useRetracMods) => RunAsync("Using Fortnite folder…", async () =>
    {
        var installation = _fortniteInstallation ?? await Task.Run(() => FortniteInstallationLocator.Detect());
        if (installation is null)
        {
            throw new InvalidOperationException("No Fortnite installation found. Set FORTNITE_PATH or choose the Paks folder manually.");
        }

        _fortniteInstallation = installation;
        PaksFolder = FortniteInstallationLocator.ResolveInstallTarget(installation, useRetracMods);
        FortniteSummary = $"Install target set to {PaksFolder}. " + installation.Summary;
        Log(FortniteSummary);
        return FortniteSummary;
    });

    public Task ConvertBlenderAsync() => RunAsync("Converting PSK/PSA to FBX with Blender…", async () =>
    {
        var output = string.IsNullOrWhiteSpace(BlenderOutputPath)
            ? Path.Combine(WorkspaceRoot, "Research", Path.GetFileNameWithoutExtension(BlenderPskPath) + ".fbx")
            : BlenderOutputPath;
        var configuredBlender = string.IsNullOrWhiteSpace(_settings.BlenderPath) ? null : _settings.BlenderPath;
        var result = await new BlenderCliService().ConvertToFbxAsync(BlenderPskPath, output, string.IsNullOrWhiteSpace(BlenderPsaPath) ? null : BlenderPsaPath, configuredBlender);
        BlenderSummary = result.Summary;
        Log(BlenderSummary);
        return BlenderSummary;
    });

    public Task BuildPhysicsAsync() => RunAsync("Building PhysicsAsset script from JSON…", async () =>
    {
        var output = Path.Combine(WorkspaceRoot, "Research", "Physics");
        var result = await Task.Run(() => new PhysicsAssetJsonService().Build(PhysicsJsonPath, output));
        PhysicsSummary = result.Summary + $" Script: {result.ScriptPath}";
        Log(PhysicsSummary);
        return PhysicsSummary;
    });

    public Task ExtractBundledToolsAsync() => RunAsync("Extracting bundled tools…", async () =>
    {
        var directory = await Task.Run(() => BundledTools.EnsureExtracted());
        var blender = ToolAutoLocator.FindBlender();
        var oodle = ToolAutoLocator.FindOodle();
        var vgmstream = SoundService.FindVgmstream();
        ToolsSummary = $"Bundled repak + retoc ready in {directory} (licenses included). Blender: {blender?.ExecutablePath ?? "not found"} · Oodle: {oodle ?? "not found"} · vgmstream: {vgmstream ?? "not found"}.";
        Log(ToolsSummary);
        return ToolsSummary;
    });

    public Task OpenToolSetupAsync(string url) => RunAsync("Opening setup page…", () =>
    {
        ToolSetupService.OpenUrl(url);
        return Task.FromResult("Opened setup page: " + url);
    });

    private string? MappingsPathOrNull() => string.IsNullOrWhiteSpace(MappingsPath) ? null : MappingsPath.Trim().Trim('"');

    private int? ParseLoadOrder()
    {
        var text = (LoadOrderText ?? string.Empty).Trim();
        if (text.Length == 0 || text.Equals("auto", StringComparison.OrdinalIgnoreCase) || text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value is < 0 or > 9999)
        {
            throw new InvalidOperationException("Pak load order must be a number between 0 and 9999, or empty for automatic (no pakchunk prefix).");
        }

        return value;
    }
}
