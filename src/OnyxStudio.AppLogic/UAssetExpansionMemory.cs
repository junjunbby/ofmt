namespace OnyxStudio.AppLogic;

/// <summary>How the UAsset tree is expanded when an asset is opened.</summary>
public enum UAssetExpandMode
{
    Default,
    All,
    Collapsed,
}

/// <summary>
/// Pure expansion state for the UAsset workbench tree. Keeps the configured preference, the current
/// mode/overrides and a per-asset session memory. The UI only calls these methods and re-reads the
/// values; no WinUI type is needed, so the logic is unit-testable on any platform.
/// </summary>
public sealed class UAssetExpansionMemory
{
    private readonly Dictionary<string, bool> _overrides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SavedState> _memory = new(StringComparer.OrdinalIgnoreCase);

    public UAssetExpandMode PreferenceMode { get; private set; } = UAssetExpandMode.Default;

    public bool Remember { get; private set; } = true;

    public UAssetExpandMode CurrentMode { get; private set; } = UAssetExpandMode.Default;

    public IReadOnlyDictionary<string, bool> Overrides => _overrides;

    public int RememberedAssetCount => _memory.Count;

    public static UAssetExpandMode ParseMode(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "all" => UAssetExpandMode.All,
            "collapsed" => UAssetExpandMode.Collapsed,
            _ => UAssetExpandMode.Default,
        };

    public static string ModeName(UAssetExpandMode mode) => mode switch
    {
        UAssetExpandMode.All => "All",
        UAssetExpandMode.Collapsed => "Collapsed",
        _ => "Default",
    };

    public static string RowKey(int exportIndex, string path) => $"{exportIndex}:{path}";

    /// <summary>Applies the Settings values without loading a specific asset.</summary>
    public void SetPreferences(string? expandOnOpen, bool rememberExpansion)
    {
        PreferenceMode = ParseMode(expandOnOpen);
        Remember = rememberExpansion;
    }

    /// <summary>Stores the current mode/overrides under the asset key when remembering is enabled.</summary>
    public void SaveForAsset(string? assetKey)
    {
        if (!Remember || string.IsNullOrWhiteSpace(assetKey))
        {
            return;
        }

        _memory[assetKey] = new SavedState(CurrentMode, new Dictionary<string, bool>(_overrides, StringComparer.Ordinal));
    }

    /// <summary>
    /// Starts from the configured preference, then restores a remembered state for the asset key
    /// (when remembering is enabled and a saved state exists).
    /// </summary>
    public void RestoreForAsset(string? assetKey)
    {
        _overrides.Clear();
        CurrentMode = PreferenceMode;
        if (Remember && !string.IsNullOrWhiteSpace(assetKey) && _memory.TryGetValue(assetKey, out var saved))
        {
            CurrentMode = saved.Mode;
            foreach (var pair in saved.Overrides)
            {
                _overrides[pair.Key] = pair.Value;
            }
        }
    }

    /// <summary>Expansion state of one row, including manual overrides and active filter text.</summary>
    public bool IsRowExpanded(int exportIndex, string path, int depth, bool hasChildren, bool filterActive = false)
    {
        if (!hasChildren)
        {
            return false;
        }

        if (filterActive)
        {
            return true;
        }

        if (_overrides.TryGetValue(RowKey(exportIndex, path), out var toggle))
        {
            return toggle;
        }

        return CurrentMode switch
        {
            UAssetExpandMode.All => true,
            UAssetExpandMode.Collapsed => false,
            _ => depth == 0,
        };
    }

    /// <summary>
    /// Toggles a manual override for one row. Rows without children and rows while a filter is active
    /// cannot be toggled. Returns true when the state changed.
    /// </summary>
    public bool ToggleRow(int exportIndex, string path, bool currentlyExpanded, bool hasChildren, bool filterActive)
    {
        if (!hasChildren || filterActive || string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        _overrides[RowKey(exportIndex, path)] = !currentlyExpanded;
        return true;
    }

    public void ExpandAll()
    {
        CurrentMode = UAssetExpandMode.All;
        _overrides.Clear();
    }

    public void CollapseAll()
    {
        CurrentMode = UAssetExpandMode.Collapsed;
        _overrides.Clear();
    }

    /// <summary>Applies the effective expansion mode for a filter: filter matches always open.</summary>
    public void ApplyFilterExpansion(bool filterActive)
    {
        if (filterActive)
        {
            CurrentMode = UAssetExpandMode.All;
        }
    }

    public void ForgetAll()
    {
        _memory.Clear();
    }

    private sealed record SavedState(UAssetExpandMode Mode, Dictionary<string, bool> Overrides);
}
