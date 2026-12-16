using OnyxStudio.Core.Models;

namespace OnyxStudio.Core.Abstractions;

public interface IBlenderService
{
    BlenderInstallation? Locate(string? configuredPath);

    Task<BlenderRunResult> RunProbeAsync(
        BlenderInstallation installation,
        CancellationToken cancellationToken);

    Task<FbxExportResult> ExportFbxAsync(
        BlenderInstallation installation,
        string sourcePath,
        string outputPath,
        string workingDirectory,
        double scale,
        IProgress<PipelineProgress>? progress,
        CancellationToken cancellationToken);
}
