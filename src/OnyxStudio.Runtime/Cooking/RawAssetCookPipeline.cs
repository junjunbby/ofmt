using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Runtime.Cooking;

public sealed record RawCookRequest
{
    public string RawAssetsFolder { get; init; } = string.Empty;
    public string? EditorPath { get; init; }
    public string? ProjectPath { get; init; }
    public string? BlenderPath { get; init; }
    public string? StagingRoot { get; init; }
    public string? PaksFolder { get; init; }
    public string ModName { get; init; } = "OnyxRawCook";
    public WeaponContainerOutput ContainerOutput { get; init; } = WeaponContainerOutput.ClassicPak;
    public string TargetPlatform { get; init; } = UnrealCookService.DefaultTargetPlatform;
    public bool Iterate { get; init; } = true;
    public bool Deploy { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(60);
    public string? RepakPath { get; init; }
    public string? RetocPath { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RawCookStepState
{
    Pending,
    Running,
    Succeeded,
    Failed,
    Skipped,
    Canceled,
}

public sealed record RawCookStep(string Id, string Title, RawCookStepState State, string Detail);

public sealed record RawCookProgress(
    string StepId,
    string StepTitle,
    RawCookStepState State,
    IReadOnlyList<RawCookStep> Steps,
    double Percent,
    string Message,
    string? LogLine = null);

public sealed record RawCookResult(
    string ModName,
    string WorkDirectory,
    string ImportScriptPath,
    string LibraryManifestPath,
    UnrealCookResult Cook,
    IReadOnlyList<RawCookedAsset> Assets,
    IReadOnlyList<RawCookStep> Steps,
    IReadOnlyList<string> Warnings);

/// <summary>
/// UFMT-style raw asset cooking pipeline:
/// validate paths → prepare assets + sidecars → (Blender PSK/PSA → FBX) → Unreal PythonScriptCommandlet
/// import → Unreal cook/package (existing <see cref="UnrealCookService"/>) → collect cooked packages
/// into the Onyx raw library. Every external process goes through injected runners, so the whole
/// sequence is testable without Unreal Engine or Blender.
/// </summary>
public sealed class RawAssetCookPipeline
{
    public const string StepValidate = "validate";
    public const string StepPrepare = "prepare";
    public const string StepBlender = "blender";
    public const string StepImport = "import";
    public const string StepCook = "cook";
    public const string StepCollect = "collect";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly IUnrealCookProcessRunner _processRunner;
    private readonly Func<UnrealCookRequest, IProgress<UnrealCookProgress>?, CancellationToken, Task<UnrealCookResult>> _cookInvoker;
    private readonly RawAssetEditor _editor;

    public RawAssetCookPipeline(
        IUnrealCookProcessRunner? processRunner = null,
        Func<UnrealCookRequest, IProgress<UnrealCookProgress>?, CancellationToken, Task<UnrealCookResult>>? cookInvoker = null,
        RawAssetEditor? editor = null)
    {
        _processRunner = processRunner ?? new UnrealCookProcessRunner();
        _cookInvoker = cookInvoker ?? ((request, progress, token) => new UnrealCookService().CookAsync(request, progress, token));
        _editor = editor ?? new RawAssetEditor();
    }

    public async Task<RawCookResult> RunAsync(
        RawCookRequest request,
        IProgress<RawCookProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var steps = new List<RawCookStep>
        {
            new(StepValidate, "Validate paths & raw assets", RawCookStepState.Pending, string.Empty),
            new(StepPrepare, "Prepare staging & import script", RawCookStepState.Pending, string.Empty),
            new(StepBlender, "Blender PSK → FBX", RawCookStepState.Pending, string.Empty),
            new(StepImport, "Unreal Python import into project", RawCookStepState.Pending, string.Empty),
            new(StepCook, "Unreal cook & package", RawCookStepState.Pending, string.Empty),
            new(StepCollect, "Collect cooked assets into library", RawCookStepState.Pending, string.Empty),
        };
        var warnings = new List<string>();
        string? currentStep = null;
        var lastPercent = 0.0;

        void Report(string stepId, RawCookStepState state, double percent, string message, string? logLine = null)
        {
            currentStep = stepId;
            if (state != RawCookStepState.Failed && state != RawCookStepState.Canceled)
            {
                lastPercent = percent;
            }

            var index = steps.FindIndex(step => step.Id == stepId);
            steps[index] = steps[index] with { State = state, Detail = message };
            progress?.Report(new RawCookProgress(stepId, steps[index].Title, state, steps.ToList(), percent, message, logLine));
        }

        try
        {
            // 1. Validate (no files are written before the whole configuration is valid).
            Report(StepValidate, RawCookStepState.Running, 3, "Checking editor, project, Blender and raw asset folder…");
            cancellationToken.ThrowIfCancellationRequested();
            var editorPath = UnrealCookService.ResolveEditorExecutable(request.EditorPath, autoDetect: false)
                ?? throw new InvalidOperationException(
                    "Unreal Editor executable (UnrealEditor-Cmd.exe) was not found. Set UNREAL EDITOR in Settings → PATHS & TOOLS or in the Raw Assets / Cooking tab.");
            var projectPath = RequireProject(request.ProjectPath);
            var projectContent = Path.Combine(Path.GetDirectoryName(projectPath)!, "Content");
            if (!Directory.Exists(projectContent))
            {
                throw new DirectoryNotFoundException(
                    $"The Unreal project has no Content folder: {projectContent}. Create or open the project in Unreal Editor once before cooking.");
            }

            var rawFolder = string.IsNullOrWhiteSpace(request.RawAssetsFolder)
                ? throw new InvalidOperationException("Choose a Raw Assets folder that contains the files to cook.")
                : Path.GetFullPath(request.RawAssetsFolder.Trim().Trim('"'));
            if (!Directory.Exists(rawFolder))
            {
                throw new DirectoryNotFoundException($"Raw assets folder not found: {rawFolder}");
            }

            var pskFiles = Directory.EnumerateFiles(rawFolder, "*.psk", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var psaFiles = Directory.EnumerateFiles(rawFolder, "*.psa", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var orphanPsaFiles = psaFiles
                .Where(psa => !pskFiles.Any(psk => Path.GetFileNameWithoutExtension(psk).Equals(Path.GetFileNameWithoutExtension(psa), StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (orphanPsaFiles.Count > 0)
            {
                throw new InvalidOperationException(
                    $"PSA animation files are not supported by the Onyx cooking pipeline yet: {string.Join(", ", orphanPsaFiles.Select(Path.GetFileName))}. " +
                    "PSA files need a matching PSK mesh with the same name so Blender can export them together as FBX. " +
                    "Onyx creates textures, sounds and meshes (FBX/OBJ/PSK); AnimSequence/AnimMontage creation is not implemented. Remove the orphan PSA files or convert animations with UFMT.");
            }

            var assetFiles = Directory.EnumerateFiles(rawFolder, "*", SearchOption.AllDirectories)
                .Where(RawAssetEditor.IsSupportedAssetFile)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (assetFiles.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No supported raw assets found in {rawFolder}. Supported: PNG/TGA/JPG/BMP textures, WAV/OGG/MP3/FLAC sounds, FBX/OBJ/PSK/GLB/glTF meshes.");
            }

            var documents = assetFiles.Select(path => _editor.Open(path)).ToList();
            var duplicate = documents.GroupBy(document => document.ContentPath, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate is not null)
            {
                throw new InvalidOperationException(
                    $"Two raw files map to the same Unreal package '{duplicate.Key}': {string.Join(", ", duplicate.Select(document => Path.GetFileName(document.FilePath)))}. " +
                    "Rename one file (for example T_Rock_A.png and T_Rock_B.png) and cook again.");
            }

            var needsBlender = documents.Any(document =>
                Path.GetExtension(document.FilePath).Equals(".psk", StringComparison.OrdinalIgnoreCase));
            string? blenderPath = null;
            if (needsBlender)
            {
                if (string.IsNullOrWhiteSpace(request.BlenderPath))
                {
                    var detected = ToolAutoLocator.FindBlender();
                    if (detected is null)
                    {
                        throw new InvalidOperationException(
                            $"PSK/PSA files need Blender. {BlenderCliService.BlenderSetupHint} Setup: {BlenderCliService.BlenderSetupUrl}");
                    }

                    blenderPath = detected.ExecutablePath;
                }
                else
                {
                    blenderPath = Path.GetFullPath(request.BlenderPath.Trim().Trim('"'));
                }

                if (!File.Exists(blenderPath))
                {
                    throw new FileNotFoundException($"Blender executable not found: {blenderPath}", blenderPath);
                }
            }

            var stagingRoot = string.IsNullOrWhiteSpace(request.StagingRoot)
                ? RawCookedLibraryStore.DefaultStagingRoot
                : Path.GetFullPath(request.StagingRoot.Trim().Trim('"'));
            var safeName = UnrealCookServiceSafeName(request.ModName, "OnyxRawCook");
            var workDirectory = Path.Combine(stagingRoot, "RawCook", $"{safeName}_{DateTime.Now:yyyyMMdd_HHmmss_fff}");
            Report(StepValidate, RawCookStepState.Succeeded, 12,
                $"{documents.Count} raw asset(s) validated · editor and project found" +
                (needsBlender ? " · Blender found for PSK/PSA" : string.Empty));

            // 2. Prepare: copy assets to staging and build the UE Python import plan/script.
            Report(StepPrepare, RawCookStepState.Running, 16, "Copying raw assets and writing the Unreal import script…");
            cancellationToken.ThrowIfCancellationRequested();
            var preparedDirectory = Path.Combine(workDirectory, "Prepared");
            var importDirectory = Path.Combine(preparedDirectory, "Imports");
            Directory.CreateDirectory(importDirectory);
            var importItems = new List<RawImportItem>();
            foreach (var document in documents)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var targetName = Path.GetFileName(document.FilePath);
                var target = Path.Combine(importDirectory, targetName);
                File.Copy(document.FilePath, target, overwrite: true);
                var sidecar = RawAssetEditor.SidecarPathFor(document.FilePath);
                if (File.Exists(sidecar))
                {
                    File.Copy(sidecar, RawAssetEditor.SidecarPathFor(target), overwrite: true);
                }

                if (document.Kind == RawAssetKind.Mesh &&
                    Path.GetExtension(document.FilePath).Equals(".psk", StringComparison.OrdinalIgnoreCase))
                {
                    var psaSource = Path.ChangeExtension(document.FilePath, ".psa");
                    if (File.Exists(psaSource))
                    {
                        File.Copy(psaSource, Path.ChangeExtension(target, ".psa"), overwrite: true);
                    }

                    warnings.Add($"{targetName}: PSK/PSA conversion needs the Blender PSK/PSA add-on (same add-on UFMT uses). If Blender reports a missing operator, install it in Blender.");
                }

                importItems.Add(new RawImportItem(document.AssetName, document.Kind, document.ContentPath, target, document.Properties));
            }

            File.WriteAllText(
                Path.Combine(preparedDirectory, "onyx_import_plan.json"),
                JsonSerializer.Serialize(importItems, JsonOptions),
                new UTF8Encoding(false));
            Report(StepPrepare, RawCookStepState.Succeeded, 24, $"Prepared {importItems.Count} asset(s) in {preparedDirectory}");

            // 3. Blender: PSK -> FBX (skipped when no PSK is present).
            var finalItems = new List<RawImportItem>();
            if (!needsBlender)
            {
                Report(StepBlender, RawCookStepState.Skipped, 30, "No PSK files — Blender conversion skipped.");
                finalItems.AddRange(importItems);
            }
            else
            {
                Report(StepBlender, RawCookStepState.Running, 28, "Converting PSK files to FBX with Blender…");
                var convertedDirectory = Path.Combine(preparedDirectory, "Converted");
                Directory.CreateDirectory(convertedDirectory);
                var convertedCount = 0;
                var blenderScript = Path.Combine(preparedDirectory, "onyx_blender_convert.py");
                File.WriteAllText(blenderScript, BlenderConversionScript, new UTF8Encoding(false));
                foreach (var item in importItems)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var extension = Path.GetExtension(item.SourceFile);
                    if (!extension.Equals(".psk", StringComparison.OrdinalIgnoreCase))
                    {
                        finalItems.Add(item);
                        continue;
                    }

                    var fbxPath = Path.Combine(convertedDirectory, item.AssetName + ".fbx");
                    var psaPath = Path.ChangeExtension(item.SourceFile, ".psa");
                    var blenderArguments = new List<string> { "--background", "--python", blenderScript, "--", item.SourceFile, fbxPath };
                    if (File.Exists(psaPath))
                    {
                        blenderArguments.Add(psaPath);
                    }

                    var result = await _processRunner.RunAsync(
                        blenderPath!,
                        blenderArguments,
                        preparedDirectory,
                        TimeSpan.FromMinutes(15),
                        new InlineProgress<string>(line => progress?.Report(new RawCookProgress(
                            StepBlender, steps[2].Title, RawCookStepState.Running, steps.ToList(), 30, "Blender output", line))),
                        cancellationToken);
                    if (!result.Succeeded || !File.Exists(fbxPath))
                    {
                        throw new InvalidOperationException(
                            $"Blender PSK conversion failed for {Path.GetFileName(item.SourceFile)} (exit {result.ExitCode}). " +
                            "Install the Blender PSK add-on or convert the mesh to FBX manually. " + Tail(result.OutputLines));
                    }

                    finalItems.Add(item with { SourceFile = fbxPath, Skeletal = true });
                    convertedCount++;
                }

                Report(StepBlender, RawCookStepState.Succeeded, 38, $"Converted {convertedCount} PSK file(s) to FBX");
            }

            // 4. Unreal Python import.
            var importScriptPath = Path.Combine(preparedDirectory, "onyx_import_assets.py");
            File.WriteAllText(importScriptPath, RawImportScriptBuilder.Build(finalItems), new UTF8Encoding(false));
            Report(StepImport, RawCookStepState.Running, 42, $"Importing {finalItems.Count} asset(s) through Unreal PythonScriptCommandlet…");
            cancellationToken.ThrowIfCancellationRequested();
            var projectDirectory = Path.GetDirectoryName(projectPath)!;
            var importArguments = new[]
            {
                projectPath,
                "-run=PythonScriptCommandlet",
                $"-script={importScriptPath}",
                "-NullRHI",
                "-NoWindow",
                "-Silent",
            };
            var importLogPath = Path.Combine(workDirectory, "Logs");
            Directory.CreateDirectory(importLogPath);
            var importResult = await _processRunner.RunAsync(
                editorPath,
                importArguments,
                projectDirectory,
                request.Timeout,
                new InlineProgress<string>(line => progress?.Report(new RawCookProgress(
                    StepImport, steps[3].Title, RawCookStepState.Running, steps.ToList(), 45, "Unreal import output", line))),
                cancellationToken);
            File.WriteAllLines(Path.Combine(importLogPath, "import.log"), importResult.OutputLines, new UTF8Encoding(false));
            if (importResult.Canceled || cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            if (!importResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Unreal Python import failed (exit {importResult.ExitCode}). " +
                    "Make sure the Python Editor Script Plugin is enabled in your .uproject. " + Tail(importResult.OutputLines));
            }

            Report(StepImport, RawCookStepState.Succeeded, 55, $"Unreal imported {finalItems.Count} asset(s) into /Game/OnyxCooked.");

            // 5. Unreal cook + package via existing UnrealCookService.
            Report(StepCook, RawCookStepState.Running, 58, "Starting Unreal cook & package…");
            cancellationToken.ThrowIfCancellationRequested();
            var cookRequest = new UnrealCookRequest
            {
                EditorPath = editorPath,
                ProjectPath = projectPath,
                StagingRoot = stagingRoot,
                ModName = safeName,
                ContainerOutput = request.ContainerOutput,
                PaksFolder = request.Deploy ? request.PaksFolder : null,
                TargetPlatform = string.IsNullOrWhiteSpace(request.TargetPlatform) ? UnrealCookService.DefaultTargetPlatform : request.TargetPlatform,
                Iterate = request.Iterate,
                Timeout = request.Timeout,
                RepakPath = request.RepakPath,
                RetocPath = request.RetocPath,
            };
            var cookProgress = new InlineProgress<UnrealCookProgress>(value =>
            {
                var percent = 58 + Math.Clamp(value.Percent, 0, 100) * 0.24;
                progress?.Report(new RawCookProgress(
                    StepCook, steps[4].Title, RawCookStepState.Running, steps.ToList(), percent, value.Message, value.LogLine));
            });
            var cookResult = await _cookInvoker(cookRequest, cookProgress, cancellationToken);
            warnings.AddRange(cookResult.Warnings);
            Report(StepCook, RawCookStepState.Succeeded, 84,
                $"Unreal cook finished · package: {cookResult.Package.PrimaryOutputPath}");

            // 6. Collect only the imported raw assets from the cooked staging tree into the library.
            Report(StepCollect, RawCookStepState.Running, 88, "Collecting cooked packages into the raw asset library…");
            cancellationToken.ThrowIfCancellationRequested();
            var libraryRoot = RawCookedLibraryStore.GetLibraryRoot(stagingRoot);
            var cookedContent = Path.Combine(cookResult.Package.StagingDirectory, "FortniteGame", "Content");
            var collected = new List<RawCookedAsset>();
            foreach (var item in finalItems)
            {
                var relativeBase = item.ContentPath.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase)
                    ? item.ContentPath["/Game/".Length..]
                    : item.ContentPath.TrimStart('/');
                var sourceStem = Path.Combine(cookedContent, relativeBase.Replace('/', Path.DirectorySeparatorChar));
                var packageFiles = new[] { ".uasset", ".uexp", ".ubulk", ".uptnl" }
                    .Select(extension => sourceStem + extension)
                    .Where(File.Exists)
                    .ToList();
                if (!packageFiles.Any(file => file.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException(
                        $"Cooking finished, but no cooked .uasset was found for '{item.AssetName}' (expected {relativeBase}.uasset under {cookedContent}). " +
                        "Check that the asset imported into the right Content path and that the cook included /Game/OnyxCooked.");
                }

                var id = relativeBase.Replace('/', '_');
                var assetLibraryRoot = Path.Combine(libraryRoot, "packages", id);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(assetLibraryRoot, relativeBase))!);
                if (item.Skeletal)
                {
                    // PSK skeletal mesh imports create a companion Skeleton asset in the same folder.
                    var contentDirectory = Path.GetDirectoryName(sourceStem)!;
                    if (Directory.Exists(contentDirectory))
                    {
                        var companionPrefix = item.AssetName + "_Skeleton";
                        foreach (var companion in Directory.EnumerateFiles(contentDirectory, companionPrefix + ".*")
                                     .Where(path => new[] { ".uasset", ".uexp", ".ubulk", ".uptnl" }
                                         .Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                                     .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                        {
                            if (packageFiles.Contains(companion, StringComparer.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            packageFiles.Add(companion);
                        }
                    }
                }

                var files = new List<string>();
                foreach (var file in packageFiles)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    var destination = Path.Combine(assetLibraryRoot, Path.GetRelativePath(cookedContent, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(file, destination, overwrite: true);
                    files.Add(Path.GetRelativePath(assetLibraryRoot, destination).Replace('\\', '/'));
                }

                collected.Add(new RawCookedAsset
                {
                    Id = id,
                    AssetName = item.AssetName,
                    Kind = item.Kind.ToString(),
                    ContentPath = item.ContentPath,
                    ContentRelativeBase = relativeBase,
                    SourcePath = documents.First(document => document.AssetName == item.AssetName).FilePath,
                    LibraryRoot = assetLibraryRoot,
                    Files = files,
                    CookedUtc = DateTimeOffset.UtcNow,
                    Properties = item.Properties,
                });
            }

            var manifestPath = RawCookedLibraryStore.Merge(stagingRoot, collected);
            Report(StepCollect, RawCookStepState.Succeeded, 100,
                $"{collected.Count} cooked raw asset(s) added to the library. Open Item Modding → Item Studio and press INSERT COOKED RAW ASSET.");

            return new RawCookResult(
                safeName,
                workDirectory,
                importScriptPath,
                manifestPath,
                cookResult,
                collected,
                steps.ToList(),
                warnings);
        }
        catch (OperationCanceledException)
        {
            if (currentStep is { } stepId)
            {
                var index = steps.FindIndex(step => step.Id == stepId);
                if (index >= 0 && steps[index].State is RawCookStepState.Running or RawCookStepState.Pending)
                {
                    steps[index] = steps[index] with { State = RawCookStepState.Canceled, Detail = "Canceled by user." };
                }
            }

            progress?.Report(new RawCookProgress(
                currentStep ?? StepValidate,
                steps[Math.Max(0, steps.FindIndex(step => step.Id == (currentStep ?? StepValidate)))].Title,
                RawCookStepState.Canceled,
                steps.ToList(),
                lastPercent,
                "Raw asset cooking canceled. Already prepared files stay in the staging folder."));
            throw;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            if (currentStep is { } canceledStep)
            {
                var canceledIndex = steps.FindIndex(step => step.Id == canceledStep);
                if (canceledIndex >= 0)
                {
                    steps[canceledIndex] = steps[canceledIndex] with { State = RawCookStepState.Canceled, Detail = "Canceled by user." };
                    progress?.Report(new RawCookProgress(canceledStep, steps[canceledIndex].Title, RawCookStepState.Canceled, steps.ToList(), lastPercent, "Raw asset cooking canceled."));
                }
            }

            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception)
        {
            if (currentStep is { } stepId)
            {
                var index = steps.FindIndex(step => step.Id == stepId);
                if (index >= 0)
                {
                    steps[index] = steps[index] with { State = RawCookStepState.Failed, Detail = exception.Message };
                    progress?.Report(new RawCookProgress(stepId, steps[index].Title, RawCookStepState.Failed, steps.ToList(), lastPercent, exception.Message));
                }
            }

            throw;
        }
    }

    public const string BlenderConversionScript = BlenderCliService.BlenderScript;

    private static string RequireProject(string? configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            throw new InvalidOperationException(
                "No Unreal project (.uproject) is configured. Set UNREAL PROJECT in Settings → PATHS & TOOLS or in the Raw Assets / Cooking tab.");
        }

        var full = Path.GetFullPath(configuredPath.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Unreal project (.uproject) not found: {full}", full);
        }

        if (!full.EndsWith(".uproject", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unreal project must be a .uproject file: {full}");
        }

        return full;
    }

    private static string UnrealCookServiceSafeName(string? name, string fallback)
    {
        var raw = string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();
        var clean = new string(raw.Select(character => char.IsLetterOrDigit(character) || character == '_' ? character : '_').ToArray()).Trim('_');
        return clean.Length == 0 ? fallback : clean;
    }

    private static string Tail(IReadOnlyList<string> lines)
    {
        var tail = lines.Where(line => !string.IsNullOrWhiteSpace(line)).TakeLast(6).ToList();
        return tail.Count == 0 ? "No output was captured." : "Last output: " + string.Join(" | ", tail);
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;
        public InlineProgress(Action<T> handler) => _handler = handler;
        public void Report(T value) => _handler(value);
    }
}
