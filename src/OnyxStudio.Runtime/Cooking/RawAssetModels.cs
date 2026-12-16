using System.Text.Json.Serialization;

namespace OnyxStudio.Runtime.Cooking;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RawAssetKind
{
    Texture,
    Sound,
    Mesh,
    Other,
}

public sealed class RawAssetProperties
{
    // Texture
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string? TextureFormat { get; set; }
    public string? Compression { get; set; }
    public string? Filter { get; set; }
    public string? MipGenSettings { get; set; }
    public string? TextureGroup { get; set; }
    public bool? Srgb { get; set; }
    public int? LodBias { get; set; }
    public bool? NeverStream { get; set; }

    // Sound
    public double? Volume { get; set; }
    public double? Pitch { get; set; }
    public bool? Looping { get; set; }
    public string? SoundCompression { get; set; }
    public bool? Streaming { get; set; }
    public string? LoadingBehavior { get; set; }

    // Mesh
    public double? ImportScale { get; set; }
    public bool? CombineMeshes { get; set; }
    public bool? ImportMaterials { get; set; }
    public string? Collision { get; set; }
    public int? LodCount { get; set; }
    public bool? GenerateLightmapUvs { get; set; }

    public RawAssetProperties Clone() => (RawAssetProperties)MemberwiseClone();

    public static RawAssetProperties DefaultsFor(RawAssetKind kind) => kind switch
    {
        RawAssetKind.Texture => new RawAssetProperties
        {
            TextureFormat = "PNG",
            Compression = "TC_DEFAULT",
            Filter = "TF_DEFAULT",
            MipGenSettings = "TMGS_FROM_TEXTURE_GROUP",
            TextureGroup = "TEXTUREGROUP_WORLD",
            Srgb = true,
            LodBias = 0,
            NeverStream = false,
        },
        RawAssetKind.Sound => new RawAssetProperties
        {
            Volume = 1.0,
            Pitch = 1.0,
            Looping = false,
            SoundCompression = "BinkAudio",
            Streaming = false,
            LoadingBehavior = "LOAD_DEFAULT",
        },
        RawAssetKind.Mesh => new RawAssetProperties
        {
            ImportScale = 1.0,
            CombineMeshes = true,
            ImportMaterials = true,
            Collision = "Default",
            LodCount = 1,
            GenerateLightmapUvs = true,
        },
        _ => new RawAssetProperties(),
    };
}

public sealed class RawAssetDocument
{
    public required string FilePath { get; init; }
    public required RawAssetKind Kind { get; init; }
    public required string AssetName { get; init; }
    public required string ContentPath { get; init; }
    public required string SidecarPath { get; init; }
    public RawAssetProperties Properties { get; set; } = new();
    public string? PreviewPath { get; init; }
    public string FileFormat { get; init; } = string.Empty;
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public bool HasAlpha { get; init; }
    public double DurationSeconds { get; init; }
    public int SampleRate { get; init; }
    public int Channels { get; init; }
    public int BitsPerSample { get; init; }
    public IReadOnlyList<float> Waveform { get; init; } = [];
    public int VertexCount { get; init; }
    public int TriangleCount { get; init; }
    public IReadOnlyList<string> Materials { get; init; } = [];
    public long FileSizeBytes { get; init; }
    public string? BoundsText { get; init; }

    public string KindLabel => Kind.ToString().ToUpperInvariant();
    public string SizeText => Kind == RawAssetKind.Texture && PixelWidth > 0
        ? $"{PixelWidth} x {PixelHeight} {(HasAlpha ? "RGBA" : "RGB")}"
        : Kind == RawAssetKind.Sound
            ? (SampleRate > 0 ? $"{DurationSeconds:0.000} s · {SampleRate} Hz · {Channels} ch · {BitsPerSample}-bit" : "Audio metadata unavailable")
            : Kind == RawAssetKind.Mesh
                ? $"{VertexCount} vertices · {TriangleCount} triangles"
                : $"{FileSizeBytes:N0} bytes";
}

public sealed record RawAssetOpenResult(RawAssetDocument Document, string Message);
