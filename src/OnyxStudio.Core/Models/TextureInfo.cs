namespace OnyxStudio.Core.Models;

public sealed record TextureInfo(
    string SourcePath,
    string FileName,
    string Format,
    int Width,
    int Height,
    int Depth,
    bool HasAlpha,
    bool HasTransparentPixels,
    long SizeBytes,
    string Sha256,
    string? PreviewPath);

public sealed record TextureResult(
    TextureInfo Source,
    string? ExportedPath,
    string? ExportedSha256,
    IReadOnlyList<string> Warnings)
{
    public bool Exported => !string.IsNullOrWhiteSpace(ExportedPath) && File.Exists(ExportedPath);
}
