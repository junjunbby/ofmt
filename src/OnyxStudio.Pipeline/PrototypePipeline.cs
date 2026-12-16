using System.Diagnostics;
using System.Globalization;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Exceptions;
using OnyxStudio.Core.Models;
using OnyxStudio.Infrastructure;
using OnyxStudio.Infrastructure.Blender;
using OnyxStudio.Infrastructure.Reports;
using OnyxStudio.Infrastructure.Unreal;
using OnyxStudio.Mesh;

namespace OnyxStudio.Pipeline;

public sealed class PrototypePipeline : IPrototypePipeline
{
    private const string SchemaVersion = "1.0";
    private readonly IMeshImporter _meshImporter;
    private readonly ITextureService _textureService;
    private readonly IBlenderService _blenderService;
    private readonly IUnrealProbe _unrealProbe;
    private readonly IReportWriter _reportWriter;

    public PrototypePipeline(
        IMeshImporter? meshImporter = null,
        ITextureService? textureService = null,
        IBlenderService? blenderService = null,
        IUnrealProbe? unrealProbe = null,
        IReportWriter? reportWriter = null)
    {
        _meshImporter = meshImporter ?? new CompositeMeshImporter();
        _textureService = textureService ?? new OnyxStudio.Textures.MagickTextureService();
        _blenderService = blenderService ?? new BlenderService();
        _unrealProbe = unrealProbe ?? new UnrealProbe();
        _reportWriter = reportWriter ?? new JsonReportWriter();
    }

    public async Task<PrototypeAnalysis> AnalyzeAsync(
        PipelineRequest request,
        IProgress<PipelineProgress>? progress,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.StartNew();
        var startedUtc = DateTimeOffset.UtcNow;
        var errors = new List<PipelineError>();
        var warnings = new List<PipelineWarning>();
        var textures = new List<TextureResult>();
        var outputDirectory = ResolveOutputDirectory(request);
        var environment = EnvironmentProbe.Capture();

        try
        {
            ValidateRequest(request);
            Directory.CreateDirectory(outputDirectory);
            Report(progress, 1, 6, "Import", $"Reading {Path.GetFileName(request.AssetPath)}");
            var mesh = await _meshImporter.ImportAsync(request.AssetPath, cancellationToken);
            AddWarnings(warnings, mesh.Warnings, "mesh.warning");

            Report(progress, 2, 6, "Textures", "Inspecting and exporting texture copies");
            textures.AddRange(await ProcessTexturesAsync(request, mesh, outputDirectory, warnings, cancellationToken));

            Report(progress, 3, 6, "UE 4.23", "Checking for an installed UE 4.23 engine");
            var unreal = await _unrealProbe.DetectAsync(cancellationToken);
            if (!unreal.IsAvailable)
            {
                warnings.Add(new PipelineWarning("ue423.blocked", unreal.Message));
            }

            started.Stop();
            return new PrototypeAnalysis(
                Guid.NewGuid().ToString("N"),
                request,
                outputDirectory,
                startedUtc,
                started.ElapsedMilliseconds,
                mesh,
                textures,
                unreal,
                environment,
                warnings.DistinctBy(warning => $"{warning.Code}|{warning.Message}").ToArray(),
                errors,
                true);
        }
        catch (OperationCanceledException)
        {
            errors.Add(new PipelineError("pipeline.canceled", "The analysis was canceled."));
        }
        catch (OnyxStudioException exception)
        {
            errors.Add(new PipelineError(exception.Code, exception.Message, exception.Details));
        }
        catch (Exception exception)
        {
            errors.Add(new PipelineError("pipeline.analysis_failed", "The analysis failed.", exception.ToString()));
        }

        UnrealAvailability unavailable;
        try
        {
            unavailable = await TryDetectUnrealAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            unavailable = new UnrealAvailability(
                false,
                "blocked",
                "Analysis was canceled before the UE 4.23 probe.",
                null,
                null,
                []);
        }

        if (!unavailable.IsAvailable)
        {
            warnings.Add(new PipelineWarning("ue423.blocked", unavailable.Message));
        }

        started.Stop();
        return new PrototypeAnalysis(
            Guid.NewGuid().ToString("N"),
            request,
            outputDirectory,
            startedUtc,
            started.ElapsedMilliseconds,
            null,
            textures,
            unavailable,
            environment,
            warnings,
            errors,
            false);
    }

    public async Task<PipelineReport> ExportAsync(
        PrototypeAnalysis analysis,
        IProgress<PipelineProgress>? progress,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.StartNew();
        var warnings = analysis.Warnings.ToList();
        var errors = analysis.Errors.ToList();
        var canceled = false;
        FbxExportResult? fbx = null;
        var manifestPath = Path.Combine(analysis.OutputDirectory, "reports", "manifest.json");
        var reportPath = Path.Combine(analysis.OutputDirectory, "reports", "pipeline-report.json");

        try
        {
            if (!analysis.Success || analysis.Mesh is null)
            {
                throw new PipelineException(
                    "pipeline.analysis_incomplete",
                    "The FBX export needs a successful mesh analysis.");
            }

            Directory.CreateDirectory(analysis.OutputDirectory);
            Report(progress, 4, 6, "Blender", "Locating Blender");
            var blender = _blenderService.Locate(analysis.Request.BlenderPath)
                ?? throw new BlenderException(
                    "blender.not_found",
                    "Blender was not found. Set ONYXSTUDIO_BLENDER or configure a path.");

            Report(progress, 4, 6, "Blender", $"Verifying {Path.GetFileName(blender.ExecutablePath)}");
            var probe = await _blenderService.RunProbeAsync(blender, cancellationToken);
            if (!probe.Succeeded)
            {
                throw new BlenderException(
                    "blender.probe_failed",
                    "Blender did not answer the version probe.",
                    Tail(probe.StdErr.Length > 0 ? probe.StdErr : probe.StdOut));
            }

            var meshDirectory = Path.Combine(analysis.OutputDirectory, "mesh");
            Directory.CreateDirectory(meshDirectory);
            var fbxName = $"{MakeSafeName(Path.GetFileNameWithoutExtension(analysis.Mesh.FileName))}_{analysis.AnalysisId[..8]}.fbx";
            var fbxPath = Path.Combine(meshDirectory, fbxName);
            var workDirectory = Path.Combine(analysis.OutputDirectory, "work");

            Report(progress, 5, 6, "FBX export", "Exporting and verifying the FBX");
            fbx = await _blenderService.ExportFbxAsync(
                blender,
                analysis.Mesh.SourcePath,
                fbxPath,
                workDirectory,
                analysis.Request.FbxScale,
                progress,
                cancellationToken);

            CompareGeometry(analysis.Mesh, fbx, errors, warnings);
            AddWarnings(warnings, fbx.Warnings, "fbx.warning");

            var manifest = BuildManifest(analysis, fbx);
            await _reportWriter.WriteManifestAsync(manifest, manifestPath, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
            errors.Add(new PipelineError("pipeline.canceled", "The export was canceled."));
        }
        catch (OnyxStudioException exception)
        {
            errors.Add(new PipelineError(exception.Code, exception.Message, exception.Details));
        }
        catch (Exception exception)
        {
            errors.Add(new PipelineError("pipeline.export_failed", "The FBX export failed.", exception.ToString()));
        }

        started.Stop();
        var status = canceled
            ? PipelineStatus.Canceled
            : errors.Count > 0
                ? PipelineStatus.Failed
                : warnings.Count > 0 || fbx is null
                    ? PipelineStatus.CompletedWithWarnings
                    : PipelineStatus.Success;

        var report = new PipelineReport(
            SchemaVersion,
            Guid.NewGuid().ToString("N"),
            DateTimeOffset.UtcNow - started.Elapsed,
            DateTimeOffset.UtcNow,
            started.ElapsedMilliseconds,
            analysis.Request,
            analysis.OutputDirectory,
            analysis.Mesh,
            analysis.Textures,
            fbx,
            analysis.Unreal,
            analysis.Environment,
            warnings.DistinctBy(warning => $"{warning.Code}|{warning.Message}").ToArray(),
            errors.DistinctBy(error => $"{error.Code}|{error.Message}").ToArray(),
            status,
            fbx is null ? null : manifestPath,
            reportPath);

        try
        {
            await _reportWriter.WriteReportAsync(report, reportPath, CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The caller still receives the in-memory report and can show the error.
        }

        return report;
    }

    private async Task<List<TextureResult>> ProcessTexturesAsync(
        PipelineRequest request,
        MeshInfo mesh,
        string outputDirectory,
        ICollection<PipelineWarning> warnings,
        CancellationToken cancellationToken)
    {
        var results = new List<TextureResult>();
        if (!request.ExportTextures)
        {
            warnings.Add(new PipelineWarning("textures.skipped", "Texture export was disabled for this run."));
            return results;
        }

        var texturePaths = mesh.Materials
            .SelectMany(material => material.Textures)
            .Where(texture => texture.Exists && !string.IsNullOrWhiteSpace(texture.Path))
            .Select(texture => texture.Path!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (texturePaths.Length == 0)
        {
            warnings.Add(new PipelineWarning("textures.none", "The mesh has no existing texture bindings."));
            return results;
        }

        var textureDirectory = Path.Combine(outputDirectory, "textures");
        var previewDirectory = Path.Combine(outputDirectory, "previews");
        foreach (var texturePath in texturePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_textureService.Supports(texturePath))
            {
                warnings.Add(new PipelineWarning(
                    "texture.unsupported",
                    $"Texture format is not processed in the prototype: {Path.GetFileName(texturePath)}"));
                continue;
            }

            try
            {
                var result = await _textureService.ExportPngAsync(
                    texturePath,
                    textureDirectory,
                    previewDirectory,
                    cancellationToken);
                results.Add(result);
                AddWarnings(warnings, result.Warnings, "texture.warning");
            }
            catch (TextureProcessingException exception)
            {
                warnings.Add(new PipelineWarning(exception.Code, exception.Message));
            }
        }

        return results;
    }

    private ManifestDocument BuildManifest(PrototypeAnalysis analysis, FbxExportResult fbx)
    {
        var mesh = analysis.Mesh!;
        return new ManifestDocument(
            SchemaVersion,
            analysis.AnalysisId,
            DateTimeOffset.UtcNow,
            mesh.SourcePath,
            mesh.Sha256,
            mesh,
            analysis.Textures.Select(texture => new TextureManifestEntry(
                texture.Source.SourcePath,
                texture.Source.Sha256,
                texture.ExportedPath,
                texture.ExportedSha256,
                texture.Source.Width,
                texture.Source.Height,
                texture.Source.HasAlpha,
                texture.Source.HasTransparentPixels)).ToArray(),
            new FbxManifestEntry(
                fbx.FbxPath,
                fbx.Sha256,
                fbx.SizeBytes,
                fbx.Inspection?.TriangleCount,
                fbx.Inspection?.MaterialCount),
            analysis.Unreal,
            analysis.Environment,
            analysis.Warnings,
            analysis.Errors);
    }

    private static void CompareGeometry(
        MeshInfo source,
        FbxExportResult fbx,
        ICollection<PipelineError> errors,
        ICollection<PipelineWarning> warnings)
    {
        var inspection = fbx.Inspection;
        if (inspection is null)
        {
            errors.Add(new PipelineError("fbx.no_inspection", "The exported FBX has no inspection result."));
            return;
        }

        if (inspection.TriangleCount != source.TriangleCount)
        {
            errors.Add(new PipelineError(
                "fbx.triangle_mismatch",
                $"Triangle count changed from {source.TriangleCount} to {inspection.TriangleCount}."));
        }

        // Assimp and the FBX file use Y-up. The Blender inspection is Z-up.
        // Compare both in the same coordinate system.
        var sourceInFbxSpace = source.Bounds.ConvertYUpToZUp();
        if (!inspection.Bounds.ApproximatelyEquals(sourceInFbxSpace, 0.01f))
        {
            errors.Add(new PipelineError(
                "fbx.bounds_mismatch",
                $"Bounding box changed from {sourceInFbxSpace.ToDisplayString()} (source, Z-up) " +
                $"to {inspection.Bounds.ToDisplayString()} (FBX inspection)."));
        }

        if (inspection.VertexCount != source.VertexCount)
        {
            warnings.Add(new PipelineWarning(
                "fbx.vertex_split",
                $"Vertex count changed from {source.VertexCount} to {inspection.VertexCount}. " +
                "UV or normal seams can split vertices during FBX conversion."));
        }

        if (inspection.MaterialCount != source.MaterialSlotCount)
        {
            warnings.Add(new PipelineWarning(
                "fbx.material_count",
                $"Material count changed from {source.MaterialSlotCount} to {inspection.MaterialCount}."));
        }
    }

    private static string ResolveOutputDirectory(PipelineRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.OutputDirectory))
        {
            return Path.GetFullPath(request.OutputDirectory);
        }

        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxStudio",
            "exports");
        var safeName = MakeSafeName(Path.GetFileNameWithoutExtension(request.AssetPath));
        return Path.Combine(
            root,
            $"{DateTime.Now:yyyyMMdd_HHmmss}_{safeName}_{Guid.NewGuid().ToString("N")[..6]}");
    }

    private static void ValidateRequest(PipelineRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.AssetPath))
        {
            throw new PipelineException("request.asset_missing", "No asset path was supplied.");
        }

        if (!File.Exists(request.AssetPath))
        {
            throw new PipelineException("request.file_missing", $"Asset not found: {request.AssetPath}");
        }

        if (!MeshFormatExtensions.IsSupported(request.AssetPath))
        {
            throw new PipelineException(
                "request.unsupported_format",
                $"Unsupported mesh format: {Path.GetExtension(request.AssetPath)}");
        }

        if (request.FbxScale is <= 0 or > 1000)
        {
            throw new PipelineException("request.scale", "FBX scale must be greater than 0 and at most 1000.");
        }
    }

    private async Task<UnrealAvailability> TryDetectUnrealAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _unrealProbe.DetectAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new UnrealAvailability(
                false,
                "probe_failed",
                "The UE 4.23 probe failed.",
                null,
                null,
                [exception.Message]);
        }
    }

    private static void AddWarnings(
        ICollection<PipelineWarning> target,
        IEnumerable<string> messages,
        string code)
    {
        foreach (var message in messages.Where(message => !string.IsNullOrWhiteSpace(message)))
        {
            target.Add(new PipelineWarning(code, message));
        }
    }

    private static void Report(
        IProgress<PipelineProgress>? progress,
        int step,
        int total,
        string stage,
        string message)
    {
        progress?.Report(new PipelineProgress(step, total, stage, message));
    }

    private static string MakeSafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "asset" : safe;
    }

    private static string Tail(string value) =>
        value.Length <= 4000 ? value : value[^4000..];
}
