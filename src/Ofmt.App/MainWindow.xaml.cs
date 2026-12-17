using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Ofmt.App.Controls;
using Ofmt.App.Services;
using Ofmt.App.Theme;
using Ofmt.App.ViewModels;
using Ofmt.AppLogic;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;
using Ofmt.Assets;
using Ofmt.Core;
using Ofmt.Core.Models;
using Ofmt.Infrastructure.Blender;
using Ofmt.Infrastructure.Logging;
using Ofmt.Infrastructure.Settings;
using Ofmt.Infrastructure.Unreal;
using Ofmt.Pipeline;
using Ofmt.Runtime.Cooking;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Media.Core;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Ofmt.App;

public sealed partial class MainWindow : Window
{
    private readonly AssetCatalog _catalog;
    private readonly ThumbnailStore _thumbnails;
    private readonly AssetImportService _importService;
    private readonly PrototypePipeline _pipeline = new();
    private readonly BlenderService _blender = new();
    private readonly UnrealProbe _unrealProbe = new();
    private readonly AppSettings _settings;
    private readonly FileLogger _logger;
    private readonly ViewportHost _viewport;
    private readonly ViewportHost _itemViewport;
    private readonly DispatcherTimer _searchTimer;
    private bool _itemViewportInitialized;
    private bool _viewportInitialized;
    private bool _itemToolsLoaded;
    private bool _startupHandled;
    private bool _applyingUiSettings;
    private bool _uiSettingsApplied;
    private bool _settingsOpen;
    private string? _appliedMappingsPath;
    private string _currentWorkspace = UiSettings.WorkspaceLibrary;
    private string _currentItemWorkspace = UiSettings.WorkspaceLibrary;
    private bool _syncingFilters;
    private bool _smokeTest;
    private string? _smokeResultPath;
    private string? _smokeAssetsFolder;
    private string? _smokeAssetsResultPath;
    private int _holdSeconds;
    private ViewportStats? _lastViewportStats;

    public MainWindow()
    {
        _settings = AppSettings.Load();
        InitializeComponent();
        UiAppearance.ExcludeColumn(BrowserSidebarColumn);
        _logger = new FileLogger();
        _catalog = new AssetCatalog(GetOption("--catalog"));
        _thumbnails = new ThumbnailStore(GetOption("--thumbs"));
        _viewport = new ViewportHost(ViewportWebView);
        _itemViewport = new ViewportHost(ItemViewportWebView, "item");
        WeaponViewModel = new WeaponModdingViewModel(_itemViewport, _settings);
        UAssetViewModel = new UAssetWorkbenchViewModel();
        RawCookingViewModel = new RawCookingViewModel(_settings);
        ModToolsViewModel = new ModToolsViewModel(_settings);
        RawCookingViewModel.AddToItemModRequested = asset =>
        {
            WeaponViewModel.AddCookedRawAsset(asset);
            _ = ShowItemStudioAsync();
        };
        UAssetViewModel.SetMapOverrides(_settings.MapStructTypeOverrides);
        UAssetViewModel.Configure(_settings.Ui);
        _appliedMappingsPath = _settings.MappingsPath;
        if (!string.IsNullOrWhiteSpace(_settings.MappingsPath))
        {
            UAssetViewModel.MappingsPath = _settings.MappingsPath!;
        }
        _itemViewport.Diagnostic += message =>
        {
            _logger.Info(message);
            WeaponViewModel.Log(message);
        };
        _importService = new AssetImportService(_catalog, _thumbnails, _viewport);
        ViewModel = new AssetBrowserViewModel(
            _catalog,
            _importService,
            _thumbnails,
            _viewport,
            _pipeline,
            _settings,
            _logger,
            _blender,
            _unrealProbe);
        _viewport.Diagnostic += message =>
        {
            _logger.Info(message);
            ViewModel.Log(message);
        };
        RootGrid.DataContext = ViewModel;
        SettingsViewModel = new UiSettingsViewModel(_settings, ApplyUiSettings);
        SettingsViewModel.ReloadFrom(_settings.Ui);
        PathsViewModel = new PathSettingsViewModel(_settings);

        _applyingUiSettings = true;
        UiAppearance.ApplyAccent(_settings.Ui.AccentColor);
        NumberText.ApplyDisplayOptions(_settings.Ui.NumberHighlight, _settings.Ui.FontScale, UiAppearance.NumberColor(_settings.Ui.NumberColor));
        UiAppearance.ApplyNumberBrushes();
        ApplySidebarWidth();
        SyncViewportToggles();
        _applyingUiSettings = false;

        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _searchTimer.Tick += async (_, _) =>
        {
            _searchTimer.Stop();
            await ViewModel.SetSearchAsync(SearchBox.Text);
        };

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarDragArea);
        AppWindow.Resize(new SizeInt32(1520, 980));
        AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonForegroundColor = StudioPalette.TextPrimary;
        AppWindow.TitleBar.ButtonHoverBackgroundColor = StudioPalette.SurfaceHover;
        AppWindow.TitleBar.ButtonHoverForegroundColor = StudioPalette.TextPrimary;
        AppWindow.TitleBar.ButtonPressedBackgroundColor = StudioPalette.SurfacePressed;
        AppWindow.TitleBar.ButtonPressedForegroundColor = StudioPalette.TextPrimary;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveForegroundColor = StudioPalette.TextTertiary;

        RootGrid.Loaded += OnRootLoaded;
        RootGrid.LayoutUpdated += OnRootLayoutUpdated;
        Closed += OnClosed;
    }

    public AssetBrowserViewModel ViewModel { get; }

    public WeaponModdingViewModel WeaponViewModel { get; }

    public UAssetWorkbenchViewModel UAssetViewModel { get; }

    public ModToolsViewModel ModToolsViewModel { get; }

    public RawCookingViewModel RawCookingViewModel { get; }

    public PathSettingsViewModel PathsViewModel { get; }

    public UiSettingsViewModel SettingsViewModel { get; }

    private void OnRootLayoutUpdated(object? sender, object e)
    {
        if (!_uiSettingsApplied || _applyingUiSettings)
        {
            return;
        }

        if (UiAppearance.FontScale == 1.0 && UiAppearance.DensityScale == 1.0)
        {
            return;
        }

        UiAppearance.ApplyScales(RootGrid);
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        if (_startupHandled)
        {
            return;
        }

        _startupHandled = true;
        ParseArguments();
        UiAppearance.Apply(RootGrid, _settings.Ui);
        _uiSettingsApplied = true;
        try
        {
            await _viewport.InitializeAsync();
            _viewportInitialized = true;
            ViewModel.Log("WebView2 viewport initialized with local Three.js.", LogLevel.Success);
            await ApplyViewportOptionsAsync();
        }
        catch (Exception exception)
        {
            _logger.Error("Viewport initialization failed.", exception);
            ViewModel.Log($"Viewport unavailable: {exception.Message}", LogLevel.Error);
            if (_smokeTest || _smokeAssetsFolder is not null)
            {
                await WriteSmokeFailureAsync(exception.Message);
            }

            return;
        }

        try
        {
            await ViewModel.InitializeAsync();
        }
        catch (Exception exception)
        {
            _logger.Error("Asset browser initialization failed.", exception);
            ViewModel.Log($"Asset browser initialization failed: {exception.Message}", LogLevel.Error);
            if (_smokeTest || _smokeAssetsFolder is not null)
            {
                await WriteSmokeFailureAsync(exception.Message);
            }

            return;
        }

        _ = WeaponViewModel.RefreshToolsAsync();
        if (_smokeAssetsFolder is not null)
        {
            await RunAssetSmokeAsync(_smokeAssetsFolder, _smokeAssetsResultPath);
            return;
        }

        if (_smokeTest)
        {
            await RunLegacySmokeTestAsync();
            return;
        }

        var startupAsset = GetOption("--asset");
        if (!string.IsNullOrWhiteSpace(startupAsset))
        {
            await ImportAndSelectAsync(startupAsset);
            return;
        }

        var startupWorkspace = _settings.Ui.RememberLastWorkspace
            ? _settings.Ui.LastWorkspace
            : _settings.Ui.DefaultWorkspace;
        await OpenWorkspaceAsync(startupWorkspace);
    }

    private void ParseArguments()
    {
        var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
        _smokeTest = arguments.Any(value => string.Equals(value, "--smoke-test", StringComparison.OrdinalIgnoreCase));
        _smokeResultPath = _smokeTest ? GetSmokeResultPath() : null;
        _holdSeconds = int.TryParse(GetOption("--hold-seconds"), out var seconds) ? Math.Clamp(seconds, 0, 60) : 0;

        var smokeAssetsIndex = Array.FindIndex(
            arguments,
            value => string.Equals(value, "--smoke-assets", StringComparison.OrdinalIgnoreCase));
        if (smokeAssetsIndex >= 0 && smokeAssetsIndex + 2 < arguments.Length)
        {
            _smokeAssetsFolder = arguments[smokeAssetsIndex + 1];
            _smokeAssetsResultPath = arguments[smokeAssetsIndex + 2];
        }

        var blenderPath = GetOption("--blender");
        if (!string.IsNullOrWhiteSpace(blenderPath))
        {
            _settings.BlenderPath = blenderPath;
            ViewModel.ApplyBlender(_blender.Locate(blenderPath));
        }
    }

    private async Task ImportAndSelectAsync(string path)
    {
        if (!File.Exists(path))
        {
            ViewModel.Log($"File not found: {path}", LogLevel.Error);
            return;
        }

        await ViewModel.ImportPathsAsync([path]);
        var page = await _catalog.QueryAsync(new AssetQuery
        {
            Search = Path.GetFileName(path),
            Limit = 20,
        });
        var record = page.Items.FirstOrDefault(item =>
            string.Equals(item.OriginalPath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        if (record is null)
        {
            return;
        }

        var tile = new AssetTile(record);
        await ViewModel.SelectAssetAsync(tile);
        if (record.Kind == AssetKind.Mesh)
        {
            await ViewModel.PreviewSelectedAsync();
        }
        else if (record.Kind == AssetKind.Item)
        {
            var metadata = AssetMetadataJson.Deserialize(record.MetadataJson);
            await ShowItemStudioAsync(Path.GetDirectoryName(record.OriginalPath), metadata?.ItemId ?? Path.GetFileNameWithoutExtension(record.OriginalPath));
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".fbx");
            picker.FileTypeFilter.Add(".obj");
            picker.FileTypeFilter.Add(".gltf");
            picker.FileTypeFilter.Add(".glb");
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".tga");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".uasset");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var files = await picker.PickMultipleFilesAsync();
            _logger.Info($"File picker returned {files.Count} file(s).");
            if (files.Count > 0)
            {
                await ViewModel.ImportPathsAsync(files.Select(file => file.Path).ToArray());
            }
            else
            {
                ViewModel.Log("Import canceled: no files were selected.", LogLevel.Warning);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("File picker failed.", exception);
            ViewModel.Log($"File picker failed: {exception.Message}", LogLevel.Error);
        }
    }

    private async void SettingsToggle_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsToggle.IsChecked == true)
        {
            ShowSettingsWorkspace();
            return;
        }

        if (_settingsOpen)
        {
            await TryCloseSettingsAsync();
        }
    }

    private void ShowSettingsWorkspace()
    {
        if (_settingsOpen)
        {
            return;
        }

        _settingsOpen = true;
        SettingsViewModel.ReloadFrom(_settings.Ui);
        PathsViewModel.ReloadFromSettings();
        BrowserWorkspace.Visibility = Visibility.Collapsed;
        WeaponOverlay.Visibility = Visibility.Collapsed;
        UAssetOverlay.Visibility = Visibility.Collapsed;
        ModToolsOverlay.Visibility = Visibility.Collapsed;
        RawCookingOverlay.Visibility = Visibility.Collapsed;
        ItemSubNav.Visibility = Visibility.Collapsed;
        SettingsOverlay.Visibility = Visibility.Visible;
        BrowserStatusBar.Visibility = Visibility.Collapsed;
        ItemStatusBar.Visibility = Visibility.Collapsed;
        UAssetStatusBar.Visibility = Visibility.Collapsed;
        ModToolsStatusBar.Visibility = Visibility.Collapsed;
        RawStatusBar.Visibility = Visibility.Collapsed;
        LibraryToggle.IsChecked = false;
        WeaponsToggle.IsChecked = false;
        AssetToggle.IsChecked = false;
        ModToolsToggle.IsChecked = false;
        ItemModdingToggle.IsChecked = false;
        RawCookingToggle.IsChecked = false;
        SettingsToggle.IsChecked = true;
        ModeLabel.Text = "SETTINGS";
        Title = "OFMT — Settings";
        UiAppearance.ApplyScales(SettingsOverlay);
    }

    private void HideSettingsOverlay()
    {
        _settingsOpen = false;
        if (SettingsOverlay is not null)
        {
            SettingsOverlay.Visibility = Visibility.Collapsed;
        }

        if (SettingsToggle is not null)
        {
            SettingsToggle.IsChecked = false;
        }
    }

    private void SettingsSave_Click(object sender, RoutedEventArgs e)
    {
        var uiSaved = SettingsViewModel.Save();
        var pathsSaved = PathsViewModel.Save();
        if (pathsSaved)
        {
            WeaponViewModel.ApplySettings();
            RawCookingViewModel.LoadSettings();
            RawCookingViewModel.LoadCookedLibrary();
            var newMappings = _settings.MappingsPath ?? string.Empty;
            if (string.IsNullOrWhiteSpace(UAssetViewModel.MappingsPath) ||
                string.Equals(UAssetViewModel.MappingsPath, _appliedMappingsPath ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                UAssetViewModel.MappingsPath = newMappings;
            }

            _appliedMappingsPath = _settings.MappingsPath;
        }

        if (uiSaved && pathsSaved)
        {
            _logger.Info("Settings saved (UI and paths).");
        }
    }

    private void SettingsReset_Click(object sender, RoutedEventArgs e)
    {
        SettingsViewModel.ResetDefaults();
        PathsViewModel.ResetDefaults();
    }

    private async void SettingsClose_Click(object sender, RoutedEventArgs e)
    {
        await TryCloseSettingsAsync();
    }

    private async Task<bool> ConfirmDiscardSettingsAsync()
    {
        if (!SettingsViewModel.HasUnsavedChanges && !PathsViewModel.HasUnsavedChanges)
        {
            return true;
        }

        var dialog = new ContentDialog
        {
            Title = "Unsaved settings",
            Content = "You have unsaved changes in Settings. Discard them and close?",
            PrimaryButtonText = "DISCARD CHANGES",
            CloseButtonText = "KEEP EDITING",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async Task TryCloseSettingsAsync()
    {
        if (!await ConfirmDiscardSettingsAsync())
        {
            SettingsToggle.IsChecked = true;
            return;
        }

        HideSettingsOverlay();
        await OpenWorkspaceAsync(_currentWorkspace);
    }

    private async void PathBrowse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PathFieldViewModel field })
        {
            return;
        }

        if (field.Kind == PathFieldKind.Folder)
        {
            var folder = await PickFolderAsync();
            if (folder is not null)
            {
                field.Value = folder;
            }

            return;
        }

        try
        {
            var picker = new FileOpenPicker();
            IEnumerable<string> extensions = field.Extensions.Length == 0 ? [".exe"] : field.Extensions;
            foreach (var extension in extensions)
            {
                picker.FileTypeFilter.Add(extension);
            }

            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                field.Value = file.Path;
            }
        }
        catch (Exception exception)
        {
            _logger.Error("Path picker failed.", exception);
        }
    }

    private void PathsDetect_Click(object sender, RoutedEventArgs e) => PathsViewModel.DetectTools();

    private void PathsClear_Click(object sender, RoutedEventArgs e) => PathsViewModel.ResetDefaults();

    private void ApplyUiSettings(UiSettings ui)
    {
        _settings.Ui = ui.Clone();
        _applyingUiSettings = true;
        try
        {
            UiAppearance.Apply(RootGrid, _settings.Ui);
            ApplySidebarWidth();
            SyncViewportToggles();
            UAssetViewModel.Configure(_settings.Ui);
        }
        finally
        {
            _applyingUiSettings = false;
        }

        _ = ApplyViewportOptionsAsync();
    }

    private void ApplySidebarWidth()
    {
        BrowserSidebarColumn.Width = new GridLength(_settings.Ui.SidebarWidth);
    }

    private void SyncViewportToggles()
    {
        GridToggle.IsChecked = _settings.Ui.ViewportGrid;
        RotateToggle.IsChecked = _settings.Ui.ViewportAutoRotate;
        ItemGridToggle.IsChecked = _settings.Ui.ViewportGrid;
        ItemRotateToggle.IsChecked = _settings.Ui.ViewportAutoRotate;
    }

    private async Task ApplyViewportOptionsAsync()
    {
        var ui = _settings.Ui.Clone();
        if (_viewportInitialized)
        {
            await SafeViewportActionAsync(async () =>
            {
                await _viewport.SetGridAsync(ui.ViewportGrid);
                await _viewport.SetLightingProfileAsync(ui.ViewportLighting);
                await _viewport.SetAutoRotateAsync(ui.ViewportAutoRotate);
                await _viewport.SetNumberOptionsAsync(ui.NumberHighlight, UiAppearance.NumberColorHex(ui.NumberColor));
            });
        }

        if (_itemViewportInitialized)
        {
            await SafeItemViewportActionAsync(async () =>
            {
                await _itemViewport.SetGridAsync(ui.ViewportGrid);
                await _itemViewport.SetLightingProfileAsync(ui.ViewportLighting);
                await _itemViewport.SetAutoRotateAsync(ui.ViewportAutoRotate);
                await _itemViewport.SetNumberOptionsAsync(ui.NumberHighlight, UiAppearance.NumberColorHex(ui.NumberColor));
            });
        }
    }

    private async void ItemModdingToggle_Click(object sender, RoutedEventArgs e)
    {
        if (ItemModdingToggle.IsChecked != true)
        {
            ItemModdingToggle.IsChecked = !_settingsOpen;
            return;
        }

        if (!await ConfirmLeaveSettingsAsync())
        {
            ItemModdingToggle.IsChecked = false;
            RawCookingToggle.IsChecked = false;
            return;
        }

        await RestoreItemWorkspaceAsync();
    }

    private async void RawCookingToggle_Click(object sender, RoutedEventArgs e)
    {
        if (RawCookingToggle.IsChecked != true)
        {
            if (WorkspaceTabs.TabForWorkspace(_currentWorkspace) == MainTab.RawCooking && !_settingsOpen)
            {
                RawCookingToggle.IsChecked = true;
                return;
            }

            await RestoreItemWorkspaceAsync();
            return;
        }

        if (!await ConfirmLeaveSettingsAsync())
        {
            ItemModdingToggle.IsChecked = false;
            RawCookingToggle.IsChecked = false;
            return;
        }

        await ShowRawCookingWorkspaceAsync();
    }

    private async Task RestoreItemWorkspaceAsync()
    {
        switch ((_currentItemWorkspace ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "itemstudio":
                await ShowItemStudioAsync();
                break;
            case "uasset":
                await ShowAssetWorkspaceAsync();
                break;
            case "modtools":
                await ShowModToolsAsync();
                break;
            default:
                ShowBrowserWorkspace();
                break;
        }
    }

    private async Task ShowRawCookingWorkspaceAsync()
    {
        HideSettingsOverlay();
        ItemModdingToggle.IsChecked = false;
        RawCookingToggle.IsChecked = true;
        LibraryToggle.IsChecked = false;
        WeaponsToggle.IsChecked = false;
        AssetToggle.IsChecked = false;
        ModToolsToggle.IsChecked = false;
        ModToolsOverlay.Visibility = Visibility.Collapsed;
        ModToolsStatusBar.Visibility = Visibility.Collapsed;
        BrowserWorkspace.Visibility = Visibility.Collapsed;
        WeaponOverlay.Visibility = Visibility.Collapsed;
        UAssetOverlay.Visibility = Visibility.Collapsed;
        ItemSubNav.Visibility = Visibility.Collapsed;
        RawCookingOverlay.Visibility = Visibility.Visible;
        BrowserStatusBar.Visibility = Visibility.Collapsed;
        ItemStatusBar.Visibility = Visibility.Collapsed;
        UAssetStatusBar.Visibility = Visibility.Collapsed;
        RawStatusBar.Visibility = Visibility.Visible;
        ModeLabel.Text = "RAW ASSETS · COOKING";
        Title = "OFMT — Raw Assets / Cooking";
        RecordWorkspace(UiSettings.WorkspaceRawCooking);
        RawCookingViewModel.LoadCookedLibrary();
        if (RawCookingViewModel.RawAssets.Count == 0 && !string.IsNullOrWhiteSpace(RawCookingViewModel.RawAssetsFolder) &&
            Directory.Exists(RawCookingViewModel.RawAssetsFolder))
        {
            await RawCookingViewModel.LoadRawAssetsAsync();
        }
    }

    private async Task<string?> PickSingleFileAsync(params string[] extensions)
    {
        try
        {
            var picker = new FileOpenPicker();
            foreach (var extension in extensions.Length == 0 ? ["*"] : extensions)
            {
                picker.FileTypeFilter.Add(extension);
            }

            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            return file?.Path;
        }
        catch (Exception exception)
        {
            _logger.Error("Raw asset file picker failed.", exception);
            RawCookingViewModel.Log($"File picker failed: {exception.Message}", LogLevel.Error);
            return null;
        }
    }

    private async void RawBrowsePath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string key })
        {
            return;
        }

        string? selected = null;
        switch (key)
        {
            case "RawAssetsFolder":
                selected = await PickFolderAsync();
                if (selected is not null) RawCookingViewModel.RawAssetsFolder = selected;
                break;
            case "StagingRoot":
                selected = await PickFolderAsync();
                if (selected is not null) RawCookingViewModel.StagingRoot = selected;
                break;
            case "PaksFolder":
                selected = await PickFolderAsync();
                if (selected is not null) RawCookingViewModel.PaksFolder = selected;
                break;
            case "RetocOutput":
                selected = await PickFolderAsync();
                if (selected is not null) RawCookingViewModel.RetocOutputPath = selected;
                break;
            case "RetocInput":
                selected = await PickSingleFileAsync(".pak", ".utoc");
                if (selected is not null) RawCookingViewModel.RetocInputPath = selected;
                break;
            case "EditorPath":
                selected = await PickSingleFileAsync(".exe");
                if (selected is not null) RawCookingViewModel.EditorPath = selected;
                break;
            case "BlenderPath":
                selected = await PickSingleFileAsync(".exe");
                if (selected is not null) RawCookingViewModel.BlenderPath = selected;
                break;
            case "RetocPath":
                selected = await PickSingleFileAsync(".exe");
                if (selected is not null) RawCookingViewModel.RetocPath = selected;
                break;
            case "ProjectPath":
                selected = await PickSingleFileAsync(".uproject");
                if (selected is not null) RawCookingViewModel.ProjectPath = selected;
                break;
        }

        if (selected is not null)
        {
            RawCookingViewModel.SavePathsToSettings();
        }
    }

    private async void RawLoadAssets_Click(object sender, RoutedEventArgs e) =>
        await RawCookingViewModel.LoadRawAssetsAsync();

    private async void RawAddFiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            foreach (var extension in new[] { ".png", ".tga", ".jpg", ".jpeg", ".bmp", ".dds", ".wav", ".ogg", ".mp3", ".flac", ".fbx", ".obj", ".psk", ".glb", ".gltf" })
            {
                picker.FileTypeFilter.Add(extension);
            }

            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var files = await picker.PickMultipleFilesAsync();
            if (files.Count > 0)
            {
                await RawCookingViewModel.AddRawAssetFilesAsync(files.Select(file => file.Path));
            }
        }
        catch (Exception exception)
        {
            _logger.Error("Raw asset add-files picker failed.", exception);
            RawCookingViewModel.Log($"File picker failed: {exception.Message}", LogLevel.Error);
        }
    }

    private void RawRefreshLibrary_Click(object sender, RoutedEventArgs e)
    {
        RawCookingViewModel.LoadCookedLibrary();
        WeaponViewModel.ReloadCookedRawAssets();
        RawCookingViewModel.Log("Cooked raw library refreshed.");
    }

    private void RawAddToItemMod_Click(object sender, RoutedEventArgs e) =>
        RawCookingViewModel.AddSelectedToItemMod();

    private async void RawChooseReplacement_Click(object sender, RoutedEventArgs e)
    {
        string[] extensions = RawCookingViewModel.SelectedRawAsset?.Kind switch
        {
            RawAssetKind.Texture => [".png", ".tga", ".jpg", ".jpeg", ".bmp", ".dds"],
            RawAssetKind.Sound => [".wav", ".ogg", ".mp3", ".flac"],
            RawAssetKind.Mesh => [".fbx", ".obj", ".psk", ".glb", ".gltf"],
            _ => [],
        };
        var selected = await PickSingleFileAsync(extensions);
        if (selected is not null)
        {
            RawCookingViewModel.SetPendingReplacement(selected);
        }
    }

    private async void RawSaveAsset_Click(object sender, RoutedEventArgs e) =>
        await RawCookingViewModel.SaveRawAssetEditsAsync();

    private void RawPlaySound_Click(object sender, RoutedEventArgs e)
    {
        var path = RawCookingViewModel.SelectedRawFilePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            RawCookingViewModel.Log("Select a sound asset first.", LogLevel.Warning);
            return;
        }

        try
        {
            RawSoundPlayer.Source = MediaSource.CreateFromUri(new Uri(Path.GetFullPath(path)));
            RawSoundPlayer.MediaPlayer?.Play();
        }
        catch (Exception exception)
        {
            RawCookingViewModel.Log($"Playback failed: {exception.Message}", LogLevel.Error);
        }
    }

    private void RawStopSound_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            RawSoundPlayer.MediaPlayer?.Pause();
        }
        catch (Exception exception)
        {
            RawCookingViewModel.Log($"Stop failed: {exception.Message}", LogLevel.Warning);
        }
    }

    private void RawSavePaths_Click(object sender, RoutedEventArgs e)
    {
        if (RawCookingViewModel.SavePathsToSettings())
        {
            WeaponViewModel.ApplySettings();
            RawCookingViewModel.Log("Raw Assets / Cooking paths saved to settings.json.", LogLevel.Success);
        }
        else
        {
            RawCookingViewModel.Log("ERROR: Could not save paths to settings.json.", LogLevel.Error);
        }
    }

    private async void RawCook_Click(object sender, RoutedEventArgs e)
    {
        await RawCookingViewModel.StartCookAsync();
        WeaponViewModel.ReloadCookedRawAssets();
    }

    private void RawCancelCook_Click(object sender, RoutedEventArgs e)
    {
        if (RawCookingViewModel.IsCooking)
        {
            RawCookingViewModel.CancelCook();
        }
        else
        {
            RawCookingViewModel.CancelRetoc();
        }
    }

    private void RawRefreshRetoc_Click(object sender, RoutedEventArgs e) =>
        RawCookingViewModel.RefreshRetocSummary();

    private async void RawRetocPack_Click(object sender, RoutedEventArgs e) =>
        await RawCookingViewModel.RunRetocPackAsync();

    private async void RawRetocUnpack_Click(object sender, RoutedEventArgs e) =>
        await RawCookingViewModel.RunRetocUnpackAsync();

    private async void RawRetocToLegacy_Click(object sender, RoutedEventArgs e) =>
        await RawCookingViewModel.RunRetocToLegacyAsync();

    private async void RawRetocToZen_Click(object sender, RoutedEventArgs e) =>
        await RawCookingViewModel.RunRetocToZenAsync();

    private void WeaponsInsertRawAsset_Click(object sender, RoutedEventArgs e) =>
        WeaponViewModel.InsertSelectedRawAsset();

    private void WeaponsRefreshRawLibrary_Click(object sender, RoutedEventArgs e)
    {
        WeaponViewModel.ReloadCookedRawAssets();
        WeaponViewModel.Log($"Raw library refreshed: {WeaponViewModel.CookedRawAssets.Count} cooked asset(s) available.");
    }

    private void WeaponsRemoveRawAsset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RawCookedAsset asset })
        {
            WeaponViewModel.RemoveCookedRawAsset(asset);
        }
    }

    private async void LibraryToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!await ConfirmLeaveSettingsAsync())
        {
            LibraryToggle.IsChecked = false;
            return;
        }

        ShowBrowserWorkspace();
    }

    private async Task<bool> ConfirmLeaveSettingsAsync()
    {
        if (!_settingsOpen)
        {
            return true;
        }

        if (await ConfirmDiscardSettingsAsync())
        {
            return true;
        }

        SettingsToggle.IsChecked = true;
        return false;
    }

    private void ShowBrowserWorkspace()
    {
        HideSettingsOverlay();
        BrowserWorkspace.Visibility = Visibility.Visible;
        WeaponOverlay.Visibility = Visibility.Collapsed;
        UAssetOverlay.Visibility = Visibility.Collapsed;
        ModToolsOverlay.Visibility = Visibility.Collapsed;
        RawCookingOverlay.Visibility = Visibility.Collapsed;
        ItemSubNav.Visibility = Visibility.Visible;
        ItemModdingToggle.IsChecked = true;
        RawCookingToggle.IsChecked = false;
        BrowserStatusBar.Visibility = Visibility.Visible;
        ItemStatusBar.Visibility = Visibility.Collapsed;
        UAssetStatusBar.Visibility = Visibility.Collapsed;
        ModToolsStatusBar.Visibility = Visibility.Collapsed;
        RawStatusBar.Visibility = Visibility.Collapsed;
        LibraryToggle.IsChecked = true;
        WeaponsToggle.IsChecked = false;
        AssetToggle.IsChecked = false;
        ModToolsToggle.IsChecked = false;
        ModeLabel.Text = "ITEM MODDING · LIBRARY";
        Title = "OFMT — Asset Library";
        _currentItemWorkspace = UiSettings.WorkspaceLibrary;
        RecordWorkspace(UiSettings.WorkspaceLibrary);
    }

    private async Task OpenWorkspaceAsync(string? workspace)
    {
        switch ((workspace ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "itemstudio":
                await ShowItemStudioAsync();
                break;
            case "uasset":
                await ShowAssetWorkspaceAsync();
                break;
            case "modtools":
                await ShowModToolsAsync();
                break;
            case "rawcooking":
                await ShowRawCookingWorkspaceAsync();
                break;
            default:
                ShowBrowserWorkspace();
                break;
        }
    }

    private void RecordWorkspace(string workspace)
    {
        _currentWorkspace = workspace;
        if (string.Equals(_settings.Ui.LastWorkspace, workspace, StringComparison.Ordinal))
        {
            return;
        }

        // LastWorkspace is always persisted, even when remembering is off; the remember flag
        // only decides whether the saved workspace is used at startup.
        _settings.Ui.LastWorkspace = workspace;
        try
        {
            _settings.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("Could not persist the last workspace.", exception);
        }
    }

    private async void AssetToggle_Click(object sender, RoutedEventArgs e)
    {
        if (AssetToggle.IsChecked == true)
        {
            if (!await ConfirmLeaveSettingsAsync())
            {
                AssetToggle.IsChecked = false;
                return;
            }

            await ShowAssetWorkspaceAsync();
        }
        else
        {
            ShowBrowserWorkspace();
        }
    }

    private async Task ShowAssetWorkspaceAsync(string? path = null)
    {
        HideSettingsOverlay();
        LibraryToggle.IsChecked = false;
        WeaponsToggle.IsChecked = false;
        AssetToggle.IsChecked = true;
        ModToolsToggle.IsChecked = false;
        ItemModdingToggle.IsChecked = true;
        RawCookingToggle.IsChecked = false;
        BrowserWorkspace.Visibility = Visibility.Collapsed;
        WeaponOverlay.Visibility = Visibility.Collapsed;
        UAssetOverlay.Visibility = Visibility.Visible;
        ModToolsOverlay.Visibility = Visibility.Collapsed;
        RawCookingOverlay.Visibility = Visibility.Collapsed;
        ItemSubNav.Visibility = Visibility.Visible;
        BrowserStatusBar.Visibility = Visibility.Collapsed;
        ItemStatusBar.Visibility = Visibility.Collapsed;
        UAssetStatusBar.Visibility = Visibility.Visible;
        ModToolsStatusBar.Visibility = Visibility.Collapsed;
        RawStatusBar.Visibility = Visibility.Collapsed;
        ModeLabel.Text = "ITEM MODDING · UASSET WORKBENCH";
        Title = "OFMT — UAsset Workbench";
        SelectAssetTab("TREE");
        _currentItemWorkspace = UiSettings.WorkspaceUAsset;
        RecordWorkspace(UiSettings.WorkspaceUAsset);
        if (!string.IsNullOrWhiteSpace(path))
        {
            await UAssetViewModel.OpenAsync(path!);
        }
    }

    private async void ModToolsToggle_Click(object sender, RoutedEventArgs e)
    {
        if (ModToolsToggle.IsChecked == true)
        {
            if (!await ConfirmLeaveSettingsAsync())
            {
                ModToolsToggle.IsChecked = false;
                return;
            }

            await ShowModToolsAsync();
        }
        else
        {
            ShowBrowserWorkspace();
        }
    }

    private async Task ShowModToolsAsync()
    {
        HideSettingsOverlay();
        LibraryToggle.IsChecked = false;
        WeaponsToggle.IsChecked = false;
        AssetToggle.IsChecked = false;
        ModToolsToggle.IsChecked = true;
        ItemModdingToggle.IsChecked = true;
        RawCookingToggle.IsChecked = false;
        BrowserWorkspace.Visibility = Visibility.Collapsed;
        WeaponOverlay.Visibility = Visibility.Collapsed;
        UAssetOverlay.Visibility = Visibility.Collapsed;
        ModToolsOverlay.Visibility = Visibility.Visible;
        RawCookingOverlay.Visibility = Visibility.Collapsed;
        ItemSubNav.Visibility = Visibility.Visible;
        BrowserStatusBar.Visibility = Visibility.Collapsed;
        ItemStatusBar.Visibility = Visibility.Collapsed;
        UAssetStatusBar.Visibility = Visibility.Collapsed;
        ModToolsStatusBar.Visibility = Visibility.Visible;
        RawStatusBar.Visibility = Visibility.Collapsed;
        ModeLabel.Text = "ITEM MODDING · MOD TOOLS";
        Title = "OFMT — Mod Tools";
        _currentItemWorkspace = UiSettings.WorkspaceModTools;
        RecordWorkspace(UiSettings.WorkspaceModTools);
        await Task.CompletedTask;
    }

    private async void ModExtractTools_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.ExtractBundledToolsAsync();

    private async void ModOpenBlenderSetup_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.OpenToolSetupAsync(BlenderCliService.BlenderSetupUrl);

    private async void ModOpenOodleSetup_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.OpenToolSetupAsync(ToolAutoLocator.OodleSetupUrl);

    private async void ModOpenVgmstreamSetup_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.OpenToolSetupAsync(SoundService.VgmstreamSetupUrl);

    private async void ModChooseLocres_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickResearchFileAsync(".locres");
        if (path is not null)
        {
            ModToolsViewModel.LocresPath = path;
        }
    }

    private async void ModLocresSearch_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.SearchLocresAsync();

    private async void ModLocresSave_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.SaveLocresEditAsync();

    private async void ModChooseTable_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickWorkbenchUAssetFileAsync();
        if (path is not null)
        {
            ModToolsViewModel.TablePath = path;
        }
    }

    private async void ModTableLoad_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.LoadTableAsync();

    private async void ModTableSave_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.SaveTableCellAsync();

    private async void ModChooseTextureInput_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickResearchFileAsync(".png", ".dds", ".tga", ".jpg", ".jpeg", ".bmp");
        if (path is not null)
        {
            ModToolsViewModel.TextureInputPath = path;
        }
    }

    private async void ModTextureConvert_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.ConvertTextureAsync();

    private async void ModDiffCompare_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.CompareResearchAsync();

    private async void ModFortniteDetect_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.DetectFortniteAsync();

    private async void ModFortniteUsePaks_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.UseFortniteFolderAsync(useRetracMods: false);

    private async void ModFortniteUseRetrac_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.UseFortniteFolderAsync(useRetracMods: true);

    private async void ModChooseBlenderPsk_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickResearchFileAsync(".psk");
        if (path is not null)
        {
            ModToolsViewModel.BlenderPskPath = path;
        }
    }

    private async void ModBlenderConvert_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.ConvertBlenderAsync();

    private async void ModPhysicsBuild_Click(object sender, RoutedEventArgs e) => await ModToolsViewModel.BuildPhysicsAsync();

    private async Task<string?> PickResearchFileAsync(params string[] extensions)
    {
        try
        {
            var picker = new FileOpenPicker();
            foreach (var extension in extensions)
            {
                picker.FileTypeFilter.Add(extension);
            }

            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            return file?.Path;
        }
        catch (Exception exception)
        {
            ModToolsViewModel.ToolsSummary = "File picker failed: " + exception.Message;
            return null;
        }
    }

    private async void ModChooseWeapon_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickWorkbenchUAssetFileAsync();
        if (path is not null)
        {
            ModToolsViewModel.WeaponPath = path;
        }
    }

    private async void ModLoadWeapon_Click(object sender, RoutedEventArgs e)
    {
        ModToolsViewModel.PendingChangesText = "Loading stat table…";
        await ModToolsViewModel.LoadWeaponAsync();
        ModToolsViewModel.PendingChangesText = ModToolsViewModel.GetPendingChangesPreview();
    }

    private async void ModChooseMappings_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickWorkbenchOpenFileAsync(".usmap");
        if (path is not null)
        {
            ModToolsViewModel.MappingsPath = path;
        }
    }

    private async void ModChoosePaks_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            ModToolsViewModel.PaksFolder = folder;
        }
    }

    private async void ModChooseWorkspace_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            ModToolsViewModel.WorkspaceRoot = folder;
        }
    }

    private async void ModApplyPreset_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.ApplyPresetAsync();

    private async void ModSaveStatOverride_Click(object sender, RoutedEventArgs e)
    {
        ModToolsViewModel.PendingChangesText = ModToolsViewModel.GetPendingChangesPreview();
        await ModToolsViewModel.SaveStatOverrideAsync();
    }

    private async void ModOneClick_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.RunOneClickAsync();

    private async void ModUninstall_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.UninstallAsync();

    private async void ModBatch_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.RunBatchAsync();

    private async void ModBatchBuild_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.RunBatchBuildAsync();

    private async void ModChooseRegistry_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickWorkbenchOpenFileAsync(".bin");
        if (path is not null)
        {
            ModToolsViewModel.RegistryPath = path;
        }
    }

    private async void ModSearchRegistry_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.SearchRegistryAsync();

    private async void ModPickReferences_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.PickReferencesAsync();

    private void ModUseUAssetSelection_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset || UAssetViewModel.SelectedRow is null)
        {
            ModToolsViewModel.SwapSummary = "Open an asset in the UAsset workbench and select a soft object/reference property first.";
            return;
        }

        var row = UAssetViewModel.SelectedRow;
        ModToolsViewModel.SetSwapFromUAsset(UAssetViewModel.SourcePathText, row.ExportIndex, row.Path);
    }

    private async void ModSwapReference_Click(object sender, RoutedEventArgs e) =>
        await ModToolsViewModel.SwapReferenceAsync();

    private async void WeaponsToggle_Click(object sender, RoutedEventArgs e)
    {
        if (WeaponsToggle.IsChecked == true)
        {
            if (!await ConfirmLeaveSettingsAsync())
            {
                WeaponsToggle.IsChecked = false;
                return;
            }

            await ShowItemStudioAsync();
        }
        else
        {
            ShowBrowserWorkspace();
        }
    }

    private async Task ShowItemStudioAsync(string? scanPath = null, string? itemId = null)
    {
        HideSettingsOverlay();
        LibraryToggle.IsChecked = false;
        WeaponsToggle.IsChecked = true;
        AssetToggle.IsChecked = false;
        ModToolsToggle.IsChecked = false;
        ItemModdingToggle.IsChecked = true;
        RawCookingToggle.IsChecked = false;

        BrowserWorkspace.Visibility = Visibility.Collapsed;
        WeaponOverlay.Visibility = Visibility.Visible;
        UAssetOverlay.Visibility = Visibility.Collapsed;
        ModToolsOverlay.Visibility = Visibility.Collapsed;
        RawCookingOverlay.Visibility = Visibility.Collapsed;
        ItemSubNav.Visibility = Visibility.Visible;
        BrowserStatusBar.Visibility = Visibility.Collapsed;
        ItemStatusBar.Visibility = Visibility.Visible;
        UAssetStatusBar.Visibility = Visibility.Collapsed;
        ModToolsStatusBar.Visibility = Visibility.Collapsed;
        RawStatusBar.Visibility = Visibility.Collapsed;
        ModeLabel.Text = "ITEM MODDING · ITEM STUDIO";
        Title = "OFMT — Item Studio";
        _currentItemWorkspace = UiSettings.WorkspaceItemStudio;
        RecordWorkspace(UiSettings.WorkspaceItemStudio);
        if (!_itemToolsLoaded || WeaponViewModel.Tools.Count == 0)
        {
            _itemToolsLoaded = true;
            await WeaponViewModel.RefreshToolsAsync();
        }

        if (!_itemViewportInitialized)
        {
            try
            {
                await _itemViewport.InitializeAsync();
                _itemViewportInitialized = true;
                WeaponViewModel.Log("Item viewport initialized with local Three.js, PBR environment and shadows.");
                await ApplyViewportOptionsAsync();
            }
            catch (Exception exception)
            {
                _logger.Error("Item viewport initialization failed.", exception);
                WeaponViewModel.Log($"ERROR: Item viewport unavailable: {exception.Message}");
            }
        }

        if (!string.IsNullOrWhiteSpace(scanPath))
        {
            await WeaponViewModel.ScanAndSelectAsync(scanPath!, itemId);
        }
        else if (_itemViewportInitialized)
        {
            await WeaponViewModel.RefreshViewportAsync();
        }
    }

    private async Task OpenSelectedAssetInItemStudioAsync()
    {
        if (ViewModel.SelectedAsset is not { } tile || tile.Record.Kind != AssetKind.Item)
        {
            ViewModel.Log("Select an imported item asset first.", LogLevel.Warning);
            return;
        }

        var metadata = AssetMetadataJson.Deserialize(tile.Record.MetadataJson);
        var folder = Path.GetDirectoryName(tile.Record.OriginalPath);
        await ShowItemStudioAsync(folder, metadata?.ItemId ?? Path.GetFileNameWithoutExtension(tile.Record.OriginalPath));
    }

    private async void OpenInItemStudio_Click(object sender, RoutedEventArgs e) =>
        await OpenSelectedAssetInItemStudioAsync();

    private void WeaponsCancelScan_Click(object sender, RoutedEventArgs e) => WeaponViewModel.CancelScan();

    private async void ItemRefreshTools_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.RefreshToolsAsync();

    private async void ItemOpenUAssetGui_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.OpenSelectedInUAssetGuiAsync();

    private async void ItemLaunchFModel_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.LaunchFModelAsync();

    private async void ItemExportJson_Click(object sender, RoutedEventArgs e)
    {
        var record = WeaponViewModel.SelectedRecord;
        if (record is null)
        {
            WeaponViewModel.Log("Select an item first.");
            return;
        }

        try
        {
            var picker = new FileSavePicker();
            picker.FileTypeChoices.Add("JSON", new List<string> { ".json" });
            picker.SuggestedFileName = record.Id;
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSaveFileAsync();
            if (file is not null)
            {
                await WeaponViewModel.ExportSelectedJsonAsync(file.Path);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("Item JSON export picker failed.", exception);
            WeaponViewModel.Log($"ERROR: JSON export picker failed: {exception.Message}");
        }
    }

    private async void ItemImportJson_Click(object sender, RoutedEventArgs e) =>
        await PickAndImportItemJsonAsync();

    private async void WeaponsImportEditedJson_Click(object sender, RoutedEventArgs e) =>
        await PickAndImportItemJsonAsync();

    private async void ItemImportFModelJson_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".json");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                await WeaponViewModel.ImportFModelJsonAsync(file.Path);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("FModel JSON picker failed.", exception);
            WeaponViewModel.Log($"ERROR: FModel JSON picker failed: {exception.Message}");
        }
    }

    private async void WeaponPropertyImportRaw_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button ||
            button.Tag is not WeaponPropertyRow row ||
            row.RawReference is not { } reference)
        {
            return;
        }

        try
        {
            var extensions = reference.IsMesh
                ? new[] { ".fbx", ".glb", ".gltf", ".obj", ".psk" }
                : reference.IsSound
                    ? new[] { ".wav", ".ogg", ".mp3", ".flac" }
                    : new[] { ".png", ".tga", ".jpg", ".jpeg", ".bmp", ".dds" };
            var source = await PickSingleFileAsync(extensions);
            if (source is null)
            {
                return;
            }

            var rawFolder = string.IsNullOrWhiteSpace(RawCookingViewModel.RawAssetsFolder)
                ? Path.Combine(_settings.CookStagingRoot ?? OfmtIdentity.LocalDataRoot, "RawAssets")
                : RawCookingViewModel.RawAssetsFolder;
            var result = await Task.Run(() => RawImportIntakeService.Import(
                source,
                rawFolder,
                reference.PackagePath,
                reference.AssetName));
            await RawCookingViewModel.LoadRawAssetsAsync();
            RawCookingViewModel.SelectedRawAsset = RawCookingViewModel.RawAssets
                .FirstOrDefault(document => string.Equals(document.FilePath, result.FilePath, StringComparison.OrdinalIgnoreCase));
            row.MarkRawImported();
            RawCookingViewModel.Log($"IMPORT RAW: {result.Kind} '{Path.GetFileName(source)}' -> {result.FilePath} ({result.ContentPath})", LogLevel.Success);
            WeaponViewModel.Log($"IMPORT RAW: {row.RawName} -> {result.FileName} [{result.Kind}] target {result.ContentPath}; saved in Raw Assets tab ({rawFolder})");
        }
        catch (Exception exception)
        {
            _logger.Error("Import raw for property failed.", exception);
            RawCookingViewModel.Log($"IMPORT RAW failed: {exception.Message}", LogLevel.Error);
            WeaponViewModel.Log($"ERROR: IMPORT RAW failed: {exception.Message}");
        }
    }

    private async Task PickAndImportItemJsonAsync()
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".json");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                await WeaponViewModel.SetEditedJsonAsync(file.Path);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("Item JSON picker failed.", exception);
            WeaponViewModel.Log($"ERROR: JSON picker failed: {exception.Message}");
        }
    }

    private async void ItemExportModel_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(WeaponViewModel.SelectedModelPath))
        {
            WeaponViewModel.Log("No 3D model resolved for this item. Export the mesh with FModel or place <stem>.obj/.fbx/.glb/.gltf or <stem>.preview.json next to the asset.");
            return;
        }

        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            await WeaponViewModel.ExportSelectedModelAsync(folder, _settings.BlenderPath);
        }
    }

    private async void ItemWireframeToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (_itemViewportInitialized)
        {
            await SafeItemViewportActionAsync(() => _itemViewport.SetWireframeAsync(ItemWireframeToggle.IsChecked == true));
        }
    }

    private async void ItemGridToggle_Changed(object sender, RoutedEventArgs e) =>
        await SetViewportOptionAsync(grid: true, ItemGridToggle.IsChecked == true);

    private async void ItemRotateToggle_Changed(object sender, RoutedEventArgs e) =>
        await SetViewportOptionAsync(grid: false, ItemRotateToggle.IsChecked == true);

    private async void ItemResetView_Click(object sender, RoutedEventArgs e)
    {
        if (_itemViewportInitialized)
        {
            await SafeItemViewportActionAsync(_itemViewport.ResetViewAsync);
        }
    }

    private async Task SafeItemViewportActionAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            WeaponViewModel.Log($"ERROR: Item viewport command failed: {exception.Message}");
        }
    }

    private async void WeaponChooseMappings_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickWorkbenchOpenFileAsync(".usmap");
        if (path is not null)
        {
            WeaponViewModel.MappingsPath = path;
            UAssetViewModel.MappingsPath = path;
            ModToolsViewModel.MappingsPath = path;
        }
    }

    private async void WeaponsScanFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            await WeaponViewModel.ScanAsync(folder);
        }
    }

    private async void WeaponsScanFile_Click(object sender, RoutedEventArgs e)
    {
        var file = await PickUassetFileAsync();
        if (file is not null)
        {
            await WeaponViewModel.ScanAsync(file);
        }
    }

    private void WeaponSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            WeaponViewModel.SearchText = sender.Text;
        }
    }

    private void PropertySearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
        {
            WeaponViewModel.PropertySearchText = box.Text;
        }
    }

    private void AddWeaponChange_Click(object sender, RoutedEventArgs e)
    {
        WeaponViewModel.EditValue = WeaponViewModel.EditValueIsNumeric ? EditNumberValueBox.Text : EditValueBox.Text;
        WeaponViewModel.AddChange();
    }

    private void ClearWeaponChanges_Click(object sender, RoutedEventArgs e) =>
        WeaponViewModel.ClearPendingChanges();

    private async void WeaponsChooseCustom_Click(object sender, RoutedEventArgs e)
    {
        var file = await PickUassetFileAsync();
        if (file is not null)
        {
            await WeaponViewModel.SetCustomAssetAsync(file);
        }
    }

    private async void WeaponsChooseEditedWid_Click(object sender, RoutedEventArgs e)
    {
        var file = await PickUassetFileAsync();
        if (file is not null)
        {
            await WeaponViewModel.SetEditedWeaponAsync(file);
        }
    }

    private async void WeaponsChooseEditedTable_Click(object sender, RoutedEventArgs e)
    {
        var file = await PickUassetFileAsync();
        if (file is not null)
        {
            await WeaponViewModel.SetEditedTableAsync(file);
        }
    }

    private async void WeaponsChooseBuildFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            WeaponViewModel.BuildFolderPath = folder;
        }
    }

    private async void WeaponsChoosePaksFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            WeaponViewModel.PaksFolderPath = folder;
        }
    }

    private async void WeaponsBuild_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.BuildAsync();

    private async void WeaponsDeploy_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.DeployAsync();

    private async void WeaponsBuildDeploy_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.RunPrimaryActionAsync();

    private async void WeaponsNewDataTable_Click(object sender, RoutedEventArgs e) =>
        await ShowItemNewDataTableDialogAsync();

    private async void WeaponsLinkDataTable_Click(object sender, RoutedEventArgs e) =>
        await ShowItemLinkTableDialogAsync();

    private async void WeaponsCook_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.CookAsync(deploy: false);

    private async void WeaponsCookDeploy_Click(object sender, RoutedEventArgs e) =>
        await WeaponViewModel.CookAsync(deploy: true);

    private async Task ShowItemNewDataTableDialogAsync()
    {
        if (WeaponViewModel.SelectedRecord is not { } item)
        {
            WeaponViewModel.Log("Select an item first.");
            return;
        }

        var panel = new StackPanel { Spacing = 8, MinWidth = 480 };
        panel.Children.Add(AssetDialogInfo($"Selected item: {item.Id} ({item.ItemKindLabel})"));
        panel.Children.Add(new TextBlock
        {
            Text = "Create a new DataTable for this item with the standard schema prefilled (FortRangedWeaponStats for weapons, FortItemRow otherwise). New tables are plain .uasset/.uexp files under /Game/Athena/Items/<Table>; no cooking or pak is needed.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var nameBox = AssetDialogTextBox("Table asset name");
        nameBox.Text = DataTableSchemas.DefaultTableName(item.Id, item.ItemKind);
        var structBox = AssetDialogTextBox("Row struct type");
        structBox.Text = DataTableSchemas.DefaultRowStruct(item.ItemKind);
        var rowBox = AssetDialogTextBox("Row name for this item");
        rowBox.Text = DataTableSchemas.DefaultRowName(item.Id);
        var schemaCheck = new CheckBox
        {
            Content = "Prefill standard schema columns",
            IsChecked = true,
            Style = AppStyle("CheckBoxStyle"),
        };
        var linkCheck = new CheckBox
        {
            Content = "Also link this item to the new row (saves a linked item copy next to the table)",
            IsChecked = true,
            Style = AppStyle("CheckBoxStyle"),
        };
        var preview = AssetDialogPreview();
        var syncingStruct = false;
        void Update()
        {
            var tableSchema = DataTableSchemas.ForTableName(nameBox.Text);
            if (tableSchema is not null &&
                !string.Equals(structBox.Text, tableSchema.RowStruct, StringComparison.Ordinal) &&
                !syncingStruct)
            {
                syncingStruct = true;
                try
                {
                    structBox.Text = tableSchema.RowStruct;
                }
                finally
                {
                    syncingStruct = false;
                }
            }

            var schema = tableSchema ?? DataTableSchemas.ForRowStruct(structBox.Text);
            var effectiveStruct = tableSchema?.RowStruct ?? structBox.Text;
            var table = SafeAssetStem(nameBox.Text, "NewTable");
            var columns = schemaCheck.IsChecked == true && schema is not null
                ? $"{schema.Columns.Count} schema columns"
                : "no schema columns";
            preview.Text = $"New: {table}.uasset  ·  struct {effectiveStruct}  ·  row {(string.IsNullOrWhiteSpace(rowBox.Text) ? "(none)" : rowBox.Text)}  ·  {columns}  ·  package /Game/Athena/Items/{table}" +
                           (linkCheck.IsChecked == true ? "  ·  links item" : string.Empty);
        }

        nameBox.TextChanged += (_, _) => Update();
        structBox.TextChanged += (_, _) => Update();
        rowBox.TextChanged += (_, _) => Update();
        schemaCheck.Checked += (_, _) => Update();
        schemaCheck.Unchecked += (_, _) => Update();
        linkCheck.Checked += (_, _) => Update();
        linkCheck.Unchecked += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("TABLE NAME (ASSET NAME)"));
        panel.Children.Add(nameBox);
        panel.Children.Add(AssetDialogLabel("ROW STRUCT TYPE"));
        panel.Children.Add(structBox);
        panel.Children.Add(AssetDialogLabel("ROW NAME FOR THIS ITEM"));
        panel.Children.Add(rowBox);
        panel.Children.Add(schemaCheck);
        panel.Children.Add(linkCheck);
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "New DataTable for item",
            Content = panel,
            PrimaryButtonText = "CHOOSE FILE AND CREATE",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var output = await PickWorkbenchSaveFileAsync(".uasset", "Unreal asset", SafeAssetStem(nameBox.Text, "NewTable"));
        if (output is null)
        {
            return;
        }

        var selectedSchema = DataTableSchemas.Resolve(nameBox.Text, structBox.Text);
        await WeaponViewModel.CreateDataTableForSelectedAsync(
            output,
            nameBox.Text,
            selectedSchema?.RowStruct ?? structBox.Text,
            rowBox.Text,
            schemaCheck.IsChecked == true,
            linkCheck.IsChecked == true,
            null);
    }

    private async Task ShowItemLinkTableDialogAsync()
    {
        if (WeaponViewModel.SelectedRecord is not { } item)
        {
            WeaponViewModel.Log("Select an item first.");
            return;
        }

        var existing = WeaponViewModel.GetSelectedHandleNames();
        var panel = new StackPanel { Spacing = 8, MinWidth = 480 };
        panel.Children.Add(AssetDialogInfo($"Selected item: {item.Id} ({item.ItemKindLabel})"));
        panel.Children.Add(new TextBlock
        {
            Text = $"{StudioDescriptions.ConceptDescription("itemlink")} {StudioDescriptions.ConceptDescription("rowname")} The original item file is never overwritten; a linked copy is saved to the output path you choose.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var tableBox = AssetDialogTextBox("DataTable .uasset path");
        var browseButton = new Button
        {
            Content = "BROWSE…",
            FontSize = 10,
            Padding = new Thickness(10, 8, 10, 8),
            Style = AppStyle("SecondaryButtonStyle"),
        };
        browseButton.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchUAssetFileAsync();
            if (picked is not null)
            {
                tableBox.Text = picked;
            }
        };
        var rowBox = AssetDialogTextBox("Row name inside the table");
        rowBox.Text = item.Id;
        var handleBox = AssetDialogTextBox("Handle name, for example WeaponStatHandle");
        handleBox.Text = existing.FirstOrDefault() ?? ItemDataTableService.DefaultHandleName(item.FilePath);
        var packageBox = AssetDialogTextBox("Package folder or full package path");
        packageBox.Text = ItemDataTableService.DefaultPackageFolder;
        var forceNewCheck = new CheckBox
        {
            Content = "Create a new handle even if one already exists",
            IsChecked = false,
            Style = AppStyle("CheckBoxStyle"),
        };
        var preview = AssetDialogPreview();
        void Update()
        {
            var tableStem = string.IsNullOrWhiteSpace(tableBox.Text) ? "(table)" : Path.GetFileNameWithoutExtension(tableBox.Text.Trim().Trim('"'));
            var package = string.IsNullOrWhiteSpace(packageBox.Text) ? ItemDataTableService.DefaultPackageFolder : packageBox.Text.Trim();
            preview.Text = $"Handle {(string.IsNullOrWhiteSpace(handleBox.Text) ? "(default)" : handleBox.Text)}  ·  {tableStem}  ·  row {(string.IsNullOrWhiteSpace(rowBox.Text) ? "(row)" : rowBox.Text)}  ·  {package}" +
                           (existing.Count > 0 ? $"  ·  existing handles: {string.Join(", ", existing)}" : "  ·  no existing handle");
        }

        tableBox.TextChanged += (_, _) => Update();
        rowBox.TextChanged += (_, _) => Update();
        handleBox.TextChanged += (_, _) => Update();
        packageBox.TextChanged += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("DATATABLE FILE (.UASSET)"));
        var tableHost = new Grid { ColumnSpacing = 6 };
        tableHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tableHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tableHost.Children.Add(tableBox);
        Grid.SetColumn(browseButton, 1);
        tableHost.Children.Add(browseButton);
        panel.Children.Add(tableHost);
        panel.Children.Add(AssetDialogLabel("ROW NAME"));
        panel.Children.Add(rowBox);
        panel.Children.Add(AssetDialogLabel("HANDLE NAME (DATATABLEROWHANDLE)"));
        panel.Children.Add(handleBox);
        panel.Children.Add(AssetDialogLabel("PACKAGE PATH (OPTIONAL)"));
        panel.Children.Add(packageBox);
        panel.Children.Add(forceNewCheck);
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Link item to DataTable row",
            Content = panel,
            PrimaryButtonText = "CHOOSE OUTPUT AND LINK",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var output = await PickWorkbenchSaveFileAsync(".uasset", "Unreal asset", item.Id + "_Linked");
        if (output is null)
        {
            return;
        }

        await WeaponViewModel.LinkSelectedToTableAsync(
            tableBox.Text.Trim().Trim('"'),
            rowBox.Text,
            output,
            handleBox.Text,
            packageBox.Text,
            forceNewCheck.IsChecked == true);
    }

    private async Task<string?> PickUassetFileAsync()
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".uasset");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var file = await picker.PickSingleFileAsync();
            return file?.Path;
        }
        catch (Exception exception)
        {
            _logger.Error("Weapon .uasset picker failed.", exception);
            WeaponViewModel.Log($"ERROR: File picker failed: {exception.Message}");
            return null;
        }
    }

    private async void ImportFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                await ViewModel.ImportFolderAsync(folder.Path);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("Folder picker failed.", exception);
            ViewModel.Log($"Folder picker failed: {exception.Message}", LogLevel.Error);
        }
    }

    private async void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            await ViewModel.OpenProjectAsync(folder);
        }
    }

    private async void CloseProject_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CloseProjectAsync();
    }

    private async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            await ViewModel.AddFolderAsync(folder);
        }
    }

    private async void RemoveProjectFolder_Click(object sender, RoutedEventArgs e)
    {
        if (FolderTree.SelectedItem is not FolderNode node)
        {
            ViewModel.Log("Select a project root in the folder tree to remove it.", LogLevel.Warning);
            return;
        }

        await ViewModel.RemoveFolderAsync(node.Path);
    }

    private async void AssignProject_Click(object sender, RoutedEventArgs e) =>
        await ViewModel.AssignSelectedToProjectAsync();

    private async Task<string?> PickFolderAsync()
    {
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            return folder?.Path;
        }
        catch (Exception exception)
        {
            _logger.Error("Folder picker failed.", exception);
            ViewModel.Log($"Folder picker failed: {exception.Message}", LogLevel.Error);
            return null;
        }
    }

    private async void ShowAll_Click(object sender, RoutedEventArgs e)
    {
        ResetFilterControls();
        await ViewModel.ShowAllAsync();
    }

    private async void ShowProjectAssets_Click(object sender, RoutedEventArgs e)
    {
        ResetFilterControls();
        await ViewModel.ShowProjectAssetsAsync();
    }

    private async void ShowFavorites_Click(object sender, RoutedEventArgs e)
    {
        ResetFilterControls();
        await ViewModel.ShowFavoritesAsync();
    }

    private async void ShowRecent_Click(object sender, RoutedEventArgs e)
    {
        ResetFilterControls();
        await ViewModel.ShowRecentAsync();
    }

    private void ResetFilterControls()
    {
        _syncingFilters = true;
        try
        {
            _searchTimer.Stop();
            SearchBox.Text = string.Empty;
            KindFilter.SelectedIndex = 0;
            FormatFilter.SelectedIndex = 0;
            SortPicker.SelectedIndex = 0;
            SortDirectionToggle.IsChecked = true;
            SortDirectionToggle.Content = "↓";
        }
        finally
        {
            _syncingFilters = false;
        }
    }

    private async void RecentList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AssetTile tile)
        {
            await ViewModel.SelectAssetAsync(tile);
        }
    }

    private async void FolderTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is FolderNode node)
        {
            await ViewModel.FilterByFolderAsync(node.Path);
        }
    }

    private void FolderTree_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (args.Item is FolderNode node)
        {
            node.LoadChildren();
        }
    }

    private async void LoadMore_Click(object sender, RoutedEventArgs e) => await ViewModel.LoadMoreAsync();

    private async void AssetGrid_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AssetTile tile)
        {
            await ViewModel.SelectAssetAsync(tile);
        }
    }

    private async void AssetGrid_DoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.SelectedAsset?.Record.Kind == AssetKind.Item)
        {
            await OpenSelectedAssetInItemStudioAsync();
        }
        else if (ViewModel.SelectedAsset is not null)
        {
            await ViewModel.PreviewSelectedAsync();
        }
    }

    private async void AssetList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AssetTile tile)
        {
            await ViewModel.SelectAssetAsync(tile);
        }
    }

    private async void AssetList_DoubleTapped(object sender, Microsoft.UI.Xaml.Input.DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.SelectedAsset?.Record.Kind == AssetKind.Item)
        {
            await OpenSelectedAssetInItemStudioAsync();
        }
        else if (ViewModel.SelectedAsset is not null)
        {
            await ViewModel.PreviewSelectedAsync();
        }
    }

    private void Browser_DragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "Import assets";
        e.DragUIOverride.IsCaptionVisible = true;
        DropOverlay.Visibility = Visibility.Visible;
    }

    private void Browser_DragLeave(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
    }

    private async void Browser_Drop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        try
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                return;
            }

            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items
                .Select(item => item switch
                {
                    StorageFile file => file.Path,
                    StorageFolder folder => folder.Path,
                    _ => null,
                })
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Cast<string>()
                .ToArray();
            if (paths.Length > 0)
            {
                await ViewModel.ImportPathsAsync(paths);
            }
        }
        catch (Exception exception)
        {
            _logger.Error("Drop import failed.", exception);
            ViewModel.Log($"Drop import failed: {exception.Message}", LogLevel.Error);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => ViewModel.Cancel();

    private void BackToLibrary_Click(object sender, RoutedEventArgs e) => ViewModel.BackToGrid();

    private async void Preview_Click(object sender, RoutedEventArgs e) => await ViewModel.PreviewSelectedAsync();

    private async void Export_Click(object sender, RoutedEventArgs e) => await ViewModel.ExportSelectedAsync();

    private async void Favorite_Click(object sender, RoutedEventArgs e) => await ViewModel.ToggleFavoriteAsync();

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        var path = ViewModel.SelectedAsset?.Record.OriginalPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            ViewModel.Log("The source file is missing.", LogLevel.Warning);
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedAsset is not { } tile)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = "Remove from catalog?",
            Content = $"\"{tile.Name}\" is removed from the OFMT catalog. The source file is not deleted.",
            PrimaryButtonText = "Remove",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.RemoveSelectedAsync();
        }
    }

    private void OpenExportFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = ViewModel.ExportFolder;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            ViewModel.Log("No export folder exists yet.", LogLevel.Warning);
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    private async void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (_syncingFilters || args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private async void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_startupHandled || _syncingFilters)
        {
            return;
        }

        var kind = (KindFilter.SelectedItem as ComboBoxItem)?.Tag switch
        {
            "mesh" => AssetKind.Mesh,
            "texture" => AssetKind.Texture,
            "item" => AssetKind.Item,
            _ => (AssetKind?)null,
        };
        var format = (FormatFilter.SelectedItem as ComboBoxItem)?.Tag switch
        {
            "all" or null => null,
            var value => value.ToString(),
        };
        var sort = (SortPicker.SelectedItem as ComboBoxItem)?.Tag switch
        {
            "name" => AssetSort.Name,
            "size" => AssetSort.Size,
            _ => AssetSort.Imported,
        };
        var descending = SortDirectionToggle.IsChecked == true;
        await ViewModel.ApplyFiltersAsync(kind, format, sort, descending);
    }

    private async void SortDirection_Click(object sender, RoutedEventArgs e)
    {
        if (_syncingFilters)
        {
            return;
        }

        var descending = SortDirectionToggle.IsChecked == true;
        SortDirectionToggle.Content = descending ? "↓" : "↑";
        await ApplyCurrentFiltersAsync();
    }

    private async void ViewToggle_Click(object sender, RoutedEventArgs e)
    {
        var grid = ViewToggle.IsChecked == true;
        ViewToggle.Content = grid ? "GRID" : "LIST";
        ViewModel.SetView(grid);
    }

    private async Task ApplyCurrentFiltersAsync()
    {
        var kind = (KindFilter.SelectedItem as ComboBoxItem)?.Tag switch
        {
            "mesh" => AssetKind.Mesh,
            "texture" => AssetKind.Texture,
            "item" => AssetKind.Item,
            _ => (AssetKind?)null,
        };
        var format = (FormatFilter.SelectedItem as ComboBoxItem)?.Tag switch
        {
            "all" or null => null,
            var value => value.ToString(),
        };
        var sort = (SortPicker.SelectedItem as ComboBoxItem)?.Tag switch
        {
            "name" => AssetSort.Name,
            "size" => AssetSort.Size,
            _ => AssetSort.Imported,
        };
        await ViewModel.ApplyFiltersAsync(kind, format, sort, SortDirectionToggle.IsChecked == true);
    }

    private async void WireframeToggle_Changed(object sender, RoutedEventArgs e) =>
        await SafeViewportActionAsync(() => _viewport.SetWireframeAsync(WireframeToggle.IsChecked == true));

    private async void BoundsToggle_Changed(object sender, RoutedEventArgs e) =>
        await SafeViewportActionAsync(() => _viewport.SetBoundingBoxAsync(BoundsToggle.IsChecked == true));

    private async void GridToggle_Changed(object sender, RoutedEventArgs e) =>
        await SetViewportOptionAsync(grid: true, GridToggle.IsChecked == true);

    private async void RotateToggle_Changed(object sender, RoutedEventArgs e) =>
        await SetViewportOptionAsync(grid: false, RotateToggle.IsChecked == true);

    /// <summary>Viewport grid/auto-rotate toggles write back to the global settings and both viewports.</summary>
    private async Task SetViewportOptionAsync(bool grid, bool value)
    {
        // Ignore the Checked event that fires during InitializeComponent and while applying
        // saved settings, so a stored ViewportGrid=false is never overwritten at startup.
        if (!_uiSettingsApplied || _applyingUiSettings)
        {
            return;
        }

        if (grid)
        {
            if (_settings.Ui.ViewportGrid == value)
            {
                return;
            }

            _settings.Ui.ViewportGrid = value;
        }
        else
        {
            if (_settings.Ui.ViewportAutoRotate == value)
            {
                return;
            }

            _settings.Ui.ViewportAutoRotate = value;
        }

        try
        {
            _settings.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("Could not save viewport toggle.", exception);
            ViewModel.Log($"Could not save viewport setting: {exception.Message}", LogLevel.Warning);
        }

        _applyingUiSettings = true;
        try
        {
            SyncViewportToggles();
        }
        finally
        {
            _applyingUiSettings = false;
        }

        SettingsViewModel.ReloadFrom(_settings.Ui);
        await ApplyViewportOptionsAsync();
    }

    private async void ResetView_Click(object sender, RoutedEventArgs e) =>
        await SafeViewportActionAsync(_viewport.ResetViewAsync);

    private async Task SafeViewportActionAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            ViewModel.Log($"Viewport command failed: {exception.Message}", LogLevel.Warning);
        }
    }

    private async Task RunAssetSmokeAsync(string folder, string? resultPath)
    {
        var started = Stopwatch.StartNew();
        try
        {
            var summary = await _importService.ImportFolderAsync(
                folder,
                new AssetImportOptions(Source: "smoke"),
                null,
                CancellationToken.None);
            var all = await _catalog.QueryAsync(new AssetQuery { Limit = 2000 });
            var meshes = await _catalog.CountAsync(new AssetQuery { Kind = AssetKind.Mesh });
            var textures = await _catalog.CountAsync(new AssetQuery { Kind = AssetKind.Texture });
            var search = await _catalog.CountAsync(new AssetQuery { Search = "cube" });
            var thumbnails = all.Items.Count(asset =>
                !string.IsNullOrWhiteSpace(asset.ThumbnailPath) && File.Exists(asset.ThumbnailPath));
            var favorites = 0;
            if (all.Items.FirstOrDefault() is { } first)
            {
                await _catalog.SetFavoriteAsync(first.Id, true);
                favorites = await _catalog.CountAsync(new AssetQuery { FavoritesOnly = true });
            }

            var reopened = new AssetCatalog(_catalog.DatabasePath);
            await reopened.InitializeAsync();
            var reopenedCount = await reopened.CountAsync(new AssetQuery());
            started.Stop();

            var status = summary.Failed == 0 && all.Total > 0 && thumbnails > 0 && reopenedCount == all.Total
                ? "passed"
                : "failed";
            var result = new AssetBrowserSmokeResult(
                status,
                _catalog.DatabasePath,
                all.Total,
                meshes,
                textures,
                summary.Imported,
                summary.Duplicates,
                summary.Failed,
                thumbnails,
                search,
                favorites,
                reopenedCount == all.Total,
                started.ElapsedMilliseconds,
                null);
            if (!string.IsNullOrWhiteSpace(resultPath))
            {
                await AssetBrowserSmokeWriter.WriteAsync(resultPath, result, CancellationToken.None);
            }

            ViewModel.Log($"Asset browser smoke: {status}", status == "passed" ? LogLevel.Success : LogLevel.Error);
        }
        catch (Exception exception)
        {
            _logger.Error("Asset browser smoke failed.", exception);
            started.Stop();
            if (!string.IsNullOrWhiteSpace(resultPath))
            {
                await AssetBrowserSmokeWriter.WriteAsync(
                    resultPath,
                    new AssetBrowserSmokeResult(
                        "failed",
                        _catalog.DatabasePath,
                        0,
                        0,
                        0,
                        0,
                        0,
                        0,
                        0,
                        0,
                        0,
                        false,
                        started.ElapsedMilliseconds,
                        exception.Message),
                    CancellationToken.None);
            }
        }

        await HoldAndExitAsync();
    }

    private async Task RunLegacySmokeTestAsync()
    {
        var assetPath = GetSmokeAsset();
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            await FinishSmokeTestAsync(null, null, "No smoke-test asset was supplied.");
            return;
        }

        try
        {
            var request = new PipelineRequest(Path.GetFullPath(assetPath), BlenderPath: _settings.BlenderPath);
            var progress = new Progress<PipelineProgress>(value =>
                ViewModel.Log($"{value.Stage}: {value.Message}"));
            var analysis = await _pipeline.AnalyzeAsync(request, progress, CancellationToken.None);
            if (!analysis.Success || analysis.Mesh is null)
            {
                await FinishSmokeTestAsync(analysis, null, analysis.Errors.FirstOrDefault()?.Message ?? "Analysis failed.");
                return;
            }

            _lastViewportStats = await _viewport.LoadAssetAsync(analysis.Mesh, CancellationToken.None);
            var report = await _pipeline.ExportAsync(analysis, progress, CancellationToken.None);
            await FinishSmokeTestAsync(analysis, report, null);
        }
        catch (Exception exception)
        {
            _logger.Error("Legacy smoke test failed.", exception);
            await FinishSmokeTestAsync(null, null, exception.Message);
        }
    }

    private async Task FinishSmokeTestAsync(
        PrototypeAnalysis? analysis,
        PipelineReport? report,
        string? error)
    {
        var viewportStats = _lastViewportStats;
        var viewportLoaded = viewportStats is not null;
        var mesh = analysis?.Mesh;
        var fbx = report?.Fbx;
        var status = error is not null
            ? "failed"
            : analysis?.Success == true && mesh is not null && fbx is not null && viewportLoaded
                ? report?.Unreal.IsAvailable == true ? "passed" : "passed_with_blocked_ue423"
                : "failed";

        var result = new SmokeTestResult(
            status,
            mesh?.SourcePath ?? GetSmokeAsset() ?? string.Empty,
            mesh?.VertexCount,
            mesh?.TriangleCount,
            viewportStats?.Vertices,
            viewportStats?.Triangles,
            mesh?.MaterialSlotCount,
            analysis?.Textures.Count,
            viewportLoaded,
            fbx is not null,
            fbx?.FbxPath,
            report?.Status.ToString(),
            report?.Unreal.Status ?? analysis?.Unreal.Status,
            report?.ReportPath,
            error ?? report?.Errors.FirstOrDefault()?.Message);

        if (!string.IsNullOrWhiteSpace(_smokeResultPath))
        {
            await SmokeTestWriter.WriteAsync(_smokeResultPath, result, CancellationToken.None);
            ViewModel.Log($"Smoke result: {Path.GetFullPath(_smokeResultPath)}", LogLevel.Success);
        }

        await HoldAndExitAsync();
    }

    private async Task WriteSmokeFailureAsync(string message)
    {
        if (!string.IsNullOrWhiteSpace(_smokeAssetsResultPath))
        {
            await AssetBrowserSmokeWriter.WriteAsync(
                _smokeAssetsResultPath,
                new AssetBrowserSmokeResult(
                    "failed",
                    _catalog.DatabasePath,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    false,
                    0,
                    message),
                CancellationToken.None);
        }

        if (!string.IsNullOrWhiteSpace(_smokeResultPath))
        {
            await SmokeTestWriter.WriteAsync(
                _smokeResultPath,
                new SmokeTestResult("failed", string.Empty, null, null, null, null, null, null, false, false, null, null, null, null, message),
                CancellationToken.None);
        }

        await HoldAndExitAsync();
    }

    private async Task HoldAndExitAsync()
    {
        if (_holdSeconds > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(_holdSeconds));
        }

        DispatcherQueue.TryEnqueue(() => Application.Current.Exit());
    }

    private string? GetSmokeAsset()
    {
        var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var index = Array.FindIndex(arguments, value => string.Equals(value, "--smoke-test", StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
    }

    private string? GetSmokeResultPath()
    {
        var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var index = Array.FindIndex(arguments, value => string.Equals(value, "--smoke-test", StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 2 < arguments.Length ? arguments[index + 2] : null;
    }

    private string? GetOption(string name)
    {
        var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var index = Array.FindIndex(arguments, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
    }

    // ----------------------------------------------------------------- UAsset workbench handlers

    private void SelectAssetTab(string tab)
    {
        UAssetViewModel.SelectTab(tab);
        AssetTabTree.IsChecked = UAssetViewModel.IsTabActive("TREE");
        AssetTabJson.IsChecked = UAssetViewModel.IsTabActive("JSON");
        AssetTabDiff.IsChecked = UAssetViewModel.IsTabActive("DIFF");
        AssetTabHeader.IsChecked = UAssetViewModel.IsTabActive("HEADER");
        AssetTabNames.IsChecked = UAssetViewModel.IsTabActive("NAMES");
        AssetTabImports.IsChecked = UAssetViewModel.IsTabActive("IMPORTS");
        AssetTabExports.IsChecked = UAssetViewModel.IsTabActive("EXPORTS");
        AssetTabContainer.IsChecked = UAssetViewModel.IsTabActive("CONTAINER");
    }

    private async void AssetOpen_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickWorkbenchAssetFileAsync();
        if (path is null)
        {
            return;
        }

        SelectAssetTab("TREE");
        await UAssetViewModel.OpenAsync(path);
    }

    private async void AssetReopen_Click(object sender, RoutedEventArgs e)
    {
        await UAssetViewModel.ReopenAsync();
        SelectAssetTab("TREE");
    }

    private async void AssetChooseMappings_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickWorkbenchOpenFileAsync(".usmap");
        if (path is not null)
        {
            UAssetViewModel.MappingsPath = path;
            UAssetViewModel.ReportInfo($"Mappings selected: {Path.GetFileName(path)}. Press REOPEN to apply it to the loaded asset.");
        }
    }

    private void AssetClearMappings_Click(object sender, RoutedEventArgs e) => UAssetViewModel.MappingsPath = string.Empty;

    private void AssetTabTree_Click(object sender, RoutedEventArgs e) => SelectAssetTab("TREE");

    private void AssetTabJson_Click(object sender, RoutedEventArgs e) => SelectAssetTab("JSON");

    private void AssetTabDiff_Click(object sender, RoutedEventArgs e) => SelectAssetTab("DIFF");

    private void AssetTabHeader_Click(object sender, RoutedEventArgs e) => SelectAssetTab("HEADER");

    private void AssetTabNames_Click(object sender, RoutedEventArgs e) => SelectAssetTab("NAMES");

    private void AssetTabImports_Click(object sender, RoutedEventArgs e) => SelectAssetTab("IMPORTS");

    private void AssetTabExports_Click(object sender, RoutedEventArgs e) => SelectAssetTab("EXPORTS");

    private void AssetTabContainer_Click(object sender, RoutedEventArgs e) => SelectAssetTab("CONTAINER");

    private void AssetUndo_Click(object sender, RoutedEventArgs e)
    {
        if (UAssetViewModel.Undo())
        {
            SelectAssetTab("TREE");
        }
    }

    private void AssetRedo_Click(object sender, RoutedEventArgs e)
    {
        if (UAssetViewModel.Redo())
        {
            SelectAssetTab("TREE");
        }
    }

    private void AssetCopyEntry_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.CopySelectedNode())
        {
            return;
        }

        try
        {
            var package = new DataPackage();
            package.SetText(UAssetViewModel.ClipboardText);
            Clipboard.SetContent(package);
        }
        catch (Exception exception)
        {
            _logger.Info($"Entry clipboard: system clipboard unavailable ({exception.Message}); the OFMT entry clipboard still works.");
        }
    }

    private async void AssetPasteEntry_Click(object sender, RoutedEventArgs e)
    {
        string? clipboardText = null;
        try
        {
            var view = Clipboard.GetContent();
            if (view.Contains(StandardDataFormats.Text))
            {
                var text = await view.GetTextAsync();
                if (text.Contains("\"PropertyJson\"", StringComparison.Ordinal) || text.Contains("\"KeyJson\"", StringComparison.Ordinal))
                {
                    clipboardText = text;
                }
            }
        }
        catch (Exception exception)
        {
            _logger.Info($"Entry clipboard: could not read the system clipboard ({exception.Message}); using the OFMT entry clipboard.");
        }

        UAssetViewModel.PasteClipboard(clipboardText);
    }

    private void AssetSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box && !string.Equals(UAssetViewModel.SearchText, box.Text, StringComparison.Ordinal))
        {
            UAssetViewModel.SearchText = box.Text;
        }
    }

    private void AssetExpandAll_Click(object sender, RoutedEventArgs e) => UAssetViewModel.ExpandAll();

    private void AssetCollapseAll_Click(object sender, RoutedEventArgs e) => UAssetViewModel.CollapseAll();

    private void AssetRefresh_Click(object sender, RoutedEventArgs e) => UAssetViewModel.RefreshView();

    private void AssetRowToggle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is UAssetTreeRow row)
        {
            UAssetViewModel.ToggleRow(row);
        }
    }

    private async void AssetRowAdd_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is UAssetTreeRow row)
        {
            await ShowAssetAddChildDialogAsync(row);
        }
    }

    private async void AssetAddChild_Click(object sender, RoutedEventArgs e)
    {
        if (UAssetViewModel.SelectedRow is { } row)
        {
            await ShowAssetAddChildDialogAsync(row);
        }
    }

    private void AssetApplyValue_Click(object sender, RoutedEventArgs e)
    {
        UAssetViewModel.EditValue = UAssetViewModel.EditNumericVisibility == Visibility.Visible
            ? AssetNumberValueBox.Text
            : AssetValueBox.Text;
        if (UAssetViewModel.ApplyEditValue())
        {
            SelectAssetTab("TREE");
        }
    }

    private void AssetDuplicate_Click(object sender, RoutedEventArgs e) => UAssetViewModel.DuplicateSelected();

    private async void AssetDelete_Click(object sender, RoutedEventArgs e)
    {
        if (UAssetViewModel.SelectedRow is not { } row || !row.CanDelete)
        {
            return;
        }

        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(new NumberText
        {
            Text = $"{row.Name}  ·  {row.Type}",
            Tone = NumberTextTone.ReadOnly,
            TextSize = 12,
        });
        content.Children.Add(new NumberText
        {
            Text = $"Path: {row.Path}",
            Tone = NumberTextTone.ReadOnly,
            TextSize = 10,
            BaseMono = true,
        });
        content.Children.Add(new NumberText
        {
            Text = $"Value: {row.Value}",
            Tone = NumberTextTone.ReadOnly,
            TextSize = 12,
        });
        content.Children.Add(new TextBlock
        {
            Text = "Delete this entry from the in-memory asset? The source file stays untouched; save a copy afterwards.",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var dialog = new ContentDialog
        {
            Title = "Delete entry?",
            Content = content,
            PrimaryButtonText = "DELETE",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            UAssetViewModel.DeleteSelected();
        }
    }

    private async void AssetSaveAs_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset)
        {
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(UAssetViewModel.SourceFileName);
        var output = await PickWorkbenchSaveFileAsync(".uasset", "Unreal asset", stem + "_Edited");
        if (output is null)
        {
            return;
        }

        await UAssetViewModel.SaveBinaryAsync(output, UAssetViewModel.SplitExports, overwrite: true);
    }

    private async void AssetExportJson_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset)
        {
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(UAssetViewModel.SourceFileName);
        var output = await PickWorkbenchSaveFileAsync(".json", "JSON", stem);
        if (output is not null)
        {
            await UAssetViewModel.ExportJsonAsync(output, formatted: true);
        }
    }

    private async void AssetImportJson_Click(object sender, RoutedEventArgs e)
    {
        var jsonPath = await PickWorkbenchOpenFileAsync(".json");
        if (jsonPath is null)
        {
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(jsonPath);
        var output = await PickWorkbenchSaveFileAsync(".uasset", "Unreal asset", stem + "_Imported");
        if (output is null)
        {
            return;
        }

        if (await UAssetViewModel.ImportJsonAsync(jsonPath, output, UAssetViewModel.SplitExports, overwrite: true))
        {
            SelectAssetTab("TREE");
        }
    }

    private void AssetCopyJson_Click(object sender, RoutedEventArgs e)
    {
        var json = UAssetViewModel.GetJsonForClipboard();
        if (string.IsNullOrEmpty(json))
        {
            return;
        }

        var package = new DataPackage();
        package.SetText(json);
        Clipboard.SetContent(package);
        UAssetViewModel.ReportInfo($"Copied JSON ({json.Length} characters) to the clipboard.");
    }

    private async void AssetOpenInUAssetGui_Click(object sender, RoutedEventArgs e) =>
        await UAssetViewModel.OpenInUAssetGuiAsync();

    private async void AssetAddProperty_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset || UAssetViewModel.SelectedExport is null)
        {
            return;
        }

        await ShowAssetAddPropertyDialogAsync();
    }

    private async void AssetAddRow_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset || !UAssetViewModel.CanAddRow)
        {
            return;
        }

        await ShowAssetAddRowDialogAsync();
    }

    private async void AssetAddColumn_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset || !UAssetViewModel.CanAddRow)
        {
            return;
        }

        await ShowAssetAddColumnDialogAsync();
    }

    private async void AssetNewTable_Click(object sender, RoutedEventArgs e) => await ShowAssetNewTableDialogAsync();

    private async void AssetLinkTable_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset || UAssetViewModel.SelectedExport is null)
        {
            return;
        }

        await ShowAssetLinkTableDialogAsync();
    }

    private async void AssetReplaceReferences_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset)
        {
            return;
        }

        await ShowAssetReplaceReferencesDialogAsync();
    }

    private async void AssetMapOverrides_Click(object sender, RoutedEventArgs e) => await ShowAssetMapOverridesDialogAsync();

    private async void AssetPatchUsmap_Click(object sender, RoutedEventArgs e) => await ShowAssetPatchUsmapDialogAsync();

    // ----------------------------------------------------------------- Round 8: bulk DataTables, diff, batch and .usmap tools

    private async void AssetTableExportCsv_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.CanUseDataTableTools)
        {
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(UAssetViewModel.SourceFileName);
        var output = await PickWorkbenchSaveFileAsync(".csv", "CSV", stem + "_Table");
        if (output is not null)
        {
            await UAssetViewModel.ExportTableCsvAsync(output, overwrite: true);
        }
    }

    private async void AssetTableExportJson_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.CanUseDataTableTools)
        {
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(UAssetViewModel.SourceFileName);
        var output = await PickWorkbenchSaveFileAsync(".json", "DataTable JSON", stem + "_Table");
        if (output is not null)
        {
            await UAssetViewModel.ExportTableJsonAsync(output, overwrite: true);
        }
    }

    private async void AssetTableImportCsv_Click(object sender, RoutedEventArgs e) =>
        await ShowAssetTableImportDialogAsync(".csv", "CSV", isJson: false);

    private async void AssetTableImportJson_Click(object sender, RoutedEventArgs e) =>
        await ShowAssetTableImportDialogAsync(".json", "DataTable JSON", isJson: true);

    private async Task ShowAssetTableImportDialogAsync(string extension, string label, bool isJson)
    {
        if (!UAssetViewModel.CanUseDataTableTools || UAssetViewModel.SelectedExport is not { } export)
        {
            await ShowAssetMessageDialogAsync("No DataTable selected", "What happened: no DataTable export is selected.\nWhat to do: open a DataTable asset and select its DataTableExport entry in the EXPORTS list, then import again.");
            return;
        }

        var panel = new StackPanel { Spacing = 8, MinWidth = 460 };
        panel.Children.Add(AssetDialogInfo($"Target: {export.IndexLabel} {export.Summary}"));
        var pathBox = AssetDialogTextBox($"{label} file path");
        var browse = new Button
        {
            Content = "BROWSE…",
            FontSize = 10,
            Padding = new Thickness(10, 8, 10, 8),
            Style = AppStyle("SecondaryButtonStyle"),
        };
        browse.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchOpenFileAsync(extension);
            if (picked is not null)
            {
                pathBox.Text = picked;
            }
        };
        panel.Children.Add(AssetDialogLabel($"{label.ToUpperInvariant()} FILE"));
        var pathRow = new Grid { ColumnSpacing = 6 };
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pathRow.Children.Add(pathBox);
        Grid.SetColumn(browse, 1);
        pathRow.Children.Add(browse);
        panel.Children.Add(pathRow);
        var addColumns = new CheckBox { Content = "Add columns that are missing in the DataTable", Style = AppStyle("CheckBoxStyle") };
        var createRows = new CheckBox { Content = "Create rows that are missing in the DataTable", Style = AppStyle("CheckBoxStyle") };
        var preview = AssetDialogPreview();
        void Update() => preview.Text = $"Import '{Path.GetFileName(pathBox.Text)}' into export +{export.Index + 1}: {(addColumns.IsChecked == true ? "adds new columns" : "existing columns only")}, {(createRows.IsChecked == true ? "creates missing rows" : "existing rows only")}.";
        pathBox.TextChanged += (_, _) => Update();
        addColumns.Checked += (_, _) => Update();
        addColumns.Unchecked += (_, _) => Update();
        createRows.Checked += (_, _) => Update();
        createRows.Unchecked += (_, _) => Update();
        panel.Children.Add(addColumns);
        panel.Children.Add(createRows);
        panel.Children.Add(preview);
        panel.Children.Add(new TextBlock
        {
            Text = "The whole document is validated first. On errors nothing is changed; on success UNDO restores the table before the import.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.TertiaryBrush(),
        });
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = $"Import {label} into DataTable",
            Content = panel,
            PrimaryButtonText = "IMPORT",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var add = addColumns.IsChecked == true;
        var create = createRows.IsChecked == true;
        var imported = isJson
            ? UAssetViewModel.ImportTableJsonFile(pathBox.Text.Trim().Trim('"'), add, create)
            : UAssetViewModel.ImportTableCsvFile(pathBox.Text.Trim().Trim('"'), add, create);
        if (imported)
        {
            SelectAssetTab("TREE");
        }
    }

    private async void AssetValidateTable_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.CanUseDataTableTools)
        {
            return;
        }

        var valid = UAssetViewModel.ValidateTable();
        var issues = UAssetViewModel.TableValidationIssues;
        var lines = new List<string> { UAssetViewModel.TableValidationSummary };
        foreach (var issue in issues.Take(40))
        {
            lines.Add($"[{issue.Severity}] {issue.Message}");
        }

        if (issues.Count > 40)
        {
            lines.Add($"… +{issues.Count - 40} more issue(s), see the activity log.");
        }

        await ShowAssetMessageDialogAsync(valid ? "DataTable is valid" : "DataTable has validation issues", string.Join("\n", lines));
    }

    private async void AssetRenameColumn_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        panel.Children.Add(AssetDialogInfo($"Table: {UAssetViewModel.SourceFileName}  ·  {UAssetViewModel.SelectedExport?.Summary}"));
        var oldBox = AssetDialogTextBox("Existing column name");
        var newBox = AssetDialogTextBox("New column name");
        var preview = AssetDialogPreview();
        void Update() => preview.Text = $"Rename column '{(string.IsNullOrWhiteSpace(oldBox.Text) ? "(old name)" : oldBox.Text.Trim())}' to '{(string.IsNullOrWhiteSpace(newBox.Text) ? "(new name)" : newBox.Text.Trim())}' in every row.";
        oldBox.TextChanged += (_, _) => Update();
        newBox.TextChanged += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("OLD COLUMN NAME"));
        panel.Children.Add(oldBox);
        panel.Children.Add(AssetDialogLabel("NEW COLUMN NAME"));
        panel.Children.Add(newBox);
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Rename DataTable column",
            Content = panel,
            PrimaryButtonText = "RENAME COLUMN",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && UAssetViewModel.RenameTableColumn(oldBox.Text, newBox.Text))
        {
            SelectAssetTab("TREE");
        }
    }

    private async void AssetDeleteColumn_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        panel.Children.Add(AssetDialogInfo($"Table: {UAssetViewModel.SourceFileName}  ·  {UAssetViewModel.SelectedExport?.Summary}"));
        panel.Children.Add(new TextBlock
        {
            Text = "Delete one column from every row of the selected DataTable. The source file stays untouched; UNDO restores the previous table.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var nameBox = AssetDialogTextBox("Column name to delete");
        panel.Children.Add(AssetDialogLabel("COLUMN NAME"));
        panel.Children.Add(nameBox);
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Delete DataTable column",
            Content = panel,
            PrimaryButtonText = "DELETE COLUMN",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && UAssetViewModel.DeleteTableColumn(nameBox.Text))
        {
            SelectAssetTab("TREE");
        }
    }

    private async void AssetRenameRow_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        panel.Children.Add(AssetDialogInfo($"Table: {UAssetViewModel.SourceFileName}  ·  {UAssetViewModel.SelectedExport?.Summary}"));
        var oldBox = AssetDialogTextBox("Existing row name");
        var newBox = AssetDialogTextBox("New row name");
        panel.Children.Add(AssetDialogLabel("OLD ROW NAME"));
        panel.Children.Add(oldBox);
        panel.Children.Add(AssetDialogLabel("NEW ROW NAME"));
        panel.Children.Add(newBox);
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Rename DataTable row",
            Content = panel,
            PrimaryButtonText = "RENAME ROW",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && UAssetViewModel.RenameTableRow(oldBox.Text, newBox.Text))
        {
            SelectAssetTab("TREE");
        }
    }

    private async void AssetDuplicateRow_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        panel.Children.Add(AssetDialogInfo($"Table: {UAssetViewModel.SourceFileName}  ·  {UAssetViewModel.SelectedExport?.Summary}"));
        var rowBox = AssetDialogTextBox("Row name to duplicate");
        var newBox = AssetDialogTextBox("New row name (optional; empty picks a unique suffix)");
        panel.Children.Add(AssetDialogLabel("ROW NAME"));
        panel.Children.Add(rowBox);
        panel.Children.Add(AssetDialogLabel("NEW ROW NAME (OPTIONAL)"));
        panel.Children.Add(newBox);
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Duplicate DataTable row",
            Content = panel,
            PrimaryButtonText = "DUPLICATE ROW",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && UAssetViewModel.DuplicateTableRow(rowBox.Text, newBox.Text))
        {
            SelectAssetTab("TREE");
        }
    }

    private async void AssetCompareWith_Click(object sender, RoutedEventArgs e)
    {
        if (!UAssetViewModel.HasAsset)
        {
            return;
        }

        var path = await PickWorkbenchAssetFileAsync();
        if (path is null)
        {
            return;
        }

        if (await UAssetViewModel.CompareWithAsync(path))
        {
            SelectAssetTab("DIFF");
        }
    }

    private void AssetClearDiff_Click(object sender, RoutedEventArgs e)
    {
        UAssetViewModel.ClearDiff();
        SelectAssetTab("DIFF");
    }

    private async void AssetBatchReplace_Click(object sender, RoutedEventArgs e) => await ShowAssetBatchReplaceDialogAsync();

    private async Task ShowAssetBatchReplaceDialogAsync()
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 500 };
        panel.Children.Add(new TextBlock
        {
            Text = "Replace all references to one name in every .uasset of a folder. OFMT writes verified copies into a separate output folder and never edits the source files.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var sourceBox = AssetDialogTextBox("Source folder with .uasset files");
        var sourceBrowse = new Button { Content = "BROWSE…", FontSize = 10, Padding = new Thickness(10, 8, 10, 8), Style = AppStyle("SecondaryButtonStyle") };
        sourceBrowse.Click += async (_, _) =>
        {
            var folder = await PickWorkbenchFolderAsync();
            if (folder is not null) sourceBox.Text = folder;
        };
        var outputBox = AssetDialogTextBox("Output folder for the changed copies");
        var outputBrowse = new Button { Content = "BROWSE…", FontSize = 10, Padding = new Thickness(10, 8, 10, 8), Style = AppStyle("SecondaryButtonStyle") };
        outputBrowse.Click += async (_, _) =>
        {
            var folder = await PickWorkbenchFolderAsync();
            if (folder is not null) outputBox.Text = folder;
        };
        var oldBox = AssetDialogTextBox("Existing name, for example Rifle_Old");
        var newBox = AssetDialogTextBox("New name, for example Rifle_New");
        var recursive = new CheckBox { Content = "Include subfolders", IsChecked = true, Style = AppStyle("CheckBoxStyle") };
        var overwrite = new CheckBox { Content = "Overwrite existing files in the output folder", IsChecked = false, Style = AppStyle("CheckBoxStyle") };
        panel.Children.Add(AssetDialogLabel("SOURCE FOLDER"));
        var sourceRow = new Grid { ColumnSpacing = 6 };
        sourceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sourceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sourceRow.Children.Add(sourceBox);
        Grid.SetColumn(sourceBrowse, 1);
        sourceRow.Children.Add(sourceBrowse);
        panel.Children.Add(sourceRow);
        panel.Children.Add(AssetDialogLabel("OUTPUT FOLDER (SEPARATE FROM SOURCE)"));
        var outputRow = new Grid { ColumnSpacing = 6 };
        outputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        outputRow.Children.Add(outputBox);
        Grid.SetColumn(outputBrowse, 1);
        outputRow.Children.Add(outputBrowse);
        panel.Children.Add(outputRow);
        panel.Children.Add(AssetDialogLabel("OLD NAME"));
        panel.Children.Add(oldBox);
        panel.Children.Add(AssetDialogLabel("NEW NAME"));
        panel.Children.Add(newBox);
        panel.Children.Add(recursive);
        panel.Children.Add(overwrite);
        var preview = AssetDialogPreview();
        void Update() => preview.Text = $"Replace '{(string.IsNullOrWhiteSpace(oldBox.Text) ? "(old name)" : oldBox.Text.Trim())}' with '{(string.IsNullOrWhiteSpace(newBox.Text) ? "(new name)" : newBox.Text.Trim())}' in {(recursive.IsChecked == true ? "this folder and subfolders" : "this folder only")}.";
        oldBox.TextChanged += (_, _) => Update();
        newBox.TextChanged += (_, _) => Update();
        recursive.Checked += (_, _) => Update();
        recursive.Unchecked += (_, _) => Update();
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Batch replace references in folder",
            Content = panel,
            PrimaryButtonText = "REPLACE IN FOLDER",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var result = await UAssetViewModel.ReplaceReferencesInFolderAsync(
            sourceBox.Text.Trim().Trim('"'),
            oldBox.Text,
            newBox.Text,
            outputBox.Text.Trim().Trim('"'),
            recursive.IsChecked == true,
            overwrite.IsChecked == true);
        if (result is null)
        {
            return;
        }

        var lines = new List<string>
        {
            result.Summary,
            $"Files scanned: {result.FileCount}  ·  saved: {result.SavedCount}  ·  no match: {result.NoMatchCount}  ·  failed: {result.FailedCount}  ·  replacements: {result.TotalReplaced}",
            $"Output folder: {result.OutputFolder}",
        };
        foreach (var item in result.FailedItems.Take(20))
        {
            lines.Add($"FAILED {item.RelativePath}: {item.Message}");
        }

        if (result.FailedCount > 20)
        {
            lines.Add($"… +{result.FailedCount - 20} more failed file(s), see the activity log.");
        }

        await ShowAssetMessageDialogAsync("Batch replace finished", string.Join("\n", lines));
    }

    private async void AssetCompareUsmap_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 480 };
        var leftBox = AssetDialogTextBox("Left .usmap file");
        var leftBrowse = new Button { Content = "BROWSE…", FontSize = 10, Padding = new Thickness(10, 8, 10, 8), Style = AppStyle("SecondaryButtonStyle") };
        leftBrowse.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchOpenFileAsync(".usmap");
            if (picked is not null) leftBox.Text = picked;
        };
        var rightBox = AssetDialogTextBox("Right .usmap file");
        var rightBrowse = new Button { Content = "BROWSE…", FontSize = 10, Padding = new Thickness(10, 8, 10, 8), Style = AppStyle("SecondaryButtonStyle") };
        rightBrowse.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchOpenFileAsync(".usmap");
            if (picked is not null) rightBox.Text = picked;
        };
        panel.Children.Add(AssetDialogLabel("LEFT .USMAP"));
        panel.Children.Add(MakePathRow(leftBox, leftBrowse));
        panel.Children.Add(AssetDialogLabel("RIGHT .USMAP"));
        panel.Children.Add(MakePathRow(rightBox, rightBrowse));
        panel.Children.Add(new TextBlock
        {
            Text = "Compares both mapping files: engine/file versions, names, enums and schemas. Identical files are reported as 0 differences.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.TertiaryBrush(),
        });
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Compare .usmap mappings",
            Content = panel,
            PrimaryButtonText = "COMPARE .USMAP",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var result = await UAssetViewModel.CompareUsmapAsync(leftBox.Text.Trim().Trim('"'), rightBox.Text.Trim().Trim('"'));
        if (result is null)
        {
            return;
        }

        var lines = new List<string>
        {
            result.Summary,
            $"Left: {result.LeftVersionLabel}",
            $"Right: {result.RightVersionLabel}",
            $"Names +{result.NameChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Added)} / -{result.NameChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Removed)} / ~{result.NameChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Changed)}",
            $"Enums +{result.EnumChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Added)} / -{result.EnumChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Removed)} / ~{result.EnumChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Changed)}",
            $"Schemas +{result.SchemaChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Added)} / -{result.SchemaChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Removed)} / ~{result.SchemaChanges.Count(e => e.Kind == UAssetDiffChangeKinds.Changed)}",
        };
        foreach (var difference in result.VersionDifferences)
        {
            lines.Add($"Version: {difference}");
        }

        foreach (var change in result.AllChanges.Take(30))
        {
            lines.Add($"{change.Kind} {change.Name}: {change.Change} ({change.LeftValue} → {change.RightValue})");
        }

        if (result.AllChanges.Count > 30)
        {
            lines.Add($"… +{result.AllChanges.Count - 30} more change(s). Use the CLI 'asset usmap-compare --json' for the full list.");
        }

        await ShowAssetMessageDialogAsync("Compare .usmap mappings", string.Join("\n", lines));
    }

    private async void AssetCheckUsmap_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 480 };
        panel.Children.Add(new TextBlock
        {
            Text = "Checks whether a .usmap mapping file fits an asset: compares the mapping versions with the asset package header and lists problems.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var mappingsBox = AssetDialogTextBox(".usmap mappings file");
        mappingsBox.Text = UAssetViewModel.MappingsPath;
        var mappingsBrowse = new Button { Content = "BROWSE…", FontSize = 10, Padding = new Thickness(10, 8, 10, 8), Style = AppStyle("SecondaryButtonStyle") };
        mappingsBrowse.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchOpenFileAsync(".usmap");
            if (picked is not null) mappingsBox.Text = picked;
        };
        var assetBox = AssetDialogTextBox("Asset .uasset/.uexp file (empty = currently open asset)");
        if (UAssetViewModel.HasAsset)
        {
            assetBox.Text = UAssetViewModel.SourcePathText;
        }
        var assetBrowse = new Button { Content = "BROWSE…", FontSize = 10, Padding = new Thickness(10, 8, 10, 8), Style = AppStyle("SecondaryButtonStyle") };
        assetBrowse.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchAssetFileAsync();
            if (picked is not null) assetBox.Text = picked;
        };
        panel.Children.Add(AssetDialogLabel(".USMAP MAPPINGS"));
        panel.Children.Add(MakePathRow(mappingsBox, mappingsBrowse));
        panel.Children.Add(AssetDialogLabel("ASSET (OPTIONAL)"));
        panel.Children.Add(MakePathRow(assetBox, assetBrowse));
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Check .usmap against asset",
            Content = panel,
            PrimaryButtonText = "CHECK MAPPINGS",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var result = await UAssetViewModel.CheckUsmapAgainstAssetAsync(mappingsBox.Text.Trim().Trim('"'), assetBox.Text.Trim().Trim('"'));
        if (result is null)
        {
            return;
        }

        var lines = new List<string>
        {
            result.Summary,
            $"Mappings: {result.MappingVersionLabel} ({Path.GetFileName(result.MappingsPath)})",
            $"Asset: {result.AssetVersionLabel} ({Path.GetFileName(result.AssetPath)})",
            result.Compatible ? "Result: compatible." : "Result: NOT compatible.",
        };
        if (result.AssetIsUnversioned)
        {
            lines.Add("The asset is unversioned, so its engine version comes from the mappings and the selected engine option.");
        }

        foreach (var issue in result.Issues)
        {
            lines.Add($"Issue: {issue}");
        }

        await ShowAssetMessageDialogAsync("Check .usmap against asset", string.Join("\n", lines));
    }

    private static Grid MakePathRow(TextBox box, Button browseButton)
    {
        var row = new Grid { ColumnSpacing = 6 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(box);
        Grid.SetColumn(browseButton, 1);
        row.Children.Add(browseButton);
        return row;
    }

    private async Task<string?> PickWorkbenchFolderAsync()
    {
        try
        {
            var picker = new FolderPicker();
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
            var folder = await picker.PickSingleFolderAsync();
            return folder?.Path;
        }
        catch (Exception exception)
        {
            _logger.Error("Workbench folder picker failed.", exception);
            UAssetViewModel.ReportInfo($"ERROR: Folder picker failed: {exception.Message}");
            return null;
        }
    }

    private async Task ShowAssetMessageDialogAsync(string title, string message)
    {
        var content = new StackPanel { Spacing = 8, MinWidth = 380 };
        content.Children.Add(new TextBlock { Text = message, FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = StudioPalette.SecondaryBrush() });
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = "OK",
            XamlRoot = RootGrid.XamlRoot,
        };
        await dialog.ShowAsync();
    }

    private async Task ShowAssetReplaceReferencesDialogAsync()
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 440 };
        panel.Children.Add(AssetDialogInfo($"Asset: {UAssetViewModel.SourceFileName}  ·  {UAssetViewModel.CountsSummary}"));
        panel.Children.Add(new TextBlock
        {
            Text = "UAssetGUI Replace all references: renames every FName in this asset that uses the old name (property names, struct types, enum values, row keys, references, name map). Names are case-sensitive.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var oldBox = AssetDialogTextBox("Existing name, for example Rifle_Old");
        var newBox = AssetDialogTextBox("New name, for example Rifle_New");
        var preview = AssetDialogPreview();
        void Update() => preview.Text = $"Preview: every reference to '{(string.IsNullOrWhiteSpace(oldBox.Text) ? "(old name)" : oldBox.Text.Trim())}' becomes '{(string.IsNullOrWhiteSpace(newBox.Text) ? "(new name)" : newBox.Text.Trim())}'";
        oldBox.TextChanged += (_, _) => Update();
        newBox.TextChanged += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("OLD NAME"));
        panel.Children.Add(oldBox);
        panel.Children.Add(AssetDialogLabel("NEW NAME"));
        panel.Children.Add(newBox);
        panel.Children.Add(preview);
        panel.Children.Add(new TextBlock
        {
            Text = "Strings built at runtime (for example item ids kept in code or configs) are not part of the package and are not renamed. Save a copy, read it back and verify gameplay references afterwards. UNDO restores the previous names.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.TertiaryBrush(),
        });
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Replace all references",
            Content = panel,
            PrimaryButtonText = "REPLACE REFERENCES",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary && UAssetViewModel.ReplaceReferences(oldBox.Text, newBox.Text))
        {
            SelectAssetTab("TREE");
        }
    }

    private async Task ShowAssetMapOverridesDialogAsync()
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 480 };
        panel.Children.Add(new TextBlock
        {
            Text = "Map struct type overrides tell UAssetAPI which struct types a Map property uses when the asset has no schema. One override per line: MapPropertyName=KeyStruct:ValueStruct. One side may stay empty (for example Ids=:LinearColor). Lines starting with # are comments. The same values are used by the CLI (--map-overrides).",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var box = new TextBox
        {
            Text = UAssetViewModel.MapOverridesText,
            PlaceholderText = "Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 130,
            FontSize = 11,
            Style = AppStyle("InputTextBoxStyle"),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, "AssetMapOverridesBox");
        panel.Children.Add(AssetDialogLabel("OVERRIDES (EMPTY = NONE)"));
        panel.Children.Add(box);
        var preview = AssetDialogPreview();
        void Update()
        {
            try
            {
                var parsed = UAssetWorkbench.ParseMapStructOverrides(box.Text);
                preview.Text = parsed.Count == 0
                    ? "Preview: no overrides; maps are read with the asset schema only."
                    : $"Preview: {parsed.Count} override(s) — {string.Join("; ", parsed.Select(pair => $"{pair.Key}={pair.Value}"))}";
            }
            catch (Exception exception)
            {
                preview.Text = $"Not valid yet: {exception.Message}";
            }
        }
        box.TextChanged += (_, _) => Update();
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Map struct type overrides",
            Content = panel,
            PrimaryButtonText = "SAVE OVERRIDES",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        try
        {
            var parsed = UAssetWorkbench.ParseMapStructOverrides(box.Text);
            var stored = parsed.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            _settings.MapStructTypeOverrides = stored;
            _settings.Save();
            UAssetViewModel.SetMapOverrides(stored);
            UAssetViewModel.ReportInfo(stored.Count == 0
                ? "Map struct type overrides cleared and saved in Settings. Reopen an asset to apply."
                : $"Saved {stored.Count} map struct type override(s) in Settings. Press REOPEN to apply them to the loaded asset.");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            await ShowAssetMessageDialogAsync("Overrides not saved", $"What happened: {exception.Message}\nWhat to do: fix the text or check that the settings file is writable, then try again. Nothing was changed.");
        }
    }

    private async Task ShowAssetPatchUsmapDialogAsync()
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 500 };
        panel.Children.Add(new TextBlock
        {
            Text = "Patch .usmap with version information (UAssetGUI usmap patch): writes the object versions and custom versions of the chosen engine into a copy of an existing .usmap mappings file. Unversioned assets need the matching .usmap; the mappings data itself (names, enums, schemas) is kept unchanged.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var sourceBox = AssetDialogTextBox("Source .usmap file");
        sourceBox.Text = string.IsNullOrWhiteSpace(UAssetViewModel.MappingsPath) ? string.Empty : UAssetViewModel.MappingsPath;
        var chooseSource = new Button { Content = "BROWSE…", Style = AppStyle("SecondaryButtonStyle"), FontSize = 9, Padding = new Thickness(10, 7, 10, 7) };
        chooseSource.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchOpenFileAsync(".usmap");
            if (picked is not null)
            {
                sourceBox.Text = picked;
            }
        };
        var sourceHost = new Grid { ColumnSpacing = 6 };
        sourceHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sourceHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sourceHost.Children.Add(sourceBox);
        Grid.SetColumn(chooseSource, 1);
        sourceHost.Children.Add(chooseSource);
        var engines = UAssetEngineVersions.Options.Where(option => !option.IsAuto).ToList();
        var engineCombo = new ComboBox
        {
            ItemsSource = engines,
            DisplayMemberPath = "Label",
            SelectedItem = engines.FirstOrDefault(option => option.EnumName == nameof(UAssetAPI.UnrealTypes.EngineVersion.VER_UE4_26)) ?? engines.FirstOrDefault(),
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Style = AppStyle("InputComboBoxStyle"),
        };
        var outputBox = AssetDialogTextBox("Output .usmap path (empty with in-place)");
        var chooseOutput = new Button { Content = "SAVE AS…", Style = AppStyle("SecondaryButtonStyle"), FontSize = 9, Padding = new Thickness(10, 7, 10, 7) };
        chooseOutput.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchSaveFileAsync(".usmap", "Mappings", Path.GetFileNameWithoutExtension(sourceBox.Text.Trim()) + "_patched");
            if (picked is not null)
            {
                outputBox.Text = picked;
            }
        };
        var outputHost = new Grid { ColumnSpacing = 6 };
        outputHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        outputHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        outputHost.Children.Add(outputBox);
        Grid.SetColumn(chooseOutput, 1);
        outputHost.Children.Add(chooseOutput);
        var inPlaceCheck = new CheckBox { Content = "Patch the source in place (writes a .bak backup first)", IsChecked = false, Style = AppStyle("CheckBoxStyle") };
        var overwriteCheck = new CheckBox { Content = "Overwrite an existing output file", IsChecked = false, Style = AppStyle("CheckBoxStyle") };
        var preview = AssetDialogPreview();
        void Update()
        {
            var engine = engineCombo.SelectedItem as UAssetEngineOption;
            var inPlace = inPlaceCheck.IsChecked == true;
            preview.Text = $"Preview: {(string.IsNullOrWhiteSpace(sourceBox.Text) ? "(source)" : Path.GetFileName(sourceBox.Text.Trim()))} → {(inPlace ? "same file (.bak backup)" : string.IsNullOrWhiteSpace(outputBox.Text) ? "(choose output)" : Path.GetFileName(outputBox.Text.Trim()))}  ·  {engine?.Label ?? "(engine)"}";
            outputBox.IsEnabled = !inPlace;
            chooseOutput.IsEnabled = !inPlace;
        }
        sourceBox.TextChanged += (_, _) => Update();
        outputBox.TextChanged += (_, _) => Update();
        engineCombo.SelectionChanged += (_, _) => Update();
        inPlaceCheck.Checked += (_, _) => Update();
        inPlaceCheck.Unchecked += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("SOURCE .USMAP"));
        panel.Children.Add(sourceHost);
        panel.Children.Add(AssetDialogLabel("TARGET ENGINE VERSION"));
        panel.Children.Add(engineCombo);
        panel.Children.Add(AssetDialogLabel("OUTPUT .USMAP (COPY)"));
        panel.Children.Add(outputHost);
        panel.Children.Add(inPlaceCheck);
        panel.Children.Add(overwriteCheck);
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Patch .usmap version info",
            Content = panel,
            PrimaryButtonText = "PATCH .USMAP",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var selectedEngine = (engineCombo.SelectedItem as UAssetEngineOption)?.EnumName;
        if (string.IsNullOrWhiteSpace(selectedEngine))
        {
            await ShowAssetMessageDialogAsync("Mappings not patched", "What happened: no target engine version was selected.\nWhat to do: choose a concrete engine version (for example 4.26) and try again.");
            return;
        }

        var inPlace = inPlaceCheck.IsChecked == true;
        var overwrite = overwriteCheck.IsChecked == true;
        var sourcePath = sourceBox.Text.Trim().Trim('"');
        var outputPath = inPlace ? null : outputBox.Text.Trim().Trim('"');
        try
        {
            var engine = UAssetEngineVersions.Parse(selectedEngine);
            var result = await Task.Run(() => UsmapPatcher.PatchVersion(sourcePath, engine, outputPath, inPlace, overwrite));
            UAssetViewModel.ReportInfo(result.Summary);
            var details = result.Summary + (string.IsNullOrEmpty(result.BackupPath)
                ? string.Empty
                : $" Backup: {result.BackupPath}.") + $" Output: {result.OutputPath}.";
            await ShowAssetMessageDialogAsync("Mappings patched", details + " Select the new .usmap under .USMAP MAPPINGS, press REOPEN on the asset and verify the tree before saving.");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            await ShowAssetMessageDialogAsync("Mappings not patched", $"What happened: {exception.Message}\nWhat to do: check the source path, choose a different output path or enable overwrite for your own copy. Nothing was overwritten unless the message says so.");
        }
    }

    private async Task ShowAssetAddColumnDialogAsync()
    {
        var panel = BuildAssetKindDialogBody(
            $"DataTable export {UAssetViewModel.SelectedExport!.IndexLabel}: {UAssetViewModel.SelectedExport.Summary}",
            "COLUMN NAME",
            "Field name, for example DmgPB",
            string.Empty,
            "Float",
            out var nameBox,
            out var kindCombo,
            out _,
            out var textValueBox,
            out var numberValueBox,
            out var structTypeBox);
        if (string.IsNullOrEmpty(numberValueBox.Text))
        {
            numberValueBox.Text = "0";
        }

        var dialog = new ContentDialog
        {
            Title = "Add DataTable column",
            Content = panel,
            PrimaryButtonText = "ADD COLUMN",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var numeric = numberValueBox.Visibility == Visibility.Visible;
            var value = numeric ? numberValueBox.Text : textValueBox.Text;
            if (UAssetViewModel.AddTableColumn(nameBox.Text, kindCombo.SelectedItem as string ?? "Float", value, structTypeBox.Text))
            {
                SelectAssetTab("TREE");
            }
        }
    }

    private async Task ShowAssetNewTableDialogAsync()
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 460 };
        panel.Children.Add(AssetDialogInfo("Create a new UE 4.26 DataTable file with one first row. Known row structs get the standard schema prefilled; add or edit columns afterwards with + COLUMN. New tables are plain .uasset/.uexp files and need no cooking or pak."));
        panel.Children.Add(new TextBlock
        {
            Text = $"{StudioDescriptions.ConceptDescription("datatable")} {StudioDescriptions.ConceptDescription("itemlink")}",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var nameBox = AssetDialogTextBox("Table asset name, for example NewItemTable");
        nameBox.Text = "NewItemTable";
        var structBox = AssetDialogTextBox("Row struct type, for example FortItemRow");
        structBox.Text = "FortItemRow";
        var rowBox = AssetDialogTextBox("First row name, for example New_Row");
        rowBox.Text = "New_Row";
        var splitCheck = new CheckBox
        {
            Content = "Split exports (.uasset + .uexp pair)",
            IsChecked = true,
            Style = AppStyle("CheckBoxStyle"),
        };
        var schemaCheck = new CheckBox
        {
            Content = "Prefill standard schema columns (FortRangedWeaponStats / FortItemRow)",
            IsChecked = true,
            Style = AppStyle("CheckBoxStyle"),
        };
        var preview = AssetDialogPreview();
        var syncingStruct = false;
        void Update()
        {
            var tableSchema = DataTableSchemas.ForTableName(nameBox.Text);
            if (tableSchema is not null &&
                !string.Equals(structBox.Text, tableSchema.RowStruct, StringComparison.Ordinal) &&
                !syncingStruct)
            {
                syncingStruct = true;
                try
                {
                    structBox.Text = tableSchema.RowStruct;
                }
                finally
                {
                    syncingStruct = false;
                }
            }

            var schema = tableSchema ?? DataTableSchemas.ForRowStruct(structBox.Text);
            var effectiveStruct = tableSchema?.RowStruct ?? structBox.Text;
            var columns = schemaCheck.IsChecked == true && schema is not null && !string.IsNullOrWhiteSpace(rowBox.Text)
                ? $"{schema.Columns.Count} schema columns"
                : "no schema columns";
            preview.Text = $"New: {SafeAssetStem(nameBox.Text, "NewItemTable")}.uasset  ·  struct {effectiveStruct}  ·  first row {(string.IsNullOrWhiteSpace(rowBox.Text) ? "(none)" : rowBox.Text)}  ·  {columns}  ·  {(splitCheck.IsChecked == true ? "split" : "single file")}";
        }

        nameBox.TextChanged += (_, _) => Update();
        structBox.TextChanged += (_, _) => Update();
        rowBox.TextChanged += (_, _) => Update();
        splitCheck.Checked += (_, _) => Update();
        splitCheck.Unchecked += (_, _) => Update();
        schemaCheck.Checked += (_, _) => Update();
        schemaCheck.Unchecked += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("TABLE NAME (ASSET NAME)"));
        panel.Children.Add(nameBox);
        panel.Children.Add(AssetDialogLabel("ROW STRUCT TYPE"));
        panel.Children.Add(structBox);
        panel.Children.Add(AssetDialogLabel("FIRST ROW NAME (OPTIONAL)"));
        panel.Children.Add(rowBox);
        panel.Children.Add(schemaCheck);
        panel.Children.Add(splitCheck);
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "New DataTable",
            Content = panel,
            PrimaryButtonText = "CHOOSE FILE AND CREATE",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var output = await PickWorkbenchSaveFileAsync(".uasset", "Unreal asset", SafeAssetStem(nameBox.Text, "NewItemTable"));
        if (output is null)
        {
            return;
        }

        var tableSchema = DataTableSchemas.ForTableName(nameBox.Text);
        var schema = schemaCheck.IsChecked == true
            ? (tableSchema ?? DataTableSchemas.ForRowStruct(structBox.Text))
            : null;
        var effectiveStruct = tableSchema?.RowStruct ?? schema?.RowStruct ?? structBox.Text;
        var columns = schema is not null && !string.IsNullOrWhiteSpace(rowBox.Text) ? schema.Columns : null;
        if (await UAssetViewModel.CreateDataTableAsync(output, nameBox.Text, effectiveStruct, rowBox.Text, splitCheck.IsChecked == true, overwrite: true, columns))
        {
            SelectAssetTab("TREE");
        }
    }

    private async Task ShowAssetLinkTableDialogAsync()
    {
        var existing = UAssetViewModel.GetTableRowHandleNames();
        var handleChoices = existing.Count > 0 ? existing.Concat(["Create a new handle"]).ToList() : ["Create a new handle"];
        var panel = new StackPanel { Spacing = 8, MinWidth = 480 };
        panel.Children.Add(AssetDialogInfo($"Export {UAssetViewModel.SelectedExport!.IndexLabel}: {UAssetViewModel.SelectedExport.Summary}"));
        panel.Children.Add(new TextBlock
        {
            Text = $"{StudioDescriptions.ConceptDescription("itemlink")} {StudioDescriptions.ConceptDescription("rowname")}",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        });
        var handleCombo = new ComboBox
        {
            ItemsSource = handleChoices,
            SelectedIndex = 0,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Style = AppStyle("InputComboBoxStyle"),
        };
        var handleBox = AssetDialogTextBox("New handle name, for example ItemData");
        var defaultNewHandle = "ItemData";
        for (var suffix = 2; existing.Contains(defaultNewHandle, StringComparer.Ordinal); suffix++)
        {
            defaultNewHandle = $"ItemData{suffix}";
        }

        handleBox.Text = defaultNewHandle;
        var tableBox = AssetDialogTextBox("DataTable .uasset path");
        var browseButton = new Button
        {
            Content = "BROWSE…",
            FontSize = 10,
            Padding = new Thickness(10, 8, 10, 8),
            Style = AppStyle("SecondaryButtonStyle"),
        };
        browseButton.Click += async (_, _) =>
        {
            var picked = await PickWorkbenchUAssetFileAsync();
            if (picked is not null)
            {
                tableBox.Text = picked;
            }
        };
        var rowBox = AssetDialogTextBox("Row name inside the table, for example New_Row");
        var packageBox = AssetDialogTextBox("Optional package path, for example /Game/Athena/Items");
        var preview = AssetDialogPreview();
        void Update()
        {
            var newHandle = handleCombo.SelectedItem as string == "Create a new handle" || existing.Count == 0;
            handleBox.Visibility = newHandle ? Visibility.Visible : Visibility.Collapsed;
            var handle = newHandle ? (string.IsNullOrWhiteSpace(handleBox.Text) ? "ItemData" : handleBox.Text) : handleCombo.SelectedItem as string ?? "handle";
            var tableStem = string.IsNullOrWhiteSpace(tableBox.Text) ? "(table)" : Path.GetFileNameWithoutExtension(tableBox.Text.Trim().Trim('"'));
            preview.Text = $"Handle {handle}  ·  {tableStem}  ·  row {(string.IsNullOrWhiteSpace(rowBox.Text) ? "(row)" : rowBox.Text)}";
        }

        handleCombo.SelectionChanged += (_, _) => Update();
        handleBox.TextChanged += (_, _) => Update();
        tableBox.TextChanged += (_, _) => Update();
        rowBox.TextChanged += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("HANDLE (DATATABLEROWHANDLE)"));
        panel.Children.Add(handleCombo);
        panel.Children.Add(AssetDialogLabel("NEW HANDLE NAME (ONLY FOR A NEW HANDLE)"));
        panel.Children.Add(handleBox);
        panel.Children.Add(AssetDialogLabel("DATATABLE FILE (.UASSET)"));
        var tableHost = new Grid { ColumnSpacing = 6 };
        tableHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tableHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tableHost.Children.Add(tableBox);
        Grid.SetColumn(browseButton, 1);
        tableHost.Children.Add(browseButton);
        panel.Children.Add(tableHost);
        panel.Children.Add(AssetDialogLabel("ROW NAME"));
        panel.Children.Add(rowBox);
        panel.Children.Add(AssetDialogLabel("PACKAGE PATH (OPTIONAL)"));
        panel.Children.Add(packageBox);
        panel.Children.Add(new TextBlock
        {
            Text = "Empty package path: keeps the folder of an existing table import or uses /Game/Athena/Items/<table>. Type a folder or a full package path ending in the table name to override it.",
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.TertiaryBrush(),
        });
        panel.Children.Add(preview);
        Update();
        UiAppearance.ApplyScales(panel);
        var dialog = new ContentDialog
        {
            Title = "Link DataTable row",
            Content = panel,
            PrimaryButtonText = "LINK ROW",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var createNew = handleCombo.SelectedItem as string == "Create a new handle" || existing.Count == 0;
        var handleName = createNew ? handleBox.Text : handleCombo.SelectedItem as string;
        var package = string.IsNullOrWhiteSpace(packageBox.Text) ? null : packageBox.Text;
        if (UAssetViewModel.LinkDataTableRow(tableBox.Text.Trim().Trim('"'), rowBox.Text, handleName, package, forceNewHandle: createNew))
        {
            SelectAssetTab("TREE");
        }
    }

    private static string SafeAssetStem(string? value, string fallback)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^".uasset".Length];
        }

        var invalid = Path.GetInvalidFileNameChars();
        text = new string(text.Where(character => !invalid.Contains(character) && !char.IsWhiteSpace(character)).ToArray());
        return string.IsNullOrWhiteSpace(text) ? fallback : text;
    }

    private async Task ShowAssetAddChildDialogAsync(UAssetTreeRow row)
    {
        var selected = UAssetViewModel.TreeRows.FirstOrDefault(item => item.ExportIndex == row.ExportIndex && item.Path == row.Path) ?? row;
        UAssetViewModel.SelectedRow = selected;
        switch (selected.AddKind)
        {
            case UAssetAddKinds.StructField:
                await ShowAssetAddFieldDialogAsync(selected);
                break;
            case UAssetAddKinds.ArrayElement:
            case UAssetAddKinds.SetElement:
                await ShowAssetAddElementDialogAsync(selected);
                break;
            case UAssetAddKinds.MapEntry:
                await ShowAssetAddMapEntryDialogAsync(selected);
                break;
            default:
                UAssetViewModel.ReportInfo("This row cannot get new children.");
                break;
        }
    }

    private async Task ShowAssetAddPropertyDialogAsync()
    {
        var panel = BuildAssetKindDialogBody(
            $"Export {UAssetViewModel.SelectedExport!.IndexLabel}: {UAssetViewModel.SelectedExport.Summary}",
            "NAME",
            "Property name, for example DmgPB",
            string.Empty,
            "Float",
            out var nameBox,
            out var kindCombo,
            out _,
            out var textValueBox,
            out var numberValueBox,
            out var structTypeBox);
        var dialog = new ContentDialog
        {
            Title = "Add property",
            Content = panel,
            PrimaryButtonText = "ADD PROPERTY",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var numeric = numberValueBox.Visibility == Visibility.Visible;
            var value = numeric ? numberValueBox.Text : textValueBox.Text;
            if (UAssetViewModel.AddProperty(nameBox.Text, kindCombo.SelectedItem as string ?? "Float", value, structTypeBox.Text))
            {
                SelectAssetTab("TREE");
            }
        }
    }

    private async Task ShowAssetAddFieldDialogAsync(UAssetTreeRow row)
    {
        var panel = BuildAssetKindDialogBody(
            $"Struct: {row.Name}  ·  {row.Type}",
            "FIELD NAME",
            "Field name",
            "NewField",
            "Int",
            out var nameBox,
            out var kindCombo,
            out _,
            out var textValueBox,
            out var numberValueBox,
            out var structTypeBox);
        var dialog = new ContentDialog
        {
            Title = $"Add field · {row.Name}",
            Content = panel,
            PrimaryButtonText = "ADD FIELD",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var numeric = numberValueBox.Visibility == Visibility.Visible;
            var value = numeric ? numberValueBox.Text : textValueBox.Text;
            UAssetViewModel.AddStructField(nameBox.Text, kindCombo.SelectedItem as string ?? "Int", value, structTypeBox.Text);
        }
    }

    private async Task ShowAssetAddElementDialogAsync(UAssetTreeRow row)
    {
        var elementType = UAssetViewModel.SelectedElementTypeHint;
        var numericKind = UAssetWorkbench.IsNumericKind(elementType);
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        panel.Children.Add(AssetDialogInfo($"Container: {row.Name}  ·  {row.Type}"));
        var textValueBox = AssetDialogTextBox("Element value");
        var numberValueBox = AssetDialogNumberBox("0");
        numberValueBox.Visibility = numericKind ? Visibility.Visible : Visibility.Collapsed;
        textValueBox.Visibility = numericKind ? Visibility.Collapsed : Visibility.Visible;
        var structTypeBox = AssetDialogTextBox("Struct type for a StructProperty element");
        structTypeBox.Text = UAssetViewModel.SelectedStructTypeHint;
        var preview = AssetDialogPreview();
        void Update() => preview.Text = $"Preview: {elementType} = {(numericKind ? numberValueBox.Text : textValueBox.Text)}";
        textValueBox.TextChanged += (_, _) => Update();
        numberValueBox.TextChanged += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel($"ELEMENT TYPE · {elementType}"));
        var valueHost = new Grid();
        valueHost.Children.Add(textValueBox);
        valueHost.Children.Add(numberValueBox);
        panel.Children.Add(valueHost);
        if (elementType.Contains("Struct", StringComparison.OrdinalIgnoreCase))
        {
            panel.Children.Add(AssetDialogLabel("STRUCT TYPE"));
            panel.Children.Add(structTypeBox);
        }

        panel.Children.Add(preview);
        Update();
        var dialog = new ContentDialog
        {
            Title = row.Node.ValueKind == UAssetValueKinds.Set ? "Add set element" : "Add array element",
            Content = panel,
            PrimaryButtonText = "ADD ELEMENT",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var value = numericKind ? numberValueBox.Text : textValueBox.Text;
            var structType = elementType.Contains("Struct", StringComparison.OrdinalIgnoreCase) ? structTypeBox.Text : null;
            UAssetViewModel.AddArrayElement(value, structType);
        }
    }

    private async Task ShowAssetAddMapEntryDialogAsync(UAssetTreeRow row)
    {
        var keyHint = UAssetViewModel.SelectedMapKeyTypeHint;
        var valueHint = UAssetViewModel.SelectedMapValueTypeHint;
        var panel = new StackPanel { Spacing = 8, MinWidth = 440 };
        panel.Children.Add(AssetDialogInfo($"Map: {row.Name}  ·  {row.Type}"));
        var keyTypeBox = AssetDialogTextBox("Key type (for example NameProperty)");
        keyTypeBox.Text = keyHint;
        var valueTypeBox = AssetDialogTextBox("Value type (for example IntProperty)");
        valueTypeBox.Text = valueHint;
        var keyTextBox = AssetDialogTextBox("Key value");
        var keyNumberBox = AssetDialogNumberBox("0");
        var valueTextBox = AssetDialogTextBox("Value");
        var valueNumberBox = AssetDialogNumberBox("0");
        var keyIsNumber = UAssetWorkbench.IsNumericKind(keyHint);
        var valueIsNumber = UAssetWorkbench.IsNumericKind(valueHint);
        keyNumberBox.Visibility = keyIsNumber ? Visibility.Visible : Visibility.Collapsed;
        keyTextBox.Visibility = keyIsNumber ? Visibility.Collapsed : Visibility.Visible;
        valueNumberBox.Visibility = valueIsNumber ? Visibility.Visible : Visibility.Collapsed;
        valueTextBox.Visibility = valueIsNumber ? Visibility.Collapsed : Visibility.Visible;
        var preview = AssetDialogPreview();
        void Update()
        {
            var keyText = keyNumberBox.Visibility == Visibility.Visible ? keyNumberBox.Text : keyTextBox.Text;
            var valueText = valueNumberBox.Visibility == Visibility.Visible ? valueNumberBox.Text : valueTextBox.Text;
            preview.Text = $"Preview: {keyText} → {valueText}";
        }

        keyTextBox.TextChanged += (_, _) => Update();
        keyNumberBox.TextChanged += (_, _) => Update();
        valueTextBox.TextChanged += (_, _) => Update();
        valueNumberBox.TextChanged += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("KEY TYPE"));
        panel.Children.Add(keyTypeBox);
        panel.Children.Add(AssetDialogLabel("KEY"));
        var keyHost = new Grid();
        keyHost.Children.Add(keyTextBox);
        keyHost.Children.Add(keyNumberBox);
        panel.Children.Add(keyHost);
        panel.Children.Add(AssetDialogLabel("VALUE TYPE"));
        panel.Children.Add(valueTypeBox);
        panel.Children.Add(AssetDialogLabel("VALUE"));
        var valueHost = new Grid();
        valueHost.Children.Add(valueTextBox);
        valueHost.Children.Add(valueNumberBox);
        panel.Children.Add(valueHost);
        panel.Children.Add(preview);
        Update();
        var dialog = new ContentDialog
        {
            Title = "Add map entry",
            Content = panel,
            PrimaryButtonText = "ADD ENTRY",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var keyValue = keyNumberBox.Visibility == Visibility.Visible ? keyNumberBox.Text : keyTextBox.Text;
            var valueValue = valueNumberBox.Visibility == Visibility.Visible ? valueNumberBox.Text : valueTextBox.Text;
            UAssetViewModel.AddMapEntry(keyValue, valueValue, keyTypeBox.Text, valueTypeBox.Text, null, null);
        }
    }

    private async Task ShowAssetAddRowDialogAsync()
    {
        var selectedRow = UAssetViewModel.SelectedRow is { Node.ValueKind: UAssetValueKinds.Row } row ? row : null;
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        panel.Children.Add(AssetDialogInfo(selectedRow is null
            ? $"DataTable export {UAssetViewModel.SelectedExport!.IndexLabel}: {UAssetViewModel.SelectedExport.Summary}"
            : $"Copy source row {selectedRow.Name}  ·  {selectedRow.Type}"));
        var nameBox = AssetDialogTextBox("New row name");
        nameBox.Text = "New_Row";
        var structTypeBox = AssetDialogTextBox("Row struct type, for example FortItemRow");
        structTypeBox.Text = selectedRow?.Node.Type.StartsWith("Row · ", StringComparison.Ordinal) == true
            ? selectedRow.Node.Type["Row · ".Length..]
            : "FortItemRow";
        var copyCheck = new CheckBox
        {
            Content = "Copy all fields from the selected row",
            IsChecked = selectedRow is not null,
            IsEnabled = selectedRow is not null,
            Style = AppStyle("CheckBoxStyle"),
        };
        var preview = AssetDialogPreview();
        void Update() => preview.Text = $"New row: {nameBox.Text}  ·  {structTypeBox.Text}  ·  {(copyCheck.IsChecked == true ? "copies selected row fields" : "starts empty")}";
        nameBox.TextChanged += (_, _) => Update();
        copyCheck.Checked += (_, _) => Update();
        copyCheck.Unchecked += (_, _) => Update();
        panel.Children.Add(AssetDialogLabel("ROW NAME"));
        panel.Children.Add(nameBox);
        panel.Children.Add(copyCheck);
        panel.Children.Add(AssetDialogLabel("ROW STRUCT TYPE (ONLY FOR A NEW EMPTY ROW)"));
        panel.Children.Add(structTypeBox);
        panel.Children.Add(preview);
        Update();
        var dialog = new ContentDialog
        {
            Title = "Add DataTable row",
            Content = panel,
            PrimaryButtonText = "ADD ROW",
            CloseButtonText = "CANCEL",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            if (copyCheck.IsChecked == true && selectedRow is not null)
            {
                UAssetViewModel.AddTableRow(nameBox.Text, copySelectedFields: true);
            }
            else
            {
                UAssetViewModel.AddTableRow(nameBox.Text, copySelectedFields: false);
            }
        }
    }

    private StackPanel BuildAssetKindDialogBody(
        string infoText,
        string nameLabel,
        string namePlaceholder,
        string defaultName,
        string defaultKind,
        out TextBox nameBox,
        out ComboBox kindCombo,
        out Grid valueHost,
        out TextBox textValueBox,
        out TextBox numberValueBox,
        out TextBox structTypeBox)
    {
        var panel = new StackPanel { Spacing = 8, MinWidth = 420 };
        panel.Children.Add(AssetDialogInfo(infoText));
        var fieldName = AssetDialogTextBox(namePlaceholder);
        fieldName.Text = defaultName;
        var fieldKind = AssetDialogKindCombo(defaultKind);
        var fieldText = AssetDialogTextBox("Value");
        var fieldNumber = AssetDialogNumberBox("0");
        var numericStart = UAssetWorkbench.IsNumericKind(defaultKind);
        fieldNumber.Visibility = numericStart ? Visibility.Visible : Visibility.Collapsed;
        fieldText.Visibility = numericStart ? Visibility.Collapsed : Visibility.Visible;
        var fieldStructType = AssetDialogTextBox("Enum/Struct type, element type (IntProperty) or Map types (NameProperty:IntProperty)");
        var kindHelp = new TextBlock
        {
            Text = StudioDescriptions.TypeDescription(defaultKind),
            FontSize = 10,
            TextWrapping = TextWrapping.Wrap,
            Foreground = StudioPalette.SecondaryBrush(),
        };
        var preview = AssetDialogPreview();
        void Update()
        {
            var numeric = fieldNumber.Visibility == Visibility.Visible;
            preview.Text = $"Preview: {(string.IsNullOrWhiteSpace(fieldName.Text) ? "(name)" : fieldName.Text)} ({fieldKind.SelectedItem ?? defaultKind}) = {(numeric ? fieldNumber.Text : fieldText.Text)}";
        }

        fieldName.TextChanged += (_, _) => Update();
        fieldText.TextChanged += (_, _) => Update();
        fieldNumber.TextChanged += (_, _) => Update();
        fieldKind.SelectionChanged += (_, _) =>
        {
            var kind = fieldKind.SelectedItem as string ?? string.Empty;
            var numeric = UAssetWorkbench.IsNumericKind(kind);
            fieldNumber.Visibility = numeric ? Visibility.Visible : Visibility.Collapsed;
            fieldText.Visibility = numeric ? Visibility.Collapsed : Visibility.Visible;
            kindHelp.Text = StudioDescriptions.TypeDescription(kind);
            kindHelp.Visibility = string.IsNullOrEmpty(kindHelp.Text) ? Visibility.Collapsed : Visibility.Visible;
            Update();
        };
        panel.Children.Add(AssetDialogLabel(nameLabel));
        panel.Children.Add(fieldName);
        panel.Children.Add(AssetDialogLabel("KIND"));
        panel.Children.Add(fieldKind);
        panel.Children.Add(kindHelp);
        panel.Children.Add(AssetDialogLabel("VALUE"));
        var fieldHost = new Grid();
        fieldHost.Children.Add(fieldText);
        fieldHost.Children.Add(fieldNumber);
        panel.Children.Add(fieldHost);
        panel.Children.Add(AssetDialogLabel("TYPE HINT (ENUM / STRUCT / ELEMENT / MAP TYPES)"));
        panel.Children.Add(fieldStructType);
        panel.Children.Add(preview);
        Update();
        nameBox = fieldName;
        kindCombo = fieldKind;
        valueHost = fieldHost;
        textValueBox = fieldText;
        numberValueBox = fieldNumber;
        structTypeBox = fieldStructType;
        UiAppearance.ApplyScales(panel);
        return panel;
    }

    private static Style? AppStyle(string key) => Application.Current?.Resources.TryGetValue(key, out var value) == true ? value as Style : null;

    private static TextBlock AssetDialogLabel(string text) => new()
    {
        Text = text,
        FontSize = 10,
        FontWeight = new Windows.UI.Text.FontWeight { Weight = 600 },
        CharacterSpacing = 40,
        Foreground = StudioPalette.TertiaryBrush(),
        Margin = new Thickness(0, 4, 0, 0),
    };

    private static NumberText AssetDialogInfo(string text) => new()
    {
        Text = text,
        Tone = NumberTextTone.ReadOnly,
        TextSize = 11,
    };

    private static NumberText AssetDialogPreview() => new()
    {
        Text = "Preview",
        Tone = NumberTextTone.ReadOnly,
        TextSize = 11,
    };

    private static TextBox AssetDialogTextBox(string placeholder) => new()
    {
        PlaceholderText = placeholder,
        FontSize = 12,
        Style = AppStyle("InputTextBoxStyle"),
    };

    private static TextBox AssetDialogNumberBox(string placeholder) => new()
    {
        PlaceholderText = placeholder,
        FontSize = 13,
        Style = AppStyle("NumberFieldStyle"),
    };

    private static ComboBox AssetDialogKindCombo(string selected)
    {
        var combo = new ComboBox
        {
            ItemsSource = UAssetWorkbench.AddPropertyKinds,
            SelectedItem = selected,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Style = AppStyle("InputComboBoxStyle"),
        };
        return combo;
    }

    private async Task<string?> PickWorkbenchAssetFileAsync()
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".uasset");
        picker.FileTypeFilter.Add(".uexp");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async Task<string?> PickWorkbenchUAssetFileAsync()
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".uasset");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async Task<string?> PickWorkbenchOpenFileAsync(string extension)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(extension);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async Task<string?> PickWorkbenchSaveFileAsync(string extension, string label, string suggestedName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = suggestedName,
        };
        picker.FileTypeChoices.Add(label, new List<string> { extension });
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        ViewModel.Dispose();
        WeaponViewModel.Dispose();
        _viewport.Dispose();
        _itemViewport.Dispose();
    }
}
