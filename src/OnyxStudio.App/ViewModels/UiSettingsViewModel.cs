using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Theme;
using OnyxStudio.Infrastructure.Settings;

namespace OnyxStudio.App.ViewModels;

/// <summary>
/// Draft editor for the UI settings workspace. Every change stays in the draft until
/// SAVE SETTINGS is pressed; saving normalizes, writes settings.json and applies the result live.
/// Paths and tool locations are edited in <see cref="PathSettingsViewModel"/> and saved in the same
/// global settings.json.
/// </summary>
public sealed class UiSettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly Action<UiSettings> _apply;
    private UiSettings _draft = new();
    private bool _statusIsError;
    private string _statusText = string.Empty;

    public UiSettingsViewModel(AppSettings settings, Action<UiSettings> apply)
    {
        _settings = settings;
        _apply = apply;
        var source = settings.Ui ?? new UiSettings();
        source.Normalize();
        LoadDraft(source);
        _statusText = $"Settings load at startup from {AppSettings.ResolvePath(null)}";
    }

    public IReadOnlyList<string> ThemeOptions => UiSettings.Themes;
    public IReadOnlyList<string> AccentOptions => UiSettings.Accents;
    public IReadOnlyList<string> FontSizeOptions => UiSettings.FontSizes;
    public IReadOnlyList<string> DensityOptions => UiSettings.Densities;
    public IReadOnlyList<string> NumberColorOptions => UiSettings.NumberColors;
    public IReadOnlyList<string> LightingOptions => UiSettings.LightingProfiles;
    public IReadOnlyList<string> WorkspaceOptions { get; } = ["Library", "Item Studio", "UAsset", "Raw Assets / Cooking"];
    public IReadOnlyList<string> UAssetExpandOptions { get; } = UiSettings.UAssetExpandModes;
    public string SettingsPathText => AppSettings.ResolvePath(null);

    /// <summary>True while the form differs from the saved UI settings; CLOSE asks before discarding.</summary>
    public bool HasUnsavedChanges => !_draft.ContentEquals(_settings.Ui);

    public string SelectedTheme
    {
        get => _draft.Theme;
        set
        {
            if (SetDraft(value, v => _draft.Theme = v))
            {
                Raise(nameof(ThemeHint));
            }
        }
    }

    public string AccentColor
    {
        get => _draft.AccentColor;
        set
        {
            if (SetDraft(value, v => _draft.AccentColor = v))
            {
                Raise(nameof(AccentPreviewBrush));
                Raise(nameof(AccentPreviewHex));
                Raise(nameof(AccentHint));
            }
        }
    }

    public string FontSize
    {
        get => _draft.FontSize;
        set
        {
            if (SetDraft(value, v => _draft.FontSize = v))
            {
                Raise(nameof(FontScaleLabel));
                Raise(nameof(FontHint));
            }
        }
    }

    public string Density
    {
        get => _draft.Density;
        set
        {
            if (SetDraft(value, v => _draft.Density = v))
            {
                Raise(nameof(DensityHint));
            }
        }
    }

    public bool NumberHighlight
    {
        get => _draft.NumberHighlight;
        set
        {
            if (SetDraft(value, v => _draft.NumberHighlight = v))
            {
                Raise(nameof(NumberHint));
            }
        }
    }

    public string NumberColor
    {
        get => _draft.NumberColor;
        set
        {
            if (SetDraft(value, v => _draft.NumberColor = v))
            {
                Raise(nameof(NumberPreviewBrush));
                Raise(nameof(NumberPreviewHex));
                Raise(nameof(NumberHint));
            }
        }
    }

    public bool ViewportGrid
    {
        get => _draft.ViewportGrid;
        set
        {
            if (SetDraft(value, v => _draft.ViewportGrid = v))
            {
                Raise(nameof(ViewportHint));
            }
        }
    }

    public string ViewportLighting
    {
        get => _draft.ViewportLighting;
        set
        {
            if (SetDraft(value, v => _draft.ViewportLighting = v))
            {
                Raise(nameof(ViewportHint));
            }
        }
    }

    public bool ViewportAutoRotate
    {
        get => _draft.ViewportAutoRotate;
        set
        {
            if (SetDraft(value, v => _draft.ViewportAutoRotate = v))
            {
                Raise(nameof(ViewportHint));
            }
        }
    }

    public double SidebarWidth
    {
        get => _draft.SidebarWidth;
        set
        {
            var clamped = (int)Math.Round(Math.Clamp(value, UiSettings.MinSidebarWidth, UiSettings.MaxSidebarWidth));
            if (SetDraft(clamped, v => _draft.SidebarWidth = v))
            {
                Raise(nameof(SidebarWidthLabel));
            }
        }
    }

    public string DefaultWorkspace
    {
        get => WorkspaceLabel(_draft.DefaultWorkspace);
        set => SetDraft(WorkspaceValue(value), v => _draft.DefaultWorkspace = v);
    }

    public bool RememberLastWorkspace
    {
        get => _draft.RememberLastWorkspace;
        set => SetDraft(value, v => _draft.RememberLastWorkspace = v);
    }

    public string UAssetExpandOnOpen
    {
        get => _draft.UAssetExpandOnOpen;
        set
        {
            if (SetDraft(value, v => _draft.UAssetExpandOnOpen = v))
            {
                Raise(nameof(UAssetHint));
            }
        }
    }

    public bool UAssetRememberExpansion
    {
        get => _draft.UAssetRememberExpansion;
        set
        {
            if (SetDraft(value, v => _draft.UAssetRememberExpansion = v))
            {
                Raise(nameof(UAssetHint));
            }
        }
    }

    public bool UAssetHideReadOnly
    {
        get => _draft.UAssetHideReadOnly;
        set
        {
            if (SetDraft(value, v => _draft.UAssetHideReadOnly = v))
            {
                Raise(nameof(UAssetHint));
            }
        }
    }

    public string UAssetHint => $"When an asset opens, the property tree shows top-level rows ({UAssetExpandOnOpen.ToLowerInvariant()}). Remembered expansion: {(UAssetRememberExpansion ? "on; manual expand/collapse per asset is kept for this session" : "off; every open uses the default above")}. Read-only rows: {(UAssetHideReadOnly ? "hidden in the tree (still present in the asset and JSON; use the CONTAINER or JSON tab to inspect them)" : "shown in grey")}.";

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

    public string ThemeHint => "The black studio theme is fixed. Accent colour changes buttons, progress bars, focus highlights and the brand mark; surfaces stay black.";

    public string AccentHint => $"{AccentColor} accent {AccentHex(AccentColor)} · applied to the whole window after saving.";

    public string AccentPreviewHex => AccentHex(AccentColor);

    public Brush AccentPreviewBrush => StudioPalette.Brush(UiAppearance.AccentColor(AccentColor));

    public string FontScaleLabel => $"{_draft.FontScale * 100:0} % of the normal type size";

    public string FontHint => "Changes text sizes across the window. Number fields, number values and fixed widths/heights scale with the rest of the UI.";

    public string DensityHint => "Scales margins, paddings, spacing and fixed widths/heights between panels. Compact fits more on screen; Comfortable adds air.";

    public string NumberHint => NumberHighlight
        ? $"Numbers are highlighted in {NumberColor.ToLowerInvariant()} ({NumberColorHex(NumberColor)}) on item cards, property rows, JSON and dialogs. Diff colours stay semantic (old red, new gold) so changes remain readable."
        : "Number highlighting is off: values render in the normal text colour without bold monospace number runs. Diff colours stay semantic (old red, new gold).";

    public string NumberPreviewHex => NumberColorHex(NumberColor);

    public Brush NumberPreviewBrush => StudioPalette.Brush(UiAppearance.NumberColor(NumberColor));

    public string ViewportHint => $"Lighting profile: {ViewportLighting}. Grid: {(ViewportGrid ? "on" : "off")}. Auto-rotation: {(ViewportAutoRotate ? "on" : "off")}.";

    public string SidebarWidthLabel => $"{_draft.SidebarWidth} px";

    public bool Save()
    {
        var previous = _settings.Ui;
        var candidate = _draft.Clone();
        candidate.Normalize();
        try
        {
            _settings.Ui = candidate;
            _settings.Save();
            _apply(candidate.Clone());
            StatusIsError = false;
            StatusText = $"Saved UI settings to {SettingsPathText} at {DateTime.Now:HH:mm:ss} and applied them.";
            Raise(nameof(HasUnsavedChanges));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _settings.Ui = previous;
            StatusIsError = true;
            StatusText = $"Could not save settings: {exception.Message}";
        }

        return !StatusIsError;
    }

    public void ResetDefaults()
    {
        LoadDraft(new UiSettings());
        StatusIsError = false;
        StatusText = "Defaults restored in the form. Press SAVE SETTINGS to apply and persist them.";
        Raise(nameof(HasUnsavedChanges));
    }

    public void ReloadFrom(UiSettings source)
    {
        var copy = source.Clone();
        copy.Normalize();
        LoadDraft(copy);
    }

    private void LoadDraft(UiSettings source)
    {
        _draft = source;
        Raise(nameof(SelectedTheme));
        Raise(nameof(AccentColor));
        Raise(nameof(FontSize));
        Raise(nameof(Density));
        Raise(nameof(NumberHighlight));
        Raise(nameof(NumberColor));
        Raise(nameof(ViewportGrid));
        Raise(nameof(ViewportLighting));
        Raise(nameof(ViewportAutoRotate));
        Raise(nameof(SidebarWidth));
        Raise(nameof(DefaultWorkspace));
        Raise(nameof(RememberLastWorkspace));
        Raise(nameof(UAssetExpandOnOpen));
        Raise(nameof(UAssetRememberExpansion));
        Raise(nameof(UAssetHideReadOnly));
        Raise(nameof(UAssetHint));
        Raise(nameof(ThemeHint));
        Raise(nameof(AccentHint));
        Raise(nameof(AccentPreviewHex));
        Raise(nameof(AccentPreviewBrush));
        Raise(nameof(FontScaleLabel));
        Raise(nameof(FontHint));
        Raise(nameof(DensityHint));
        Raise(nameof(NumberHint));
        Raise(nameof(NumberPreviewHex));
        Raise(nameof(NumberPreviewBrush));
        Raise(nameof(ViewportHint));
        Raise(nameof(SidebarWidthLabel));
        Raise(nameof(HasUnsavedChanges));
    }

    private bool SetDraft<T>(T value, Action<T> apply, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        var current = propertyName is not null ? GetType().GetProperty(propertyName!)?.GetValue(this) : null;
        apply(value);
        _draft.Normalize();
        Raise(propertyName);
        Raise(nameof(HasUnsavedChanges));
        return !Equals(current, value);
    }

    private static string WorkspaceLabel(string value) => value switch
    {
        UiSettings.WorkspaceItemStudio => "Item Studio",
        UiSettings.WorkspaceUAsset => "UAsset",
        UiSettings.WorkspaceRawCooking => "Raw Assets / Cooking",
        _ => "Library",
    };

    private static string WorkspaceValue(string? label) => (label ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "item studio" or "itemstudio" => UiSettings.WorkspaceItemStudio,
        "uasset" => UiSettings.WorkspaceUAsset,
        "raw assets / cooking" or "rawcooking" or "raw" or "cooking" => UiSettings.WorkspaceRawCooking,
        _ => UiSettings.WorkspaceLibrary,
    };

    private static string AccentHex(string accent) => UiAppearance.AccentHex(accent);

    private static string NumberColorHex(string color) => UiAppearance.NumberColorHex(color);
}
