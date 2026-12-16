using System.Text;
using System.Text.Json;

namespace OnyxStudio.App.Services;

public sealed record AssetBrowserSmokeResult(
    string Status,
    string CatalogPath,
    int Total,
    int Meshes,
    int Textures,
    int Imported,
    int Duplicates,
    int Failed,
    int Thumbnails,
    int SearchCube,
    int Favorites,
    bool DatabaseReopened,
    long DurationMs,
    string? Error);

public static class AssetBrowserSmokeWriter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task WriteAsync(
        string path,
        AssetBrowserSmokeResult result,
        CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var json = JsonSerializer.Serialize(result, Options);
        await File.WriteAllTextAsync(fullPath, json, new UTF8Encoding(false), cancellationToken);
    }
}
