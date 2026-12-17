using System.Text;
using System.Text.Json;
using OnyxStudio.Core.Models;
using OnyxStudio.Infrastructure;
using OnyxStudio.Infrastructure.Blender;
using OnyxStudio.Infrastructure.Logging;
using OnyxStudio.Infrastructure.Unreal;
using OnyxStudio.Pipeline;

OnyxStudio.Infrastructure.Settings.LegacyDataMigration.EnsureMigrated();
var logger = new FileLogger();
var jsonOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Converters = { new OnyxStudio.Infrastructure.Reports.Vector3JsonConverter() },
};
var pipeline = new PrototypePipeline();
var blender = new BlenderService();
var unreal = new UnrealProbe();

try
{
    if (args.Length == 0 || IsHelp(args[0]))
    {
        PrintHelp();
        return 0;
    }

    return args[0].ToLowerInvariant() switch
    {
        "probe" => await ProbeAsync(),
        "run" => await RunOneAsync(args.Skip(1).ToArray()),
        "all" => await RunAllAsync(args.Skip(1).ToArray()),
        "weapons" => await OnyxStudio.Cli.WeaponCommands.RunAsync(args.Skip(1).ToArray()),
        "items" => await OnyxStudio.Cli.ItemCommands.RunAsync(args.Skip(1).ToArray()),
        "item" => await OnyxStudio.Cli.ItemCommands.RunAsync(args.Skip(1).ToArray()),
        "asset" or "assets" or "uasset" => OnyxStudio.Cli.AssetCommands.Run(args.Skip(1).ToArray()),
        "raw" or "cooking" => await OnyxStudio.Cli.RawCommands.RunAsync(args.Skip(1).ToArray()),
        "retoc" => OnyxStudio.Cli.RetocCommands.Run(args.Skip(1).ToArray()),
        "mod" or "mods" => await OnyxStudio.Cli.ModCommands.RunAsync(args.Skip(1).ToArray()),
        "selftest" or "self-test" => OnyxStudio.Cli.SelfTestCommands.Run(args.Skip(1).ToArray()),
        _ => Unknown(args[0]),
    };
}
catch (Exception exception)
{
    logger.Error("Unhandled CLI failure.", exception);
    Console.Error.WriteLine($"ERROR: {exception.Message}");
    return 2;
}

async Task<int> ProbeAsync()
{
    Console.WriteLine("Onyx Studio Phase 2 environment probe");
    Console.WriteLine($"OS: {EnvironmentProbe.Capture().OperatingSystem}");
    Console.WriteLine($"Runtime: {EnvironmentProbe.Capture().DotNetVersion}");
    Console.WriteLine($"Process architecture: {EnvironmentProbe.Capture().Architecture}");

    var installation = blender.Locate(null);
    if (installation is null)
    {
        Console.WriteLine("Blender: NOT FOUND");
    }
    else
    {
        var probe = await blender.RunProbeAsync(installation, CancellationToken.None);
        Console.WriteLine($"Blender: {installation.ExecutablePath}");
        Console.WriteLine($"Blender probe exit: {probe.ExitCode}");
        Console.WriteLine($"Blender version: {FirstLine(probe.StdOut)}");
    }

    var ue = await unreal.DetectAsync(CancellationToken.None);
    Console.WriteLine($"UE 4.23: {ue.Status} - {ue.Message}");
    foreach (var path in ue.CheckedPaths)
    {
        Console.WriteLine($"  checked: {path}");
    }

    var report = new
    {
        generatedUtc = DateTimeOffset.UtcNow,
        environment = EnvironmentProbe.Capture(),
        blender = installation is null
            ? null
            : new { installation.ExecutablePath, installation.Version, installation.Source },
        unreal = ue,
        webView2 = FindWebView2Version(),
    };
    var output = Path.Combine("artifacts", "phase2", "probe.json");
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    File.WriteAllText(output, JsonSerializer.Serialize(report, jsonOptions), new UTF8Encoding(false));
    Console.WriteLine($"Probe written: {Path.GetFullPath(output)}");
    return 0;
}

async Task<int> RunOneAsync(string[] runArgs)
{
    if (runArgs.Length == 0)
    {
        Console.Error.WriteLine("Missing asset path. Use: run <asset> [--out <dir>]");
        return 1;
    }

    var asset = Path.GetFullPath(runArgs[0]);
    var output = ReadOption(runArgs, "--out");
    var blenderPath = ReadOption(runArgs, "--blender");
    var scale = double.TryParse(ReadOption(runArgs, "--scale"), out var parsedScale) ? parsedScale : 1.0;
    var noTextures = runArgs.Contains("--no-textures", StringComparer.OrdinalIgnoreCase);
    var outputDirectory = string.IsNullOrWhiteSpace(output)
        ? Path.Combine(
            "artifacts",
            "phase2",
            "runs",
            $"{Path.GetFileNameWithoutExtension(asset)}_{DateTime.Now:yyyyMMdd_HHmmss}")
        : Path.GetFullPath(output);

    logger.Info($"CLI run started: {asset} -> {outputDirectory}");
    var request = new PipelineRequest(asset, outputDirectory, blenderPath, scale, !noTextures);
    var progress = new Progress<PipelineProgress>(value =>
    {
        Console.WriteLine($"[{value.Step}/{value.TotalSteps}] {value.Stage}: {value.Message}");
        logger.Info($"{value.Stage}: {value.Message}");
    });

    var analysis = await pipeline.AnalyzeAsync(request, progress, CancellationToken.None);
    if (!analysis.Success)
    {
        PrintErrors("Analysis failed", analysis.Errors);
        return 2;
    }

    PrintAnalysis(analysis);
    var report = await pipeline.ExportAsync(analysis, progress, CancellationToken.None);
    PrintReport(report);
    logger.Info($"CLI run finished: {report.Status} {report.ReportPath}");
    return report.Status is PipelineStatus.Success or PipelineStatus.CompletedWithWarnings ? 0 : 2;
}

async Task<int> RunAllAsync(string[] allArgs)
{
    var root = Path.GetFullPath(ReadOption(allArgs, "--root") ?? "assets/test");
    var outputRoot = Path.GetFullPath(ReadOption(allArgs, "--out") ?? "artifacts/phase2/runs");
    var blenderPath = ReadOption(allArgs, "--blender");
    var assets = Directory
        .EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
        .Where(path => MeshFormatExtensions.IsSupported(path))
        .Where(path => !path.EndsWith("broken.obj", StringComparison.OrdinalIgnoreCase))
        .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    if (assets.Length == 0)
    {
        Console.Error.WriteLine($"No supported meshes found in {root}");
        return 2;
    }

    var summaries = new List<object>();
    var failed = false;
    foreach (var asset in assets)
    {
        var name = Path.GetFileNameWithoutExtension(asset);
        var outputDirectory = Path.Combine(outputRoot, name);
        if (Directory.Exists(outputDirectory))
        {
            Directory.Delete(outputDirectory, recursive: true);
        }

        Console.WriteLine($"=== {name} ===");
        var request = new PipelineRequest(asset, outputDirectory, blenderPath);
        var progress = new Progress<PipelineProgress>(value =>
            Console.WriteLine($"[{value.Step}/{value.TotalSteps}] {value.Stage}: {value.Message}"));
        var analysis = await pipeline.AnalyzeAsync(request, progress, CancellationToken.None);
        PipelineReport? report = null;
        if (analysis.Success)
        {
            report = await pipeline.ExportAsync(analysis, progress, CancellationToken.None);
            PrintReport(report);
        }
        else
        {
            PrintErrors("Analysis failed", analysis.Errors);
        }

        var status = report?.Status.ToString() ?? "AnalysisFailed";
        failed |= status == "Failed";
        summaries.Add(new
        {
            asset = Path.GetRelativePath(root, asset),
            status,
            vertices = analysis.Mesh?.VertexCount,
            triangles = analysis.Mesh?.TriangleCount,
            materials = analysis.Mesh?.MaterialSlotCount,
            textures = analysis.Textures.Count,
            fbx = report?.Fbx?.FbxPath,
            report = report?.ReportPath,
            errors = report?.Errors ?? analysis.Errors,
            warnings = report?.Warnings ?? analysis.Warnings,
            ue423 = analysis.Unreal,
        });
    }

    var summaryPath = Path.Combine(outputRoot, "batch-summary.json");
    Directory.CreateDirectory(outputRoot);
    File.WriteAllText(
        summaryPath,
        JsonSerializer.Serialize(new
        {
            generatedUtc = DateTimeOffset.UtcNow,
            root,
            assets = summaries,
        }, jsonOptions),
        new UTF8Encoding(false));

    Console.WriteLine($"Batch summary: {summaryPath}");
    return failed ? 2 : 0;
}

void PrintAnalysis(PrototypeAnalysis analysis)
{
    if (analysis.Mesh is null)
    {
        Console.WriteLine("Mesh: not available");
        return;
    }

    Console.WriteLine($"Mesh: {analysis.Mesh.FileName}");
    Console.WriteLine($"  vertices={analysis.Mesh.VertexCount} triangles={analysis.Mesh.TriangleCount} " +
                      $"materials={analysis.Mesh.MaterialSlotCount} textures={analysis.Mesh.TextureBindingCount}");
    Console.WriteLine($"  bounds={analysis.Mesh.Bounds.ToDisplayString()}");
    Console.WriteLine($"  output={analysis.OutputDirectory}");
    foreach (var texture in analysis.Textures)
    {
        Console.WriteLine($"  texture: {texture.Source.FileName} {texture.Source.Width}x{texture.Source.Height} " +
                          $"alpha={texture.Source.HasTransparentPixels} -> {texture.ExportedPath}");
    }
}

void PrintReport(PipelineReport report)
{
    Console.WriteLine($"Status: {report.Status}");
    Console.WriteLine($"FBX: {report.Fbx?.FbxPath ?? "not created"}");
    Console.WriteLine($"Inspection: triangles={report.Fbx?.Inspection?.TriangleCount} " +
                      $"materials={report.Fbx?.Inspection?.MaterialCount} " +
                      $"bounds={report.Fbx?.Inspection?.Bounds.ToDisplayString()}");
    Console.WriteLine($"UE 4.23: {report.Unreal.Status} - {report.Unreal.Message}");
    Console.WriteLine($"Report: {report.ReportPath}");
    foreach (var warning in report.Warnings)
    {
        Console.WriteLine($"WARN {warning.Code}: {warning.Message}");
    }

    foreach (var error in report.Errors)
    {
        Console.WriteLine($"ERROR {error.Code}: {error.Message}");
    }
}

void PrintErrors(string title, IReadOnlyList<PipelineError> errors)
{
    Console.Error.WriteLine(title);
    foreach (var error in errors)
    {
        Console.Error.WriteLine($"ERROR {error.Code}: {error.Message}");
        if (!string.IsNullOrWhiteSpace(error.Details))
        {
            Console.Error.WriteLine(error.Details);
        }
    }
}

int Unknown(string command)
{
    Console.Error.WriteLine($"Unknown command: {command}");
    PrintHelp();
    return 1;
}

void PrintHelp()
{
    Console.WriteLine("""
        Onyx Studio Phase 2 CLI

        probe
            Detect Blender, UE 4.23 and the runtime; writes artifacts/phase2/probe.json.

        run <asset> [--out <dir>] [--blender <path>] [--scale <value>] [--no-textures]
            Analyze one OBJ/FBX/GLB/glTF file, export textures and create an FBX report.

        all [--root <dir>] [--out <dir>] [--blender <path>]
            Run every supported test asset and write batch-summary.json.

        weapons inspect <path>
            Inspect a build/Paks folder or asset folder (.uasset, .pak, .utoc/.ucas).

        weapons scan <path> [--json <file>] [--detail <weaponId>]
            Read WID_* weapon assets and linked stat DataTables; print raw and readable values.

        items <command> [options]
            Phase 5 item studio: items help for tools, scan, properties, export-json,
            import-json, viewport, build, export-model, pak*, retoc <info|pack|unpack|to-zen|to-legacy>,
            raw <info|list|cook|library>, open-uassetgui, fmodel.

        mod <command> [options]
            Round B mod tools: mod help for stat show/set, preset list/apply, batch,
            registry, refs, preflight, install, uninstall, oneclick. Saves copies only.

        asset <command> [options]
            UAsset workbench (UAssetGUI counterpart): asset help for header, tree, set,
            add-property, add-field, add-element, add-map-entry, add-row, duplicate,
            delete, replace-references, copy-node, paste-node, patch-usmap, usmap-info,
            export-json, import-json, export-csv, import-csv, export-table-json,
            import-table-json, validate-table, rename-column, delete-column, rename-row,
            duplicate-row, diff, replace-references-folder, usmap-compare, usmap-check,
            types, engines. Saves verified copies only.

        selftest [--json <report.json>] [--keep]
            Engine-independent smoke checks: DataTable create/edit/undo/clipboard/save/read-back,
            CSV/JSON bulk table tools, asset diff, batch reference replace, .usmap tools/compare/check,
            new property types, settings, hardening and friendly error messages. Use this
            on a Windows PC right after building (scripts\windows-smoke.ps1 runs it for you).

        weapons build <source> [--weapon <id>] [--set <[Role.]Property=Value> ...]
                      [--replace-weapon <idOrFile> | --replace-custom <file.uasset>]
                      [--name <modName>] [--out <workspaceDir>] [--container classic|iostore]
                      [--load-order <n>] [--build-folder <path>] [--paks <PaksFolder>]
            Show the diff, write a new mod package, verify the roundtrip, and optionally deploy
            the new *_P files without overwriting anything.

        The UE 4.23 import is never simulated. If UE 4.23 is missing, the report
        records the concrete blocker.
        """);
}

static string? ReadOption(string[] values, string name)
{
    var index = Array.FindIndex(values, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
    return index >= 0 && index + 1 < values.Length ? values[index + 1] : null;
}

static string FirstLine(string value) =>
    value.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "(no output)";

static bool IsHelp(string value) =>
    value is "-h" or "--help" or "/?";

static string? FindWebView2Version()
{
    var root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        "Microsoft",
        "EdgeWebView",
        "Application");
    if (!Directory.Exists(root))
    {
        return null;
    }

    return Directory.EnumerateDirectories(root)
        .Select(Path.GetFileName)
        .Where(name => Version.TryParse(name, out _))
        .OrderByDescending(name => Version.Parse(name!))
        .FirstOrDefault();
}

