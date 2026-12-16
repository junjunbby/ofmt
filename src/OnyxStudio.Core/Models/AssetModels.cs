using System.Text.Json;
using System.Text.Json.Serialization;

namespace OnyxStudio.Core.Models;

public enum AssetKind
{
    Unknown = 0,
    Mesh = 1,
    Texture = 2,
    Item = 3,
}

public enum AssetStatus
{
    Ready = 0,
    Missing = 1,
    Invalid = 2,
    Importing = 3,
    Canceled = 4,
}

public enum AssetSort
{
    Name = 0,
    Size = 1,
    Imported = 2,
}

public enum AssetImportItemStatus
{
    Imported = 0,
    Duplicate = 1,
    Failed = 2,
    Canceled = 3,
}

public sealed record AssetRecord(
    string Id,
    string FileName,
    string OriginalPath,
    string Format,
    long SizeBytes,
    string Sha256,
    DateTimeOffset ImportedUtc,
    AssetKind Kind,
    string? ThumbnailPath,
    AssetStatus Status,
    string? ProjectId,
    bool Favorite,
    string? MetadataJson,
    string? License,
    string? Source,
    string? Error,
    DateTimeOffset? ModifiedUtc)
{
    public string Extension => Path.GetExtension(FileName).TrimStart('.').ToLowerInvariant();
}

public sealed record AssetQuery
{
    public string? Search { get; init; }

    public AssetKind? Kind { get; init; }

    public string? Format { get; init; }

    public string? ProjectId { get; init; }

    public string? PathPrefix { get; init; }

    public bool FavoritesOnly { get; init; }

    public bool RecentOnly { get; init; }

    public AssetSort Sort { get; init; } = AssetSort.Imported;

    public bool Descending { get; init; } = true;

    public int Offset { get; init; }

    public int Limit { get; init; } = 200;
}

public sealed record AssetPage(IReadOnlyList<AssetRecord> Items, int Total);

public sealed record ProjectRecord(
    string Id,
    string Name,
    string Path,
    DateTimeOffset CreatedUtc,
    DateTimeOffset LastOpenedUtc);

public sealed record ProjectRoot(
    string Id,
    string ProjectId,
    string Path,
    DateTimeOffset AddedUtc);

public sealed record ImportRun(
    string Id,
    DateTimeOffset StartedUtc,
    DateTimeOffset? FinishedUtc,
    string Status,
    int Total,
    int Imported,
    int Duplicates,
    int Failed,
    int Canceled,
    string? Source,
    string? Message);

public sealed record AssetMetadata(
    int? VertexCount = null,
    int? TriangleCount = null,
    int? UvChannelCount = null,
    int? NormalCount = null,
    int? MaterialCount = null,
    int? TextureCount = null,
    string? Bounds = null,
    double? MetersPerUnit = null,
    int? Width = null,
    int? Height = null,
    bool? HasAlpha = null,
    bool? HasTransparentPixels = null,
    string[]? Materials = null,
    string[]? Textures = null,
    string? ItemKind = null,
    string? ClassName = null,
    string? Rarity = null,
    string? ItemId = null,
    string? GamePath = null,
    string? DataTable = null,
    string? DataTableRow = null,
    bool? ItemSupported = null,
    string? ModelPath = null,
    string? IconPath = null,
    string[]? Warnings = null)
{
    public bool IsMesh => VertexCount.HasValue || TriangleCount.HasValue;

    public bool IsTexture => Width.HasValue || Height.HasValue;

    public bool IsItem => !string.IsNullOrWhiteSpace(ItemKind);
}

public sealed record AssetImportOptions(
    string? ProjectId = null,
    string? License = null,
    string? Source = null,
    bool GenerateThumbnails = true);

public sealed record AssetImportProgress(
    int Completed,
    int Total,
    string FileName,
    string Stage,
    double? Fraction = null);

public sealed record AssetImportItem(
    string Path,
    AssetImportItemStatus Status,
    string? AssetId,
    string Message);

public sealed record AssetImportSummary(
    string RunId,
    int Total,
    int Imported,
    int Duplicates,
    int Failed,
    int Canceled,
    IReadOnlyList<AssetImportItem> Items,
    long DurationMs,
    bool WasCanceled);

public static class AssetMetadataJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(AssetMetadata metadata) =>
        JsonSerializer.Serialize(metadata, Options);

    public static AssetMetadata? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AssetMetadata>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
