using System.Diagnostics;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Models;
using OnyxStudio.Core.Utilities;
using OnyxStudio.Mesh;
using OnyxStudio.Textures;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Assets;

/// <summary>
/// Imports meshes and textures into the local catalog. Files are hashed first,
/// so an already indexed asset is never analyzed or thumbnailed again.
/// </summary>
public sealed class AssetImportService
{
    public const int ThumbnailSize = 512;

    private readonly AssetCatalog _catalog;
    private readonly ThumbnailStore _thumbnails;
    private readonly IMeshThumbnailRenderer? _meshThumbnails;
    private readonly TextureThumbnailGenerator _textureThumbnails;
    private readonly IMeshImporter _meshes;
    private readonly ITextureService _textures;

    public AssetImportService(
        AssetCatalog catalog,
        ThumbnailStore thumbnails,
        IMeshThumbnailRenderer? meshThumbnails = null,
        IMeshImporter? meshes = null,
        ITextureService? textures = null,
        TextureThumbnailGenerator? textureThumbnails = null)
    {
        _catalog = catalog;
        _thumbnails = thumbnails;
        _meshThumbnails = meshThumbnails;
        _meshes = meshes ?? new CompositeMeshImporter();
        _textures = textures ?? new MagickTextureService();
        _textureThumbnails = textureThumbnails ?? new TextureThumbnailGenerator();
    }

    public async Task<AssetImportSummary> ImportFolderAsync(
        string folder,
        AssetImportOptions options,
        IProgress<AssetImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"Asset folder not found: {folder}");
        }

        if (AssetPathGuard.IsProtected(folder))
        {
            throw new InvalidOperationException(
                "Protected Fortnite installation folders are not indexed. Choose your own project folder.");
        }

        var files = await Task.Run(() => DiscoverFiles(folder, cancellationToken), cancellationToken);
        return await ImportFilesAsync(files, folder, options, progress, cancellationToken);
    }

    public async Task<AssetImportSummary> ImportPathsAsync(
        IEnumerable<string> paths,
        AssetImportOptions options,
        IProgress<AssetImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var requested = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var rejected = requested
            .Where(AssetPathGuard.IsProtected)
            .Select(path => new AssetImportItem(
                path,
                AssetImportItemStatus.Failed,
                null,
                "Protected Fortnite installation paths are not indexed."))
            .ToArray();

        var files = new List<string>();
        foreach (var path in requested.Where(path => !AssetPathGuard.IsProtected(path)))
        {
            if (Directory.Exists(path))
            {
                var discovered = await Task.Run(
                    () => DiscoverFiles(path, cancellationToken),
                    cancellationToken);
                files.AddRange(discovered);
            }
            else if (File.Exists(path) && AssetPathGuard.IsSupported(path))
            {
                files.Add(path);
            }
        }

        var unique = files
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var source = requested.Length == 1 ? requested[0] : "File picker";
        return await ImportFilesAsync(unique, source, options, progress, cancellationToken, rejected);
    }

    public static IReadOnlyList<string> DiscoverFiles(
        string folder,
        CancellationToken cancellationToken = default)
    {
        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(folder));
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();
            if (AssetPathGuard.IsProtected(current))
            {
                continue;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var file in Directory.EnumerateFiles(current))
                {
                    if (!AssetPathGuard.IsSupported(file) || AssetPathGuard.IsProtected(file))
                    {
                        continue;
                    }

                    // DataTables and unrelated .uassets are not items; skip them in folder discovery
                    // so a scan does not report avoidable import errors. Direct file imports still
                    // validate and report a clear error.
                    if (Path.GetExtension(file).Equals(".uasset", StringComparison.OrdinalIgnoreCase) &&
                        !ItemClassifier.IsItemCandidateName(file))
                    {
                        continue;
                    }

                    var attributes = File.GetAttributes(file);
                    if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                    {
                        continue;
                    }

                    files.Add(file);
                }

                foreach (var directory in Directory.EnumerateDirectories(current))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    pending.Push(directory);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A locked or protected subfolder must not stop the import.
            }
        }

        return files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private async Task<AssetImportSummary> ImportFilesAsync(
        IReadOnlyList<string> files,
        string source,
        AssetImportOptions options,
        IProgress<AssetImportProgress>? progress,
        CancellationToken cancellationToken,
        IReadOnlyList<AssetImportItem>? rejected = null)
    {
        var started = Stopwatch.StartNew();
        var items = new List<AssetImportItem>(rejected ?? []);
        var imported = 0;
        var duplicates = 0;
        var failed = rejected?.Count ?? 0;
        var canceled = 0;
        var wasCanceled = false;
        var total = files.Count + (rejected?.Count ?? 0);
        var run = await _catalog.StartImportRunAsync(source, total, cancellationToken);

        try
        {
            for (var index = 0; index < files.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = files[index];
                progress?.Report(new AssetImportProgress(
                    index + (rejected?.Count ?? 0),
                    total,
                    Path.GetFileName(path),
                    "Hashing",
                    total == 0 ? 1 : (double)index / total));

                try
                {
                    var item = await ImportFileAsync(path, options, cancellationToken);
                    items.Add(item);
                    switch (item.Status)
                    {
                        case AssetImportItemStatus.Imported:
                            imported++;
                            break;
                        case AssetImportItemStatus.Duplicate:
                            duplicates++;
                            break;
                        case AssetImportItemStatus.Canceled:
                            canceled++;
                            wasCanceled = true;
                            break;
                        default:
                            failed++;
                            break;
                    }

                    if (wasCanceled)
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    canceled++;
                    wasCanceled = true;
                    items.Add(new AssetImportItem(path, AssetImportItemStatus.Canceled, null, "Canceled by user."));
                    break;
                }
                catch (Exception exception)
                {
                    failed++;
                    items.Add(new AssetImportItem(path, AssetImportItemStatus.Failed, null, exception.Message));
                }
            }
        }
        catch (OperationCanceledException)
        {
            wasCanceled = true;
            canceled++;
        }

        started.Stop();
        var status = wasCanceled ? "canceled" : failed > 0 ? "completed_with_errors" : "completed";
        var message = wasCanceled
            ? "Import canceled by the user."
            : failed > 0
                ? $"{failed} file(s) could not be imported."
                : null;
        await _catalog.FinishImportRunAsync(
            run.Id,
            status,
            imported,
            duplicates,
            failed,
            canceled,
            message,
            CancellationToken.None);

        progress?.Report(new AssetImportProgress(total, total, string.Empty, "Finished", 1));
        return new AssetImportSummary(
            run.Id,
            total,
            imported,
            duplicates,
            failed,
            canceled,
            items,
            started.ElapsedMilliseconds,
            wasCanceled);
    }

    private async Task<AssetImportItem> ImportFileAsync(
        string path,
        AssetImportOptions options,
        CancellationToken cancellationToken)
    {
        var fileInfo = new FileInfo(path);
        if (!fileInfo.Exists)
        {
            return new AssetImportItem(path, AssetImportItemStatus.Failed, null, "File not found.");
        }

        if (fileInfo.Length == 0)
        {
            return new AssetImportItem(path, AssetImportItemStatus.Failed, null, "File is empty.");
        }

        var sha256 = await FileHasher.ComputeSha256Async(path, cancellationToken);
        var existing = await _catalog.FindByHashAsync(sha256, fileInfo.Length, cancellationToken);
        if (existing is not null)
        {
            return new AssetImportItem(
                path,
                AssetImportItemStatus.Duplicate,
                existing.Id,
                $"Already indexed as {existing.FileName}.");
        }

        var kind = AssetPathGuard.KindFor(path);
        var warnings = new List<string>();
        AssetMetadata? metadata = null;
        var status = AssetStatus.Ready;
        string? error = null;
        string? thumbnailPath = null;

        try
        {
            if (kind == AssetKind.Mesh)
            {
                var mesh = await _meshes.ImportAsync(path, cancellationToken);
                metadata = BuildMeshMetadata(mesh);
                warnings.AddRange(mesh.Warnings);
                if (options.GenerateThumbnails && _meshThumbnails is not null)
                {
                    try
                    {
                        var png = await _meshThumbnails.RenderAsync(mesh, ThumbnailSize, cancellationToken);
                        if (png is { Length: > 0 })
                        {
                            thumbnailPath = await _thumbnails.SaveAsync(sha256, png, cancellationToken);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        warnings.Add($"Thumbnail could not be rendered: {exception.Message}");
                    }
                }
            }
            else if (kind == AssetKind.Texture)
            {
                var texture = await _textures.InspectAsync(path, cancellationToken);
                metadata = BuildTextureMetadata(texture);
                if (options.GenerateThumbnails)
                {
                    try
                    {
                        var png = await _textureThumbnails.CreateAsync(path, cancellationToken);
                        thumbnailPath = await _thumbnails.SaveAsync(sha256, png, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        warnings.Add($"Thumbnail could not be rendered: {exception.Message}");
                    }
                }
            }
            else if (kind == AssetKind.Item)
            {
                var item = await Task.Run(
                    () => WeaponAssetReader.ReadSingleForValidation(path),
                    cancellationToken);
                metadata = BuildItemMetadata(item);
                warnings.AddRange(item.Warnings);
                if (options.GenerateThumbnails &&
                    !string.IsNullOrWhiteSpace(item.IconPath) &&
                    item.IconPath!.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(item.IconPath))
                {
                    try
                    {
                        var iconBytes = await File.ReadAllBytesAsync(item.IconPath, cancellationToken);
                        thumbnailPath = await _thumbnails.SaveAsync(sha256, iconBytes, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        warnings.Add($"Item icon could not be stored as thumbnail: {exception.Message}");
                    }
                }
            }
            else
            {
                status = AssetStatus.Invalid;
                error = "Unsupported asset type.";
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            status = AssetStatus.Invalid;
            error = exception.Message;
        }

        if (warnings.Count > 0)
        {
            metadata = (metadata ?? new AssetMetadata()) with { Warnings = warnings.Distinct(StringComparer.Ordinal).ToArray() };
        }

        var record = new AssetRecord(
            Guid.NewGuid().ToString("N"),
            fileInfo.Name,
            fileInfo.FullName,
            fileInfo.Extension.TrimStart('.').ToLowerInvariant(),
            fileInfo.Length,
            sha256,
            DateTimeOffset.UtcNow,
            kind,
            thumbnailPath,
            status,
            options.ProjectId,
            false,
            metadata is null ? null : AssetMetadataJson.Serialize(metadata),
            options.License,
            options.Source ?? fileInfo.DirectoryName,
            error,
            fileInfo.LastWriteTimeUtc);

        var added = await _catalog.AddAsync(record, cancellationToken);
        if (!added)
        {
            var duplicate = await _catalog.FindByHashAsync(sha256, fileInfo.Length, cancellationToken);
            return new AssetImportItem(
                path,
                AssetImportItemStatus.Duplicate,
                duplicate?.Id,
                duplicate is null ? "Already indexed." : $"Already indexed as {duplicate.FileName}.");
        }

        return status == AssetStatus.Ready
            ? new AssetImportItem(path, AssetImportItemStatus.Imported, record.Id, "Imported.")
            : new AssetImportItem(path, AssetImportItemStatus.Failed, record.Id, error ?? "Import failed.");
    }

    private static AssetMetadata BuildMeshMetadata(MeshInfo mesh) =>
        new(
            VertexCount: mesh.VertexCount,
            TriangleCount: mesh.TriangleCount,
            UvChannelCount: mesh.UvChannelCount,
            NormalCount: mesh.NormalCount,
            MaterialCount: mesh.MaterialSlotCount,
            TextureCount: mesh.TextureBindingCount,
            Bounds: mesh.Bounds.ToDisplayString(),
            MetersPerUnit: mesh.MetersPerUnit,
            Materials: mesh.Materials.Select(material => material.Name).ToArray(),
            Textures: mesh.Materials
                .SelectMany(material => material.Textures)
                .Where(texture => texture.Exists)
                .Select(texture => texture.FileName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            Warnings: mesh.Warnings.ToArray());

    private static AssetMetadata BuildTextureMetadata(TextureInfo texture) =>
        new(
            Width: texture.Width,
            Height: texture.Height,
            HasAlpha: texture.HasAlpha,
            HasTransparentPixels: texture.HasTransparentPixels);

    private static AssetMetadata BuildItemMetadata(WeaponRecord item) =>
        new(
            ItemKind: item.ItemKindLabel,
            ClassName: item.ClassName,
            Rarity: item.RarityText,
            ItemId: item.Id,
            GamePath: item.ContentRelativePath,
            DataTable: item.StatTableName,
            DataTableRow: item.StatRowName,
            ItemSupported: item.Supported,
            ModelPath: item.ModelPath,
            IconPath: item.IconPath,
            Warnings: item.Warnings.ToArray());
}
