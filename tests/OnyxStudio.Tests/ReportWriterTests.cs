using System.Text.Json;
using OnyxStudio.Core.Models;
using OnyxStudio.Infrastructure.Reports;
using OnyxStudio.Mesh.Wavefront;

namespace OnyxStudio.Tests;

public sealed class ReportWriterTests
{
    [Fact]
    public async Task Report_SerializesBoundsAsObjectsAndStatusAsString()
    {
        var mesh = await new ObjMeshImporter().ImportAsync(
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            CancellationToken.None);
        var output = TestPaths.NewOutput("report");
        var reportPath = Path.Combine(output, "reports", "pipeline-report.json");
        var now = DateTimeOffset.UtcNow;
        var request = new PipelineRequest(mesh.SourcePath, output);
        var unavailable = new UnrealAvailability(
            false, "not_found", "UE 4.23 is not installed.", null, null, []);
        var environment = new EnvironmentInfo(
            "Windows", "X64", ".NET 10", "test", null);
        var report = new PipelineReport(
            "1.0",
            "report-test",
            now,
            now,
            10,
            request,
            output,
            mesh,
            [],
            null,
            unavailable,
            environment,
            [new PipelineWarning("ue423.blocked", "UE 4.23 is not installed.")],
            [],
            PipelineStatus.CompletedWithWarnings,
            null,
            reportPath);

        await new JsonReportWriter().WriteReportAsync(report, reportPath, CancellationToken.None);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(reportPath, CancellationToken.None));
        var root = document.RootElement;
        var bounds = root.GetProperty("mesh").GetProperty("bounds");
        var min = bounds.GetProperty("min");

        Assert.Equal(-1f, min.GetProperty("x").GetSingle());
        Assert.Equal(-1f, min.GetProperty("y").GetSingle());
        Assert.Equal(-1f, min.GetProperty("z").GetSingle());
        Assert.Equal("completedWithWarnings", root.GetProperty("status").GetString());
        Assert.Equal("ue423.blocked", root.GetProperty("warnings")[0].GetProperty("code").GetString());

        Directory.Delete(output, recursive: true);
    }
}
