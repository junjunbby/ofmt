namespace OnyxStudio.Core.Models;

public sealed record PipelineRequest(
    string AssetPath,
    string? OutputDirectory = null,
    string? BlenderPath = null,
    double FbxScale = 1.0,
    bool ExportTextures = true,
    TimeSpan? BlenderTimeout = null);

public sealed record PipelineProgress(
    int Step,
    int TotalSteps,
    string Stage,
    string Message,
    double? Fraction = null);

public sealed record PipelineWarning(string Code, string Message);

public sealed record PipelineError(string Code, string Message, string? Details = null);

public enum PipelineStatus
{
    Success,
    CompletedWithWarnings,
    Failed,
    Canceled,
}

public sealed record EnvironmentInfo(
    string OperatingSystem,
    string Architecture,
    string DotNetVersion,
    string AppVersion,
    string? WebView2Version);

public sealed record PrototypeAnalysis(
    string AnalysisId,
    PipelineRequest Request,
    string OutputDirectory,
    DateTimeOffset StartedUtc,
    long DurationMs,
    MeshInfo? Mesh,
    IReadOnlyList<TextureResult> Textures,
    UnrealAvailability Unreal,
    EnvironmentInfo Environment,
    IReadOnlyList<PipelineWarning> Warnings,
    IReadOnlyList<PipelineError> Errors,
    bool Success);

public sealed record PipelineReport(
    string SchemaVersion,
    string ReportId,
    DateTimeOffset StartedUtc,
    DateTimeOffset FinishedUtc,
    long DurationMs,
    PipelineRequest Request,
    string OutputDirectory,
    MeshInfo? Mesh,
    IReadOnlyList<TextureResult> Textures,
    FbxExportResult? Fbx,
    UnrealAvailability Unreal,
    EnvironmentInfo Environment,
    IReadOnlyList<PipelineWarning> Warnings,
    IReadOnlyList<PipelineError> Errors,
    PipelineStatus Status,
    string? ManifestPath,
    string? ReportPath);

public sealed record TextureManifestEntry(
    string SourcePath,
    string SourceSha256,
    string? ExportedPath,
    string? ExportedSha256,
    int Width,
    int Height,
    bool HasAlpha,
    bool HasTransparentPixels);

public sealed record FbxManifestEntry(
    string Path,
    string Sha256,
    long SizeBytes,
    int? TriangleCount,
    int? MaterialCount);

public sealed record ManifestDocument(
    string SchemaVersion,
    string ExportId,
    DateTimeOffset CreatedUtc,
    string SourcePath,
    string SourceSha256,
    MeshInfo Mesh,
    IReadOnlyList<TextureManifestEntry> Textures,
    FbxManifestEntry? Fbx,
    UnrealAvailability Unreal,
    EnvironmentInfo Environment,
    IReadOnlyList<PipelineWarning> Warnings,
    IReadOnlyList<PipelineError> Errors);
