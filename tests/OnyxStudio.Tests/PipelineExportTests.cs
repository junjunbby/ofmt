using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Exceptions;
using OnyxStudio.Core.Models;
using OnyxStudio.Mesh.Wavefront;
using OnyxStudio.Pipeline;

namespace OnyxStudio.Tests;

public sealed class PipelineExportTests
{
    [Fact]
    public async Task ExportError_IsRecordedAndReturnsFailed()
    {
        var analysis = await CreateAnalysisAsync("export-error");
        var pipeline = new PrototypePipeline(
            blenderService: new FailingBlender(new BlenderException("blender.export_failed", "Synthetic export failure.")),
            unrealProbe: new NoUnreal(),
            reportWriter: new NoopReportWriter());

        var report = await pipeline.ExportAsync(analysis, null, CancellationToken.None);

        Assert.Equal(PipelineStatus.Failed, report.Status);
        Assert.Contains(report.Errors, error => error.Code == "blender.export_failed");
    }

    [Fact]
    public async Task CanceledExport_ReturnsCanceledStatus()
    {
        var analysis = await CreateAnalysisAsync("export-cancel");
        var pipeline = new PrototypePipeline(
            blenderService: new FailingBlender(new OperationCanceledException()),
            unrealProbe: new NoUnreal(),
            reportWriter: new NoopReportWriter());

        var report = await pipeline.ExportAsync(analysis, null, CancellationToken.None);

        Assert.Equal(PipelineStatus.Canceled, report.Status);
        Assert.Contains(report.Errors, error => error.Code == "pipeline.canceled");
    }

    private static async Task<PrototypeAnalysis> CreateAnalysisAsync(string name)
    {
        var output = TestPaths.NewOutput(name);
        var request = new PipelineRequest(
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            output);
        var mesh = await new ObjMeshImporter().ImportAsync(request.AssetPath, CancellationToken.None);
        var unavailable = new UnrealAvailability(
            false, "blocked", "UE 4.23 is not installed.", null, null, []);
        var environment = new EnvironmentInfo("Windows", "X64", ".NET 10", "test", null);
        return new PrototypeAnalysis(
            Guid.NewGuid().ToString("N"),
            request,
            output,
            DateTimeOffset.UtcNow,
            1,
            mesh,
            [],
            unavailable,
            environment,
            [new PipelineWarning("ue423.blocked", "UE 4.23 is not installed.")],
            [],
            true);
    }

    private sealed class FailingBlender(Exception failure) : IBlenderService
    {
        public BlenderInstallation? Locate(string? configuredPath) =>
            new("fake-blender.exe", "5.2", "test");

        public Task<BlenderRunResult> RunProbeAsync(
            BlenderInstallation installation,
            CancellationToken cancellationToken) =>
            Task.FromResult(new BlenderRunResult(0, "ok", string.Empty, false, false, TimeSpan.Zero, []));

        public Task<FbxExportResult> ExportFbxAsync(
            BlenderInstallation installation,
            string sourcePath,
            string outputPath,
            string workingDirectory,
            double scale,
            IProgress<PipelineProgress>? progress,
            CancellationToken cancellationToken) =>
            Task.FromException<FbxExportResult>(failure);
    }

    private sealed class NoUnreal : IUnrealProbe
    {
        public Task<UnrealAvailability> DetectAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new UnrealAvailability(
                false, "blocked", "UE 4.23 is not installed.", null, null, []));
    }

    private sealed class NoopReportWriter : IReportWriter
    {
        public Task WriteManifestAsync(ManifestDocument manifest, string path, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task WriteReportAsync(PipelineReport report, string path, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
