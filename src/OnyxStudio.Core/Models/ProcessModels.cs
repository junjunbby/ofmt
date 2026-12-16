namespace OnyxStudio.Core.Models;

public sealed record BlenderInstallation(string ExecutablePath, string Version, string Source);

public sealed record BlenderRunResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    bool TimedOut,
    bool Canceled,
    TimeSpan Duration,
    IReadOnlyList<string> OutputLines)
{
    public bool Succeeded => !TimedOut && !Canceled && ExitCode == 0;
}

public sealed record FbxInspection(
    int ObjectCount,
    int MeshCount,
    int VertexCount,
    int TriangleCount,
    int MaterialCount,
    BoundingBox Bounds,
    IReadOnlyList<string> MaterialNames,
    IReadOnlyList<string> Warnings);

public sealed record FbxExportResult(
    string FbxPath,
    long SizeBytes,
    string Sha256,
    BlenderRunResult BlenderRun,
    FbxInspection? Inspection,
    IReadOnlyList<string> Warnings);

public sealed record UnrealAvailability(
    bool IsAvailable,
    string Status,
    string Message,
    string? EnginePath,
    string? EngineVersion,
    IReadOnlyList<string> CheckedPaths);
