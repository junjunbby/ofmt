using Ofmt.Weapons.Services;

namespace Ofmt.Runtime.Cooking;

public sealed record RawImportIntakeResult(
    string FilePath,
    string SidecarPath,
    string AssetName,
    RawAssetKind Kind,
    string ContentPath,
    long SizeBytes)
{
    public string FileName => Path.GetFileName(FilePath);
}

/// <summary>
/// Copies a locally exported raw source asset (mesh, texture, sound) straight from an item
/// property into the Raw Assets folder, writes its OFMT sidecar with the referenced game
/// content path and makes it available to the Raw Assets tab and the cook pipeline.
/// </summary>
public static class RawImportIntakeService
{
    public static RawImportIntakeResult Import(
        string sourcePath,
        string rawAssetsFolder,
        string? targetContentPath = null,
        string? targetAssetName = null)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("A source raw asset path is required.", nameof(sourcePath));
        }

        if (string.IsNullOrWhiteSpace(rawAssetsFolder))
        {
            throw new ArgumentException("A raw assets folder is required.", nameof(rawAssetsFolder));
        }

        var source = Path.GetFullPath(sourcePath.Trim().Trim('"'));
        if (!File.Exists(source))
        {
            throw new FileNotFoundException($"Raw source file not found: {source}", source);
        }

        if (!RawAssetEditor.IsSupportedAssetFile(source))
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(source)}' is not a supported raw asset. Supported: textures (.png/.tga/.jpg/.bmp/.dds), sounds (.wav/.ogg/.mp3/.flac), meshes (.fbx/.obj/.psk/.gltf/.glb).");
        }

        var kind = RawAssetEditor.DetectKind(source);
        if (kind == RawAssetKind.Other)
        {
            throw new InvalidOperationException($"Could not detect the raw asset kind of '{Path.GetFileName(source)}'.");
        }

        var reference = string.IsNullOrWhiteSpace(targetContentPath) ? null : RawAssetReference.Parse(targetContentPath, string.Empty);
        var rawAssetName = !string.IsNullOrWhiteSpace(targetAssetName)
            ? targetAssetName!.Trim()
            : reference?.AssetName ?? Path.GetFileNameWithoutExtension(source);
        var assetName = RawAssetEditor.MakeAssetName(rawAssetName);
        var contentPath = reference?.PackagePath
            ?? (string.IsNullOrWhiteSpace(targetContentPath) ? RawAssetEditor.DefaultContentPath(kind, assetName) : targetContentPath!.Trim());
        if (!contentPath.StartsWith('/'))
        {
            contentPath = RawAssetEditor.DefaultContentPath(kind, assetName);
        }

        var folder = Path.GetFullPath(rawAssetsFolder.Trim().Trim('"'));
        Directory.CreateDirectory(folder);
        var extension = Path.GetExtension(source).ToLowerInvariant();
        var destination = Path.Combine(folder, assetName + extension);
        if (!string.Equals(source, Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(source, destination, overwrite: true);
        }

        var properties = RawAssetProperties.DefaultsFor(kind);
        if (kind == RawAssetKind.Texture)
        {
            properties.TextureFormat = extension.TrimStart('.').ToUpperInvariant();
        }

        var document = new RawAssetDocument
        {
            FilePath = destination,
            Kind = kind,
            AssetName = assetName,
            ContentPath = contentPath,
            SidecarPath = RawAssetEditor.SidecarPathFor(destination),
            Properties = properties,
            FileFormat = extension.TrimStart('.').ToLowerInvariant(),
            FileSizeBytes = new FileInfo(destination).Length,
        };
        RawAssetEditor.WriteSidecar(document);

        return new RawImportIntakeResult(
            destination,
            document.SidecarPath,
            assetName,
            kind,
            contentPath,
            document.FileSizeBytes);
    }
}
