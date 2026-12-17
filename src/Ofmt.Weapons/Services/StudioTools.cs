using Ofmt.Core;
using System.Diagnostics;

namespace Ofmt.Weapons.Services;

public enum StudioToolKind
{
    UAssetGui = 0,
    FModel = 1,
    Repak = 2,
    Retoc = 3,
    Blender = 4,
}

public sealed record StudioToolInfo(
    StudioToolKind Kind,
    string Name,
    bool Found,
    string? ExecutablePath,
    string? Version,
    string Message,
    string DownloadUrl,
    string DownloadHint,
    IReadOnlyList<string> SearchedLocations);

public sealed record StudioToolDetectionOptions
{
    /// <summary>Additional folders to search before the system paths (useful for portable tools and tests).</summary>
    public IReadOnlyList<string>? SearchDirectories { get; init; }

    public bool IncludeSystemPaths { get; init; } = true;

    public bool ProbeVersions { get; init; } = true;

    public IReadOnlyDictionary<StudioToolKind, string>? ConfiguredPaths { get; init; }

    /// <summary>Fall back to the repak/retoc binaries bundled with OFMT when no installed or configured copy is found.</summary>
    public bool IncludeBundledTools { get; init; } = true;
}

/// <summary>
/// Locates UAssetGUI, FModel, repak, retoc and Blender on the local PC.
/// Nothing is downloaded and no missing tool is replaced by a fake result.
/// </summary>
public sealed class StudioToolDetector
{
    private static readonly Dictionary<StudioToolKind, (string Name, string[] Executables, string Url, string Hint, string EnvSuffix)> Definitions = new()
    {
        [StudioToolKind.UAssetGui] = (
            "UAssetGUI",
            ["UAssetGUI.exe", "UAssetGUI"],
            "https://github.com/atenfyr/UAssetGUI/releases",
            "Download UAssetGUI, extract it into a folder on your PC and add that folder to PATH (or set OFMT_UASSETGUI to UAssetGUI.exe). OFMT can still edit assets without it.",
            "UASSETGUI"),
        [StudioToolKind.FModel] = (
            "FModel",
            ["FModel.exe", "FModel"],
            "https://fmodel.app/",
            "Download FModel, select your own Fortnite Paks folder in FModel and export the assets you need. OFMT reads exported .uasset files with its own reader when FModel is absent.",
            "FMODEL"),
        [StudioToolKind.Repak] = (
            "repak",
            ["repak.exe", "repak"],
            "https://github.com/trumank/repak/releases",
            "repak 0.2.3 is bundled with OFMT and extracted automatically into the Tools folder. A configured path or PATH entry still wins.",
            "REPAK"),
        [StudioToolKind.Retoc] = (
            "retoc",
            ["retoc.exe", "retoc"],
            "https://github.com/trumank/retoc/releases",
            "retoc 0.1.5 is bundled with OFMT and extracted automatically into the Tools folder. A configured path or PATH entry still wins.",
            "RETOC"),
        [StudioToolKind.Blender] = (
            "Blender",
            ["blender.exe", "blender"],
            "https://www.blender.org/download/",
            "Download Blender and add blender.exe to PATH (or set OFMT_BLENDER). Blender is used for FBX model export/import verification.",
            "BLENDER"),
    };

    private readonly IReadOnlyList<string> _extraDirectories;

    public StudioToolDetector(IEnumerable<string>? extraDirectories = null)
    {
        _extraDirectories = (extraDirectories ?? [])
            .Where(directory => !string.IsNullOrWhiteSpace(directory))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<StudioToolInfo> DetectAll(StudioToolDetectionOptions? options = null)
    {
        options ??= new StudioToolDetectionOptions();
        return Enum.GetValues<StudioToolKind>().Select(kind => Detect(kind, options)).ToList();
    }

    public StudioToolInfo Detect(StudioToolKind kind, StudioToolDetectionOptions? options = null)
    {
        options ??= new StudioToolDetectionOptions();
        var definition = Definitions[kind];
        var searched = new List<string>();
        string? found = null;

        if (options.ConfiguredPaths is not null &&
            options.ConfiguredPaths.TryGetValue(kind, out var configured) &&
            !string.IsNullOrWhiteSpace(configured))
        {
            var full = SafeFullPath(configured);
            searched.Add(full ?? configured);
            if (full is not null && File.Exists(full))
            {
                found = full;
            }
        }

        var environmentOverride = OfmtIdentity.GetEnvironmentVariable(definition.EnvSuffix);
        if (found is null && !string.IsNullOrWhiteSpace(environmentOverride))
        {
            var full = SafeFullPath(environmentOverride);
            searched.Add(full ?? environmentOverride);
            if (full is not null && File.Exists(full))
            {
                found = full;
            }
        }

        var directories = new List<string>();
        directories.AddRange(_extraDirectories);
        if (options.SearchDirectories is not null)
        {
            directories.AddRange(options.SearchDirectories.Where(directory => !string.IsNullOrWhiteSpace(directory)));
        }

        if (options.IncludeSystemPaths)
        {
            directories.AddRange(DefaultSearchDirectories(kind));
        }

        foreach (var directory in directories
                     .Select(SafeFullPath)
                     .Where(directory => !string.IsNullOrWhiteSpace(directory))
                     .Select(directory => directory!)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(directory))
            {
                continue;
            }

            if (!searched.Contains(directory, StringComparer.OrdinalIgnoreCase))
            {
                searched.Add(directory);
            }

            if (found is not null)
            {
                continue;
            }

            foreach (var executable in definition.Executables)
            {
                string candidate;
                try
                {
                    candidate = Path.Combine(directory, executable);
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    continue;
                }

                if (File.Exists(candidate))
                {
                    found = Path.GetFullPath(candidate);
                    break;
                }
            }

            if (found is null && kind == StudioToolKind.Blender)
            {
                found = FindNestedBlender(directory);
            }
        }

        if (found is null && options.IncludeBundledTools && OperatingSystem.IsWindows() &&
            (kind is StudioToolKind.Repak or StudioToolKind.Retoc))
        {
            var bundled = kind == StudioToolKind.Repak ? BundledTools.FindBundledRepak() : BundledTools.FindBundledRetoc();
            if (bundled is not null)
            {
                searched.Add(bundled);
                found = bundled;
            }
        }

        if (found is null)
        {
            var message =
                $"{definition.Name} was not found on this PC. OFMT works without a fake result. " +
                $"Download: {definition.Url}. {definition.Hint}";
            return new StudioToolInfo(kind, definition.Name, false, null, null, message, definition.Url, definition.Hint, searched);
        }

        var version = options.ProbeVersions && kind is StudioToolKind.Repak or StudioToolKind.Retoc or StudioToolKind.Blender
            ? ProbeVersion(kind, found)
            : null;
        var foundMessage = version is null
            ? $"{definition.Name} found: {found}"
            : $"{definition.Name} found: {found} ({version})";
        return new StudioToolInfo(kind, definition.Name, true, found, version, foundMessage, definition.Url, definition.Hint, searched);
    }

    public static string FormatReport(IEnumerable<StudioToolInfo> tools)
    {
        var lines = new List<string>();
        foreach (var tool in tools)
        {
            lines.Add($"[{(tool.Found ? "FOUND" : "MISSING")}] {tool.Name}: {(tool.Found ? tool.ExecutablePath : "not found")}");
            if (!tool.Found)
            {
                lines.Add($"  {tool.DownloadUrl} — {tool.DownloadHint}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static IReadOnlyList<string> DefaultSearchDirectories(StudioToolKind kind)
    {
        var directories = new List<string>();
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        directories.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "UAssetGUI");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UAssetGUI");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "FModel");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FModel");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo", "bin");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "UAssetGUI");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FModel");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "repak");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "retoc");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "UAssetGUI");
        AddIfNotEmpty(directories, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "FModel");

        if (kind == StudioToolKind.Blender)
        {
            var foundation = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation");
            if (Directory.Exists(foundation))
            {
                try
                {
                    directories.AddRange(Directory.EnumerateDirectories(foundation));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Ignore unreadable tool folders.
                }
            }
        }

        return directories.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string? FindNestedBlender(string directory)
    {
        try
        {
            foreach (var subdirectory in Directory.EnumerateDirectories(directory))
            {
                foreach (var executable in Definitions[StudioToolKind.Blender].Executables)
                {
                    var candidate = Path.Combine(subdirectory, executable);
                    if (File.Exists(candidate))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Ignore unreadable tool folders.
        }

        return null;
    }

    private static string? ProbeVersion(StudioToolKind kind, string executable)
    {
        try
        {
            var arguments = kind == StudioToolKind.Blender ? new[] { "--version" } : new[] { "--version" };
            var result = ExternalToolLocator.Run(executable, arguments, TimeSpan.FromSeconds(6));
            var text = result.CombinedOutput;
            var line = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();
            return result.Success && !string.IsNullOrWhiteSpace(line) ? line : null;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TimeoutException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static void AddIfNotEmpty(List<string> directories, params string[] parts)
    {
        if (parts.Any(string.IsNullOrWhiteSpace))
        {
            return;
        }

        directories.Add(Path.Combine(parts));
    }

    private static string? SafeFullPath(string value)
    {
        try
        {
            return Path.GetFullPath(value.Trim().Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}

public static class StudioToolLauncher
{
    public static void OpenInUAssetGui(string assetPath, StudioToolDetectionOptions? options = null)
    {
        var fullPath = Path.GetFullPath(assetPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Asset file not found.", fullPath);
        }

        var tool = new StudioToolDetector().Detect(StudioToolKind.UAssetGui, options);
        if (!tool.Found || string.IsNullOrWhiteSpace(tool.ExecutablePath))
        {
            throw new InvalidOperationException(tool.Message);
        }

        Start(tool.ExecutablePath, [fullPath]);
    }

    public static void Launch(StudioToolKind kind, StudioToolDetectionOptions? options = null)
    {
        var tool = new StudioToolDetector().Detect(kind, options);
        if (!tool.Found || string.IsNullOrWhiteSpace(tool.ExecutablePath))
        {
            throw new InvalidOperationException(tool.Message);
        }

        Start(tool.ExecutablePath, []);
    }

    /// <summary>
    /// Starts the user's FModel installation. FModel has no documented folder command-line argument,
    /// so the user selects the local Paks folder in FModel and exports assets into a folder that
    /// OFMT scans with its own reader. FModel is never required.
    /// </summary>
    public static void OpenInFModel(StudioToolDetectionOptions? options = null)
    {
        var tool = new StudioToolDetector().Detect(StudioToolKind.FModel, options);
        if (!tool.Found || string.IsNullOrWhiteSpace(tool.ExecutablePath))
        {
            throw new InvalidOperationException(tool.Message);
        }

        Start(tool.ExecutablePath, []);
    }

    private static void Start(string executablePath, IEnumerable<string> arguments, string? workingDirectory = null)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            CreateNoWindow = false,
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (Process.Start(startInfo) is null)
        {
            throw new InvalidOperationException($"Could not start {Path.GetFileName(executablePath)}.");
        }
    }
}
