using System.Text;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public sealed record IoStoreBuildResult(
    string PakPath,
    string UtocPath,
    string UcasPath,
    IReadOnlyList<string> OutputFiles,
    IReadOnlyList<string> Verification,
    string RetocPath);

public static class IoStorePackService
{
    public const string RetocVersionArgument = "UE4_26";

    public static ExternalTool? FindRetoc(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            try
            {
                var full = Path.GetFullPath(configuredPath.Trim().Trim('"'));
                if (File.Exists(full))
                {
                    return new ExternalTool("retoc", full);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Fall back to auto-detection.
            }
        }

        var bundled = BundledTools.FindBundledRetoc();
        if (bundled is not null)
        {
            return new ExternalTool("retoc", bundled);
        }

        return ExternalToolLocator.Find("retoc",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo", "bin"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links"));
    }

    /// <summary>Builds the retoc to-zen command line; version defaults to UE4_26 when empty.</summary>
    public static IReadOnlyList<string> BuildToZenArguments(string stagingRoot, string utocPath, string? version)
    {
        var retocVersion = string.IsNullOrWhiteSpace(version) ? RetocVersionArgument : version.Trim();
        return ["to-zen", "--version", retocVersion, stagingRoot, utocPath];
    }

    public static IoStoreBuildResult CreateIoStoreContainer(string stagingRoot, string outputDirectory, string pakBaseName, string? configuredRetocPath = null, string? version = null)
    {
        if (!Directory.Exists(stagingRoot))
        {
            throw new DirectoryNotFoundException($"Staging folder not found: {stagingRoot}");
        }

        var retoc = FindRetoc(configuredRetocPath)
            ?? throw new InvalidOperationException(
                "IoStore output needs 'retoc' (retoc-cli) on PATH or in %USERPROFILE%\\.cargo\\bin, but retoc was not found. " +
                "Set retoc.exe in Settings → PATHS & TOOLS → RETOC, install retoc, or select classic .pak output if the target build loads classic mod paks.");

        var stagedAssets = Directory.EnumerateFiles(stagingRoot, "*.uasset", SearchOption.AllDirectories).ToList();
        if (stagedAssets.Count == 0)
        {
            throw new InvalidOperationException("Staging folder has no .uasset files; nothing to pack for IoStore.");
        }

        foreach (var asset in stagedAssets)
        {
            var uexp = Path.ChangeExtension(asset, ".uexp");
            if (!File.Exists(uexp))
            {
                throw new InvalidOperationException(
                    $"IoStore packing needs split exports, but '{Path.GetRelativePath(stagingRoot, asset)}' has no .uexp file.");
            }
        }

        Directory.CreateDirectory(outputDirectory);
        var utocPath = Path.Combine(outputDirectory, pakBaseName + ".utoc");
        var ucasPath = Path.Combine(outputDirectory, pakBaseName + ".ucas");
        var pakPath = Path.Combine(outputDirectory, pakBaseName + ".pak");
        foreach (var existing in new[] { utocPath, ucasPath, pakPath })
        {
            if (File.Exists(existing))
            {
                throw new IOException($"IoStore output already exists: {existing}");
            }
        }

        // retoc derives the package path from the directory tree. Staging root must contain FortniteGame/Content/... .
        var retocVersion = string.IsNullOrWhiteSpace(version) ? RetocVersionArgument : version.Trim();
        var toZen = ExternalToolLocator.Run(
            retoc.ExecutablePath,
            BuildToZenArguments(stagingRoot, utocPath, retocVersion),
            TimeSpan.FromMinutes(5));
        if (!toZen.Success)
        {
            throw new InvalidDataException(
                $"retoc to-zen failed (exit {toZen.ExitCode}): {Truncate(toZen.CombinedOutput, 800)}");
        }

        var missing = new[] { utocPath, ucasPath, pakPath }.Where(path => !File.Exists(path) || new FileInfo(path).Length == 0).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidDataException(
                $"retoc to-zen finished but did not create non-empty container files: {string.Join(", ", missing.Select(Path.GetFileName))}. " +
                $"Output: {Truncate(toZen.CombinedOutput, 500)}");
        }

        var verification = new List<string>
        {
            $"retoc to-zen --version {retocVersion}: exit 0; wrote {pakBaseName}.utoc, {pakBaseName}.ucas and {pakBaseName}.pak.",
        };

        var info = ExternalToolLocator.Run(retoc.ExecutablePath, ["info", utocPath], TimeSpan.FromSeconds(60));
        if (!info.Success)
        {
            throw new InvalidDataException($"retoc info failed (exit {info.ExitCode}): {Truncate(info.CombinedOutput, 600)}");
        }

        var infoSummary = string.Join(" | ",
            info.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(line => line.Contains("version", StringComparison.OrdinalIgnoreCase) ||
                               line.Contains("mount_point", StringComparison.OrdinalIgnoreCase) ||
                               line.Contains("packages", StringComparison.OrdinalIgnoreCase) ||
                               line.Contains("chunks", StringComparison.OrdinalIgnoreCase))
                .Take(6));
        verification.Add($"retoc info: exit 0{(string.IsNullOrWhiteSpace(infoSummary) ? string.Empty : $" ({infoSummary})")}.");

        var list = ExternalToolLocator.Run(retoc.ExecutablePath, ["list", utocPath], TimeSpan.FromSeconds(60));
        if (!list.Success)
        {
            throw new InvalidDataException($"retoc list failed (exit {list.ExitCode}): {Truncate(list.CombinedOutput, 600)}");
        }

        var chunkCount = list.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
        verification.Add($"retoc list: exit 0, {chunkCount} chunk line(s) indexed.");

        return new IoStoreBuildResult(
            Path.GetFullPath(pakPath),
            Path.GetFullPath(utocPath),
            Path.GetFullPath(ucasPath),
            [Path.GetFullPath(utocPath), Path.GetFullPath(ucasPath), Path.GetFullPath(pakPath)],
            verification,
            retoc.ExecutablePath);
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "(no output)";
        }

        var builder = new StringBuilder(value.Trim());
        return builder.Length <= maxLength ? builder.ToString() : builder.ToString(0, maxLength) + "…";
    }
}
