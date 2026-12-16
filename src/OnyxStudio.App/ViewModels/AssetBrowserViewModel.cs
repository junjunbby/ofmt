using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Services;
using OnyxStudio.App.Theme;
using OnyxStudio.Assets;
using OnyxStudio.Core.Models;
using OnyxStudio.Infrastructure.Blender;
using OnyxStudio.Infrastructure.Logging;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Infrastructure.Unreal;
using OnyxStudio.Mesh;
using OnyxStudio.Pipeline;

namespace OnyxStudio.App.ViewModels;

public sealed class AssetBrowserViewModel : ObservableObject
{
    private const int PageSize = 120;

    private readonly AssetCatalog _catalog;
    private readonly AssetImportService _importService;
    private readonly ThumbnailStore _thumbnails;
    private readonly ViewportHost _viewport;
    private readonly PrototypePipeline _pipeline;
    private readonly AppSettings _settings;
    private readonly FileLogger _logger;
    private readonly BlenderService _blender;
    private readonly UnrealProbe _unrealProbe;
    private readonly CompositeMeshImporter _meshImporter = new();

    private CancellationTokenSource? _cancellation;
    private AssetTile? _selectedAsset;
    private ProjectRecord? _currentProject;
    private string _search = string.Empty;
    private AssetKind? _kind;
    private string? _format;
    private AssetSort _sort = AssetSort.Imported;
    private bool _descending = true;
    private bool _favoritesOnly;
    private bool _recentOnly;
    private bool _projectOnly;
    private string? _folderFilter;
    private int _offset;
    private int _resultTotal;
    private int _allCount;
    private int _favoriteCount;
    private int _recentCount;
    private int _projectCount;
    private bool _isBusy;
    private bool _isInitialized;
    private bool _isGridView = true;
    private bool _isPreviewMode;
    private bool _progressIndeterminate;
    private double _progressValue;
    private string _statusText = "Ready";
    private string _statusDetail = "Import a model or texture to start your library.";
    private string _progressText = "Idle";
    private string _unrealText = "Checking UE 4.23…";
    private Brush _unrealBrush = StudioPalette.SecondaryBrush();
    private string _blenderText = "Detecting Blender…";
    private string _exportFolder = string.Empty;

    public AssetBrowserViewModel(
        AssetCatalog catalog,
        AssetImportService importService,
        ThumbnailStore thumbnails,
        ViewportHost viewport,
        PrototypePipeline pipeline,
        AppSettings settings,
        FileLogger logger,
        BlenderService blender,
        UnrealProbe unrealProbe)
    {
        _catalog = catalog;
        _importService = importService;
        _thumbnails = thumbnails;
        _viewport = viewport;
        _pipeline = pipeline;
        _settings = settings;
        _logger = logger;
        _blender = blender;
        _unrealProbe = unrealProbe;
    }

    public ObservableCollection<AssetTile> Assets { get; } = [];

    public ObservableCollection<AssetTile> RecentAssets { get; } = [];

    public ObservableCollection<FolderNode> FolderRoots { get; } = [];

    public ObservableCollection<ImportRunRow> ImportRuns { get; } = [];

    public ObservableCollection<LogEntry> Logs { get; } = [];

    public AssetTile? SelectedAsset
    {
        get => _selectedAsset;
        set
        {
            if (Set(ref _selectedAsset, value))
            {
                RaiseInspector();
            }
        }
    }

    public ProjectRecord? CurrentProject
    {
        get => _currentProject;
        private set
        {
            if (Set(ref _currentProject, value))
            {
                Raise(nameof(ProjectName));
                Raise(nameof(ProjectPath));
                Raise(nameof(ProjectBadge));
                Raise(nameof(HasProject));
                Raise(nameof(ProjectCountText));
                Raise(nameof(SelectedProject));
                Raise(nameof(AssignProjectText));
                Raise(nameof(CanAssignProject));
                Raise(nameof(CanManageProject));
            }
        }
    }

    public string ProjectName => CurrentProject?.Name ?? "No project open";

    public string ProjectPath => CurrentProject?.Path ?? "Open a folder to group assets into a project.";

    public string ProjectBadge => CurrentProject is null ? "LOCAL CATALOG" : "PROJECT";

    public bool HasProject => CurrentProject is not null;

    public string AllCountText => $"All assets   {_allCount:N0}";

    public string ProjectCountText => $"Project assets   {_projectCount:N0}";

    public string FavoriteCountText => $"Favorites   {_favoriteCount:N0}";

    public string RecentCountText => $"Recent imports   {_recentCount:N0}";

    public string ResultCountText => $"{_resultTotal:N0} assets";

    public string EmptyText => _projectOnly && CurrentProject is not null
        ? "No assets assigned to this project."
        : string.IsNullOrWhiteSpace(_search) && _kind is null && _format is null && !_favoritesOnly && !_recentOnly && _folderFilter is null
            ? "Import a model or texture to start your library."
            : "No assets match this view.";

    public Visibility EmptyVisibility => Assets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public bool HasMore => _offset < _resultTotal;

    public Visibility HasMoreVisibility => HasMore ? Visibility.Visible : Visibility.Collapsed;

    public string LoadMoreText => "LOAD MORE";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                Raise(nameof(CanPreview));
                Raise(nameof(CanExport));
                Raise(nameof(CanRemove));
                Raise(nameof(CanImport));
                Raise(nameof(CanAssignProject));
                Raise(nameof(CanManageProject));
                Raise(nameof(CanOpenInItemStudio));
                Raise(nameof(BusyVisibility));
            }
        }
    }

    public Visibility BusyVisibility => IsBusy ? Visibility.Visible : Visibility.Collapsed;

    public bool IsGridView
    {
        get => _isGridView;
        private set
        {
            if (Set(ref _isGridView, value))
            {
                Raise(nameof(GridVisibility));
                Raise(nameof(ListVisibility));
            }
        }
    }

    public bool IsPreviewMode
    {
        get => _isPreviewMode;
        private set
        {
            if (Set(ref _isPreviewMode, value))
            {
                Raise(nameof(BrowserVisibility));
                Raise(nameof(PreviewVisibility));
            }
        }
    }

    public Visibility GridVisibility => IsGridView ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ListVisibility => IsGridView ? Visibility.Collapsed : Visibility.Visible;

    public Visibility BrowserVisibility => IsPreviewMode ? Visibility.Collapsed : Visibility.Visible;

    public Visibility PreviewVisibility => IsPreviewMode ? Visibility.Visible : Visibility.Collapsed;

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public string StatusDetail
    {
        get => _statusDetail;
        private set => Set(ref _statusDetail, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => Set(ref _progressText, value);
    }

    public double ProgressValue
    {
        get => _progressValue;
        private set => Set(ref _progressValue, value);
    }

    public bool ProgressIndeterminate
    {
        get => _progressIndeterminate;
        private set => Set(ref _progressIndeterminate, value);
    }

    public string UnrealText
    {
        get => _unrealText;
        private set => Set(ref _unrealText, value);
    }

    public Brush UnrealBrush
    {
        get => _unrealBrush;
        private set => Set(ref _unrealBrush, value);
    }

    public string BlenderText
    {
        get => _blenderText;
        private set => Set(ref _blenderText, value);
    }

    public string DatabaseText => _catalog.DatabasePath;

    public string ExportFolder
    {
        get => _exportFolder;
        private set
        {
            if (Set(ref _exportFolder, value))
            {
                Raise(nameof(ExportFolderVisibility));
            }
        }
    }

    public Visibility ExportFolderVisibility =>
        string.IsNullOrWhiteSpace(ExportFolder) ? Visibility.Collapsed : Visibility.Visible;

    public string SelectedName => SelectedAsset?.Name ?? "No asset selected";

    public string SelectedPath => SelectedAsset?.Path ?? "Select an asset to inspect its metadata.";

    public string SelectedFormat => SelectedAsset?.FormatLabel ?? "—";

    public string SelectedSize => SelectedAsset?.SizeText ?? "—";

    public string SelectedHash => SelectedAsset?.HashShort ?? "—";

    public string SelectedImported => SelectedAsset?.ImportedText ?? "—";

    public string SelectedStatus => SelectedAsset?.StatusLabel ?? "—";

    public string SelectedKind => SelectedAsset?.KindLabel ?? "—";

    public string SelectedProject
    {
        get
        {
            if (SelectedAsset?.Record.ProjectId is not { } projectId)
            {
                return "Unassigned";
            }

            return CurrentProject?.Id == projectId ? CurrentProject.Name : "Assigned project";
        }
    }

    public ImageSource? SelectedThumbnail => SelectedAsset?.Thumbnail;

    public string SelectedPlaceholderGlyph => SelectedAsset?.KindGlyph ?? "\uE7C3";

    public Visibility SelectedThumbnailVisibility => SelectedAsset?.ThumbnailVisibility ?? Visibility.Collapsed;

    public Visibility SelectedPlaceholderVisibility => SelectedAsset?.PlaceholderVisibility ?? Visibility.Visible;

    public Visibility MeshSectionVisibility => SelectedAsset?.MeshVisibility ?? Visibility.Collapsed;

    public Visibility TextureSectionVisibility => SelectedAsset?.TextureVisibility ?? Visibility.Collapsed;

    public Visibility ItemSectionVisibility => SelectedAsset?.ItemVisibility ?? Visibility.Collapsed;

    public string SelectedItemKind => SelectedAsset?.ItemKindText ?? "—";

    public string SelectedItemClass => SelectedAsset?.ItemClassText ?? "—";

    public string SelectedItemRarity => SelectedAsset?.ItemRarityText ?? "—";

    public string SelectedItemGamePath => SelectedAsset?.ItemGamePathText ?? "—";

    public string SelectedItemDataTable => SelectedAsset?.ItemDataTableText ?? "—";

    public string SelectedItemSupport => SelectedAsset?.ItemSupportText ?? "—";

    public string SelectedItemModel => SelectedAsset?.ItemModelText ?? "—";

    public string SelectedItemIcon => SelectedAsset?.ItemIconText ?? "—";

    public bool CanOpenInItemStudio => SelectedAsset is { Record.Kind: AssetKind.Item, Record.Status: AssetStatus.Ready } &&
                                       File.Exists(SelectedAsset.Record.OriginalPath) &&
                                       !IsBusy;

    public Visibility ErrorVisibility => SelectedAsset?.ErrorVisibility ?? Visibility.Collapsed;

    public Visibility WarningVisibility => SelectedAsset?.WarningVisibility ?? Visibility.Collapsed;

    public string SelectedError => SelectedAsset?.ErrorText ?? string.Empty;

    public string SelectedWarnings => SelectedAsset?.WarningsText ?? string.Empty;

    public string SelectedVertexText => SelectedAsset?.VertexText ?? "—";

    public string SelectedTriangleText => SelectedAsset?.TriangleText ?? "—";

    public string SelectedUvText => SelectedAsset?.UvText ?? "—";

    public string SelectedNormalText => SelectedAsset?.NormalText ?? "—";

    public string SelectedBoundsText => SelectedAsset?.BoundsText ?? "—";

    public string SelectedMaterialText => SelectedAsset?.MaterialText ?? "—";

    public string SelectedTextureCountText => SelectedAsset?.TextureCountText ?? "—";

    public string SelectedWidthText => SelectedAsset?.WidthText ?? "—";

    public string SelectedHeightText => SelectedAsset?.HeightText ?? "—";

    public string SelectedAlphaText => SelectedAsset?.AlphaText ?? "—";

    public string SelectedTransparentText => SelectedAsset?.TransparentText ?? "—";

    public string SelectedMaterialsText => SelectedAsset?.MaterialsText ?? "—";

    public string SelectedTexturesText => SelectedAsset?.TexturesText ?? "—";

    public string SelectedLicense => SelectedAsset?.LicenseText ?? "—";

    public string SelectedSource => SelectedAsset?.SourceText ?? "—";

    public string FavoriteButtonText => SelectedAsset?.Record.Favorite == true ? "★ FAVORITE" : "☆ FAVORITE";

    public bool IsInitialized
    {
        get => _isInitialized;
        private set
        {
            if (Set(ref _isInitialized, value))
            {
                Raise(nameof(CanImport));
            }
        }
    }

    public bool CanImport => IsInitialized && !IsBusy;

    public string AssignProjectText => SelectedAsset is null
        ? "SELECT AN ASSET"
        : CurrentProject is null
            ? "OPEN PROJECT TO ASSIGN"
            : SelectedAsset.Record.ProjectId == CurrentProject.Id
                ? "ASSIGNED TO PROJECT"
                : "ASSIGN TO PROJECT";

    public bool CanAssignProject => SelectedAsset is not null &&
                                    CurrentProject is not null &&
                                    SelectedAsset.Record.ProjectId != CurrentProject.Id &&
                                    !IsBusy;

    public bool CanManageProject => CurrentProject is not null && !IsBusy;

    public bool CanPreview => SelectedAsset is { Record.Kind: AssetKind.Mesh, Record.Status: AssetStatus.Ready } &&
                              File.Exists(SelectedAsset.Record.OriginalPath) &&
                              !IsBusy;

    public bool CanExport => CanPreview;

    public bool CanRemove => SelectedAsset is not null && !IsBusy;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _catalog.InitializeAsync(cancellationToken);
        var lastProject = await _catalog.GetLastProjectAsync(cancellationToken);
        if (lastProject is not null)
        {
            CurrentProject = lastProject;
            await RefreshFoldersAsync(cancellationToken);
        }

        ApplyBlender(_blender.Locate(_settings.BlenderPath));
        await RefreshAllAsync(cancellationToken);
        IsInitialized = true;
        await DetectUnrealAsync(cancellationToken);
        Log($"Catalog ready: {_catalog.DatabasePath}", LogLevel.Success);
    }

    public async Task RefreshAllAsync(CancellationToken cancellationToken = default)
    {
        await RefreshAsync(cancellationToken);
        await RefreshCountsAsync(cancellationToken);
        await RefreshRecentAsync(cancellationToken);
        await RefreshRunsAsync(cancellationToken);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var query = BuildQuery() with
        {
            Offset = 0,
            Limit = PageSize,
        };
        var page = await _catalog.QueryAsync(query, cancellationToken);
        Assets.Clear();
        foreach (var record in page.Items)
        {
            Assets.Add(new AssetTile(record));
        }

        _offset = page.Items.Count;
        _resultTotal = page.Total;
        Raise(nameof(ResultCountText));
        Raise(nameof(HasMore));
        Raise(nameof(HasMoreVisibility));
        Raise(nameof(EmptyVisibility));
        Raise(nameof(EmptyText));
    }

    public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
    {
        if (!HasMore || IsBusy)
        {
            return;
        }

        var page = await _catalog.QueryAsync(
            BuildQuery() with { Offset = _offset, Limit = PageSize },
            cancellationToken);
        foreach (var record in page.Items)
        {
            Assets.Add(new AssetTile(record));
        }

        _offset += page.Items.Count;
        _resultTotal = page.Total;
        Raise(nameof(ResultCountText));
        Raise(nameof(HasMore));
        Raise(nameof(HasMoreVisibility));
        Raise(nameof(EmptyVisibility));
    }

    public async Task RefreshCountsAsync(CancellationToken cancellationToken = default)
    {
        var baseQuery = BuildQuery() with
        {
            Search = null,
            Kind = null,
            Format = null,
            PathPrefix = null,
            FavoritesOnly = false,
            RecentOnly = false,
            Limit = 1,
        };
        _allCount = await _catalog.CountAsync(baseQuery with { ProjectId = null }, cancellationToken);
        _favoriteCount = await _catalog.CountAsync(baseQuery with { ProjectId = null, FavoritesOnly = true }, cancellationToken);
        _recentCount = await _catalog.CountAsync(baseQuery with { ProjectId = null, RecentOnly = true }, cancellationToken);
        _projectCount = CurrentProject is null
            ? 0
            : await _catalog.CountAsync(baseQuery with { ProjectId = CurrentProject.Id }, cancellationToken);
        Raise(nameof(AllCountText));
        Raise(nameof(FavoriteCountText));
        Raise(nameof(RecentCountText));
        Raise(nameof(ProjectCountText));
    }

    public async Task RefreshRecentAsync(CancellationToken cancellationToken = default)
    {
        var page = await _catalog.QueryAsync(
            BuildQuery() with
            {
                Search = null,
                Kind = null,
                Format = null,
                PathPrefix = null,
                ProjectId = null,
                FavoritesOnly = false,
                RecentOnly = true,
                Sort = AssetSort.Imported,
                Descending = true,
                Offset = 0,
                Limit = 6,
            },
            cancellationToken);
        RecentAssets.Clear();
        foreach (var record in page.Items)
        {
            RecentAssets.Add(new AssetTile(record));
        }
    }

    public async Task RefreshRunsAsync(CancellationToken cancellationToken = default)
    {
        var runs = await _catalog.GetImportRunsAsync(5, cancellationToken);
        ImportRuns.Clear();
        foreach (var run in runs)
        {
            ImportRuns.Add(new ImportRunRow(run));
        }
    }

    public async Task RefreshFoldersAsync(CancellationToken cancellationToken = default)
    {
        FolderRoots.Clear();
        if (CurrentProject is null)
        {
            return;
        }

        var roots = await _catalog.GetRootsAsync(CurrentProject.Id, cancellationToken);
        foreach (var root in roots)
        {
            var hasChildren = false;
            try
            {
                hasChildren = Directory.EnumerateDirectories(root.Path).Any();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                hasChildren = false;
            }

            FolderRoots.Add(new FolderNode(root.Path, Path.GetFileName(root.Path.TrimEnd('\\', '/')), hasChildren));
        }
    }

    public async Task SetSearchAsync(string? search, CancellationToken cancellationToken = default)
    {
        _search = search?.Trim() ?? string.Empty;
        await RefreshAsync(cancellationToken);
    }

    public async Task SetKindAsync(AssetKind? kind, CancellationToken cancellationToken = default)
    {
        _kind = kind;
        await RefreshAsync(cancellationToken);
    }

    public async Task SetFormatAsync(string? format, CancellationToken cancellationToken = default)
    {
        _format = string.IsNullOrWhiteSpace(format) ? null : format;
        await RefreshAsync(cancellationToken);
    }

    public async Task SetSortAsync(AssetSort sort, bool descending, CancellationToken cancellationToken = default)
    {
        _sort = sort;
        _descending = descending;
        await RefreshAsync(cancellationToken);
    }

    public async Task ApplyFiltersAsync(
        AssetKind? kind,
        string? format,
        AssetSort sort,
        bool descending,
        CancellationToken cancellationToken = default)
    {
        _kind = kind;
        _format = string.IsNullOrWhiteSpace(format) ? null : format;
        _sort = sort;
        _descending = descending;
        await RefreshAsync(cancellationToken);
    }

    public void SetView(bool grid) => IsGridView = grid;

    public async Task ShowAllAsync(CancellationToken cancellationToken = default)
    {
        ClearSearchAndFilters();
        _favoritesOnly = false;
        _recentOnly = false;
        _projectOnly = false;
        _folderFilter = null;
        await RefreshAsync(cancellationToken);
    }

    public async Task ShowProjectAssetsAsync(CancellationToken cancellationToken = default)
    {
        if (CurrentProject is null)
        {
            Log("Open a project to show its assets.", LogLevel.Warning);
            return;
        }

        ClearSearchAndFilters();
        _favoritesOnly = false;
        _recentOnly = false;
        _projectOnly = true;
        _folderFilter = null;
        await RefreshAsync(cancellationToken);
    }

    public async Task ShowFavoritesAsync(CancellationToken cancellationToken = default)
    {
        ClearSearchAndFilters();
        _favoritesOnly = true;
        _recentOnly = false;
        _projectOnly = false;
        _folderFilter = null;
        await RefreshAsync(cancellationToken);
    }

    public async Task ShowRecentAsync(CancellationToken cancellationToken = default)
    {
        ClearSearchAndFilters();
        _recentOnly = true;
        _favoritesOnly = false;
        _projectOnly = false;
        _folderFilter = null;
        await RefreshAsync(cancellationToken);
    }

    private void ClearSearchAndFilters()
    {
        _search = string.Empty;
        _kind = null;
        _format = null;
        _sort = AssetSort.Imported;
        _descending = true;
    }

    public async Task FilterByFolderAsync(string? path, CancellationToken cancellationToken = default)
    {
        _folderFilter = string.IsNullOrWhiteSpace(path) ? null : path;
        await RefreshAsync(cancellationToken);
    }

    public async Task OpenProjectAsync(string path, CancellationToken cancellationToken = default)
    {
        CurrentProject = await _catalog.OpenProjectAsync(path, cancellationToken);
        await _catalog.AddRootAsync(CurrentProject.Id, path, cancellationToken);
        _projectOnly = false;
        _folderFilter = null;
        await RefreshFoldersAsync(cancellationToken);
        await RefreshAllAsync(cancellationToken);
        Log($"Project opened: {CurrentProject.Name}", LogLevel.Success);
    }

    public async Task CloseProjectAsync(CancellationToken cancellationToken = default)
    {
        CurrentProject = null;
        _projectOnly = false;
        _folderFilter = null;
        FolderRoots.Clear();
        await RefreshAllAsync(cancellationToken);
        Log("Project closed. The local catalog is still available.", LogLevel.Info);
    }

    public async Task AddFolderAsync(string path, CancellationToken cancellationToken = default)
    {
        if (CurrentProject is null)
        {
            await OpenProjectAsync(path, cancellationToken);
            return;
        }

        await _catalog.AddRootAsync(CurrentProject.Id, path, cancellationToken);
        await RefreshFoldersAsync(cancellationToken);
        Log($"Asset folder added: {path}", LogLevel.Success);
    }

    public async Task RemoveFolderAsync(string path, CancellationToken cancellationToken = default)
    {
        if (CurrentProject is null)
        {
            Log("Open a project before removing a folder.", LogLevel.Warning);
            return;
        }

        var roots = await _catalog.GetRootsAsync(CurrentProject.Id, cancellationToken);
        var root = roots.FirstOrDefault(item =>
            string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        if (root is null)
        {
            Log("Select a project root in the folder tree to remove it.", LogLevel.Warning);
            return;
        }

        await _catalog.RemoveRootAsync(root.Id, cancellationToken);
        var node = FolderRoots.FirstOrDefault(item =>
            string.Equals(item.Path, root.Path, StringComparison.OrdinalIgnoreCase));
        if (node is not null)
        {
            FolderRoots.Remove(node);
        }

        await RefreshFoldersAsync(cancellationToken);
        await RefreshAllAsync(cancellationToken);
        Log($"Asset folder removed: {root.Path}", LogLevel.Success);
    }

    public async Task AssignSelectedToProjectAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedAsset is not { } tile || CurrentProject is null)
        {
            return;
        }

        if (tile.Record.ProjectId == CurrentProject.Id)
        {
            return;
        }

        var record = tile.Record with { ProjectId = CurrentProject.Id };
        await _catalog.UpdateAsync(record, cancellationToken);
        var updated = new AssetTile(record);
        var index = Assets.IndexOf(tile);
        if (index >= 0)
        {
            Assets[index] = updated;
        }

        SelectedAsset = updated;
        await RefreshCountsAsync(cancellationToken);
        Log($"Assigned to project {CurrentProject.Name}: {tile.Name}", LogLevel.Success);
    }

    public async Task ImportPathsAsync(
        IReadOnlyList<string> paths,
        CancellationToken cancellationToken = default)
    {
        if (!IsInitialized)
        {
            Log("The asset catalog is still initializing.", LogLevel.Warning);
            return;
        }

        if (IsBusy)
        {
            Log("An import is already running.", LogLevel.Warning);
            return;
        }

        if (paths.Count == 0)
        {
            return;
        }

        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IsBusy = true;
        ProgressIndeterminate = true;
        ProgressValue = 0;
        StatusText = "Importing assets";
        StatusDetail = $"{paths.Count} source(s) selected.";
        ProgressText = "Preparing import";

        var progress = new Progress<AssetImportProgress>(value =>
        {
            ProgressIndeterminate = value.Fraction is null;
            ProgressValue = (value.Fraction ?? 0) * 100;
            ProgressText = $"{value.Completed}/{value.Total}  {value.FileName}  ·  {value.Stage}";
            StatusDetail = value.FileName;
        });

        try
        {
            var summary = await _importService.ImportPathsAsync(
                paths,
                new AssetImportOptions(ProjectId: CurrentProject?.Id),
                progress,
                _cancellation.Token);
            ApplyImportSummary(summary);
            await RefreshAllAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            StatusText = "Import canceled";
            StatusDetail = "Finished files stay in the catalog.";
            ProgressText = "Canceled";
            Log("Import canceled by the user.", LogLevel.Warning);
        }
        catch (Exception exception)
        {
            _logger.Error("Asset import failed.", exception);
            StatusText = "Import failed";
            StatusDetail = exception.Message;
            Log($"Import failed: {exception.Message}", LogLevel.Error);
        }
        finally
        {
            IsBusy = false;
            ProgressIndeterminate = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    public async Task ImportFolderAsync(string folder, CancellationToken cancellationToken = default)
    {
        if (!IsInitialized)
        {
            Log("The asset catalog is still initializing.", LogLevel.Warning);
            return;
        }

        if (IsBusy)
        {
            Log("An import is already running.", LogLevel.Warning);
            return;
        }

        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IsBusy = true;
        ProgressIndeterminate = true;
        ProgressValue = 0;
        StatusText = "Scanning folder";
        StatusDetail = folder;
        ProgressText = "Scanning folder";

        var progress = new Progress<AssetImportProgress>(value =>
        {
            ProgressIndeterminate = value.Fraction is null;
            ProgressValue = (value.Fraction ?? 0) * 100;
            ProgressText = $"{value.Completed}/{value.Total}  {value.FileName}  ·  {value.Stage}";
            StatusDetail = value.FileName;
        });

        try
        {
            var summary = await _importService.ImportFolderAsync(
                folder,
                new AssetImportOptions(ProjectId: CurrentProject?.Id),
                progress,
                _cancellation.Token);
            ApplyImportSummary(summary);
            await RefreshAllAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            StatusText = "Import canceled";
            StatusDetail = "Finished files stay in the catalog.";
            ProgressText = "Canceled";
            Log("Folder import canceled by the user.", LogLevel.Warning);
        }
        catch (Exception exception)
        {
            _logger.Error("Folder import failed.", exception);
            StatusText = "Import failed";
            StatusDetail = exception.Message;
            Log($"Folder import failed: {exception.Message}", LogLevel.Error);
        }
        finally
        {
            IsBusy = false;
            ProgressIndeterminate = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    public void Cancel()
    {
        try
        {
            _cancellation?.Cancel();
            StatusText = "Canceling";
            StatusDetail = "Waiting for the current file to stop.";
        }
        catch (ObjectDisposedException)
        {
            // The job already finished.
        }
    }

    public async Task SelectAssetAsync(AssetTile? tile, CancellationToken cancellationToken = default)
    {
        SelectedAsset = tile;
        if (tile is null ||
            tile.Record.Kind != AssetKind.Mesh ||
            tile.Record.Status != AssetStatus.Ready ||
            !string.IsNullOrWhiteSpace(tile.Record.ThumbnailPath))
        {
            return;
        }

        await EnsureThumbnailAsync(tile, cancellationToken);
    }

    public async Task PreviewSelectedAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedAsset is not { } tile || tile.Record.Kind != AssetKind.Mesh)
        {
            return;
        }

        if (!File.Exists(tile.Record.OriginalPath))
        {
            StatusText = "Preview unavailable";
            StatusDetail = "The source file is missing.";
            Log($"Preview failed: file not found: {tile.Record.OriginalPath}", LogLevel.Error);
            return;
        }

        StatusText = "Loading 3D preview";
        StatusDetail = tile.Name;
        try
        {
            var mesh = await _meshImporter.ImportAsync(tile.Record.OriginalPath, cancellationToken);
            var stats = await _viewport.LoadAssetAsync(mesh, cancellationToken);
            if (stats is null)
            {
                StatusText = "Preview unavailable";
                StatusDetail = "The viewport does not support this format.";
                return;
            }

            IsPreviewMode = true;
            StatusText = "3D preview";
            StatusDetail = $"{stats.Triangles:N0} triangles  ·  {stats.Materials} materials  ·  {stats.Textures} textures";
            Log($"Preview loaded: {tile.Name}", LogLevel.Success);
        }
        catch (Exception exception)
        {
            _logger.Error("3D preview failed.", exception);
            StatusText = "Preview failed";
            StatusDetail = exception.Message;
            Log($"Preview failed: {exception.Message}", LogLevel.Error);
        }
    }

    public void BackToGrid()
    {
        IsPreviewMode = false;
        StatusText = "Asset browser";
        StatusDetail = "Select an asset to inspect it.";
    }

    public async Task ExportSelectedAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedAsset is not { } tile || tile.Record.Kind != AssetKind.Mesh || IsBusy)
        {
            return;
        }

        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        IsBusy = true;
        ProgressIndeterminate = true;
        ProgressValue = 0;
        StatusText = "Exporting FBX";
        StatusDetail = "Blender is importing the mesh and exporting FBX.";
        ProgressText = "Starting Blender";

        var progress = new Progress<PipelineProgress>(value =>
        {
            ProgressText = $"{value.Stage}: {value.Message}";
            StatusDetail = value.Message;
        });

        try
        {
            var request = new PipelineRequest(tile.Record.OriginalPath, OutputDirectory: _settings.ExportRoot, BlenderPath: _settings.BlenderPath);
            var analysis = await _pipeline.AnalyzeAsync(request, progress, _cancellation.Token);
            if (!analysis.Success || analysis.Mesh is null)
            {
                StatusText = "Export failed";
                StatusDetail = analysis.Errors.FirstOrDefault()?.Message ?? "Analysis failed.";
                Log(StatusDetail, LogLevel.Error);
                return;
            }

            var report = await _pipeline.ExportAsync(analysis, progress, _cancellation.Token);
            ExportFolder = report.OutputDirectory;
            StatusText = report.Status switch
            {
                PipelineStatus.Success => "Export complete",
                PipelineStatus.CompletedWithWarnings => "Export complete with warnings",
                PipelineStatus.Canceled => "Export canceled",
                _ => "Export failed",
            };
            StatusDetail = report.Status is PipelineStatus.Success or PipelineStatus.CompletedWithWarnings
                ? $"FBX verified by Blender re-import. {report.Fbx?.Inspection?.TriangleCount ?? 0:N0} triangles."
                : report.Errors.FirstOrDefault()?.Message ?? "The FBX export failed.";
            ProgressText = $"{report.DurationMs} ms";
            Log($"FBX export: {StatusText} · {report.OutputDirectory}",
                report.Status is PipelineStatus.Success or PipelineStatus.CompletedWithWarnings
                    ? LogLevel.Success
                    : LogLevel.Warning);
        }
        catch (OperationCanceledException)
        {
            StatusText = "Export canceled";
            StatusDetail = "No verified FBX was produced.";
            ProgressText = "Canceled";
            Log("FBX export canceled by the user.", LogLevel.Warning);
        }
        catch (Exception exception)
        {
            _logger.Error("FBX export failed.", exception);
            StatusText = "Export failed";
            StatusDetail = exception.Message;
            Log($"FBX export failed: {exception.Message}", LogLevel.Error);
        }
        finally
        {
            IsBusy = false;
            ProgressIndeterminate = false;
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    public async Task ToggleFavoriteAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedAsset is not { } tile)
        {
            return;
        }

        var favorite = !tile.Record.Favorite;
        await _catalog.SetFavoriteAsync(tile.Record.Id, favorite, cancellationToken);
        var updated = new AssetTile(tile.Record with { Favorite = favorite });
        var index = Assets.IndexOf(tile);
        if (index >= 0)
        {
            Assets[index] = updated;
        }

        SelectedAsset = updated;
        await RefreshCountsAsync(cancellationToken);
        await RefreshRecentAsync(cancellationToken);
        if (_favoritesOnly && !favorite)
        {
            SelectedAsset = null;
            await RefreshAsync(cancellationToken);
        }

        Log(favorite ? $"Added to favorites: {tile.Name}" : $"Removed from favorites: {tile.Name}", LogLevel.Info);
    }

    public async Task RemoveSelectedAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedAsset is not { } tile)
        {
            return;
        }

        await _catalog.RemoveAsync(tile.Record.Id, cancellationToken);
        Assets.Remove(tile);
        SelectedAsset = null;
        await RefreshAllAsync(cancellationToken);
        Log($"Removed from catalog: {tile.Name}", LogLevel.Info);
    }

    public void ApplyBlender(BlenderInstallation? installation)
    {
        BlenderText = installation is null
            ? "Not found. Set ONYXSTUDIO_BLENDER or choose blender.exe."
            : $"{installation.Version} · {installation.ExecutablePath}";
    }

    public void ApplyUnreal(UnrealAvailability availability)
    {
        UnrealText = availability.IsAvailable
            ? $"{availability.EngineVersion} · {availability.EnginePath}"
            : "UE 4.23 not installed. Engine import was not performed.";
        UnrealBrush = availability.IsAvailable
            ? StudioPalette.SuccessBrush()
            : StudioPalette.WarningBrush();
        Log(availability.Message, availability.IsAvailable ? LogLevel.Success : LogLevel.Warning);
    }

    public void Log(string message, LogLevel level = LogLevel.Info)
    {
        Logs.Add(new LogEntry(message, level));
        while (Logs.Count > 80)
        {
            Logs.RemoveAt(0);
        }
    }

    public void Dispose()
    {
        try
        {
            _cancellation?.Cancel();
            _cancellation?.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // The job already finished.
        }
    }

    private AssetQuery BuildQuery() => new()
    {
        Search = string.IsNullOrWhiteSpace(_search) ? null : _search,
        Kind = _kind,
        Format = _format,
        ProjectId = _projectOnly ? CurrentProject?.Id : null,
        PathPrefix = _folderFilter,
        FavoritesOnly = _favoritesOnly,
        RecentOnly = _recentOnly,
        Sort = _sort,
        Descending = _descending,
        Limit = PageSize,
    };

    private async Task EnsureThumbnailAsync(AssetTile tile, CancellationToken cancellationToken)
    {
        try
        {
            var mesh = await _meshImporter.ImportAsync(tile.Record.OriginalPath, cancellationToken);
            var png = await _viewport.RenderAsync(mesh, AssetImportService.ThumbnailSize, cancellationToken);
            if (png is null)
            {
                return;
            }

            var path = await _thumbnails.SaveAsync(tile.Record.Sha256, png, cancellationToken);
            var updatedRecord = tile.Record with { ThumbnailPath = path };
            await _catalog.UpdateAsync(updatedRecord, cancellationToken);
            var updatedTile = new AssetTile(updatedRecord);
            var index = Assets.IndexOf(tile);
            if (index >= 0)
            {
                Assets[index] = updatedTile;
            }

            if (ReferenceEquals(SelectedAsset, tile))
            {
                SelectedAsset = updatedTile;
            }

            Log($"Thumbnail created: {tile.Name}", LogLevel.Success);
        }
        catch (Exception exception)
        {
            _logger.Warning($"Thumbnail failed for {tile.Name}: {exception.Message}");
            Log($"Thumbnail failed: {exception.Message}", LogLevel.Warning);
        }
    }

    private void ApplyImportSummary(AssetImportSummary summary)
    {
        StatusText = summary.WasCanceled
            ? "Import canceled"
            : summary.Failed > 0
                ? "Import completed with errors"
                : "Import complete";
        StatusDetail = $"{summary.Imported} imported  ·  {summary.Duplicates} duplicates  ·  {summary.Failed} failed";
        ProgressText = $"{summary.DurationMs} ms";
        ProgressValue = 100;
        Log(
            $"Import finished: {summary.Imported} imported, {summary.Duplicates} duplicates, {summary.Failed} failed.",
            summary.Failed > 0 || summary.WasCanceled ? LogLevel.Warning : LogLevel.Success);
        foreach (var item in summary.Items.Where(item => item.Status == AssetImportItemStatus.Failed).Take(5))
        {
            Log($"{Path.GetFileName(item.Path)}: {item.Message}", LogLevel.Error);
        }
    }

    private async Task DetectUnrealAsync(CancellationToken cancellationToken)
    {
        try
        {
            ApplyUnreal(await _unrealProbe.DetectAsync(cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            UnrealText = "UE 4.23 probe failed.";
            Log($"UE 4.23 probe failed: {exception.Message}", LogLevel.Warning);
        }
    }

    private void RaiseInspector()
    {
        Raise(nameof(SelectedName));
        Raise(nameof(SelectedPath));
        Raise(nameof(SelectedFormat));
        Raise(nameof(SelectedSize));
        Raise(nameof(SelectedHash));
        Raise(nameof(SelectedImported));
        Raise(nameof(SelectedStatus));
        Raise(nameof(SelectedKind));
        Raise(nameof(SelectedProject));
        Raise(nameof(AssignProjectText));
        Raise(nameof(CanAssignProject));
        Raise(nameof(ItemSectionVisibility));
        Raise(nameof(SelectedItemKind));
        Raise(nameof(SelectedItemClass));
        Raise(nameof(SelectedItemRarity));
        Raise(nameof(SelectedItemGamePath));
        Raise(nameof(SelectedItemDataTable));
        Raise(nameof(SelectedItemSupport));
        Raise(nameof(SelectedItemModel));
        Raise(nameof(SelectedItemIcon));
        Raise(nameof(CanOpenInItemStudio));
        Raise(nameof(SelectedThumbnail));
        Raise(nameof(SelectedPlaceholderGlyph));
        Raise(nameof(SelectedThumbnailVisibility));
        Raise(nameof(SelectedPlaceholderVisibility));
        Raise(nameof(MeshSectionVisibility));
        Raise(nameof(TextureSectionVisibility));
        Raise(nameof(ErrorVisibility));
        Raise(nameof(WarningVisibility));
        Raise(nameof(SelectedError));
        Raise(nameof(SelectedWarnings));
        Raise(nameof(SelectedVertexText));
        Raise(nameof(SelectedTriangleText));
        Raise(nameof(SelectedUvText));
        Raise(nameof(SelectedNormalText));
        Raise(nameof(SelectedBoundsText));
        Raise(nameof(SelectedMaterialText));
        Raise(nameof(SelectedTextureCountText));
        Raise(nameof(SelectedWidthText));
        Raise(nameof(SelectedHeightText));
        Raise(nameof(SelectedAlphaText));
        Raise(nameof(SelectedTransparentText));
        Raise(nameof(SelectedMaterialsText));
        Raise(nameof(SelectedTexturesText));
        Raise(nameof(SelectedLicense));
        Raise(nameof(SelectedSource));
        Raise(nameof(FavoriteButtonText));
        Raise(nameof(CanPreview));
        Raise(nameof(CanExport));
        Raise(nameof(CanRemove));
    }
}
