using System.Text.Json;
using Microsoft.Win32;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Infrastructure.Unreal;

public sealed class UnrealProbe : IUnrealProbe
{
    public Task<UnrealAvailability> DetectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var checkedPaths = new List<string>();
        var candidates = new List<string>();

        var configured = Environment.GetEnvironmentVariable("ONYXSTUDIO_UE423");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            AddCandidate(configured, candidates, checkedPaths);
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var epicRoot = Path.Combine(programFiles, "Epic Games");
        foreach (var folder in new[] { "UE_4.23", "UE_4.23.0", "UE_4.23.1" })
        {
            AddCandidate(Path.Combine(epicRoot, folder), candidates, checkedPaths);
        }

        // Custom engine builds registered by the Epic launcher.
        try
        {
            using var builds = Registry.CurrentUser.OpenSubKey(@"Software\Epic Games\Unreal Engine\Builds");
            if (builds is not null)
            {
                foreach (var valueName in builds.GetValueNames())
                {
                    if (builds.GetValue(valueName) is string path)
                    {
                        AddCandidate(path, candidates, checkedPaths);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // Registry access is optional. The standard paths remain checked.
        }

        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var executable = FindExecutable(candidate);
            if (executable is null)
            {
                continue;
            }

            var buildVersion = ReadBuildVersion(candidate);
            if (buildVersion is not null && (buildVersion.Major != 4 || buildVersion.Minor != 23))
            {
                checkedPaths.Add($"{candidate} (found {buildVersion.Major}.{buildVersion.Minor}, expected 4.23)");
                continue;
            }

            return Task.FromResult(new UnrealAvailability(
                true,
                "available",
                buildVersion is null
                    ? "UE 4.23 executable found. The build version file was not readable."
                    : $"Unreal Engine {buildVersion.Major}.{buildVersion.Minor}.{buildVersion.Patch} found.",
                candidate,
                buildVersion is null ? "4.23 (unconfirmed)" : $"{buildVersion.Major}.{buildVersion.Minor}.{buildVersion.Patch}",
                checkedPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
        }

        return Task.FromResult(new UnrealAvailability(
            false,
            "blocked",
            "UE 4.23 is not installed in the checked locations. The FBX was not imported into an engine.",
            null,
            null,
            checkedPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
    }

    private static void AddCandidate(string path, ICollection<string> candidates, ICollection<string> checkedPaths)
    {
        var normalized = path.Trim().Trim('"').Replace('/', '\\');

        // The product scope excludes protected Fortnite clients. A registry
        // entry can point at a Fortnite engine build; do not inspect it.
        if (normalized.Contains("Fortnite", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        checkedPaths.Add(normalized);
        if (Directory.Exists(normalized))
        {
            candidates.Add(normalized);
            return;
        }

        var executable = normalized;
        if (File.Exists(executable))
        {
            var engineRoot = Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(executable)!,
                "..",
                "..",
                ".."));
            candidates.Add(engineRoot);
        }
    }

    private static string? FindExecutable(string engineRoot)
    {
        var binaries = Path.Combine(engineRoot, "Engine", "Binaries", "Win64");
        foreach (var name in new[] { "UE4Editor.exe", "UnrealEditor.exe", "UE4Editor-Cmd.exe" })
        {
            var path = Path.Combine(binaries, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static BuildVersion? ReadBuildVersion(string engineRoot)
    {
        var path = Path.Combine(engineRoot, "Engine", "Build", "Build.version");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            return new BuildVersion(
                root.GetProperty("MajorVersion").GetInt32(),
                root.GetProperty("MinorVersion").GetInt32(),
                root.GetProperty("PatchVersion").GetInt32());
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or IOException)
        {
            return null;
        }
    }

    private sealed record BuildVersion(int Major, int Minor, int Patch);
}
