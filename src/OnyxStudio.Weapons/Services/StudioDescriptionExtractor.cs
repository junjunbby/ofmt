using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public sealed record StudioDescriptionExtractionResult(
    string SourcePath,
    int AssetsScanned,
    IReadOnlyList<string> Fields,
    IReadOnlyDictionary<string, string> Items,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Reads real exported 14.60 assets and extracts what they actually contain: item description
/// texts (Description / ShortDescription) and the field names used by the assets. The result is
/// written as descriptions.json, which <see cref="StudioDescriptions"/> uses before its curated
/// English fallback. Cooked assets do not carry editor tooltips, so field explanations stay curated.
/// </summary>
public static class StudioDescriptionExtractor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static StudioDescriptionExtractionResult Extract(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Choose an exported asset file or folder to read descriptions from.", nameof(sourcePath));
        }

        var full = Path.GetFullPath(sourcePath.Trim().Trim('"'));
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            throw new FileNotFoundException($"Asset path not found: {full}", full);
        }

        var scan = new WeaponAssetReader().Scan(full, new ItemScanOptions
        {
            ResolveNearbyDataTables = true,
            UseCache = false,
        });

        var fields = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in scan.Items)
        {
            foreach (var property in item.Properties)
            {
                if (!string.IsNullOrWhiteSpace(property.RawName))
                {
                    fields.Add(property.RawName.Trim());
                }
            }

            var description = FirstNonEmpty(item.Description, item.ShortDescription);
            if (description is not null)
            {
                items[item.Id] = description;
            }
        }

        var warnings = scan.Issues.Select(issue => $"{Path.GetFileName(issue.Path)}: {issue.Message}")
            .Concat(scan.Warnings)
            .ToList();
        return new StudioDescriptionExtractionResult(full, scan.Items.Count, fields.ToList(), items, warnings);
    }

    /// <summary>Writes or merges the extracted catalog. Existing custom overrides are kept.</summary>
    public static string WriteCatalog(string outputPath, StudioDescriptionExtractionResult result, bool mergeExisting = true)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Choose an output path for descriptions.json.", nameof(outputPath));
        }

        var full = Path.GetFullPath(outputPath.Trim().Trim('"'));
        var catalog = mergeExisting && File.Exists(full) ? ReadCatalog(full) : new DescriptionCatalogDocument();
        catalog.Schema = "onyxstudio.descriptions/1";
        catalog.GeneratedUtc = DateTimeOffset.UtcNow;
        catalog.Source = result.SourcePath;
        catalog.Properties ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        catalog.Types ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        catalog.Concepts ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        catalog.Headers ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        catalog.Items ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        catalog.Fields ??= [];

        foreach (var item in result.Items)
        {
            catalog.Items[item.Key] = item.Value;
        }

        var fields = new SortedSet<string>(catalog.Fields, StringComparer.OrdinalIgnoreCase);
        foreach (var field in result.Fields)
        {
            fields.Add(field);
        }

        catalog.Fields = fields.ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, JsonSerializer.Serialize(catalog, JsonOptions), new UTF8Encoding(false));
        return full;
    }

    /// <summary>Writes the catalog to the global Onyx Studio folder and activates it immediately.</summary>
    public static string Install(StudioDescriptionExtractionResult result, string? outputPath = null)
    {
        var target = string.IsNullOrWhiteSpace(outputPath) ? StudioDescriptions.DefaultOverridesPath : outputPath;
        var written = WriteCatalog(target, result, mergeExisting: true);
        StudioDescriptions.ReloadOverrides(written);
        return written;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();

    private static DescriptionCatalogDocument ReadCatalog(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<DescriptionCatalogDocument>(File.ReadAllText(path), JsonOptions)
                ?? new DescriptionCatalogDocument();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new DescriptionCatalogDocument();
        }
    }

    private sealed class DescriptionCatalogDocument
    {
        public string? Schema { get; set; }
        public DateTimeOffset GeneratedUtc { get; set; }
        public string? Source { get; set; }
        public Dictionary<string, string>? Properties { get; set; }
        public Dictionary<string, string>? Types { get; set; }
        public Dictionary<string, string>? Concepts { get; set; }
        public Dictionary<string, string>? Headers { get; set; }
        public Dictionary<string, string>? Items { get; set; }
        public List<string>? Fields { get; set; }
    }
}
