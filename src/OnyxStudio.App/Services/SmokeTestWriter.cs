using System.Text;
using System.Text.Json;

namespace OnyxStudio.App.Services;

public sealed record SmokeTestResult(
    string Status,
    string Asset,
    int? Vertices,
    int? Triangles,
    int? ViewportVertices,
    int? ViewportTriangles,
    int? Materials,
    int? Textures,
    bool ViewportLoaded,
    bool FbxCreated,
    string? FbxPath,
    string? ReportStatus,
    string? UnrealStatus,
    string? ReportPath,
    string? Error);

public static class SmokeTestWriter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task WriteAsync(string path, SmokeTestResult result, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var json = JsonSerializer.Serialize(result, Options);
        await File.WriteAllTextAsync(fullPath, json, new UTF8Encoding(false), cancellationToken);
    }
}
