using System.Text.Json;

namespace OnyxStudio.Infrastructure.Settings;

public sealed class AppSettings
{
    public string? UnrealEditorPath { get; set; }

    public string? UnrealProjectPath { get; set; }

    public string? GameBuildPath { get; set; }

    public string? PaksFolder { get; set; }

    public string? ExportRoot { get; set; }

    public string? CookStagingRoot { get; set; }

    public string? WorkspaceRoot { get; set; }

    public string? UAssetGuiPath { get; set; }

    public string? FModelPath { get; set; }

    public string? BlenderPath { get; set; }

    public string? RetocPath { get; set; }

    public string? RepakPath { get; set; }

    /// <summary>Optional path to UnrealPak.exe from UE 4.26. Empty = built-in classic pak packer.</summary>
    public string? UnrealPakPath { get; set; }

    public string? MappingsPath { get; set; }

    /// <summary>Folder with raw source assets (textures, sounds, meshes) edited in the Raw Assets tab.</summary>
    public string? RawAssetsFolder { get; set; }

    /// <summary>
    /// UAssetGUI-style map struct type overrides for unversioned map properties.
    /// Key = map property name, Value = "KeyStructType:ValueStructType" (one side may stay empty).
    /// </summary>
    public Dictionary<string, string> MapStructTypeOverrides { get; set; } = new(StringComparer.Ordinal);

    /// <summary>User-interface preferences. Paths and tools are stored next to this block in the same global settings.json.</summary>
    public UiSettings Ui { get; set; } = new();

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        LegacyDataMigration.CurrentFolderName,
        "settings.json");

    public static string ResolvePath(string? path) =>
        string.IsNullOrWhiteSpace(path) ? SettingsPath : Path.GetFullPath(path.Trim().Trim('"'));

    public static AppSettings Load(string? path = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            LegacyDataMigration.EnsureMigrated();
        }

        var full = ResolvePath(path);
        try
        {
            if (!File.Exists(full))
            {
                return new AppSettings();
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(full)) ?? new AppSettings();
            settings.Ui ??= new UiSettings();
            settings.Ui.Normalize();
            settings.NormalizePaths();
            return settings;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return new AppSettings();
        }
    }

    public void Save(string? path = null)
    {
        var full = ResolvePath(path);
        Ui ??= new UiSettings();
        Ui.Normalize();
        NormalizePaths();
        var directory = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        var temp = full + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            File.WriteAllText(temp, json);
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try
                {
                    File.Delete(temp);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }

    /// <summary>Trims whitespace and surrounding quotes from every configured path; empty values become null (auto-detect).</summary>
    public void NormalizePaths()
    {
        UnrealEditorPath = CleanPath(UnrealEditorPath);
        UnrealProjectPath = CleanPath(UnrealProjectPath);
        GameBuildPath = CleanPath(GameBuildPath);
        PaksFolder = CleanPath(PaksFolder);
        ExportRoot = CleanPath(ExportRoot);
        CookStagingRoot = CleanPath(CookStagingRoot);
        WorkspaceRoot = CleanPath(WorkspaceRoot);
        UAssetGuiPath = CleanPath(UAssetGuiPath);
        FModelPath = CleanPath(FModelPath);
        BlenderPath = CleanPath(BlenderPath);
        RetocPath = CleanPath(RetocPath);
        RepakPath = CleanPath(RepakPath);
        UnrealPakPath = CleanPath(UnrealPakPath);
        MappingsPath = CleanPath(MappingsPath);
        RawAssetsFolder = CleanPath(RawAssetsFolder);
        MapStructTypeOverrides ??= new(StringComparer.Ordinal);
        var cleanedOverrides = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in MapStructTypeOverrides)
        {
            var key = (pair.Key ?? string.Empty).Trim();
            var value = (pair.Value ?? string.Empty).Trim();
            var colon = value.IndexOf(':');
            if (colon >= 0)
            {
                var keyType = value[..colon].Trim();
                var valueType = value[(colon + 1)..].Trim();
                value = keyType.Length + valueType.Length > 0 ? $"{keyType}:{valueType}" : string.Empty;
            }

            if (key.Length > 0 && value.Length > 0)
            {
                cleanedOverrides[key] = value;
            }
        }

        MapStructTypeOverrides = cleanedOverrides;
    }

    private static string? CleanPath(string? value)
    {
        var cleaned = (value ?? string.Empty).Trim().Trim('"').Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}

/// <summary>
/// All options in the Settings workspace. They affect only the Onyx Studio surface:
/// colours, type scale, spacing, number highlighting, the 3D viewport, column widths and startup.
/// Values are normalized on load and save so a hand-edited settings.json cannot break the UI.
/// </summary>
public sealed class UiSettings
{
    public const string ThemeBlack = "Black";
    public const string AccentNeutral = "Neutral";
    public const string DefaultFontSize = "Normal";
    public const string DefaultDensity = "Normal";
    public const string DefaultNumberColor = "Ice";
    public const string DefaultLighting = "Studio";
    public const string WorkspaceLibrary = "Library";
    public const string WorkspaceItemStudio = "ItemStudio";
    public const string WorkspaceUAsset = "UAsset";
    public const string WorkspaceModTools = "ModTools";
    public const string WorkspaceRawCooking = "RawCooking";
    public const int MinSidebarWidth = 220;
    public const int MaxSidebarWidth = 360;

    public static readonly IReadOnlyList<string> Themes = [ThemeBlack];
    public static readonly IReadOnlyList<string> Accents = [AccentNeutral, "Ice", "Gold", "Mint", "Rose"];
    public static readonly IReadOnlyList<string> FontSizes = ["Compact", "Normal", "Large"];
    public static readonly IReadOnlyList<string> Densities = ["Compact", "Normal", "Comfortable"];
    public static readonly IReadOnlyList<string> NumberColors = ["Ice", "Gold", "Mint", "Rose", "White"];
    public static readonly IReadOnlyList<string> LightingProfiles = ["Studio", "Soft", "Contrast"];
    public static readonly IReadOnlyList<string> Workspaces = [WorkspaceLibrary, WorkspaceItemStudio, WorkspaceUAsset, WorkspaceModTools, WorkspaceRawCooking];
    public const string UAssetExpandDefault = "Default";
    public const string UAssetExpandAll = "All";
    public const string UAssetExpandCollapsed = "Collapsed";
    public static readonly IReadOnlyList<string> UAssetExpandModes = [UAssetExpandDefault, UAssetExpandAll, UAssetExpandCollapsed];

    public string Theme { get; set; } = ThemeBlack;

    public string AccentColor { get; set; } = AccentNeutral;

    public string FontSize { get; set; } = DefaultFontSize;

    public string Density { get; set; } = DefaultDensity;

    public bool NumberHighlight { get; set; } = true;

    public string NumberColor { get; set; } = DefaultNumberColor;

    public bool ViewportGrid { get; set; } = true;

    public string ViewportLighting { get; set; } = DefaultLighting;

    public bool ViewportAutoRotate { get; set; }

    public int SidebarWidth { get; set; } = 264;

    public string DefaultWorkspace { get; set; } = WorkspaceLibrary;

    public bool RememberLastWorkspace { get; set; } = true;

    public string LastWorkspace { get; set; } = WorkspaceLibrary;

    /// <summary>How the UAsset property tree starts after opening an asset (Default expands roots, All expands everything, Collapsed hides children).</summary>
    public string UAssetExpandOnOpen { get; set; } = UAssetExpandDefault;

    /// <summary>Remember expanded/collapsed rows per asset for this session.</summary>
    public bool UAssetRememberExpansion { get; set; } = true;

    /// <summary>Hide read-only leaf rows in the UAsset property tree (containers stay visible).</summary>
    public bool UAssetHideReadOnly { get; set; }

    public double FontScale => FontSize switch
    {
        "Compact" => 0.9,
        "Large" => 1.15,
        _ => 1.0,
    };

    public double DensityScale => Density switch
    {
        "Compact" => 0.82,
        "Comfortable" => 1.16,
        _ => 1.0,
    };

    public void Normalize()
    {
        Theme = NormalizeChoice(Theme, Themes, ThemeBlack);
        AccentColor = NormalizeChoice(AccentColor, Accents, AccentNeutral);
        FontSize = NormalizeChoice(FontSize, FontSizes, DefaultFontSize);
        Density = NormalizeChoice(Density, Densities, DefaultDensity);
        NumberColor = NormalizeChoice(NumberColor, NumberColors, DefaultNumberColor);
        ViewportLighting = NormalizeChoice(ViewportLighting, LightingProfiles, DefaultLighting);
        DefaultWorkspace = NormalizeChoice(DefaultWorkspace, Workspaces, WorkspaceLibrary);
        LastWorkspace = NormalizeChoice(LastWorkspace, Workspaces, WorkspaceLibrary);
        UAssetExpandOnOpen = NormalizeChoice(UAssetExpandOnOpen, UAssetExpandModes, UAssetExpandDefault);
        SidebarWidth = Math.Clamp(SidebarWidth == 0 ? 264 : SidebarWidth, MinSidebarWidth, MaxSidebarWidth);
    }

    public UiSettings Clone() => (UiSettings)MemberwiseClone();

    /// <summary>Value comparison used to detect unsaved changes in the settings form.</summary>
    public bool ContentEquals(UiSettings? other)
    {
        if (other is null)
        {
            return false;
        }

        var left = Clone();
        var right = other.Clone();
        left.Normalize();
        right.Normalize();
        return left.Theme == right.Theme &&
               left.AccentColor == right.AccentColor &&
               left.FontSize == right.FontSize &&
               left.Density == right.Density &&
               left.NumberHighlight == right.NumberHighlight &&
               left.NumberColor == right.NumberColor &&
               left.ViewportGrid == right.ViewportGrid &&
               left.ViewportLighting == right.ViewportLighting &&
               left.ViewportAutoRotate == right.ViewportAutoRotate &&
               left.SidebarWidth == right.SidebarWidth &&
               left.DefaultWorkspace == right.DefaultWorkspace &&
               left.RememberLastWorkspace == right.RememberLastWorkspace &&
               left.LastWorkspace == right.LastWorkspace &&
               left.UAssetExpandOnOpen == right.UAssetExpandOnOpen &&
               left.UAssetRememberExpansion == right.UAssetRememberExpansion &&
               left.UAssetHideReadOnly == right.UAssetHideReadOnly;
    }

    private static string NormalizeChoice(string? value, IReadOnlyList<string> allowed, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        foreach (var option in allowed)
        {
            if (string.Equals(option, value.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return option;
            }
        }

        return fallback;
    }
}
