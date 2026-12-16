using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Models;
using OnyxStudio.Pipeline;

namespace OnyxStudio.Tests;

public sealed class PipelineAnalysisTests
{
    [Fact]
    public async Task Cube_AnalysisCompletesWithMeshAndTextureOutputs()
    {
        var output = TestPaths.NewOutput("pipeline-analysis");
        var request = new PipelineRequest(
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            output,
            ExportTextures: true);
        var progress = new List<PipelineProgress>();

        var analysis = await new PrototypePipeline().AnalyzeAsync(
            request,
            new Progress<PipelineProgress>(progress.Add),
            CancellationToken.None);

        Assert.True(
            analysis.Success,
            string.Join(" | ", analysis.Errors.Select(error => $"{error.Code}: {error.Message}")));
        Assert.NotNull(analysis.Mesh);
        Assert.Equal(24, analysis.Mesh.VertexCount);
        Assert.Equal(12, analysis.Mesh.TriangleCount);
        Assert.Equal(1, analysis.Mesh.MaterialSlotCount);
        Assert.Equal(2, analysis.Textures.Count);
        Assert.All(analysis.Textures, texture => Assert.True(texture.Exported));
        Assert.All(analysis.Textures, texture => Assert.True(File.Exists(texture.ExportedPath)));
        Assert.Contains(analysis.Warnings, warning => warning.Code == "ue423.blocked");

        Directory.Delete(output, recursive: true);
    }

    [Fact]
    public async Task CanceledAnalysis_ReturnsCanceledResultWithoutProbingUnreal()
    {
        var output = TestPaths.NewOutput("pipeline-analysis-canceled");
        var request = new PipelineRequest(
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            output);
        var pipeline = new PrototypePipeline(
            meshImporter: new CancelImporter(),
            unrealProbe: new ThrowingUnrealProbe());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var analysis = await pipeline.AnalyzeAsync(request, null, cancellation.Token);

        Assert.False(analysis.Success);
        Assert.Contains(analysis.Errors, error => error.Code == "pipeline.canceled");
        Assert.Equal("blocked", analysis.Unreal.Status);
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }
    }

    private sealed class CancelImporter : IMeshImporter
    {
        public bool Supports(string path) => true;

        public Task<MeshInfo> ImportAsync(string path, CancellationToken cancellationToken) =>
            Task.FromException<MeshInfo>(new OperationCanceledException(cancellationToken));
    }

    private sealed class ThrowingUnrealProbe : IUnrealProbe
    {
        public Task<UnrealAvailability> DetectAsync(CancellationToken cancellationToken) =>
            Task.FromException<UnrealAvailability>(new OperationCanceledException(cancellationToken));
    }
}
