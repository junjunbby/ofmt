using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ofmt.Core.Abstractions;
using Ofmt.Core.Exceptions;
using Ofmt.Core.Models;
using Ofmt.Core.Utilities;

namespace Ofmt.Infrastructure.Blender;

public sealed class BlenderService : IBlenderService
{
    private readonly BlenderLocator _locator;
    private readonly BlenderProcessRunner _runner;

    public BlenderService(BlenderLocator? locator = null, BlenderProcessRunner? runner = null)
    {
        _locator = locator ?? new BlenderLocator();
        _runner = runner ?? new BlenderProcessRunner();
    }

    public BlenderInstallation? Locate(string? configuredPath) => _locator.Locate(configuredPath);

    public async Task<BlenderRunResult> RunProbeAsync(
        BlenderInstallation installation,
        CancellationToken cancellationToken)
    {
        return await _runner.RunAsync(
            installation.ExecutablePath,
            ["--version"],
            Path.GetTempPath(),
            TimeSpan.FromSeconds(30),
            output: null,
            cancellationToken);
    }

    public async Task<FbxExportResult> ExportFbxAsync(
        BlenderInstallation installation,
        string sourcePath,
        string outputPath,
        string workingDirectory,
        double scale,
        IProgress<PipelineProgress>? progress,
        CancellationToken cancellationToken)
    {
        var sourceFullPath = Path.GetFullPath(sourcePath);
        var outputFullPath = Path.GetFullPath(outputPath);
        if (!File.Exists(sourceFullPath))
        {
            throw new BlenderException("blender.source_missing", $"Source mesh not found: {sourceFullPath}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(outputFullPath)!);
        Directory.CreateDirectory(workingDirectory);

        var exportScript = ScriptPath("export_fbx.py");
        var inspectScript = ScriptPath("inspect_fbx.py");
        var inspectionPath = Path.Combine(workingDirectory, "fbx-inspection.json");

        progress?.Report(new PipelineProgress(1, 3, "FBX export", "Starting Blender."));
        var exportRun = await _runner.RunAsync(
            installation.ExecutablePath,
            BuildExportArguments(exportScript, sourceFullPath, outputFullPath, scale),
            workingDirectory,
            TimeSpan.FromSeconds(180),
            new Progress<string>(line => ReportRelevantLine(line, progress, "FBX export")),
            cancellationToken);

        if (exportRun.Canceled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (!exportRun.Succeeded)
        {
            throw new BlenderException(
                "blender.export_failed",
                "Blender did not create the FBX file.",
                DescribeFailure(exportRun));
        }

        if (!File.Exists(outputFullPath) || new FileInfo(outputFullPath).Length == 0)
        {
            throw new BlenderException(
                "blender.output_missing",
                "Blender reported success, but the FBX file is missing or empty.",
                DescribeFailure(exportRun));
        }

        progress?.Report(new PipelineProgress(2, 3, "FBX verification", "Re-importing the FBX in Blender."));
        var inspectRun = await _runner.RunAsync(
            installation.ExecutablePath,
            BuildInspectArguments(inspectScript, outputFullPath, inspectionPath),
            workingDirectory,
            TimeSpan.FromSeconds(120),
            new Progress<string>(line => ReportRelevantLine(line, progress, "FBX verification")),
            cancellationToken);

        if (inspectRun.Canceled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (!inspectRun.Succeeded)
        {
            throw new BlenderException(
                "blender.inspect_failed",
                "The exported FBX could not be re-imported for verification.",
                DescribeFailure(inspectRun));
        }

        var inspection = ParseInspection(inspectionPath);
        var hash = await FileHasher.ComputeSha256Async(outputFullPath, cancellationToken);
        var warnings = new List<string>();
        if (inspection.MeshCount == 0)
        {
            warnings.Add("The FBX re-import found no mesh objects.");
        }

        progress?.Report(new PipelineProgress(3, 3, "FBX verification", "FBX round-trip inspection passed."));
        return new FbxExportResult(
            outputFullPath,
            new FileInfo(outputFullPath).Length,
            hash,
            exportRun,
            inspection,
            warnings);
    }

    private static IReadOnlyList<string> BuildExportArguments(
        string script,
        string source,
        string output,
        double scale)
    {
        return
        [
            "-b",
            "--factory-startup",
            "--disable-autoexec",
            "--python-exit-code",
            "1",
            "--python",
            script,
            "--",
            source,
            output,
            scale.ToString("0.######", CultureInfo.InvariantCulture),
        ];
    }

    private static IReadOnlyList<string> BuildInspectArguments(
        string script,
        string fbxPath,
        string inspectionPath)
    {
        return
        [
            "-b",
            "--factory-startup",
            "--disable-autoexec",
            "--python-exit-code",
            "1",
            "--python",
            script,
            "--",
            fbxPath,
            inspectionPath,
        ];
    }

    private static string ScriptPath(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Blender", fileName);
        if (!File.Exists(path))
        {
            throw new BlenderException(
                "blender.script_missing",
                $"Blender helper script not found: {path}");
        }

        return path;
    }

    private static FbxInspection ParseInspection(string path)
    {
        if (!File.Exists(path))
        {
            throw new BlenderException(
                "blender.inspection_missing",
                "Blender did not write the FBX inspection result.");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            var bounds = root.GetProperty("bounds");
            var min = ReadVector(bounds.GetProperty("min"));
            var max = ReadVector(bounds.GetProperty("max"));
            var warnings = root.TryGetProperty("warnings", out var warningElement)
                ? warningElement.EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray()
                : [];

            return new FbxInspection(
                root.GetProperty("objectCount").GetInt32(),
                root.GetProperty("meshCount").GetInt32(),
                root.GetProperty("vertexCount").GetInt32(),
                root.GetProperty("triangleCount").GetInt32(),
                root.GetProperty("materialCount").GetInt32(),
                new BoundingBox(min, max),
                root.GetProperty("materialNames")
                    .EnumerateArray()
                    .Select(value => value.GetString() ?? string.Empty)
                    .ToArray(),
                warnings);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new BlenderException(
                "blender.inspection_parse",
                "The FBX inspection result is not valid.",
                exception.Message,
                exception);
        }
    }

    private static Vector3 ReadVector(JsonElement element)
    {
        var values = element.EnumerateArray().Select(value => (float)value.GetDouble()).ToArray();
        if (values.Length != 3)
        {
            throw new JsonException("Expected a three-component vector.");
        }

        return new Vector3(values[0], values[1], values[2]);
    }

    private static void ReportRelevantLine(
        string line,
        IProgress<PipelineProgress>? progress,
        string stage)
    {
        const string stagePrefix = "OFMT_STAGE ";
        const string legacyStagePrefix = "ONYXSTUDIO_STAGE ";
        var prefix = line.StartsWith(stagePrefix, StringComparison.Ordinal)
            ? stagePrefix
            : line.StartsWith(legacyStagePrefix, StringComparison.Ordinal)
                ? legacyStagePrefix
                : null;
        if (prefix is not null)
        {
            progress?.Report(new PipelineProgress(
                1,
                3,
                stage,
                line[prefix.Length..].Trim()));
        }
    }

    private static string DescribeFailure(BlenderRunResult result)
    {
        var detail = result.StdErr.Trim();
        if (detail.Length == 0)
        {
            detail = result.StdOut.Trim();
        }

        if (detail.Length > 4000)
        {
            detail = detail[^4000..];
        }

        return $"Exit code {result.ExitCode}; timed out: {result.TimedOut}; canceled: {result.Canceled}. {detail}";
    }
}
