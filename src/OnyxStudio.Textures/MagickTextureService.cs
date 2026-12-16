using System.Globalization;
using ImageMagick;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Exceptions;
using OnyxStudio.Core.Models;
using OnyxStudio.Core.Utilities;

namespace OnyxStudio.Textures;

public sealed class MagickTextureService : ITextureService
{
    private const int MaxTransparencyScanPixels = 16_000_000;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".tga",
        ".jpg",
        ".jpeg",
    };

    public bool Supports(string path) => SupportedExtensions.Contains(Path.GetExtension(path));

    public Task<TextureInfo> InspectAsync(string path, CancellationToken cancellationToken)
    {
        return Task.Run(() => InspectCore(path, cancellationToken), cancellationToken);
    }

    public Task<TextureResult> ExportPngAsync(
        string sourcePath,
        string outputDirectory,
        string previewDirectory,
        CancellationToken cancellationToken)
    {
        return Task.Run(
            () => ExportPngCore(sourcePath, outputDirectory, previewDirectory, cancellationToken),
            cancellationToken);
    }

    private static TextureInfo InspectCore(string path, CancellationToken cancellationToken)
    {
        var fullPath = ValidatePath(path);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var image = new MagickImage(fullPath);
            var hasTransparentPixels = HasTransparentPixels(image);
            var hash = FileHasher.ComputeSha256Async(fullPath, cancellationToken)
                .GetAwaiter()
                .GetResult();
            var fileInfo = new FileInfo(fullPath);

            return new TextureInfo(
                fullPath,
                fileInfo.Name,
                image.Format.ToString(),
                (int)image.Width,
                (int)image.Height,
                (int)image.Depth,
                image.HasAlpha,
                hasTransparentPixels,
                fileInfo.Length,
                hash,
                null);
        }
        catch (Exception exception) when (exception is MagickException or IOException or UnauthorizedAccessException)
        {
            throw new TextureProcessingException(
                "texture.inspect",
                $"Could not read texture {Path.GetFileName(path)}.",
                exception.Message,
                exception);
        }
    }

    private static TextureResult ExportPngCore(
        string sourcePath,
        string outputDirectory,
        string previewDirectory,
        CancellationToken cancellationToken)
    {
        var fullPath = ValidatePath(sourcePath);
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(outputDirectory);
        Directory.CreateDirectory(previewDirectory);

        try
        {
            using var image = new MagickImage(fullPath);
            var hash = FileHasher.ComputeSha256Async(fullPath, cancellationToken)
                .GetAwaiter()
                .GetResult();
            var warnings = new List<string>();
            var sourceFormat = image.Format.ToString();
            var sourceHasAlpha = image.HasAlpha;
            var sourceTransparency = HasTransparentPixels(image);
            var sourceWidth = (int)image.Width;
            var sourceHeight = (int)image.Height;
            var sourceDepth = (int)image.Depth;

            var safeName = MakeSafeName(Path.GetFileNameWithoutExtension(fullPath));
            var outputName = $"{safeName}_{hash[..8]}.png";
            var outputPath = Path.Combine(outputDirectory, outputName);

            image.Format = image.HasAlpha ? MagickFormat.Png32 : MagickFormat.Png24;
            image.Write(outputPath);

            var previewName = $"{safeName}_{hash[..8]}_preview.png";
            var previewPath = Path.Combine(previewDirectory, previewName);
            using (var preview = image.Clone())
            {
                preview.Resize(new MagickGeometry(256, 256) { IgnoreAspectRatio = false });
                preview.Format = MagickFormat.Png32;
                preview.Write(previewPath);
            }

            if (sourceFormat.Equals("Jpeg", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add("JPG has no alpha channel; the PNG export uses the decoded image data.");
            }

            var exportedHash = FileHasher.ComputeSha256Async(outputPath, cancellationToken)
                .GetAwaiter()
                .GetResult();
            var sourceInfo = new TextureInfo(
                fullPath,
                Path.GetFileName(fullPath),
                sourceFormat,
                sourceWidth,
                sourceHeight,
                sourceDepth,
                sourceHasAlpha,
                sourceTransparency,
                new FileInfo(fullPath).Length,
                hash,
                previewPath);

            return new TextureResult(sourceInfo, outputPath, exportedHash, warnings);
        }
        catch (Exception exception) when (exception is MagickException or IOException or UnauthorizedAccessException)
        {
            throw new TextureProcessingException(
                "texture.export",
                $"Could not export texture {Path.GetFileName(sourcePath)}.",
                exception.Message,
                exception);
        }
    }

    private static string ValidatePath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new TextureProcessingException(
                "texture.file_missing",
                $"Texture file not found: {fullPath}");
        }

        if (!SupportedExtensions.Contains(Path.GetExtension(fullPath)))
        {
            throw new TextureProcessingException(
                "texture.unsupported",
                $"Unsupported texture format: {Path.GetExtension(fullPath)}");
        }

        return fullPath;
    }

    private static bool HasTransparentPixels(MagickImage image)
    {
        if (!image.HasAlpha)
        {
            return false;
        }

        var pixelCount = checked((long)image.Width * image.Height);
        if (pixelCount > MaxTransparencyScanPixels)
        {
            // Conservative result for very large textures: the alpha channel
            // exists, but a full scan would need hundreds of MB.
            return true;
        }

        var bytes = image.GetPixels().ToByteArray(PixelMapping.RGBA);
        if (bytes is null || bytes.Length < 4)
        {
            return true;
        }

        for (var index = 3; index < bytes.Length; index += 4)
        {
            if (bytes[index] < byte.MaxValue)
            {
                return true;
            }
        }

        return false;
    }

    private static string MakeSafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(character => invalid.Contains(character) ? '_' : character).ToArray();
        var safe = new string(chars).Trim();
        return string.IsNullOrWhiteSpace(safe) ? "texture" : safe;
    }
}
