using ImageMagick;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Runtime.Cooking;

/// <summary>
/// Texture editor for raw textures: PNG/TGA/JPG/BMP/DDS in and out, with an optional
/// DirectX ↔ OpenGL normal-map green-channel flip (negates the green channel).
/// </summary>
public static class TextureEditorService
{
    private static readonly HashSet<string> InputExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".tga", ".jpg", ".jpeg", ".bmp", ".dds",
    };

    public static TextureEditResult Convert(
        string inputPath,
        string outputPath,
        bool normalFlip = false,
        bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new ArgumentException("Choose an input texture (PNG, TGA, JPG, BMP or DDS).", nameof(inputPath));
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Choose an output texture path (.png, .tga, .jpg, .bmp or .dds).", nameof(outputPath));
        }

        var input = Path.GetFullPath(inputPath.Trim().Trim('"'));
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Texture file not found: {input}", input);
        }

        if (!InputExtensions.Contains(Path.GetExtension(input)))
        {
            throw new InvalidOperationException($"Unsupported texture input '{Path.GetExtension(input)}'. Supported: PNG, TGA, JPG, BMP, DDS.");
        }

        var output = Path.GetFullPath(outputPath.Trim().Trim('"'));
        var extension = Path.GetExtension(output).ToLowerInvariant();
        if (extension.Length == 0)
        {
            throw new InvalidOperationException("Output path needs an extension: .png, .tga, .jpg, .bmp or .dds.");
        }

        if (!InputExtensions.Contains(extension))
        {
            throw new InvalidOperationException($"Unsupported texture output '{extension}'. Supported: .png, .tga, .jpg, .bmp, .dds.");
        }

        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (output.Equals(input, pathComparison) && !overwrite)
        {
            throw new InvalidOperationException("Refusing to overwrite the source texture. Choose a new output path or enable overwrite.");
        }

        if (File.Exists(output) && !overwrite)
        {
            throw new IOException($"Output already exists: {output}. Choose a new path or enable overwrite.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var temp = output + $".onyx-{Guid.NewGuid():N}.tmp{extension}";
        try
        {
            using var image = new MagickImage(input);
            if (normalFlip)
            {
                image.Negate(Channels.Green);
            }

            var format = extension switch
            {
                ".dds" => MagickFormat.Dds,
                ".tga" => MagickFormat.Tga,
                ".jpg" or ".jpeg" => MagickFormat.Jpeg,
                ".bmp" => MagickFormat.Bmp,
                _ => image.HasAlpha ? MagickFormat.Png32 : MagickFormat.Png24,
            };
            image.Format = format;
            if (extension == ".dds")
            {
                image.Settings.SetDefine(MagickFormat.Dds, "compression", "dxt5");
            }

            image.Write(temp);
            using (var verify = new MagickImage(temp))
            {
                if (verify.Width != image.Width || verify.Height != image.Height)
                {
                    throw new InvalidDataException($"Texture read-back size differs ({verify.Width}x{verify.Height} vs {image.Width}x{image.Height}).");
                }
            }

            File.Move(temp, output, overwrite: true);
            var label = extension.TrimStart('.').ToUpperInvariant();
            var flipText = normalFlip ? " · normal green channel flipped (DirectX ↔ OpenGL)" : string.Empty;
            return new TextureEditResult(input, output, label, (int)image.Width, (int)image.Height, normalFlip,
                $"Texture saved: {Path.GetFileName(output)} ({image.Width}x{image.Height}, {label}{flipText}).");
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException($"Texture conversion failed for '{Path.GetFileName(input)}': {exception.Message}", exception);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Temp cleanup is best effort.
                }
            }
        }
    }

    public static TextureEditResult ConvertToDds(string inputPath, string outputPath, bool normalFlip = false, bool overwrite = false) =>
        Convert(inputPath, outputPath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) ? outputPath : outputPath + ".dds", normalFlip, overwrite);

    public static TextureEditResult ConvertToPng(string inputPath, string outputPath, bool normalFlip = false, bool overwrite = false) =>
        Convert(inputPath, outputPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? outputPath : outputPath + ".png", normalFlip, overwrite);

    public static string Inspect(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Choose a texture file to inspect.", nameof(path));
        }

        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Texture file not found: {full}", full);
        }

        try
        {
            using var image = new MagickImage(full);
            return $"{Path.GetFileName(full)}: {image.Width}x{image.Height}, {image.Format}, depth {image.Depth}, alpha {(image.HasAlpha ? "yes" : "no")}.";
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException($"Texture '{Path.GetFileName(full)}' could not be read: {exception.Message}", exception);
        }
    }
}
