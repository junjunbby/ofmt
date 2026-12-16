using System.Text;

namespace OnyxStudio.Weapons.Services;

public sealed record RetocConversionResult(
    string Operation,
    int ExitCode,
    string StdOut,
    string StdErr,
    IReadOnlyList<string> OutputFiles);

/// <summary>
/// retoc wrapper for IoStore containers (UE4_26). Every call requires the real retoc executable;
/// when it is missing the service fails with a download hint instead of simulating a container.
/// </summary>
public sealed class RetocToolService
{
    public const string DefaultVersion = "UE4_26";
    public const string DownloadUrl = "https://github.com/trumank/retoc/releases";
    public const string MissingMessage =
        "retoc was not found on this PC. IoStore read/pack/convert needs retoc_cli. " +
        "Set retoc.exe in Settings → PATHS & TOOLS → RETOC, or download it from https://github.com/trumank/retoc/releases and add retoc to PATH or %USERPROFILE%\\.cargo\\bin.";

    private readonly ExternalTool? _retoc;

    public RetocToolService(ExternalTool? retoc = null, bool autoDetect = true, string? configuredRetocPath = null)
    {
        _retoc = autoDetect && retoc is null ? IoStorePackService.FindRetoc(configuredRetocPath) : retoc;
    }

    public bool IsAvailable => _retoc is not null && File.Exists(_retoc.ExecutablePath);

    public string? ExecutablePath => IsAvailable ? _retoc!.ExecutablePath : null;

    public ExternalCommandResult Info(string utocPath)
    {
        var tool = RequireTool();
        var fullPath = RequireFile(utocPath, ".utoc");
        return ExternalToolLocator.Run(tool.ExecutablePath, ["info", fullPath], TimeSpan.FromSeconds(60));
    }

    public ExternalCommandResult List(string utocPath)
    {
        var tool = RequireTool();
        var fullPath = RequireFile(utocPath, ".utoc");
        return ExternalToolLocator.Run(tool.ExecutablePath, ["list", fullPath], TimeSpan.FromSeconds(60));
    }

    public ExternalCommandResult Verify(string utocPath)
    {
        var tool = RequireTool();
        var fullPath = RequireFile(utocPath, ".utoc");
        return ExternalToolLocator.Run(tool.ExecutablePath, ["verify", fullPath], TimeSpan.FromMinutes(5));
    }

    public RetocConversionResult ToLegacy(
        string inputPaksOrUtoc,
        string outputDirectory,
        string version = DefaultVersion,
        IEnumerable<string>? filters = null,
        bool includeShaders = false)
    {
        var tool = RequireTool();
        var input = Path.GetFullPath(inputPaksOrUtoc);
        if (!Directory.Exists(input) && !File.Exists(input))
        {
            throw new FileNotFoundException("retoc input container/folder not found.", input);
        }

        var output = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(output);
        var arguments = new List<string> { "to-legacy", "--version", version };
        if (!includeShaders)
        {
            arguments.Add("--no-shaders");
        }

        foreach (var filter in (filters ?? []).Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            arguments.Add("--filter");
            arguments.Add(filter);
        }

        arguments.Add(input);
        arguments.Add(output);
        var result = ExternalToolLocator.Run(tool.ExecutablePath, arguments, TimeSpan.FromMinutes(10));
        if (!result.Success)
        {
            throw new InvalidDataException(
                $"retoc to-legacy failed (exit {result.ExitCode}): {Truncate(result.CombinedOutput, 800)}");
        }

        var outputs = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new RetocConversionResult("to-legacy", result.ExitCode, result.StdOut, result.StdErr, outputs);
    }

    public RetocConversionResult ToZen(
        string stagingRoot,
        string outputUtocPath,
        string version = DefaultVersion)
    {
        var tool = RequireTool();
        var staging = Path.GetFullPath(stagingRoot);
        if (!Directory.Exists(staging))
        {
            throw new DirectoryNotFoundException($"retoc staging folder not found: {staging}");
        }

        var utoc = Path.GetFullPath(outputUtocPath);
        Directory.CreateDirectory(Path.GetDirectoryName(utoc)!);
        var result = ExternalToolLocator.Run(
            tool.ExecutablePath,
            ["to-zen", "--version", version, staging, utoc],
            TimeSpan.FromMinutes(5));
        if (!result.Success)
        {
            throw new InvalidDataException(
                $"retoc to-zen failed (exit {result.ExitCode}): {Truncate(result.CombinedOutput, 800)}");
        }

        var ucas = Path.ChangeExtension(utoc, ".ucas");
        var pak = Path.ChangeExtension(utoc, ".pak");
        var outputs = new[] { utoc, ucas, pak }.Where(File.Exists).ToList();
        return new RetocConversionResult("to-zen", result.ExitCode, result.StdOut, result.StdErr, outputs);
    }

    private ExternalTool RequireTool()
    {
        if (!IsAvailable)
        {
            throw new InvalidOperationException(MissingMessage);
        }

        return _retoc!;
    }

    private static string RequireFile(string path, string extension)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException($"A {extension} file path is required.", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"File not found: {fullPath}", fullPath);
        }

        if (!fullPath.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Expected a {extension} file.");
        }

        return fullPath;
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "(no output)";
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength] + "…";
    }
}
