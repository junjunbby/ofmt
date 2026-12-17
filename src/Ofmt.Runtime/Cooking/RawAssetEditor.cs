using Ofmt.Core;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ImageMagick;

namespace Ofmt.Runtime.Cooking;

/// <summary>
/// Opens raw source assets (textures, sounds, meshes and generic files), reads and writes the
/// OFMT sidecar (&lt;file&gt;.ofmtraw.json) and produces previews. The sidecar carries the Unreal
/// import settings that <see cref="RawAssetCookPipeline"/> hands to the generated UE Python script.
/// All operations work on plain files and need no Unreal Engine installation.
/// </summary>
public sealed class RawAssetEditor
{
    public const string SidecarSuffix = ".ofmtraw.json";
    // Legacy compatibility (docs/LEGACY_COMPATIBILITY.md): existing .onyxraw.json sidecars stay readable.
    public const string LegacySidecarSuffix = ".onyxraw.json";
    public const string SidecarSchema = "ofmt.raw-asset/1";

    private static readonly HashSet<string> TextureExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".tga", ".jpg", ".jpeg", ".bmp", ".dds",
    };

    private static readonly HashSet<string> SoundExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".wav", ".ogg", ".mp3", ".flac",
    };

    private static readonly HashSet<string> MeshExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".fbx", ".obj", ".psk", ".gltf", ".glb",
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _previewDirectory;

    public RawAssetEditor(string? previewDirectory = null)
    {
        _previewDirectory = string.IsNullOrWhiteSpace(previewDirectory)
            ? Path.Combine(OfmtIdentity.LocalDataRoot, "raw_previews")
            : Path.GetFullPath(previewDirectory);
    }

    public static string SidecarPathFor(string filePath) => filePath + SidecarSuffix;

    /// <summary>Finds the current sidecar or the legacy .onyxraw.json sidecar written before the OFMT rename.</summary>
    public static string? FindExistingSidecar(string filePath)
    {
        var current = SidecarPathFor(filePath);
        if (File.Exists(current))
        {
            return current;
        }

        var legacy = filePath + LegacySidecarSuffix;
        return File.Exists(legacy) ? legacy : null;
    }

    public static bool IsSupportedAssetFile(string path)
    {
        if (path.EndsWith(SidecarSuffix, StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(LegacySidecarSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var extension = Path.GetExtension(path);
        return TextureExtensions.Contains(extension) || SoundExtensions.Contains(extension) || MeshExtensions.Contains(extension);
    }

    public static RawAssetKind DetectKind(string path)
    {
        var extension = Path.GetExtension(path);
        if (TextureExtensions.Contains(extension))
        {
            return RawAssetKind.Texture;
        }

        if (SoundExtensions.Contains(extension))
        {
            return RawAssetKind.Sound;
        }

        if (MeshExtensions.Contains(extension))
        {
            return RawAssetKind.Mesh;
        }

        return RawAssetKind.Other;
    }

    public static string? ReadSidecarContentPath(string filePath)
    {
        var sidecar = FindExistingSidecar(filePath);
        if (sidecar is null)
        {
            return null;
        }

        try
        {
            var dto = JsonSerializer.Deserialize<SidecarDto>(File.ReadAllText(sidecar), JsonOptions);
            var contentPath = dto?.ContentPath?.Trim();
            return !string.IsNullOrWhiteSpace(contentPath) && contentPath.StartsWith('/') ? contentPath : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public static string DefaultContentPath(RawAssetKind kind, string assetName) =>
        $"/Game/OFMTCooked/{FolderFor(kind)}/{assetName}";

    public static RawAssetProperties ReadSidecar(string filePath)
    {
        var sidecar = FindExistingSidecar(filePath);
        if (sidecar is null)
        {
            return new RawAssetProperties();
        }

        try
        {
            var dto = JsonSerializer.Deserialize<SidecarDto>(File.ReadAllText(sidecar), JsonOptions);
            return dto?.Properties ?? new RawAssetProperties();
        }
        catch (JsonException)
        {
            return new RawAssetProperties();
        }
    }

    public static void WriteSidecar(RawAssetDocument document)
    {
        var dto = new SidecarDto
        {
            Schema = SidecarSchema,
            AssetName = document.AssetName,
            Kind = document.Kind,
            ContentPath = document.ContentPath,
            Properties = document.Properties,
        };
        var options = new JsonSerializerOptions(JsonOptions) { WriteIndented = true };
        File.WriteAllText(document.SidecarPath, JsonSerializer.Serialize(dto, options), new UTF8Encoding(false));
    }

    public RawAssetDocument Open(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("An asset path is required.", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Raw asset not found: {fullPath}", fullPath);
        }

        var kind = DetectKind(fullPath);
        var hasSidecar = FindExistingSidecar(fullPath) is not null;
        var sidecar = ReadSidecar(fullPath);
        var properties = RawAssetProperties.DefaultsFor(kind);
        Merge(properties, sidecar);
        if (kind == RawAssetKind.Texture && !hasSidecar)
        {
            properties.TextureFormat = NormalizeTextureFormat(null, Path.GetExtension(fullPath));
        }

        var assetName = MakeAssetName(Path.GetFileNameWithoutExtension(fullPath));
        var contentPath = ReadSidecarContentPath(fullPath) ?? DefaultContentPath(kind, assetName);
        var fileInfo = new FileInfo(fullPath);
        var common = new RawAssetDocument
        {
            FilePath = fullPath,
            Kind = kind,
            AssetName = assetName,
            ContentPath = contentPath,
            SidecarPath = SidecarPathFor(fullPath),
            FileSizeBytes = fileInfo.Length,
        };

        return kind switch
        {
            RawAssetKind.Texture => OpenTexture(common, properties),
            RawAssetKind.Sound => OpenSound(common, properties),
            RawAssetKind.Mesh => OpenMesh(common, properties),
            _ => WithProperties(common, properties),
        };
    }

    /// <summary>
    /// Applies property changes (and optionally a replacement file) to the document.
    /// Textures are resized/rewritten through ImageMagick, sounds and meshes copy the replacement
    /// over the source, and the sidecar is saved. Returns the refreshed document.
    /// </summary>
    public RawAssetDocument Save(RawAssetDocument document, RawAssetProperties editedProperties, string? replacementPath = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(editedProperties);

        if (!File.Exists(document.FilePath))
        {
            throw new FileNotFoundException($"Raw asset not found: {document.FilePath}", document.FilePath);
        }

        if (!string.IsNullOrWhiteSpace(replacementPath))
        {
            var replacement = Path.GetFullPath(replacementPath.Trim().Trim('"'));
            if (!File.Exists(replacement))
            {
                throw new FileNotFoundException($"Replacement file not found: {replacement}", replacement);
            }

            if (DetectKind(replacement) != document.Kind)
            {
                throw new InvalidOperationException(
                    $"Replacement '{Path.GetFileName(replacement)}' is not a {document.Kind.ToString().ToLowerInvariant()} file.");
            }
        }

        var properties = editedProperties.Clone();
        var targetPath = document.FilePath;
        string? obsoletePath = null;
        var backupPath = document.FilePath + ".ofmtraw.bak";
        if (document.Kind == RawAssetKind.Texture)
        {
            using var image = new MagickImage(string.IsNullOrWhiteSpace(replacementPath) ? document.FilePath : replacementPath);
            if (properties.Width is > 0 && properties.Height is > 0 &&
                ((int)image.Width != properties.Width.Value || (int)image.Height != properties.Height.Value))
            {
                image.Resize(new MagickGeometry((uint)properties.Width.Value, (uint)properties.Height.Value)
                {
                    IgnoreAspectRatio = true,
                });
            }

            var format = NormalizeTextureFormat(properties.TextureFormat, Path.GetExtension(document.FilePath));
            properties.TextureFormat = format;
            image.Format = format switch
            {
                "TGA" => MagickFormat.Tga,
                "JPG" or "JPEG" => MagickFormat.Jpeg,
                "DDS" => MagickFormat.Dds,
                _ => image.HasAlpha ? MagickFormat.Png32 : MagickFormat.Png24,
            };
            if (format == "DDS")
            {
                image.Settings.SetDefine(MagickFormat.Dds, "compression", "dxt5");
            }

            var extension = format switch
            {
                "TGA" => ".tga",
                "JPG" or "JPEG" => ".jpg",
                "DDS" => ".dds",
                _ => ".png",
            };
            var desiredPath = Path.ChangeExtension(document.FilePath, extension);
            if (File.Exists(document.FilePath) && !File.Exists(backupPath) &&
                (!string.IsNullOrWhiteSpace(replacementPath) || !desiredPath.Equals(document.FilePath, StringComparison.OrdinalIgnoreCase)))
            {
                File.Copy(document.FilePath, backupPath, overwrite: false);
            }

            image.Write(desiredPath);
            properties.Width = (int)image.Width;
            properties.Height = (int)image.Height;
            targetPath = desiredPath;
            if (!desiredPath.Equals(document.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                obsoletePath = document.FilePath;
            }
        }
        else if (!string.IsNullOrWhiteSpace(replacementPath))
        {
            var replacement = Path.GetFullPath(replacementPath.Trim().Trim('"'));
            if (!File.Exists(backupPath))
            {
                File.Copy(document.FilePath, backupPath, overwrite: false);
            }

            targetPath = Path.ChangeExtension(document.FilePath, Path.GetExtension(replacement));
            File.Copy(replacement, targetPath, overwrite: true);
            if (!targetPath.Equals(document.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                obsoletePath = document.FilePath;
            }
        }

        if (obsoletePath is not null)
        {
            foreach (var oldSidecar in new[] { SidecarPathFor(obsoletePath), obsoletePath + LegacySidecarSuffix })
            {
                if (File.Exists(oldSidecar))
                {
                    File.Delete(oldSidecar);
                }
            }

            if (File.Exists(obsoletePath))
            {
                File.Delete(obsoletePath);
            }
        }

        var staged = new RawAssetDocument
        {
            FilePath = targetPath,
            Kind = document.Kind,
            AssetName = document.AssetName,
            ContentPath = document.ContentPath,
            SidecarPath = SidecarPathFor(targetPath),
            FileSizeBytes = new FileInfo(targetPath).Length,
            Properties = properties,
        };
        WriteSidecar(staged);
        var legacySidecar = targetPath + LegacySidecarSuffix;
        if (File.Exists(legacySidecar))
        {
            try
            {
                File.Delete(legacySidecar);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        document.Properties = properties;
        return Open(targetPath);
    }

    private RawAssetDocument OpenTexture(RawAssetDocument common, RawAssetProperties properties)
    {
        using var image = new MagickImage(common.FilePath);
        properties.Width = (int)image.Width;
        properties.Height = (int)image.Height;
        properties.TextureFormat ??= NormalizeTextureFormat(null, Path.GetExtension(common.FilePath));
        var previewPath = GenerateTexturePreview(common.FilePath, image);
        return new RawAssetDocument
        {
            FilePath = common.FilePath,
            Kind = RawAssetKind.Texture,
            AssetName = common.AssetName,
            ContentPath = common.ContentPath,
            SidecarPath = common.SidecarPath,
            Properties = properties,
            PreviewPath = previewPath,
            FileFormat = image.Format.ToString(),
            PixelWidth = (int)image.Width,
            PixelHeight = (int)image.Height,
            HasAlpha = image.HasAlpha,
            FileSizeBytes = common.FileSizeBytes,
        };
    }

    private RawAssetDocument OpenSound(RawAssetDocument common, RawAssetProperties properties)
    {
        if (Path.GetExtension(common.FilePath).Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            var wav = WavReader.Read(common.FilePath);
            return new RawAssetDocument
            {
                FilePath = common.FilePath,
                Kind = RawAssetKind.Sound,
                AssetName = common.AssetName,
                ContentPath = common.ContentPath,
                SidecarPath = common.SidecarPath,
                Properties = properties,
                FileFormat = "WAV",
                DurationSeconds = wav.DurationSeconds,
                SampleRate = wav.SampleRate,
                Channels = wav.Channels,
                BitsPerSample = wav.BitsPerSample,
                Waveform = wav.Waveform,
                FileSizeBytes = common.FileSizeBytes,
            };
        }

        return new RawAssetDocument
        {
            FilePath = common.FilePath,
            Kind = RawAssetKind.Sound,
            AssetName = common.AssetName,
            ContentPath = common.ContentPath,
            SidecarPath = common.SidecarPath,
            Properties = properties,
            FileFormat = Path.GetExtension(common.FilePath).TrimStart('.').ToUpperInvariant(),
            FileSizeBytes = common.FileSizeBytes,
        };
    }

    private static RawAssetDocument OpenMesh(RawAssetDocument common, RawAssetProperties properties)
    {
        var stats = Path.GetExtension(common.FilePath).Equals(".obj", StringComparison.OrdinalIgnoreCase)
            ? ObjStats.Read(common.FilePath)
            : new ObjStats();
        return new RawAssetDocument
        {
            FilePath = common.FilePath,
            Kind = RawAssetKind.Mesh,
            AssetName = common.AssetName,
            ContentPath = common.ContentPath,
            SidecarPath = common.SidecarPath,
            Properties = properties,
            FileFormat = Path.GetExtension(common.FilePath).TrimStart('.').ToUpperInvariant(),
            VertexCount = stats.Vertices,
            TriangleCount = stats.Triangles,
            Materials = stats.Materials,
            BoundsText = stats.BoundsText,
            FileSizeBytes = common.FileSizeBytes,
        };
    }

    private static RawAssetDocument WithProperties(RawAssetDocument common, RawAssetProperties properties) => new()
    {
        FilePath = common.FilePath,
        Kind = common.Kind,
        AssetName = common.AssetName,
        ContentPath = common.ContentPath,
        SidecarPath = common.SidecarPath,
        Properties = properties,
        FileFormat = Path.GetExtension(common.FilePath).TrimStart('.').ToUpperInvariant(),
        FileSizeBytes = common.FileSizeBytes,
    };

    private string GenerateTexturePreview(string sourcePath, MagickImage image)
    {
        Directory.CreateDirectory(_previewDirectory);
        var info = new FileInfo(sourcePath);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{sourcePath}|{info.Length}|{info.LastWriteTimeUtc.Ticks}")))[..16];
        var previewPath = Path.Combine(_previewDirectory, key + ".png");
        using var preview = image.Clone();
        preview.Thumbnail(new MagickGeometry(512, 512) { IgnoreAspectRatio = false });
        preview.Format = MagickFormat.Png32;
        preview.Write(previewPath);
        return previewPath;
    }

    private static string NormalizeTextureFormat(string? requested, string currentExtension)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested.Trim().TrimStart('.').ToUpperInvariant() switch
            {
                "PNG" => "PNG",
                "TGA" => "TGA",
                "JPG" or "JPEG" => "JPG",
                "DDS" => "DDS",
                var other => other,
            };
        }

        return currentExtension.TrimStart('.').ToUpperInvariant() switch
        {
            "TGA" => "TGA",
            "JPG" or "JPEG" => "JPG",
            "DDS" => "DDS",
            _ => "PNG",
        };
    }

    public static string FolderFor(RawAssetKind kind) => kind switch
    {
        RawAssetKind.Texture => "Textures",
        RawAssetKind.Sound => "Sounds",
        RawAssetKind.Mesh => "Meshes",
        _ => "Other",
    };

    public static string MakeAssetName(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
        }

        var clean = builder.ToString().Trim('_');
        if (clean.Length == 0)
        {
            clean = "RawAsset";
        }

        return char.IsDigit(clean[0]) ? "A_" + clean : clean;
    }

    private static void Merge(RawAssetProperties target, RawAssetProperties source)
    {
        foreach (var property in typeof(RawAssetProperties).GetProperties())
        {
            if (!property.CanRead || !property.CanWrite)
            {
                continue;
            }

            var value = property.GetValue(source);
            if (value is not null)
            {
                property.SetValue(target, value);
            }
        }
    }

    private sealed class SidecarDto
    {
        public string Schema { get; set; } = SidecarSchema;
        public string AssetName { get; set; } = string.Empty;
        public RawAssetKind Kind { get; set; }
        public string ContentPath { get; set; } = string.Empty;
        public RawAssetProperties? Properties { get; set; }
    }
}

public sealed record WavInfo(double DurationSeconds, int SampleRate, int Channels, int BitsPerSample, IReadOnlyList<float> Waveform);

/// <summary>Small dependency-free RIFF/WAVE reader for duration, format and waveform peaks.</summary>
public static class WavReader
{
    public static WavInfo Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 12 || !Tag(bytes, 0, "RIFF") || !Tag(bytes, 8, "WAVE"))
        {
            throw new InvalidDataException($"Not a RIFF/WAVE file: {Path.GetFileName(path)}");
        }

        int formatTag = 1, channels = 0, sampleRate = 0, bitsPerSample = 0, blockAlign = 0;
        var dataOffset = -1;
        var dataLength = 0;
        var position = 12;
        while (position + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes, position, 4);
            var size = BitConverter.ToInt32(bytes, position + 4);
            var body = position + 8;
            if (size < 0 || body + size > bytes.Length)
            {
                size = Math.Max(0, bytes.Length - body);
            }

            if (id == "fmt " && size >= 16)
            {
                formatTag = BitConverter.ToInt16(bytes, body);
                channels = BitConverter.ToInt16(bytes, body + 2);
                sampleRate = BitConverter.ToInt32(bytes, body + 4);
                blockAlign = BitConverter.ToInt16(bytes, body + 12);
                bitsPerSample = BitConverter.ToInt16(bytes, body + 14);
                if (formatTag == 0xFFFE && size >= 40)
                {
                    formatTag = BitConverter.ToInt16(bytes, body + 24);
                }
            }
            else if (id == "data")
            {
                dataOffset = body;
                dataLength = size;
                break;
            }

            position = body + size + (size % 2);
        }

        if (dataOffset < 0 || channels <= 0 || sampleRate <= 0 || bitsPerSample <= 0 || blockAlign <= 0)
        {
            throw new InvalidDataException($"WAV file has no readable fmt/data chunk: {Path.GetFileName(path)}");
        }

        var bytesPerSample = bitsPerSample / 8;
        var frameCount = dataLength / blockAlign;
        var duration = (double)frameCount / sampleRate;
        // Waveform overview: use the first channel only, like most audio editors' mono overview.
        var peaks = ComputePeaks(bytes, dataOffset, dataLength, bytesPerSample, channels, formatTag, 128);
        return new WavInfo(duration, sampleRate, channels, bitsPerSample, peaks);
    }

    private static IReadOnlyList<float> ComputePeaks(
        byte[] bytes, int offset, int length, int bytesPerSample, int channels, int formatTag, int buckets)
    {
        var frameSize = bytesPerSample * channels;
        var frames = frameSize > 0 ? length / frameSize : 0;
        var peaks = new float[buckets];
        if (frames == 0)
        {
            return peaks;
        }

        var framesPerBucket = Math.Max(1, frames / buckets);
        for (var frame = 0; frame < frames; frame++)
        {
            var frameOffset = offset + frame * frameSize;
            var sample = Math.Abs(ReadSample(bytes, frameOffset, bytesPerSample, formatTag));
            var bucket = Math.Min(buckets - 1, frame / framesPerBucket);
            if (sample > peaks[bucket])
            {
                peaks[bucket] = sample;
            }
        }

        return peaks;
    }

    private static float ReadSample(byte[] bytes, int offset, int bytesPerSample, int formatTag)
    {
        if (formatTag == 3 && bytesPerSample == 4)
        {
            return Math.Clamp(BitConverter.ToSingle(bytes, offset), -1f, 1f);
        }

        return bytesPerSample switch
        {
            1 => (bytes[offset] - 128) / 128f,
            2 => BitConverter.ToInt16(bytes, offset) / 32768f,
            3 => ((bytes[offset] | (bytes[offset + 1] << 8) | ((sbyte)bytes[offset + 2] << 16)) / 8388608f),
            4 => BitConverter.ToInt32(bytes, offset) / 2147483648f,
            _ => 0f,
        };
    }

    private static bool Tag(byte[] bytes, int offset, string tag) =>
        offset + 4 <= bytes.Length && bytes[offset] == tag[0] && bytes[offset + 1] == tag[1] &&
        bytes[offset + 2] == tag[2] && bytes[offset + 3] == tag[3];
}

internal sealed class ObjStats
{
    public int Vertices { get; private set; }
    public int Triangles { get; private set; }
    public IReadOnlyList<string> Materials { get; private set; } = [];
    public string? BoundsText { get; private set; }

    public static ObjStats Read(string path)
    {
        var stats = new ObjStats();
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        var materials = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawLine in File.ReadLines(path))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("v ", StringComparison.Ordinal))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 4 &&
                    double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) &&
                    double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) &&
                    double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var z))
                {
                    stats.Vertices++;
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                    minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
                }
            }
            else if (line.StartsWith("f ", StringComparison.Ordinal))
            {
                var corners = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length - 1;
                if (corners >= 3)
                {
                    stats.Triangles += corners - 2;
                }
            }
            else if (line.StartsWith("usemtl ", StringComparison.Ordinal))
            {
                var name = line["usemtl ".Length..].Trim();
                if (name.Length > 0)
                {
                    materials.Add(name);
                }
            }
        }

        stats.Materials = materials.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();
        if (stats.Vertices > 0)
        {
            stats.BoundsText = $"X {minX:0.###}..{maxX:0.###}  Y {minY:0.###}..{maxY:0.###}  Z {minZ:0.###}..{maxZ:0.###}";
        }

        return stats;
    }
}
