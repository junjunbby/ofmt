using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Runtime.Retoc;

public enum RetocExecutionMode
{
    Native,
    ExternalRetoc,
}

public sealed record RetocProgress(
    string Operation,
    double Percent,
    string Message,
    RetocExecutionMode Mode,
    string? LogLine = null);

public sealed record RetocOperationResult(
    string Operation,
    RetocExecutionMode Mode,
    string Message,
    IReadOnlyList<string> OutputFiles,
    IReadOnlyList<string> Verification,
    int ExitCode = 0);

public sealed record RetocPackRequest
{
    public string StagingDirectory { get; init; } = string.Empty;
    public string OutputDirectory { get; init; } = string.Empty;
    public string PakBaseName { get; init; } = "OnyxRaw_P";
    public WeaponContainerOutput ContainerOutput { get; init; } = WeaponContainerOutput.ClassicPak;
    public string Version { get; init; } = RetocEngine.DefaultVersion;
    public string? RetocPath { get; init; }
    public string? RepakPath { get; init; }
}

/// <summary>
/// One entry point for retoc-style container work:
/// classic .pak pack/unpack is fully native (built-in PakBuilder/PakReader, no external tool).
/// IoStore .utoc/.ucas pack/unpack and Legacy ↔ Zen conversion use the retoc engine:
/// when a retoc executable is configured/found it is wrapped behind this API with progress and
/// clear errors; when it is missing the failure names the exact download source and the native
/// classic .pak alternative. retoc itself is an external tool (not embedded in Onyx).
/// </summary>
public sealed class RetocEngine
{
    public const string DefaultVersion = RetocToolService.DefaultVersion;
    public const string RetocDownloadUrl = RetocToolService.DownloadUrl;

    private readonly string? _retocPath;
    private readonly string? _repakPath;
    private readonly bool _autoDetect;

    public RetocEngine(string? retocPath = null, string? repakPath = null, bool autoDetect = true)
    {
        _retocPath = retocPath;
        _repakPath = repakPath;
        _autoDetect = autoDetect;
    }

    public string? ExternalRetocPath => new RetocToolService(autoDetect: _autoDetect, configuredRetocPath: _retocPath).ExecutablePath;

    public bool ExternalRetocAvailable => ExternalRetocPath is not null;

    public string CapabilitySummary =>
        $"Native classic .pak pack/unpack/verify (built-in PakBuilder/PakReader). " +
        $"IoStore .utoc/.ucas and Legacy ↔ Zen: {(ExternalRetocAvailable ? "retoc found" : "retoc not found — set RETOC.EXE in Settings or install retoc")}.";

    public RetocOperationResult Pack(RetocPackRequest request, IProgress<RetocProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(request.StagingDirectory) || !Directory.Exists(request.StagingDirectory))
        {
            throw new DirectoryNotFoundException($"Staging directory not found: {request.StagingDirectory}");
        }

        if (string.IsNullOrWhiteSpace(request.OutputDirectory))
        {
            throw new ArgumentException("An output directory is required.", nameof(request));
        }

        var outputDirectory = Path.GetFullPath(request.OutputDirectory);
        Directory.CreateDirectory(outputDirectory);
        var pakBaseName = string.IsNullOrWhiteSpace(request.PakBaseName) ? "OnyxRaw_P" : request.PakBaseName.Trim();
        if (!pakBaseName.EndsWith("_P", StringComparison.OrdinalIgnoreCase))
        {
            pakBaseName += "_P";
        }

        return request.ContainerOutput == WeaponContainerOutput.IoStore
            ? PackIoStore(request, outputDirectory, pakBaseName, progress, cancellationToken)
            : PackClassic(request, outputDirectory, pakBaseName, progress, cancellationToken);
    }

    private RetocOperationResult PackClassic(RetocPackRequest request, string outputDirectory, string pakBaseName, IProgress<RetocProgress>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(new RetocProgress("pack", 10, "Packing staging folder as classic .pak with the built-in PakBuilder…", RetocExecutionMode.Native));
        cancellationToken.ThrowIfCancellationRequested();
        var output = Path.Combine(outputDirectory, pakBaseName + ".pak");
        var result = PakPackService.CreateClassicPak(request.StagingDirectory, output, request.RepakPath ?? _repakPath);
        progress?.Report(new RetocProgress("pack", 100, $"Classic .pak written and verified: {result.PakPath}", RetocExecutionMode.Native));
        return new RetocOperationResult(
            "pack",
            RetocExecutionMode.Native,
            $"Packed {result.Entries.Count} file(s) into classic .pak (no retoc needed).",
            [result.PakPath],
            result.Verification);
    }

    private RetocOperationResult PackIoStore(RetocPackRequest request, string outputDirectory, string pakBaseName, IProgress<RetocProgress>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(new RetocProgress("pack", 10, "Packing staging folder as IoStore container through the retoc engine…", RetocExecutionMode.ExternalRetoc));
        cancellationToken.ThrowIfCancellationRequested();
        var service = CreateRetocService();
        if (!service.IsAvailable)
        {
            throw new InvalidOperationException(
                $"IoStore packing needs retoc (retoc-cli), but retoc was not found. {RetocToolService.MissingMessage} " +
                "Alternative: pack as classic .pak — that works natively without retoc.");
        }

        var result = IoStorePackService.CreateIoStoreContainer(request.StagingDirectory, outputDirectory, pakBaseName, request.RetocPath ?? _retocPath, request.Version);
        progress?.Report(new RetocProgress("pack", 100, $"IoStore container written: {result.UtocPath}", RetocExecutionMode.ExternalRetoc));
        return new RetocOperationResult(
            "pack",
            RetocExecutionMode.ExternalRetoc,
            "Packed IoStore container (.utoc/.ucas/.pak) through retoc to-zen.",
            result.OutputFiles,
            result.Verification);
    }

    /// <summary>Unpacks a classic .pak natively, or an IoStore .utoc via retoc to-legacy + native extraction.</summary>
    public RetocOperationResult Unpack(string containerPath, string outputDirectory, string version = DefaultVersion, IProgress<RetocProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(containerPath))
        {
            throw new ArgumentException("A .pak or .utoc path is required.", nameof(containerPath));
        }

        var input = Path.GetFullPath(containerPath.Trim().Trim('"'));
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Container not found: {input}", input);
        }

        var output = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(output);
        if (input.EndsWith(".pak", StringComparison.OrdinalIgnoreCase))
        {
            progress?.Report(new RetocProgress("unpack", 15, "Unpacking classic .pak with the built-in PakReader…", RetocExecutionMode.Native));
            cancellationToken.ThrowIfCancellationRequested();
            var nativeExtracted = new PakToolService(autoDetect: false, repak: null).ExtractPak(input, output);
            progress?.Report(new RetocProgress("unpack", 100, $"Extracted {nativeExtracted.Count} file(s) natively from {Path.GetFileName(input)}.", RetocExecutionMode.Native));
            return new RetocOperationResult(
                "unpack",
                RetocExecutionMode.Native,
                $"Unpacked {nativeExtracted.Count} file(s) from classic .pak with the built-in PakReader (no retoc needed).",
                nativeExtracted,
                [$"Native PakReader extraction: {nativeExtracted.Count} file(s)", $"Output: {output}"]);
        }

        if (!input.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Expected a classic .pak or an IoStore .utoc file.");
        }

        var service = CreateRetocService();
        if (!service.IsAvailable)
        {
            throw new InvalidOperationException(
                $"IoStore unpack needs retoc (retoc-cli), but retoc was not found. {RetocToolService.MissingMessage} " +
                "Classic .pak files can be unpacked natively without retoc.");
        }

        progress?.Report(new RetocProgress("unpack", 15, "Converting IoStore to legacy .pak files through retoc to-legacy…", RetocExecutionMode.ExternalRetoc));
        cancellationToken.ThrowIfCancellationRequested();
        var legacyDirectory = Path.Combine(
            Path.GetDirectoryName(output)!,
            "." + Path.GetFileName(output.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) + "_legacy_tmp_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(legacyDirectory);
        try
        {
            var legacy = service.ToLegacy(input, legacyDirectory, version, filters: null, includeShaders: false);
            var paks = legacy.OutputFiles.Where(file => file.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)).OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToList();
            progress?.Report(new RetocProgress("unpack", 65, $"retoc produced {paks.Count} legacy .pak file(s); extracting with the built-in PakReader…", RetocExecutionMode.ExternalRetoc));
            var extracted = new List<string>();
            foreach (var pak in paks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                extracted.AddRange(new PakToolService(autoDetect: false, repak: null).ExtractPak(pak, output));
            }

            progress?.Report(new RetocProgress("unpack", 100, $"Extracted {extracted.Count} file(s) from IoStore.", RetocExecutionMode.ExternalRetoc));
            return new RetocOperationResult(
                "unpack",
                RetocExecutionMode.ExternalRetoc,
                $"Unpacked IoStore container via retoc to-legacy ({version}) and extracted {extracted.Count} file(s).",
                extracted,
                [$"retoc to-legacy --version {version}", $"Legacy paks: {paks.Count}", $"Output: {output}"],
                legacy.ExitCode);
        }
        finally
        {
            try
            {
                if (Directory.Exists(legacyDirectory))
                {
                    Directory.Delete(legacyDirectory, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public RetocOperationResult ToZen(string stagingDirectory, string outputUtocPath, string version = DefaultVersion, IProgress<RetocProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var staging = Path.GetFullPath(stagingDirectory);
        if (!Directory.Exists(staging))
        {
            throw new DirectoryNotFoundException($"retoc staging folder not found: {staging}");
        }

        progress?.Report(new RetocProgress("to-zen", 10, $"Converting staged legacy assets to Zen/IoStore (retoc to-zen --version {version})…", RetocExecutionMode.ExternalRetoc));
        cancellationToken.ThrowIfCancellationRequested();
        var service = CreateRetocService();
        if (!service.IsAvailable)
        {
            throw new InvalidOperationException(
                $"Legacy → Zen conversion needs retoc (retoc-cli), but retoc was not found. {RetocToolService.MissingMessage} " +
                "Classic .pak output works natively without retoc.");
        }

        var result = service.ToZen(staging, outputUtocPath, version);
        progress?.Report(new RetocProgress("to-zen", 100, $"Zen/IoStore container written: {Path.GetFileName(outputUtocPath)}", RetocExecutionMode.ExternalRetoc));
        return new RetocOperationResult(
            "to-zen",
            RetocExecutionMode.ExternalRetoc,
            $"Converted to Zen/IoStore via retoc to-zen ({version}).",
            result.OutputFiles,
            [$"retoc to-zen --version {version}", $"Output files: {result.OutputFiles.Count}"],
            result.ExitCode);
    }

    public RetocOperationResult ToLegacy(
        string inputPaksOrUtoc,
        string outputDirectory,
        string version = DefaultVersion,
        IEnumerable<string>? filters = null,
        bool includeShaders = false,
        IProgress<RetocProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var input = Path.GetFullPath(inputPaksOrUtoc);
        if (!Directory.Exists(input) && !File.Exists(input))
        {
            throw new FileNotFoundException("retoc input container/folder not found.", input);
        }

        var output = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(output);
        var filterList = (filters ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
        if (File.Exists(input) && input.EndsWith(".pak", StringComparison.OrdinalIgnoreCase))
        {
            progress?.Report(new RetocProgress("to-legacy", 20, "Input is already a legacy .pak — extracting natively with the built-in PakReader…", RetocExecutionMode.Native));
            cancellationToken.ThrowIfCancellationRequested();
            var extracted = new PakToolService(autoDetect: false, repak: null).ExtractPak(input, output);
            progress?.Report(new RetocProgress("to-legacy", 100, $"Legacy content ready: {extracted.Count} file(s).", RetocExecutionMode.Native));
            return new RetocOperationResult(
                "to-legacy",
                RetocExecutionMode.Native,
                "Legacy .pak extracted natively; no Legacy ↔ Zen conversion was needed.",
                extracted,
                [$"Native PakReader extraction: {extracted.Count} file(s)", $"Output: {output}"]);
        }

        if (Directory.Exists(input))
        {
            var legacyPaks = Directory.EnumerateFiles(input, "*.pak", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var hasIoStore = Directory.EnumerateFiles(input, "*.utoc", SearchOption.AllDirectories).Any();
            if (!hasIoStore && legacyPaks.Count > 0)
            {
                progress?.Report(new RetocProgress("to-legacy", 15, $"Folder contains {legacyPaks.Count} legacy .pak file(s) and no IoStore — extracting natively with the built-in PakReader…", RetocExecutionMode.Native));
                var nativeFiles = new List<string>();
                var reader = new PakToolService(autoDetect: false, repak: null);
                foreach (var pak in legacyPaks)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    nativeFiles.AddRange(reader.ExtractPak(pak, output));
                }

                progress?.Report(new RetocProgress("to-legacy", 100, $"Legacy content ready: {nativeFiles.Count} file(s).", RetocExecutionMode.Native));
                return new RetocOperationResult(
                    "to-legacy",
                    RetocExecutionMode.Native,
                    $"Legacy .pak folder extracted natively ({legacyPaks.Count} pak file(s)); no Legacy ↔ Zen conversion was needed.",
                    nativeFiles,
                    [$"Native PakReader extraction: {nativeFiles.Count} file(s) from {legacyPaks.Count} pak(s)", $"Output: {output}"]);
            }
        }

        progress?.Report(new RetocProgress("to-legacy", 10, $"Converting Zen/IoStore to legacy (retoc to-legacy --version {version})…", RetocExecutionMode.ExternalRetoc));
        cancellationToken.ThrowIfCancellationRequested();
        var service = CreateRetocService();
        if (!service.IsAvailable)
        {
            throw new InvalidOperationException(
                $"Zen → Legacy conversion needs retoc (retoc-cli), but retoc was not found. {RetocToolService.MissingMessage} " +
                "Classic .pak files can be unpacked natively without retoc.");
        }

        var result = service.ToLegacy(input, output, version, filterList, includeShaders);
        progress?.Report(new RetocProgress("to-legacy", 100, $"Legacy output written: {result.OutputFiles.Count} file(s).", RetocExecutionMode.ExternalRetoc));
        return new RetocOperationResult(
            "to-legacy",
            RetocExecutionMode.ExternalRetoc,
            $"Converted to legacy via retoc to-legacy ({version}).",
            result.OutputFiles,
            [$"retoc to-legacy --version {version}", $"Output files: {result.OutputFiles.Count}", $"Output: {output}"],
            result.ExitCode);
    }

    public RetocOperationResult Inspect(string containerPath, IProgress<RetocProgress>? progress = null)
    {
        var input = Path.GetFullPath(containerPath.Trim().Trim('"'));
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Container not found: {input}", input);
        }

        if (input.EndsWith(".pak", StringComparison.OrdinalIgnoreCase))
        {
            var service = new PakToolService(repak: null, autoDetect: false);
            var info = service.ReadPak(input);
            var files = service.ListPak(input);
            return new RetocOperationResult(
                "inspect",
                RetocExecutionMode.Native,
                $"Classic .pak: version {info.Version}, mount '{info.MountPoint}', {info.FileCount} file(s), {info.SizeBytes} bytes.",
                [input],
                files);
        }

        var retoc = CreateRetocService();
        if (!retoc.IsAvailable)
        {
            throw new InvalidOperationException($"IoStore inspect needs retoc (retoc-cli), but retoc was not found. {RetocToolService.MissingMessage}");
        }

        var result = retoc.Info(input);
        return new RetocOperationResult(
            "inspect",
            RetocExecutionMode.ExternalRetoc,
            "Inspected IoStore container through retoc info.",
            [input],
            result.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries),
            result.ExitCode);
    }

    private RetocToolService CreateRetocService() =>
        new(configuredRetocPath: _retocPath, autoDetect: _autoDetect);
}
