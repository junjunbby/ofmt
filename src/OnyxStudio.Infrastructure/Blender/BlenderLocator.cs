using OnyxStudio.Core.Models;

namespace OnyxStudio.Infrastructure.Blender;

public sealed class BlenderLocator
{
    private static readonly string[] DefaultRoots =
    [
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Blender Foundation"),
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Blender Foundation"),
    ];

    public BlenderInstallation? Locate(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var configured = NormalizeExecutable(configuredPath);
            if (configured is not null)
            {
                return new BlenderInstallation(configured, GetVersionLabel(configured), "configured");
            }
        }

        var environmentPath = Environment.GetEnvironmentVariable("ONYXSTUDIO_BLENDER");
        if (!string.IsNullOrWhiteSpace(environmentPath))
        {
            var fromEnvironment = NormalizeExecutable(environmentPath);
            if (fromEnvironment is not null)
            {
                return new BlenderInstallation(fromEnvironment, GetVersionLabel(fromEnvironment), "ONYXSTUDIO_BLENDER");
            }
        }

        var candidates = new List<(Version Version, string Path)>();
        foreach (var root in DefaultRoots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var directory in Directory.EnumerateDirectories(root, "Blender *"))
            {
                var executable = Path.Combine(directory, "blender.exe");
                if (!File.Exists(executable))
                {
                    continue;
                }

                var versionText = Path.GetFileName(directory)["Blender ".Length..].Trim();
                var version = Version.TryParse(versionText, out var parsed) ? parsed : new Version(0, 0);
                candidates.Add((version, executable));
            }
        }

        var best = candidates
            .OrderByDescending(candidate => candidate.Version)
            .ThenBy(candidate => candidate.Path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        return best.Path is null
            ? null
            : new BlenderInstallation(best.Path, GetVersionLabel(best.Path), "auto-detected");
    }

    private static string? NormalizeExecutable(string path)
    {
        var candidate = path.Trim().Trim('"');
        if (Directory.Exists(candidate))
        {
            candidate = Path.Combine(candidate, "blender.exe");
        }

        return File.Exists(candidate) ? Path.GetFullPath(candidate) : null;
    }

    private static string GetVersionLabel(string executable)
    {
        var directory = Path.GetFileName(Path.GetDirectoryName(executable) ?? string.Empty);
        return directory.StartsWith("Blender ", StringComparison.OrdinalIgnoreCase)
            ? directory["Blender ".Length..].Trim()
            : "unknown";
    }
}
