using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using OnyxStudio.App.Services;
using OnyxStudio.App.Theme;
using OnyxStudio.AppLogic;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Runtime.Cooking;
using OnyxStudio.Runtime.Retoc;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.App.ViewModels;

/// <summary>
/// View model behind Tab 2 "Raw Assets / Cooking": raw asset browser + texture/sound/mesh editor,
/// the UFMT-style cooking pipeline (steps, log, cancel) and the bundled retoc panel.
/// Engine logic lives in OnyxStudio.Runtime; this class only binds it to the UI.
/// </summary>
public sealed class RawCookingViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly RawAssetEditor _editor = new();
    private readonly RawAssetCookPipeline _pipeline = new();
    private CancellationTokenSource? _cookCts;
    private RawAssetDocument? _selectedRawAsset;
    private RawCookedAsset? _selectedCookedAsset;
    private string? _pendingReplacementPath;
    private bool _isLoadingEditorFields;

    private string _editorPath = string.Empty;
    private string _projectPath = string.Empty;
    private string _blenderPath = string.Empty;
    private string _stagingRoot = string.Empty;
    private string _paksFolder = string.Empty;
    private string _retocPath = string.Empty;
    private string _rawAssetsFolder = string.Empty;
    private string _cookModName = "OnyxRawCook";
    private int _cookContainerIndex;
    private bool _deployAfterCook;
    private bool _isCooking;
    private double _cookProgressValue;
    private string _cookStatusText = "Ready. Choose a raw assets folder, edit assets, then press COOK RAW ASSETS.";
    private string _rawAssetsSummary = "No raw assets loaded.";
    private string _rawStatusText = "Open or add raw assets (textures, sounds, meshes) to edit them.";
    private bool _rawStatusIsError;
    private bool _rawStatusIsSuccess;

    // Editor fields
    private string _selectedTitle = "No raw asset selected";
    private string _selectedPath = string.Empty;
    private string _selectedKindLabel = string.Empty;
    private string _selectedSizeText = string.Empty;
    private string _selectedContentPath = string.Empty;
    private ImageSource? _previewImage;
    private string _waveformText = string.Empty;
    private string _durationText = string.Empty;
    private string _meshStatsText = string.Empty;
    private string _textureWidthText = string.Empty;
    private string _textureHeightText = string.Empty;
    private string _selectedTextureFormat = RawAssetUi.TextureFormatOptions[0];
    private string _selectedTextureCompression = RawAssetUi.TextureCompressionOptions[0];
    private string _selectedTextureFilter = RawAssetUi.TextureFilterOptions[0];
    private string _selectedMipGen = RawAssetUi.TextureMipGenOptions[0];
    private string _selectedTextureGroup = RawAssetUi.TextureGroupOptions[0];
    private bool _srgb = true;
    private string _lodBiasText = "0";
    private bool _neverStream;
    private string _volumeText = "1";
    private string _pitchText = "1";
    private bool _looping;
    private bool _streaming;
    private string _selectedSoundCompression = RawAssetUi.SoundCompressionOptions[0];
    private string _selectedLoadingBehavior = RawAssetUi.SoundLoadingOptions[0];
    private string _importScaleText = "1";
    private bool _combineMeshes = true;
    private bool _importMaterials = true;
    private string _selectedCollision = RawAssetUi.MeshCollisionOptions[0];
    private string _lodCountText = "1";
    private bool _generateLightmapUvs = true;
    private string _replacementStatus = "No replacement file chosen. SAVE writes property changes and resizes textures.";

    // Retoc
    private string _retocInputPath = string.Empty;
    private string _retocOutputPath = string.Empty;
    private string _retocPakName = "OnyxRaw_P";
    private int _retocContainerIndex;
    private string _retocVersion = RetocEngine.DefaultVersion;
    private string _retocStatusText = string.Empty;
    private string _retocModeSummary = string.Empty;
    private bool _isRetocBusy;

    public RawCookingViewModel(AppSettings? settings = null)
    {
        _settings = settings ?? new AppSettings();
        RawLogs = [];
        CookSteps =
        [
            new CookStepRow("validate", "Validate paths & raw assets"),
            new CookStepRow("prepare", "Prepare staging & import script"),
            new CookStepRow("blender", "Blender PSK/PSA → FBX"),
            new CookStepRow("import", "Unreal Python import into project"),
            new CookStepRow("cook", "Unreal cook & package"),
            new CookStepRow("collect", "Collect cooked assets into library"),
        ];
        LoadSettings();
        RefreshRetocSummary();
        LoadCookedLibrary();
    }

    /// <summary>Called by the main window when the user presses ADD TO ITEM MOD on a cooked asset.</summary>
    public Action<RawCookedAsset>? AddToItemModRequested { get; set; }

    public ObservableCollection<RawAssetDocument> RawAssets { get; } = [];

    public ObservableCollection<RawCookedAsset> CookedAssets { get; } = [];

    public ObservableCollection<CookStepRow> CookSteps { get; }

    public ObservableCollection<LogEntry> RawLogs { get; }

    public IReadOnlyList<string> TextureFormatOptions => RawAssetUi.TextureFormatOptions;
    public IReadOnlyList<string> TextureCompressionOptions => RawAssetUi.TextureCompressionOptions;
    public IReadOnlyList<string> TextureFilterOptions => RawAssetUi.TextureFilterOptions;
    public IReadOnlyList<string> TextureMipGenOptions => RawAssetUi.TextureMipGenOptions;
    public IReadOnlyList<string> TextureGroupOptions => RawAssetUi.TextureGroupOptions;
    public IReadOnlyList<string> SoundCompressionOptions => RawAssetUi.SoundCompressionOptions;
    public IReadOnlyList<string> SoundLoadingOptions => RawAssetUi.SoundLoadingOptions;
    public IReadOnlyList<string> MeshCollisionOptions => RawAssetUi.MeshCollisionOptions;

    // ---- paths -------------------------------------------------------------------------------
    public string EditorPath { get => _editorPath; set => Set(ref _editorPath, value ?? string.Empty); }
    public string ProjectPath { get => _projectPath; set => Set(ref _projectPath, value ?? string.Empty); }
    public string BlenderPath { get => _blenderPath; set => Set(ref _blenderPath, value ?? string.Empty); }
    public string StagingRoot { get => _stagingRoot; set => Set(ref _stagingRoot, value ?? string.Empty); }
    public string PaksFolder { get => _paksFolder; set => Set(ref _paksFolder, value ?? string.Empty); }
    public string RetocPath { get => _retocPath; set { if (Set(ref _retocPath, value ?? string.Empty)) { RefreshRetocSummary(); } } }
    public string RawAssetsFolder { get => _rawAssetsFolder; set => Set(ref _rawAssetsFolder, value ?? string.Empty); }
    public string CookModName { get => _cookModName; set => Set(ref _cookModName, value ?? string.Empty); }
    public int CookContainerIndex { get => _cookContainerIndex; set { if (Set(ref _cookContainerIndex, value is >= 0 and <= 1 ? value : 0)) { Raise(nameof(CookContainerSummary)); } } }
    public string CookContainerSummary => CookContainerIndex == 1
        ? "IoStore (.utoc/.ucas/.pak) via bundled retoc to-zen; classic .pak works without retoc."
        : "Classic *_P.pak (V8B, Zlib), packed natively with the built-in PakBuilder.";
    public bool DeployAfterCook { get => _deployAfterCook; set => Set(ref _deployAfterCook, value); }

    // ---- cooking state -----------------------------------------------------------------------
    public bool IsCooking
    {
        get => _isCooking;
        private set
        {
            if (Set(ref _isCooking, value))
            {
                Raise(nameof(CanCook));
                Raise(nameof(CookButtonLabel));
                Raise(nameof(CookingVisibility));
            }
        }
    }

    public bool CanCook => !IsCooking;
    public Visibility CookingVisibility => IsCooking ? Visibility.Visible : Visibility.Collapsed;
    public string CookButtonLabel => IsCooking ? "COOKING…" : "COOK RAW ASSETS";
    public double CookProgressValue { get => _cookProgressValue; private set => Set(ref _cookProgressValue, value); }

    public string CookStatusText
    {
        get => _cookStatusText;
        private set { if (Set(ref _cookStatusText, value)) { Raise(nameof(CookStatusBrush)); } }
    }

    private bool _cookStatusIsError;
    public Brush CookStatusBrush => _cookStatusIsError ? StudioPalette.DangerBrush() : StudioPalette.PrimaryBrush();

    public string RawAssetsSummary { get => _rawAssetsSummary; private set => Set(ref _rawAssetsSummary, value); }
    public string RawStatusText { get => _rawStatusText; private set => Set(ref _rawStatusText, value); }
    public bool RawStatusIsError { get => _rawStatusIsError; private set { if (Set(ref _rawStatusIsError, value)) { Raise(nameof(RawStatusBrush)); } } }
    public bool RawStatusIsSuccess { get => _rawStatusIsSuccess; private set { if (Set(ref _rawStatusIsSuccess, value)) { Raise(nameof(RawStatusBrush)); } } }
    public Brush RawStatusBrush => RawStatusIsError ? StudioPalette.DangerBrush() : RawStatusIsSuccess ? StudioPalette.SuccessBrush() : StudioPalette.PrimaryBrush();
    public string ReplacementStatus { get => _replacementStatus; private set => Set(ref _replacementStatus, value); }

    // ---- editor state ------------------------------------------------------------------------
    public RawAssetDocument? SelectedRawAsset
    {
        get => _selectedRawAsset;
        set
        {
            if (Set(ref _selectedRawAsset, value))
            {
                _pendingReplacementPath = null;
                ReplacementStatus = "No replacement file chosen. SAVE writes property changes and resizes textures.";
                LoadEditorFromSelected();
            }
        }
    }

    public string SelectedTitle { get => _selectedTitle; private set => Set(ref _selectedTitle, value); }
    public string SelectedPath { get => _selectedPath; private set => Set(ref _selectedPath, value); }
    public string SelectedKindLabel { get => _selectedKindLabel; private set => Set(ref _selectedKindLabel, value); }
    public string SelectedSizeText { get => _selectedSizeText; private set => Set(ref _selectedSizeText, value); }
    public string SelectedContentPath { get => _selectedContentPath; private set => Set(ref _selectedContentPath, value); }
    public ImageSource? PreviewImage { get => _previewImage; private set { if (Set(ref _previewImage, value)) { Raise(nameof(HasPreview)); } } }
    public bool HasPreview => PreviewImage is not null;
    public string WaveformText { get => _waveformText; private set => Set(ref _waveformText, value); }
    public string DurationText { get => _durationText; private set => Set(ref _durationText, value); }
    public string MeshStatsText { get => _meshStatsText; private set => Set(ref _meshStatsText, value); }

    public Visibility EditorVisibility => _selectedRawAsset is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility NoRawAssetVisibility => _selectedRawAsset is null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility TextureEditorVisibility => _selectedRawAsset?.Kind == RawAssetKind.Texture ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SoundEditorVisibility => _selectedRawAsset?.Kind == RawAssetKind.Sound ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MeshEditorVisibility => _selectedRawAsset?.Kind == RawAssetKind.Mesh ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OtherEditorVisibility => _selectedRawAsset?.Kind == RawAssetKind.Other ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SoundPlaybackVisibility => SoundEditorVisibility;
    public bool CanPlaySound => _selectedRawAsset?.Kind == RawAssetKind.Sound;
    public string SelectedRawFilePath => _selectedRawAsset?.FilePath ?? string.Empty;

    public string TextureWidthText { get => _textureWidthText; set => Set(ref _textureWidthText, value ?? string.Empty); }
    public string TextureHeightText { get => _textureHeightText; set => Set(ref _textureHeightText, value ?? string.Empty); }
    public string SelectedTextureFormat { get => _selectedTextureFormat; set => Set(ref _selectedTextureFormat, value ?? RawAssetUi.TextureFormatOptions[0]); }
    public string SelectedTextureCompression { get => _selectedTextureCompression; set => Set(ref _selectedTextureCompression, value ?? RawAssetUi.TextureCompressionOptions[0]); }
    public string SelectedTextureFilter { get => _selectedTextureFilter; set => Set(ref _selectedTextureFilter, value ?? RawAssetUi.TextureFilterOptions[0]); }
    public string SelectedMipGen { get => _selectedMipGen; set => Set(ref _selectedMipGen, value ?? RawAssetUi.TextureMipGenOptions[0]); }
    public string SelectedTextureGroup { get => _selectedTextureGroup; set => Set(ref _selectedTextureGroup, value ?? RawAssetUi.TextureGroupOptions[0]); }
    public bool Srgb { get => _srgb; set => Set(ref _srgb, value); }
    public string LodBiasText { get => _lodBiasText; set => Set(ref _lodBiasText, value ?? "0"); }
    public bool NeverStream { get => _neverStream; set => Set(ref _neverStream, value); }

    public string VolumeText { get => _volumeText; set => Set(ref _volumeText, value ?? "1"); }
    public string PitchText { get => _pitchText; set => Set(ref _pitchText, value ?? "1"); }
    public bool Looping { get => _looping; set => Set(ref _looping, value); }
    public bool Streaming { get => _streaming; set => Set(ref _streaming, value); }
    public string SelectedSoundCompression { get => _selectedSoundCompression; set => Set(ref _selectedSoundCompression, value ?? RawAssetUi.SoundCompressionOptions[0]); }
    public string SelectedLoadingBehavior { get => _selectedLoadingBehavior; set => Set(ref _selectedLoadingBehavior, value ?? RawAssetUi.SoundLoadingOptions[0]); }

    public string ImportScaleText { get => _importScaleText; set => Set(ref _importScaleText, value ?? "1"); }
    public bool CombineMeshes { get => _combineMeshes; set => Set(ref _combineMeshes, value); }
    public bool ImportMaterials { get => _importMaterials; set => Set(ref _importMaterials, value); }
    public string SelectedCollision { get => _selectedCollision; set => Set(ref _selectedCollision, value ?? RawAssetUi.MeshCollisionOptions[0]); }
    public string LodCountText { get => _lodCountText; set => Set(ref _lodCountText, value ?? "1"); }
    public bool GenerateLightmapUvs { get => _generateLightmapUvs; set => Set(ref _generateLightmapUvs, value); }

    // ---- cooked library ----------------------------------------------------------------------
    public RawCookedAsset? SelectedCookedAsset { get => _selectedCookedAsset; set { if (Set(ref _selectedCookedAsset, value)) { Raise(nameof(CanAddToItemMod)); } } }
    public bool CanAddToItemMod => SelectedCookedAsset is { IsValid: true } && !IsCooking;

    // ---- retoc -------------------------------------------------------------------------------
    public string RetocInputPath { get => _retocInputPath; set => Set(ref _retocInputPath, value ?? string.Empty); }
    public string RetocOutputPath { get => _retocOutputPath; set => Set(ref _retocOutputPath, value ?? string.Empty); }
    public string RetocPakName { get => _retocPakName; set => Set(ref _retocPakName, value ?? string.Empty); }
    public int RetocContainerIndex { get => _retocContainerIndex; set => Set(ref _retocContainerIndex, value is >= 0 and <= 1 ? value : 0); }
    public string RetocVersion { get => _retocVersion; set => Set(ref _retocVersion, value ?? RetocEngine.DefaultVersion); }
    public string RetocStatusText { get => _retocStatusText; private set => Set(ref _retocStatusText, value); }
    public string RetocModeSummary { get => _retocModeSummary; private set => Set(ref _retocModeSummary, value); }
    public bool IsRetocBusy { get => _isRetocBusy; private set { if (Set(ref _isRetocBusy, value)) { Raise(nameof(CanRunRetoc)); } } }
    public bool CanRunRetoc => !IsRetocBusy;

    // ---- settings ----------------------------------------------------------------------------
    public void LoadSettings()
    {
        var staging = string.IsNullOrWhiteSpace(_settings.CookStagingRoot)
            ? RawCookedLibraryStore.DefaultStagingRoot
            : _settings.CookStagingRoot!;
        EditorPath = _settings.UnrealEditorPath ?? string.Empty;
        ProjectPath = _settings.UnrealProjectPath ?? string.Empty;
        BlenderPath = _settings.BlenderPath ?? string.Empty;
        StagingRoot = staging;
        PaksFolder = _settings.PaksFolder ?? string.Empty;
        RetocPath = _settings.RetocPath ?? string.Empty;
        RawAssetsFolder = string.IsNullOrWhiteSpace(_settings.RawAssetsFolder)
            ? Path.Combine(staging, "RawAssets")
            : _settings.RawAssetsFolder!;
        if (string.IsNullOrWhiteSpace(RetocOutputPath))
        {
            RetocOutputPath = Path.Combine(staging, "RetocOut");
        }

        RefreshRetocSummary();
    }

    public bool SavePathsToSettings()
    {
        _settings.UnrealEditorPath = Clean(EditorPath);
        _settings.UnrealProjectPath = Clean(ProjectPath);
        _settings.BlenderPath = Clean(BlenderPath);
        _settings.CookStagingRoot = Clean(StagingRoot);
        _settings.PaksFolder = Clean(PaksFolder);
        _settings.RetocPath = Clean(RetocPath);
        _settings.RawAssetsFolder = Clean(RawAssetsFolder);
        try
        {
            _settings.Save();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Log($"ERROR: Could not save path settings: {exception.Message}", LogLevel.Error);
            return false;
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().Trim('"');

    // ---- raw asset list/editor ---------------------------------------------------------------
    public async Task LoadRawAssetsAsync()
    {
        if (string.IsNullOrWhiteSpace(RawAssetsFolder))
        {
            RawStatusText = "Choose a raw assets folder first.";
            return;
        }

        try
        {
            Directory.CreateDirectory(RawAssetsFolder);
            var folder = RawAssetsFolder;
            var documents = await Task.Run(() =>
                Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                    .Where(RawAssetEditor.IsSupportedAssetFile)
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                    .Select(path => _editor.Open(path))
                    .ToList());
            RawAssets.Clear();
            foreach (var document in documents)
            {
                RawAssets.Add(document);
            }

            RawAssetsSummary = $"{RawAssets.Count} raw asset(s) in {RawAssetsFolder}";
            RawStatusText = RawAssets.Count == 0
                ? "Folder is empty. Use ADD FILES to copy textures (.png/.tga/.jpg), sounds (.wav/.ogg/.mp3) or meshes (.fbx/.obj/.psk/.psa) into it."
                : $"Loaded {RawAssets.Count} raw asset(s). Select one to edit its properties.";
            SetRawStatus(RawStatusText, success: false);
            SelectedRawAsset = RawAssets.FirstOrDefault();
            LoadEditorFromSelected();
        }
        catch (Exception exception)
        {
            RawAssetsSummary = "Scan failed";
            SetRawStatus($"Could not load raw assets: {exception.Message}", error: true);
            Log($"ERROR: {exception.Message}", LogLevel.Error);
        }
    }

    public async Task AddRawAssetFilesAsync(IEnumerable<string> sourcePaths)
    {
        try
        {
            Directory.CreateDirectory(RawAssetsFolder);
            var copied = 0;
            foreach (var source in sourcePaths.Where(File.Exists))
            {
                if (!RawAssetEditor.IsSupportedAssetFile(source))
                {
                    continue;
                }

                var target = Path.Combine(RawAssetsFolder, Path.GetFileName(source));
                if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(source, target, overwrite: true);
                }

                var sidecar = RawAssetEditor.SidecarPathFor(source);
                if (File.Exists(sidecar))
                {
                    var targetSidecar = RawAssetEditor.SidecarPathFor(target);
                    if (!string.Equals(Path.GetFullPath(sidecar), Path.GetFullPath(targetSidecar), StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(sidecar, targetSidecar, overwrite: true);
                    }
                }

                copied++;
            }

            await LoadRawAssetsAsync();
            SetRawStatus($"Added {copied} raw file(s) to {RawAssetsFolder}.", success: copied > 0);
        }
        catch (Exception exception)
        {
            SetRawStatus($"Could not add raw files: {exception.Message}", error: true);
            Log($"ERROR: {exception.Message}", LogLevel.Error);
        }
    }

    public void SetPendingReplacement(string? path)
    {
        _pendingReplacementPath = string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
        ReplacementStatus = _pendingReplacementPath is null
            ? "No replacement file chosen. SAVE writes property changes and resizes textures."
            : $"Replacement ready: {Path.GetFileName(_pendingReplacementPath)} — press SAVE RAW ASSET to apply.";
    }

    public async Task SaveRawAssetEditsAsync()
    {
        if (_selectedRawAsset is null)
        {
            SetRawStatus("Select a raw asset first.", error: true);
            return;
        }

        try
        {
            var document = _selectedRawAsset;
            var properties = BuildPropertiesFromEditor(document);
            var replacement = _pendingReplacementPath;
            var saved = await Task.Run(() => _editor.Save(document, properties, replacement));
            _pendingReplacementPath = null;
            var index = RawAssets.IndexOf(document);
            if (index >= 0)
            {
                RawAssets[index] = saved;
            }
            else
            {
                RawAssets.Add(saved);
            }

            SelectedRawAsset = saved;
            ReplacementStatus = replacement is null
                ? "Saved property changes to the asset and its sidecar."
                : $"Saved. Replacement '{Path.GetFileName(replacement)}' applied; the previous file is kept as .onyxraw.bak.";
            SetRawStatus($"Saved '{saved.AssetName}' ({saved.KindLabel}, {saved.SizeText}) and wrote {Path.GetFileName(saved.SidecarPath)}.", success: true);
            Log($"SAVED raw asset: {saved.FilePath} · {saved.SizeText}");
        }
        catch (Exception exception)
        {
            SetRawStatus($"Save failed: {exception.Message}", error: true);
            Log($"ERROR: Save raw asset failed: {exception.Message}", LogLevel.Error);
        }
    }

    private RawAssetProperties BuildPropertiesFromEditor(RawAssetDocument document)
    {
        var properties = document.Properties.Clone();
        if (document.Kind == RawAssetKind.Texture)
        {
            properties.Width = ParseInt(TextureWidthText, "Width");
            properties.Height = ParseInt(TextureHeightText, "Height");
            properties.TextureFormat = SelectedTextureFormat;
            properties.Compression = SelectedTextureCompression;
            properties.Filter = SelectedTextureFilter;
            properties.MipGenSettings = SelectedMipGen;
            properties.TextureGroup = SelectedTextureGroup;
            properties.Srgb = Srgb;
            properties.LodBias = ParseInt(LodBiasText, "LOD bias");
            properties.NeverStream = NeverStream;
        }
        else if (document.Kind == RawAssetKind.Sound)
        {
            properties.Volume = ParseDouble(VolumeText, "Volume");
            properties.Pitch = ParseDouble(PitchText, "Pitch");
            properties.Looping = Looping;
            properties.Streaming = Streaming;
            properties.SoundCompression = SelectedSoundCompression;
            properties.LoadingBehavior = SelectedLoadingBehavior;
        }
        else if (document.Kind == RawAssetKind.Mesh)
        {
            properties.ImportScale = ParseDouble(ImportScaleText, "Import scale");
            properties.CombineMeshes = CombineMeshes;
            properties.ImportMaterials = ImportMaterials;
            properties.Collision = SelectedCollision;
            properties.LodCount = ParseInt(LodCountText, "LOD count");
            properties.GenerateLightmapUvs = GenerateLightmapUvs;
        }

        return properties;
    }

    private static int ParseInt(string text, string label)
    {
        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException($"{label} must be a whole number (got '{text}').");
        }

        return value;
    }

    private static double ParseDouble(string text, string label)
    {
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException($"{label} must be a number (got '{text}').");
        }

        return value;
    }

    private void LoadEditorFromSelected()
    {
        _isLoadingEditorFields = true;
        try
        {
            var document = _selectedRawAsset;
            Raise(nameof(EditorVisibility));
            Raise(nameof(NoRawAssetVisibility));
            Raise(nameof(TextureEditorVisibility));
            Raise(nameof(SoundEditorVisibility));
            Raise(nameof(MeshEditorVisibility));
            Raise(nameof(OtherEditorVisibility));
            Raise(nameof(SoundPlaybackVisibility));
            Raise(nameof(CanPlaySound));
            Raise(nameof(SelectedRawFilePath));
            if (document is null)
            {
                SelectedTitle = "No raw asset selected";
                SelectedPath = string.Empty;
                SelectedKindLabel = string.Empty;
                SelectedSizeText = string.Empty;
                SelectedContentPath = string.Empty;
                PreviewImage = null;
                WaveformText = string.Empty;
                DurationText = string.Empty;
                MeshStatsText = string.Empty;
                return;
            }

            var p = document.Properties;
            SelectedTitle = $"{document.AssetName} · {document.KindLabel}";
            SelectedPath = document.FilePath;
            SelectedKindLabel = document.KindLabel;
            SelectedSizeText = $"{document.SizeText}  ·  {document.FileSizeBytes:N0} bytes";
            SelectedContentPath = document.ContentPath;
            PreviewImage = document.PreviewPath is not null && File.Exists(document.PreviewPath)
                ? new BitmapImage(new Uri(Path.GetFullPath(document.PreviewPath)))
                : null;
            WaveformText = document.Waveform.Count > 0 ? RawAssetUi.ToWaveformText(document.Waveform, 72) : "Waveform preview is available for PCM WAV files. Use PLAY to listen to other formats.";
            DurationText = document.DurationSeconds > 0 ? RawAssetUi.FormatDuration(document.DurationSeconds) : "—";
            MeshStatsText = document.Kind == RawAssetKind.Mesh
                ? $"{document.VertexCount} vertices · {document.TriangleCount} triangles · materials: {(document.Materials.Count == 0 ? "—" : string.Join(", ", document.Materials))}" +
                  (string.IsNullOrWhiteSpace(document.BoundsText) ? string.Empty : Environment.NewLine + "Bounds: " + document.BoundsText)
                : string.Empty;

            TextureWidthText = (p.Width ?? document.PixelWidth).ToString(CultureInfo.InvariantCulture);
            TextureHeightText = (p.Height ?? document.PixelHeight).ToString(CultureInfo.InvariantCulture);
            SelectedTextureFormat = EnsureOption(p.TextureFormat, RawAssetUi.TextureFormatOptions);
            SelectedTextureCompression = EnsureOption(p.Compression, RawAssetUi.TextureCompressionOptions);
            SelectedTextureFilter = EnsureOption(p.Filter, RawAssetUi.TextureFilterOptions);
            SelectedMipGen = EnsureOption(p.MipGenSettings, RawAssetUi.TextureMipGenOptions);
            SelectedTextureGroup = EnsureOption(p.TextureGroup, RawAssetUi.TextureGroupOptions);
            Srgb = p.Srgb ?? true;
            LodBiasText = (p.LodBias ?? 0).ToString(CultureInfo.InvariantCulture);
            NeverStream = p.NeverStream ?? false;

            VolumeText = (p.Volume ?? 1.0).ToString("0.###", CultureInfo.InvariantCulture);
            PitchText = (p.Pitch ?? 1.0).ToString("0.###", CultureInfo.InvariantCulture);
            Looping = p.Looping ?? false;
            Streaming = p.Streaming ?? false;
            SelectedSoundCompression = EnsureOption(p.SoundCompression, RawAssetUi.SoundCompressionOptions);
            SelectedLoadingBehavior = EnsureOption(p.LoadingBehavior, RawAssetUi.SoundLoadingOptions);

            ImportScaleText = (p.ImportScale ?? 1.0).ToString("0.###", CultureInfo.InvariantCulture);
            CombineMeshes = p.CombineMeshes ?? true;
            ImportMaterials = p.ImportMaterials ?? true;
            SelectedCollision = EnsureOption(p.Collision, RawAssetUi.MeshCollisionOptions);
            LodCountText = (p.LodCount ?? 1).ToString(CultureInfo.InvariantCulture);
            GenerateLightmapUvs = p.GenerateLightmapUvs ?? true;
        }
        finally
        {
            _isLoadingEditorFields = false;
        }
    }

    private static string EnsureOption(string? value, IReadOnlyList<string> options) =>
        !string.IsNullOrWhiteSpace(value) && options.Contains(value, StringComparer.OrdinalIgnoreCase)
            ? options.First(option => option.Equals(value, StringComparison.OrdinalIgnoreCase))
            : options[0];

    // ---- cooking -----------------------------------------------------------------------------
    public async Task StartCookAsync()
    {
        if (IsCooking)
        {
            return;
        }

        SavePathsToSettings();
        ResetCookSteps();
        _cookStatusIsError = false;
        Raise(nameof(CookStatusBrush));
        IsCooking = true;
        CookProgressValue = 0;
        CookStatusText = "Starting raw asset cook…";
        _cookCts = new CancellationTokenSource();
        Log($"COOK START: {RawAssetsFolder} → {CookModName}");
        try
        {
            var request = new RawCookRequest
            {
                RawAssetsFolder = RawAssetsFolder,
                EditorPath = Clean(EditorPath),
                ProjectPath = Clean(ProjectPath),
                BlenderPath = Clean(BlenderPath),
                StagingRoot = Clean(StagingRoot),
                PaksFolder = Clean(PaksFolder),
                ModName = CookModName,
                ContainerOutput = CookContainerIndex == 1 ? WeaponContainerOutput.IoStore : WeaponContainerOutput.ClassicPak,
                Deploy = DeployAfterCook,
                RepakPath = _settings.RepakPath,
                RetocPath = Clean(RetocPath),
            };
            var progress = new Progress<RawCookProgress>(OnCookProgress);
            var result = await _pipeline.RunAsync(request, progress, _cookCts.Token);
            CookProgressValue = 100;
            foreach (var step in result.Steps)
            {
                UpdateCookStep(step);
            }

            CookStatusText = $"Cook OK: {result.Assets.Count} raw asset(s) cooked, packed ({Path.GetFileName(result.Cook.Package.PrimaryOutputPath)}) and added to the raw library. " +
                             "Switch to Item Modding → Item Studio and press INSERT COOKED RAW ASSET, or use ADD TO ITEM MOD below.";
            Log($"COOK OK: {result.Assets.Count} asset(s) · package {result.Cook.Package.PrimaryOutputPath} · library {result.LibraryManifestPath}", LogLevel.Success);
            foreach (var warning in result.Warnings.Distinct())
            {
                Log($"WARN: {warning}", LogLevel.Warning);
            }

            LoadCookedLibrary();
        }
        catch (OperationCanceledException)
        {
            _cookStatusIsError = true;
            CookStatusText = "Raw asset cook canceled. Prepared files stay in the staging folder.";
            Log("COOK CANCELED by user.", LogLevel.Warning);
        }
        catch (Exception exception)
        {
            _cookStatusIsError = true;
            CookStatusText = $"Cook failed: {exception.Message}";
            Log($"ERROR: Cook failed: {exception.Message}", LogLevel.Error);
        }
        finally
        {
            IsCooking = false;
            _cookCts?.Dispose();
            _cookCts = null;
            Raise(nameof(CookStatusBrush));
            Raise(nameof(CanAddToItemMod));
        }
    }

    public void CancelCook()
    {
        if (_cookCts is { IsCancellationRequested: false } cts)
        {
            cts.Cancel();
            CookStatusText = "Canceling raw asset cook…";
            Log("Cook cancellation requested.");
        }
    }

    private void OnCookProgress(RawCookProgress progress)
    {
        CookProgressValue = progress.Percent;
        foreach (var step in progress.Steps)
        {
            UpdateCookStep(step);
        }

        if (progress.LogLine is not null)
        {
            if (!string.IsNullOrWhiteSpace(progress.LogLine))
            {
                RawLogs.Add(new LogEntry(progress.LogLine, LogLevel.Info));
                TrimLogs();
            }

            return;
        }

        CookStatusText = $"{progress.StepTitle}: {progress.Message}";
    }

    private void ResetCookSteps()
    {
        foreach (var step in CookSteps)
        {
            step.Reset();
        }
    }

    private void UpdateCookStep(RawCookStep step)
    {
        var row = CookSteps.FirstOrDefault(item => item.Id == step.Id);
        row?.Apply(step);
    }

    // ---- cooked library / insert -------------------------------------------------------------
    public void LoadCookedLibrary()
    {
        var staging = Clean(StagingRoot);
        var previous = SelectedCookedAsset?.Id;
        CookedAssets.Clear();
        foreach (var asset in RawCookedLibraryStore.Load(staging))
        {
            CookedAssets.Add(asset);
        }

        SelectedCookedAsset = CookedAssets.FirstOrDefault(asset => asset.Id == previous) ?? CookedAssets.FirstOrDefault();
        Raise(nameof(CanAddToItemMod));
        RawAssetsSummary = RawAssets.Count == 0
            ? $"{CookedAssets.Count} cooked raw asset(s) in library · no raw source files loaded"
            : $"{RawAssets.Count} raw source asset(s) · {CookedAssets.Count} cooked asset(s) in library";
    }

    public void AddSelectedToItemMod()
    {
        if (SelectedCookedAsset is not { IsValid: true } asset)
        {
            SetRawStatus("Select a valid cooked raw asset in the library first. If a file is missing, re-cook it.", error: true);
            return;
        }

        AddToItemModRequested?.Invoke(asset);
        SetRawStatus($"Added '{asset.AssetName}' ({asset.Kind}) to the Item Modding merge list. Build the item mod there to pack it.", success: true);
        Log($"ADDED to item mod: {asset.AssetName} ({asset.ContentPath})", LogLevel.Success);
    }

    public RawAssetInsertion? SelectedInsertion()
    {
        var asset = SelectedCookedAsset;
        return asset is null
            ? null
            : new RawAssetInsertion
            {
                Id = asset.Id,
                AssetName = asset.AssetName,
                Kind = asset.Kind,
                ContentPath = asset.ContentPath,
                LibraryRoot = asset.LibraryRoot,
                Files = asset.Files.ToList(),
            };
    }

    // ---- retoc -------------------------------------------------------------------------------
    public void RefreshRetocSummary()
    {
        var engine = new RetocEngine(Clean(RetocPath) ?? _settings.RetocPath, _settings.RepakPath);
        RetocModeSummary = engine.CapabilitySummary;
    }

    public Task RunRetocPackAsync() => RunRetocAsync("pack", (engine, progress, token) =>
    {
        if (string.IsNullOrWhiteSpace(RetocInputPath))
        {
            throw new InvalidOperationException("Enter the staging folder to pack in 'Input path'.");
        }

        var outputFolder = string.IsNullOrWhiteSpace(RetocOutputPath) ? Path.Combine(StagingRoot, "RetocOut") : RetocOutputPath;
        return engine.Pack(new RetocPackRequest
        {
            StagingDirectory = RetocInputPath,
            OutputDirectory = outputFolder,
            PakBaseName = RetocPakName,
            ContainerOutput = RetocContainerIndex == 1 ? WeaponContainerOutput.IoStore : WeaponContainerOutput.ClassicPak,
            Version = RetocVersion,
            RetocPath = Clean(RetocPath),
            RepakPath = _settings.RepakPath,
        }, progress, token);
    });

    public Task RunRetocUnpackAsync() => RunRetocAsync("unpack", (engine, progress, token) =>
    {
        if (string.IsNullOrWhiteSpace(RetocInputPath))
        {
            throw new InvalidOperationException("Enter the .pak or .utoc file to unpack in 'Input path'.");
        }

        var outputFolder = string.IsNullOrWhiteSpace(RetocOutputPath) ? Path.Combine(StagingRoot, "RetocUnpacked") : RetocOutputPath;
        return engine.Unpack(RetocInputPath, outputFolder, RetocVersion, progress, token);
    });

    public Task RunRetocToLegacyAsync() => RunRetocAsync("to-legacy", (engine, progress, token) =>
    {
        if (string.IsNullOrWhiteSpace(RetocInputPath))
        {
            throw new InvalidOperationException("Enter a .pak/.utoc file or paks folder in 'Input path'.");
        }

        var outputFolder = string.IsNullOrWhiteSpace(RetocOutputPath) ? Path.Combine(StagingRoot, "RetocLegacy") : RetocOutputPath;
        return engine.ToLegacy(RetocInputPath, outputFolder, RetocVersion,
            filters: null, includeShaders: false, progress: progress, cancellationToken: token);
    });

    public Task RunRetocToZenAsync() => RunRetocAsync("to-zen", (engine, progress, token) =>
    {
        if (string.IsNullOrWhiteSpace(RetocInputPath))
        {
            throw new InvalidOperationException("Enter the staging folder to convert in 'Input path'.");
        }

        var output = RetocOutputPath;
        if (string.IsNullOrWhiteSpace(output) || (!output.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) && Directory.Exists(output)))
        {
            output = Path.Combine(string.IsNullOrWhiteSpace(output) ? Path.Combine(StagingRoot, "RetocOut") : output, RetocPakName + ".utoc");
        }

        return engine.ToZen(RetocInputPath, output, RetocVersion, progress, token);
    });

    private async Task RunRetocAsync(string operation, Func<RetocEngine, IProgress<RetocProgress>, CancellationToken, RetocOperationResult> action)
    {
        if (IsRetocBusy)
        {
            return;
        }

        IsRetocBusy = true;
        RetocStatusText = $"retoc {operation}: starting…";
        Log($"RETOC {operation.ToUpperInvariant()} START");
        try
        {
            var engine = new RetocEngine(Clean(RetocPath), _settings.RepakPath);
            var progress = new Progress<RetocProgress>(value =>
            {
                RetocStatusText = $"retoc {value.Operation}: {value.Message}";
                if (!string.IsNullOrWhiteSpace(value.LogLine))
                {
                    RawLogs.Add(new LogEntry($"retoc: {value.LogLine}", LogLevel.Info));
                    TrimLogs();
                }
            });
            var result = await Task.Run(() => action(engine, progress, CancellationToken.None));
            RetocStatusText = $"retoc {operation} OK ({result.Mode}): {result.Message}";
            Log($"RETOC {operation.ToUpperInvariant()} OK ({result.Mode}): {result.Message}", LogLevel.Success);
            foreach (var line in result.Verification.Take(10))
            {
                Log($"  {line}");
            }

            RefreshRetocSummary();
        }
        catch (Exception exception)
        {
            RetocStatusText = $"retoc {operation} failed: {exception.Message}";
            Log($"ERROR: retoc {operation} failed: {exception.Message}", LogLevel.Error);
        }
        finally
        {
            IsRetocBusy = false;
        }
    }

    private void SetRawStatus(string text, bool error = false, bool success = false)
    {
        RawStatusIsError = error;
        RawStatusIsSuccess = success && !error;
        RawStatusText = text;
    }

    public void Log(string message, LogLevel level = LogLevel.Info)
    {
        RawLogs.Add(new LogEntry(message, level));
        TrimLogs();
    }

    private void TrimLogs()
    {
        while (RawLogs.Count > 500)
        {
            RawLogs.RemoveAt(0);
        }
    }
}

/// <summary>Mutable row for one visible cooking step.</summary>
public sealed class CookStepRow : ObservableObject
{
    private string _state = "Pending";
    private string _detail = string.Empty;
    private Brush _brush = StudioPalette.SecondaryBrush();

    public CookStepRow(string id, string title)
    {
        Id = id;
        Title = title;
    }

    public string Id { get; }
    public string Title { get; }
    public string State { get => _state; private set => Set(ref _state, value); }
    public string Detail { get => _detail; private set => Set(ref _detail, value); }
    public Brush Brush { get => _brush; private set => Set(ref _brush, value); }

    public void Reset()
    {
        State = "Pending";
        Detail = string.Empty;
        Brush = StudioPalette.SecondaryBrush();
    }

    public void Apply(RawCookStep step)
    {
        State = step.State.ToString().ToUpperInvariant();
        Detail = step.Detail;
        Brush = step.State switch
        {
            RawCookStepState.Succeeded => StudioPalette.SuccessBrush(),
            RawCookStepState.Failed or RawCookStepState.Canceled => StudioPalette.DangerBrush(),
            RawCookStepState.Running => StudioPalette.PrimaryBrush(),
            RawCookStepState.Skipped => StudioPalette.WarningBrush(),
            _ => StudioPalette.SecondaryBrush(),
        };
    }
}
