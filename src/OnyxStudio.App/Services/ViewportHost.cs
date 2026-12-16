using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Models;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.App.Services;

public sealed class ViewportHost : IDisposable, IMeshThumbnailRenderer
{
    private const string ViewportHostName = "onyxstudio.local";
    private static readonly HashSet<string> PreviewExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".obj", ".mtl", ".fbx", ".png", ".tga", ".jpg", ".jpeg", ".bmp", ".webp",
        ".dds", ".glb", ".gltf", ".bin", ".ktx2",
    };

    private readonly WebView2 _webView;
    private readonly string _viewportFolder;
    private readonly string _runtimeFolder;
    private readonly string _userDataFolder;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private TaskCompletionSource<bool>? _ready;
    private TaskCompletionSource<ViewportStats>? _pendingLoad;
    private bool _initialized;

    public ViewportHost(WebView2 webView, string? profile = null)
    {
        _webView = webView;
        _viewportFolder = Path.Combine(AppContext.BaseDirectory, "Viewport");
        var suffix = string.IsNullOrWhiteSpace(profile)
            ? string.Empty
            : "-" + new string(profile.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        _runtimeFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxStudio",
            "viewport-runtime" + suffix);
        _userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxStudio",
            "webview2");
    }

    public bool IsInitialized => _initialized;

    public event Action<string>? Diagnostic;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        if (!Directory.Exists(_viewportFolder))
        {
            throw new InvalidOperationException($"Viewport folder not found: {_viewportFolder}");
        }

        Directory.CreateDirectory(_userDataFolder);
        Directory.CreateDirectory(_runtimeFolder);
        var importsRoot = Path.Combine(_runtimeFolder, "imports");
        if (Directory.Exists(importsRoot))
        {
            Directory.Delete(importsRoot, recursive: true);
        }

        CopyDirectory(_viewportFolder, _runtimeFolder);
        // The Windows App SDK host creates the default WebView2 environment.
        // The viewport itself is still restricted to one local virtual host.
        await _webView.EnsureCoreWebView2Async();

        var core = _webView.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 did not create a CoreWebView2 instance.");

        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsWebMessageEnabled = true;
        core.Settings.AreHostObjectsAllowed = false;

        core.SetVirtualHostNameToFolderMapping(
            ViewportHostName,
            _runtimeFolder,
            CoreWebView2HostResourceAccessKind.Allow);

        core.WebMessageReceived += OnWebMessageReceived;
        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.DownloadStarting += OnDownloadStarting;
        core.WebResourceResponseReceived += OnWebResourceResponseReceived;

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnWebResourceRequested;

        _ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        core.Navigate($"https://{ViewportHostName}/index.html");

        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(25), cancellationToken);
        _initialized = true;
    }

    public async Task<ViewportStats?> LoadAssetAsync(MeshInfo mesh, CancellationToken cancellationToken = default)
    {
        await _loadGate.WaitAsync(cancellationToken);
        try
        {
            return await LoadAssetCoreAsync(mesh, cancellationToken);
        }
        finally
        {
            _loadGate.Release();
        }
    }

    /// <summary>
    /// Shows an item in the viewport: real staged model (OBJ/FBX/GLB/glTF) with PBR environment,
    /// shadows and the in-game style item card, or an honest no-model state with the icon if available.
    /// </summary>
    public async Task<ViewportStats?> LoadItemAsync(ItemViewportPayload payload, CancellationToken cancellationToken = default)
    {
        await _loadGate.WaitAsync(cancellationToken);
        try
        {
            return await LoadItemCoreAsync(payload, cancellationToken);
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private async Task<ViewportStats?> LoadItemCoreAsync(ItemViewportPayload payload, CancellationToken cancellationToken)
    {
        await InitializeAsync(cancellationToken);
        var core = _webView.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 is not initialized.");

        PruneImportFolders();
        var importFolder = Path.Combine(
            _runtimeFolder,
            "imports",
            Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(importFolder);

        string? modelUrl = null;
        string? mtlUrl = null;
        string? modelFormat = null;
        if (!string.IsNullOrWhiteSpace(payload.ModelPath) && File.Exists(payload.ModelPath))
        {
            var modelPath = Path.GetFullPath(payload.ModelPath);
            var modelDirectory = Path.GetDirectoryName(modelPath)!;
            CopyPreviewFiles(modelDirectory, importFolder);
            var stagedModel = Path.Combine(importFolder, Path.GetFileName(modelPath));
            if (File.Exists(stagedModel))
            {
                modelUrl = ToVirtualUrl(stagedModel, _runtimeFolder);
                var stagedMtl = Path.ChangeExtension(stagedModel, ".mtl");
                mtlUrl = File.Exists(stagedMtl) ? ToVirtualUrl(stagedMtl, _runtimeFolder) : null;
                modelFormat = string.IsNullOrWhiteSpace(payload.ModelFormat)
                    ? Path.GetExtension(modelPath).TrimStart('.').ToLowerInvariant()
                    : payload.ModelFormat!.ToLowerInvariant();
            }
        }

        string? iconUrl = null;
        if (!string.IsNullOrWhiteSpace(payload.IconPath) && File.Exists(payload.IconPath))
        {
            var iconPath = Path.GetFullPath(payload.IconPath);
            var stagedIcon = Path.Combine(importFolder, "icon" + Path.GetExtension(iconPath).ToLowerInvariant());
            File.Copy(iconPath, stagedIcon, overwrite: true);
            iconUrl = ToVirtualUrl(stagedIcon, _runtimeFolder);
        }

        var hasModel = modelUrl is not null;
        var hint = payload.Hint;
        if (payload.HasModel && !hasModel)
        {
            hint = $"Model file was not found: {payload.ModelPath}. {payload.Hint}";
        }

        var windowPayload = new
        {
            id = payload.Id,
            name = payload.DisplayName,
            displayName = payload.DisplayName,
            kind = payload.Kind,
            kindLabel = payload.KindLabel,
            rarity = payload.Rarity,
            rarityText = payload.RarityText,
            rarityColor = payload.RarityColor,
            ammoType = payload.AmmoType,
            description = payload.Description,
            focus = payload.Focus,
            focusLabel = payload.FocusLabel,
            className = payload.ClassName,
            supported = payload.Supported,
            supportNote = payload.SupportNote,
            subtitle = payload.Subtitle,
            scale = payload.Scale > 0 ? payload.Scale : 1.0,
            hint,
            cardStats = payload.CardStats,
            tags = payload.Tags,
            hasModel,
            url = modelUrl,
            mtlUrl,
            format = modelFormat,
            hasIcon = iconUrl is not null,
            iconUrl,
        };
        var json = JsonSerializer.Serialize(windowPayload, _jsonOptions);

        Task<ViewportStats>? pending = null;
        if (hasModel)
        {
            _pendingLoad = new TaskCompletionSource<ViewportStats>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending = _pendingLoad.Task;
        }
        else
        {
            _pendingLoad = null;
        }

        await core.ExecuteScriptAsync($"window.onyxViewport.loadItem({json});");
        if (pending is null)
        {
            return null;
        }

        return await pending.WaitAsync(TimeSpan.FromSeconds(60), cancellationToken);
    }

    public async Task<byte[]?> RenderAsync(MeshInfo mesh, int size, CancellationToken cancellationToken)
    {
        await _loadGate.WaitAsync(cancellationToken);
        try
        {
            var stats = await LoadAssetCoreAsync(mesh, cancellationToken);
            if (stats is null)
            {
                return null;
            }

            var core = _webView.CoreWebView2
                ?? throw new InvalidOperationException("WebView2 is not initialized.");
            var result = await core.ExecuteScriptAsync(
                $"window.onyxViewport.captureThumbnail({Math.Clamp(size, 64, 1024)});");
            var dataUrl = JsonSerializer.Deserialize<string?>(result);
            if (string.IsNullOrWhiteSpace(dataUrl))
            {
                return null;
            }

            var comma = dataUrl.IndexOf(',');
            if (comma < 0 || comma == dataUrl.Length - 1)
            {
                return null;
            }

            return Convert.FromBase64String(dataUrl[(comma + 1)..]);
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private async Task<ViewportStats?> LoadAssetCoreAsync(MeshInfo mesh, CancellationToken cancellationToken)
    {
        if (!mesh.Format.CanPreviewInPrototypeViewport())
        {
            return null;
        }

        await InitializeAsync(cancellationToken);
        var core = _webView.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 is not initialized.");

        var assetDirectory = Path.GetDirectoryName(mesh.SourcePath)
            ?? throw new InvalidOperationException("The asset has no directory.");
        PruneImportFolders();
        var importFolder = Path.Combine(
            _runtimeFolder,
            "imports",
            Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(importFolder);
        CopyPreviewFiles(assetDirectory, importFolder);

        var stagedModelPath = Path.Combine(importFolder, Path.GetRelativePath(assetDirectory, mesh.SourcePath));
        if (!File.Exists(stagedModelPath))
        {
            throw new InvalidOperationException("The viewport staging copy of the model is missing.");
        }

        var stagedMtlPath = Path.ChangeExtension(stagedModelPath, ".mtl");
        var payload = new
        {
            name = mesh.FileName,
            url = ToVirtualUrl(stagedModelPath, _runtimeFolder),
            mtlUrl = File.Exists(stagedMtlPath) ? ToVirtualUrl(stagedMtlPath, _runtimeFolder) : null,
            format = mesh.Format.ToShortLabel().ToLowerInvariant(),
            scale = mesh.MetersPerUnit,
        };
        var json = JsonSerializer.Serialize(payload, _jsonOptions);

        _pendingLoad = new TaskCompletionSource<ViewportStats>(TaskCreationOptions.RunContinuationsAsynchronously);
        await core.ExecuteScriptAsync($"window.onyxViewport.loadAsset({json});");
        return await _pendingLoad.Task.WaitAsync(TimeSpan.FromSeconds(45), cancellationToken);
    }

    public async Task SetWireframeAsync(bool value)
    {
        if (_initialized)
        {
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onyxViewport.setWireframe({value.ToString().ToLowerInvariant()});");
        }
    }

    public async Task SetBoundingBoxAsync(bool value)
    {
        if (_initialized)
        {
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onyxViewport.setBoundingBox({value.ToString().ToLowerInvariant()});");
        }
    }

    public async Task SetGridAsync(bool value)
    {
        if (_initialized)
        {
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onyxViewport.setGrid({value.ToString().ToLowerInvariant()});");
        }
    }

    public async Task SetAutoRotateAsync(bool value)
    {
        if (_initialized)
        {
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onyxViewport.setAutoRotate({value.ToString().ToLowerInvariant()});");
        }
    }

    public async Task SetNumberOptionsAsync(bool highlight, string? colorHex)
    {
        if (_initialized)
        {
            var payload = JsonSerializer.Serialize(new { highlight, color = colorHex ?? string.Empty }, _jsonOptions);
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onyxViewport.setNumberOptions({payload});");
        }
    }

    public async Task SetLightingProfileAsync(string profile)
    {
        if (_initialized)
        {
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onyxViewport.setLightingProfile({JsonSerializer.Serialize(profile ?? "Studio")});");
        }
    }

    public async Task SetBackgroundAsync(string value)
    {
        if (_initialized)
        {
            await _webView.CoreWebView2.ExecuteScriptAsync($"window.onyxViewport.setBackground({JsonSerializer.Serialize(value)});");
        }
    }

    public async Task ResetViewAsync()
    {
        if (_initialized)
        {
            await _webView.CoreWebView2.ExecuteScriptAsync("window.onyxViewport.resetView();");
        }
    }

    public void Dispose()
    {
        _loadGate.Dispose();
        if (_webView.CoreWebView2 is { } core)
        {
            core.WebMessageReceived -= OnWebMessageReceived;
            core.NavigationStarting -= OnNavigationStarting;
            core.NewWindowRequested -= OnNewWindowRequested;
            core.DownloadStarting -= OnDownloadStarting;
            core.WebResourceRequested -= OnWebResourceRequested;
            core.WebResourceResponseReceived -= OnWebResourceResponseReceived;
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var message = ViewportProtocol.Parse(e.WebMessageAsJson);
            Diagnostic?.Invoke($"Viewport message: {message.Type}");
            switch (message.Type)
            {
                case "ready":
                    _ready?.TrySetResult(true);
                    break;
                case "loaded":
                    if (message.Stats is not null)
                    {
                        _pendingLoad?.TrySetResult(message.Stats);
                    }
                    else
                    {
                        _pendingLoad?.TrySetException(new InvalidOperationException("The viewport returned no statistics."));
                    }

                    break;
                case "error":
                    Diagnostic?.Invoke($"Viewport error: {message.Message} {message.Details}");
                    var exception = new InvalidOperationException(message.Message ?? "The viewport reported an error.");
                    _ready?.TrySetException(exception);
                    _pendingLoad?.TrySetException(exception);
                    break;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            _pendingLoad?.TrySetException(exception);
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (e.Uri.StartsWith($"https://{ViewportHostName}/", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        e.Cancel = true;
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        e.Cancel = true;
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = e.Request.Uri;
        if (uri.StartsWith($"https://{ViewportHostName}/", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var core = _webView.CoreWebView2;
        if (core is null)
        {
            return;
        }

        var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        using (var writer = new Windows.Storage.Streams.DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(Encoding.UTF8.GetBytes("Blocked local-only viewport request."));
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
        }

        e.Response = core.Environment.CreateWebResourceResponse(
            stream,
            403,
            "Blocked",
            "Content-Type: text/plain");
    }

    private void OnWebResourceResponseReceived(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
    {
        var uri = e.Request.Uri;
        if (uri.StartsWith($"https://{ViewportHostName}/", StringComparison.OrdinalIgnoreCase) &&
            e.Response.StatusCode >= 400)
        {
            Diagnostic?.Invoke($"Viewport HTTP {e.Response.StatusCode}: {uri}");
        }
    }

    private static string ToVirtualUrl(string path, string root)
    {
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        var segments = relative.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString);
        return $"https://{ViewportHostName}/{string.Join('/', segments)}";
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target) || File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(target))
            {
                File.Copy(file, target, overwrite: true);
            }
        }
    }

    private void PruneImportFolders(int keep = 8)
    {
        var imports = Path.Combine(_runtimeFolder, "imports");
        if (!Directory.Exists(imports))
        {
            return;
        }

        try
        {
            foreach (var directory in Directory.GetDirectories(imports)
                         .OrderByDescending(Directory.GetLastWriteTimeUtc)
                         .Skip(keep))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Staging cleanup is best effort and must not block a preview.
        }
    }

    private static void CopyPreviewFiles(string source, string destination)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            if (!PreviewExtensions.Contains(Path.GetExtension(file)))
            {
                continue;
            }

            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
