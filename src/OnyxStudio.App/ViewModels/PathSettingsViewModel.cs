using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Theme;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.App.ViewModels;

public enum PathFieldKind
{
    File,
    Folder,
}

public sealed class PathFieldViewModel : ObservableObject
{
    private readonly Func<string, bool> _existsCheck;
    private string _value = string.Empty;
    private string _statusText = "Not set";
    private bool _statusIsError;

    public PathFieldViewModel(
        string key,
        string label,
        string hint,
        PathFieldKind kind,
        string[] extensions,
        Func<string, bool> existsCheck,
        string? value)
    {
        Key = key;
        Label = label;
        Hint = hint;
        Kind = kind;
        Extensions = extensions;
        _existsCheck = existsCheck;
        _value = value ?? string.Empty;
        RefreshStatus();
    }

    public string Key { get; }

    public string Label { get; }

    public string Hint { get; }

    public PathFieldKind Kind { get; }

    public string[] Extensions { get; }

    public string Value
    {
        get => _value;
        set
        {
            var next = value ?? string.Empty;
            if (Set(ref _value, next))
            {
                RefreshStatus();
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set
        {
            if (Set(ref _statusText, value))
            {
                Raise(nameof(StatusBrush));
            }
        }
    }

    public bool StatusIsError
    {
        get => _statusIsError;
        private set
        {
            if (Set(ref _statusIsError, value))
            {
                Raise(nameof(StatusBrush));
            }
        }
    }

    public Brush StatusBrush => StatusIsError
        ? StudioPalette.DangerBrush()
        : string.IsNullOrWhiteSpace(Value) ? StudioPalette.TertiaryBrush() : StudioPalette.SuccessBrush();

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Value);

    public bool Exists => IsConfigured && _existsCheck(Clean(Value));

    public void RefreshStatus()
    {
        var cleaned = Clean(Value);
        if (cleaned.Length == 0)
        {
            StatusText = "Not set · auto-detect / optional";
            StatusIsError = false;
            return;
        }

        if (_existsCheck(cleaned))
        {
            StatusText = Kind == PathFieldKind.Folder ? "Folder found" : "File found";
            StatusIsError = false;
        }
        else
        {
            StatusText = Kind == PathFieldKind.Folder ? "Folder not found" : "File not found";
            StatusIsError = true;
        }
    }

    public static string Clean(string? value) => (value ?? string.Empty).Trim().Trim('"').Trim();
}

/// <summary>
/// Draft editor for every path and tool location Onyx Studio uses. Empty fields keep the
/// automatic detection as suggestion; filled fields take precedence. All values are saved in the
/// global settings.json next to the UI settings.
/// </summary>
public sealed class PathSettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private string _statusText = string.Empty;
    private bool _statusIsError;

    public PathSettingsViewModel(AppSettings settings)
    {
        _settings = settings;
        Fields =
        [
            Add("UnrealEditorPath", "UNREAL EDITOR (UNREALEDITOR-CMD.EXE)", "UnrealEditor-Cmd.exe / UE4Editor-Cmd.exe or the engine folder. Used for cooking. Empty = auto-detect.", PathFieldKind.File, [".exe"], value => UnrealCookService.ResolveEditorExecutable(value, autoDetect: false) is not null, settings.UnrealEditorPath),
            Add("UnrealProjectPath", "UNREAL PROJECT (.UPROJECT)", "Unreal project with your imported models, sounds and textures in Content. Used for cooking.", PathFieldKind.File, [".uproject"], File.Exists, settings.UnrealProjectPath),
            Add("GameBuildPath", "14.60 BUILD FOLDER", "Folder of your local 14.60 test build. Used as build folder for container checks.", PathFieldKind.Folder, [], Directory.Exists, settings.GameBuildPath),
            Add("PaksFolder", "PAKS FOLDER (DEPLOY TARGET)", "Paks folder of your local test build. New *_P files are deployed here; existing files are never overwritten.", PathFieldKind.Folder, [], Directory.Exists, settings.PaksFolder),
            Add("ExportRoot", "EXPORT FOLDER", "Default output folder for exported FBX/models from the Asset Library.", PathFieldKind.Folder, [], Directory.Exists, settings.ExportRoot),
            Add("CookStagingRoot", "COOK / STAGING FOLDER", "Cook work folders, logs, staged cooked content and packages. Empty = %LOCALAPPDATA%\\OnyxStudio\\cook.", PathFieldKind.Folder, [], Directory.Exists, settings.CookStagingRoot),
            Add("WorkspaceRoot", "MOD WORKSPACE (BACKUPS & BUILDS)", "Workspace for item mod backups, staging and outputs. Empty = %LOCALAPPDATA%\\OnyxStudio\\weapon_mods.", PathFieldKind.Folder, [], Directory.Exists, settings.WorkspaceRoot),
            Add("UAssetGuiPath", "UASSETGUI.EXE", "Optional. Opens assets in UAssetGUI. Empty = auto-detect.", PathFieldKind.File, [".exe"], File.Exists, settings.UAssetGuiPath),
            Add("FModelPath", "FMODEL.EXE", "Optional. Opens FModel for exporting assets. Empty = auto-detect.", PathFieldKind.File, [".exe"], File.Exists, settings.FModelPath),
            Add("BlenderPath", "BLENDER.EXE", "Used for FBX export and verification. Empty = auto-detect.", PathFieldKind.File, [".exe"], File.Exists, settings.BlenderPath),
            Add("RetocPath", "RETOC.EXE", "IoStore output (.utoc/.ucas). retoc 0.1.5 is bundled and extracted automatically; a manual path overrides it.", PathFieldKind.File, [".exe"], File.Exists, settings.RetocPath),
            Add("RepakPath", "REPAK.EXE", "Classic .pak verification. repak 0.2.3 is bundled and extracted automatically; a manual path overrides it.", PathFieldKind.File, [".exe"], File.Exists, settings.RepakPath),
            Add("UnrealPakPath", "UNREALPAK.EXE (OPTIONAL)", "Optional UnrealPak.exe from UE 4.26. Empty = built-in packer.", PathFieldKind.File, [".exe"], File.Exists, settings.UnrealPakPath),
            Add("MappingsPath", "MAPPINGS (.USMAP, OPTIONAL)", "Default mappings file for the UAsset Workbench. Empty = choose per asset.", PathFieldKind.File, [".usmap"], File.Exists, settings.MappingsPath),
            Add("RawAssetsFolder", "RAW ASSETS FOLDER", "Source folder for textures, sounds and meshes edited and cooked in the Raw Assets / Cooking tab. Empty = %LOCALAPPDATA%\\OnyxStudio\\cook\\RawAssets.", PathFieldKind.Folder, [], Directory.Exists, settings.RawAssetsFolder),
        ];
        foreach (var field in Fields)
        {
            field.PropertyChanged += OnFieldChanged;
        }

        _statusText = $"Paths load from {SettingsPathText}. Empty fields use automatic detection.";
    }

    public ObservableCollection<PathFieldViewModel> Fields { get; }

    public string SettingsPathText => AppSettings.ResolvePath(null);

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public bool StatusIsError
    {
        get => _statusIsError;
        private set
        {
            if (Set(ref _statusIsError, value))
            {
                Raise(nameof(StatusBrush));
            }
        }
    }

    public Brush StatusBrush => StatusIsError ? StudioPalette.DangerBrush() : StudioPalette.PrimaryBrush();

    public string ConfiguredCountText
    {
        get
        {
            var configured = Fields.Count(item => item.IsConfigured);
            return $"{configured} of {Fields.Count} path(s) set";
        }
    }

    public bool HasUnsavedChanges => Fields.Any(item => !string.Equals(
        PathFieldViewModel.Clean(item.Value),
        PathFieldViewModel.Clean(ReadSetting(item.Key)),
        StringComparison.Ordinal));

    public void ReloadFromSettings()
    {
        foreach (var field in Fields)
        {
            field.Value = ReadSetting(field.Key) ?? string.Empty;
        }

        StatusIsError = false;
        StatusText = $"Paths loaded from {SettingsPathText}. Empty fields use automatic detection.";
        Raise(nameof(ConfiguredCountText));
        Raise(nameof(HasUnsavedChanges));
    }

    public bool Save()
    {
        var missing = Fields.Where(field => field.IsConfigured && !field.Exists).ToList();
        if (missing.Count > 0)
        {
            StatusIsError = true;
            StatusText = $"Not saved: path not found for {string.Join(", ", missing.Select(field => field.Label))}. Fix or clear the field.";
            return false;
        }

        var previous = Snapshot();
        try
        {
            foreach (var field in Fields)
            {
                WriteSetting(field.Key, PathFieldViewModel.Clean(field.Value));
            }

            _settings.Save();
            foreach (var field in Fields)
            {
                field.Value = ReadSetting(field.Key) ?? string.Empty;
            }

            StatusIsError = false;
            StatusText = $"Saved paths to {SettingsPathText} at {DateTime.Now:HH:mm:ss}.";
            Raise(nameof(ConfiguredCountText));
            Raise(nameof(HasUnsavedChanges));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Restore(previous);
            StatusIsError = true;
            StatusText = $"Could not save paths: {exception.Message}";
            return false;
        }
    }

    public void ResetDefaults()
    {
        foreach (var field in Fields)
        {
            field.Value = string.Empty;
        }

        StatusIsError = false;
        StatusText = "Paths cleared in the form (automatic detection). Press SAVE SETTINGS to persist.";
        Raise(nameof(ConfiguredCountText));
        Raise(nameof(HasUnsavedChanges));
    }

    /// <summary>Fills empty fields with detected tool paths as a suggestion; nothing is saved until SAVE SETTINGS.</summary>
    public int DetectTools()
    {
        var detected = 0;
        var options = new StudioToolDetectionOptions
        {
            ConfiguredPaths = Fields
                .Where(field => field.IsConfigured && field.Exists)
                .Select(field => (field.Key, field.Value))
                .Where(pair => pair.Key is "UAssetGuiPath" or "FModelPath" or "BlenderPath" or "RetocPath" or "RepakPath")
                .ToDictionary(
                    pair => pair.Key switch
                    {
                        "UAssetGuiPath" => StudioToolKind.UAssetGui,
                        "FModelPath" => StudioToolKind.FModel,
                        "BlenderPath" => StudioToolKind.Blender,
                        "RetocPath" => StudioToolKind.Retoc,
                        _ => StudioToolKind.Repak,
                    },
                    pair => pair.Value),
        };
        var tools = new StudioToolDetector().DetectAll(options);
        foreach (var tool in tools.Where(tool => tool.Found && !string.IsNullOrWhiteSpace(tool.ExecutablePath)))
        {
            var key = tool.Kind switch
            {
                StudioToolKind.UAssetGui => "UAssetGuiPath",
                StudioToolKind.FModel => "FModelPath",
                StudioToolKind.Blender => "BlenderPath",
                StudioToolKind.Retoc => "RetocPath",
                StudioToolKind.Repak => "RepakPath",
                _ => null,
            };
            var field = key is null ? null : Fields.FirstOrDefault(candidate => candidate.Key == key);
            if (field is not null && string.IsNullOrWhiteSpace(field.Value))
            {
                field.Value = tool.ExecutablePath!;
                detected++;
            }
        }

        var editorField = Fields.First(field => field.Key == "UnrealEditorPath");
        if (string.IsNullOrWhiteSpace(editorField.Value))
        {
            var editor = UnrealCookService.ResolveEditorExecutable(null);
            if (editor is not null)
            {
                editorField.Value = editor;
                detected++;
            }
        }

        StatusIsError = false;
        StatusText = detected == 0
            ? "No additional tools were auto-detected. Enter paths manually or leave fields empty."
            : $"Detected {detected} path(s) as suggestions. Press SAVE SETTINGS to persist them.";
        Raise(nameof(ConfiguredCountText));
        Raise(nameof(HasUnsavedChanges));
        return detected;
    }

    private PathFieldViewModel Add(
        string key,
        string label,
        string hint,
        PathFieldKind kind,
        string[] extensions,
        Func<string, bool> existsCheck,
        string? value)
    {
        return new PathFieldViewModel(key, label, hint, kind, extensions, existsCheck, value);
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(PathFieldViewModel.Value))
        {
            Raise(nameof(ConfiguredCountText));
            Raise(nameof(HasUnsavedChanges));
        }
    }

    private string? ReadSetting(string key) => key switch
    {
        "UnrealEditorPath" => _settings.UnrealEditorPath,
        "UnrealProjectPath" => _settings.UnrealProjectPath,
        "GameBuildPath" => _settings.GameBuildPath,
        "PaksFolder" => _settings.PaksFolder,
        "ExportRoot" => _settings.ExportRoot,
        "CookStagingRoot" => _settings.CookStagingRoot,
        "WorkspaceRoot" => _settings.WorkspaceRoot,
        "UAssetGuiPath" => _settings.UAssetGuiPath,
        "FModelPath" => _settings.FModelPath,
        "BlenderPath" => _settings.BlenderPath,
        "RetocPath" => _settings.RetocPath,
        "RepakPath" => _settings.RepakPath,
        "UnrealPakPath" => _settings.UnrealPakPath,
        "MappingsPath" => _settings.MappingsPath,
        "RawAssetsFolder" => _settings.RawAssetsFolder,
        _ => null,
    };

    private void WriteSetting(string key, string? value)
    {
        switch (key)
        {
            case "UnrealEditorPath": _settings.UnrealEditorPath = value; break;
            case "UnrealProjectPath": _settings.UnrealProjectPath = value; break;
            case "GameBuildPath": _settings.GameBuildPath = value; break;
            case "PaksFolder": _settings.PaksFolder = value; break;
            case "ExportRoot": _settings.ExportRoot = value; break;
            case "CookStagingRoot": _settings.CookStagingRoot = value; break;
            case "WorkspaceRoot": _settings.WorkspaceRoot = value; break;
            case "UAssetGuiPath": _settings.UAssetGuiPath = value; break;
            case "FModelPath": _settings.FModelPath = value; break;
            case "BlenderPath": _settings.BlenderPath = value; break;
            case "RetocPath": _settings.RetocPath = value; break;
            case "RepakPath": _settings.RepakPath = value; break;
            case "UnrealPakPath": _settings.UnrealPakPath = value; break;
            case "MappingsPath": _settings.MappingsPath = value; break;
            case "RawAssetsFolder": _settings.RawAssetsFolder = value; break;
        }
    }

    private Dictionary<string, string?> Snapshot() => Fields.ToDictionary(field => field.Key, field => ReadSetting(field.Key));

    private void Restore(Dictionary<string, string?> snapshot)
    {
        foreach (var pair in snapshot)
        {
            WriteSetting(pair.Key, pair.Value);
        }
    }
}
