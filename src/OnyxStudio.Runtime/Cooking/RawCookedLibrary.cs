using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OnyxStudio.Runtime.Cooking;

/// <summary>A cooked raw asset stored in the Onyx raw library, ready to be inserted into an item mod.</summary>
public sealed class RawCookedAsset
{
    public string Id { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public string Kind { get; set; } = "Other";
    public string ContentPath { get; set; } = string.Empty;
    public string ContentRelativeBase { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string LibraryRoot { get; set; } = string.Empty;
    public List<string> Files { get; set; } = [];
    public DateTimeOffset CookedUtc { get; set; }
    public RawAssetProperties? Properties { get; set; }

    [JsonIgnore]
    public string DisplayName => $"{AssetName} · {Kind} · {ContentRelativeBase}";

    [JsonIgnore]
    public bool IsValid => Files.Count > 0 && Files.All(file => File.Exists(Path.Combine(LibraryRoot, file.Replace('/', Path.DirectorySeparatorChar))));
}

public static class RawCookedLibraryStore
{
    public const string LibraryFolderName = "RawAssetLibrary";
    public const string ManifestFileName = "raw-library.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultStagingRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OnyxStudio",
        "cook");

    public static string GetLibraryRoot(string? stagingRoot) => Path.Combine(
        string.IsNullOrWhiteSpace(stagingRoot) ? DefaultStagingRoot : Path.GetFullPath(stagingRoot.Trim().Trim('"')),
        LibraryFolderName);

    public static string GetManifestPath(string? stagingRoot) => Path.Combine(GetLibraryRoot(stagingRoot), ManifestFileName);

    public static IReadOnlyList<RawCookedAsset> Load(string? stagingRoot)
    {
        var manifest = GetManifestPath(stagingRoot);
        if (!File.Exists(manifest))
        {
            return [];
        }

        try
        {
            var dto = JsonSerializer.Deserialize<LibraryDto>(File.ReadAllText(manifest), JsonOptions);
            return dto?.Assets ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Merge(string? stagingRoot, IEnumerable<RawCookedAsset> assets)
    {
        var libraryRoot = GetLibraryRoot(stagingRoot);
        Directory.CreateDirectory(libraryRoot);
        var existing = Load(stagingRoot)
            .GroupBy(asset => asset.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var asset in assets)
        {
            existing[asset.Id] = asset;
        }

        var manifest = GetManifestPath(stagingRoot);
        var dto = new LibraryDto
        {
            Schema = "onyxstudio.raw-cook/1",
            GeneratedUtc = DateTimeOffset.UtcNow,
            Assets = existing.Values.OrderBy(asset => asset.AssetName, StringComparer.OrdinalIgnoreCase).ToList(),
        };
        File.WriteAllText(manifest, JsonSerializer.Serialize(dto, JsonOptions), new UTF8Encoding(false));
        return manifest;
    }

    private sealed class LibraryDto
    {
        public string Schema { get; set; } = "onyxstudio.raw-cook/1";
        public DateTimeOffset GeneratedUtc { get; set; }
        public List<RawCookedAsset> Assets { get; set; } = [];
    }
}
