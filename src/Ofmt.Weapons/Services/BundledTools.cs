using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using Ofmt.Core;

namespace Ofmt.Weapons.Services;

public sealed record BundledToolInfo(string Name, string Version, string ExecutableName, string License, string SourceUrl);

/// <summary>
/// Ships repak and retoc inside the OFMT assembly and extracts them into a Tools folder
/// next to the executable on first use. A manually configured path still wins.
/// </summary>
public static class BundledTools
{
    public const string RepakResource = "Ofmt.EmbeddedTools.repak.exe.gz";
    public const string RetocResource = "Ofmt.EmbeddedTools.retoc.exe.gz";
    public const string RepakLicenseResource = "Ofmt.EmbeddedTools.repak-LICENSE-MIT.txt";
    public const string RepakApacheResource = "Ofmt.EmbeddedTools.repak-LICENSE-APACHE.txt";
    public const string RetocLicenseResource = "Ofmt.EmbeddedTools.retoc-LICENSE-MIT.txt";

    public const string RepakSha256 = "fcd538e5994b9bb833622d425ae346f4e0692f02d4b0025114a559f9b6286022";
    public const string RetocSha256 = "a145f3557ec60b163ed1b78b2f380232d2753fa30350c8013c98e171db3ae7e7";

    public static IReadOnlyList<BundledToolInfo> Tools { get; } =
    [
        new("repak", "0.2.3", "repak.exe", "MIT / Apache-2.0", "https://github.com/trumank/repak"),
        new("retoc", "0.1.5", "retoc.exe", "MIT", "https://github.com/trumank/retoc"),
    ];

    private static readonly object Gate = new();

    public static string DefaultToolsDirectory
    {
        get
        {
            var besideExe = Path.Combine(AppContext.BaseDirectory, "Tools");
            if (IsWritableDirectory(besideExe))
            {
                return besideExe;
            }

            return Path.Combine(OfmtIdentity.LocalDataRoot, "Tools");
        }
    }

    /// <summary>Extracts all bundled tools and license texts into <paramref name="directory"/> and verifies their hashes.</summary>
    public static IReadOnlyList<string> ExtractTo(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new ArgumentException("Tools directory is empty.", nameof(directory));
        }

        var full = Path.GetFullPath(directory);
        lock (Gate)
        {
            Directory.CreateDirectory(full);
            var written = new List<string>();
            ExtractExecutable(RepakResource, Path.Combine(full, "repak.exe"), RepakSha256, written);
            ExtractExecutable(RetocResource, Path.Combine(full, "retoc.exe"), RetocSha256, written);
            ExtractText(RepakLicenseResource, Path.Combine(full, "repak-LICENSE-MIT.txt"), written);
            ExtractText(RepakApacheResource, Path.Combine(full, "repak-LICENSE-APACHE.txt"), written);
            ExtractText(RetocLicenseResource, Path.Combine(full, "retoc-LICENSE-MIT.txt"), written);
            return written;
        }
    }

    public static string EnsureExtracted() => EnsureExtracted(DefaultToolsDirectory);

    public static string EnsureExtracted(string directory)
    {
        var full = Path.GetFullPath(directory);
        var repak = Path.Combine(full, "repak.exe");
        var retoc = Path.Combine(full, "retoc.exe");
        if (File.Exists(repak) && File.Exists(retoc) &&
            ComputeSha256(repak).Equals(RepakSha256, StringComparison.OrdinalIgnoreCase) &&
            ComputeSha256(retoc).Equals(RetocSha256, StringComparison.OrdinalIgnoreCase) &&
            File.Exists(Path.Combine(full, "repak-LICENSE-MIT.txt")) &&
            File.Exists(Path.Combine(full, "repak-LICENSE-APACHE.txt")) &&
            File.Exists(Path.Combine(full, "retoc-LICENSE-MIT.txt")))
        {
            return full;
        }

        ExtractTo(full);
        return full;
    }

    /// <summary>Returns the extracted repak path on Windows; null on other platforms (the embedded binary is Windows x64).</summary>
    public static string? FindBundledRepak()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var directory = EnsureExtracted();
        var path = Path.Combine(directory, "repak.exe");
        return File.Exists(path) ? path : null;
    }

    /// <summary>Returns the extracted retoc path on Windows; null on other platforms (the embedded binary is Windows x64).</summary>
    public static string? FindBundledRetoc()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var directory = EnsureExtracted();
        var path = Path.Combine(directory, "retoc.exe");
        return File.Exists(path) ? path : null;
    }

    public static bool HasEmbeddedResource(string resourceName)
    {
        using var stream = typeof(BundledTools).Assembly.GetManifestResourceStream(resourceName);
        return stream is not null;
    }

    private static void ExtractExecutable(string resourceName, string destination, string expectedSha256, List<string> written)
    {
        if (File.Exists(destination) && ComputeSha256(destination).Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using var resource = OpenResource(resourceName);
        using var gzip = new GZipStream(resource, CompressionMode.Decompress);
        var temp = destination + $".ofmt-{Guid.NewGuid():N}.tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                gzip.CopyTo(output);
            }

            var actual = ComputeSha256(temp);
            if (!actual.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"Bundled tool '{Path.GetFileName(destination)}' failed its SHA-256 check (expected {expectedSha256}, got {actual}).");
            }

            File.Move(temp, destination, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                try
                {
                    File.SetUnixFileMode(destination, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
                {
                    // Best effort on platforms without Unix file modes.
                }
            }

            written.Add(destination);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Temp cleanup is best effort.
                }
            }
        }
    }

    private static void ExtractText(string resourceName, string destination, List<string> written)
    {
        if (File.Exists(destination) && new FileInfo(destination).Length > 0)
        {
            return;
        }

        using var resource = OpenResource(resourceName);
        using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
        resource.CopyTo(output);
        written.Add(destination);
    }

    private static Stream OpenResource(string resourceName) =>
        typeof(BundledTools).Assembly.GetManifestResourceStream(resourceName)
        ?? throw new InvalidOperationException($"Bundled tool resource '{resourceName}' is missing from this build.");

    private static string ComputeSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static bool IsWritableDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, $".ofmt-write-{Guid.NewGuid():N}.tmp");
            File.WriteAllBytes(probe, [0]);
            File.Delete(probe);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }
}

/// <summary>Opens a setup/download page in the user's browser (for tools that cannot be bundled).</summary>
public static class ToolSetupService
{
    public static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException($"Invalid setup URL: {url}");
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = uri.AbsoluteUri,
            UseShellExecute = true,
        });
    }
}

/// <summary>Automatic discovery for tools that cannot be bundled (UnrealPak, Blender) and the Oodle DLL.</summary>
public static class ToolAutoLocator
{
    public const string OodleFileName = "oo2core_9_win64.dll";
    public const string OodleSetupUrl = "https://github.com/WorkingRobot/OodleUE";
    public const string OodleHint =
        "OFMT does not bundle oo2core_9_win64.dll. Copy it from your local Fortnite or UE 4.26 installation, " +
        "or get it through OodleUE and place it next to the game executable.";

    public static ExternalTool? FindUnrealPak(string? configuredPath = null, string? unrealEditorPath = null)
    {
        var configured = PakPackService.FindUnrealPak(configuredPath);
        if (configured is not null)
        {
            return configured;
        }

        var candidates = new List<string>();
        foreach (var root in EngineRootCandidates(unrealEditorPath))
        {
            candidates.Add(Path.Combine(root, "Engine", "Binaries", "Win64", "UnrealPak.exe"));
            candidates.Add(Path.Combine(root, "Binaries", "Win64", "UnrealPak.exe"));
        }

        return FirstExisting("UnrealPak", candidates);
    }

    public static ExternalTool? FindBlender(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            try
            {
                var full = Path.GetFullPath(configuredPath.Trim().Trim('"'));
                if (File.Exists(full))
                {
                    return new ExternalTool("Blender", full);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Fall back to auto-detection.
            }
        }

        var env = OfmtIdentity.GetEnvironmentVariable("BLENDER");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
        {
            return new ExternalTool("Blender", env);
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var directories = path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var foundation = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blender Foundation");
        if (Directory.Exists(foundation))
        {
            try
            {
                directories.AddRange(Directory.EnumerateDirectories(foundation));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Ignore unreadable folders.
            }
        }

        foreach (var directory in directories)
        {
            foreach (var name in new[] { "blender.exe", "blender" })
            {
                try
                {
                    var candidate = Path.Combine(directory, name);
                    if (File.Exists(candidate))
                    {
                        return new ExternalTool("Blender", candidate);
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    // Ignore malformed PATH entries.
                }
            }
        }

        return null;
    }

    public static string? FindOodle(string? gameBuildPath = null, string? unrealEditorPath = null)
    {
        var candidates = new List<string>();
        foreach (var root in GameRootCandidates(gameBuildPath))
        {
            candidates.Add(Path.Combine(root, "FortniteGame", "Binaries", "Win64", OodleFileName));
            candidates.Add(Path.Combine(root, "Binaries", "Win64", OodleFileName));
            candidates.Add(Path.Combine(root, "Engine", "Binaries", "Win64", OodleFileName));
        }

        foreach (var root in EngineRootCandidates(unrealEditorPath))
        {
            candidates.Add(Path.Combine(root, "Engine", "Binaries", "Win64", OodleFileName));
            candidates.Add(Path.Combine(root, "Binaries", "Win64", OodleFileName));
        }

        foreach (var candidate in candidates)
        {
            try
            {
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Ignore malformed candidates.
            }
        }

        return null;
    }

    private static IEnumerable<string> EngineRootCandidates(string? unrealEditorPath)
    {
        var roots = new List<string>();
        foreach (var env in new[] { "UE4_ROOT", "UNREAL_ENGINE_PATH" })
        {
            var value = Environment.GetEnvironmentVariable(env);
            if (!string.IsNullOrWhiteSpace(value))
            {
                roots.Add(value);
            }
        }

        var ofmtRoot = OfmtIdentity.GetEnvironmentVariable("UE_ROOT");
        if (!string.IsNullOrWhiteSpace(ofmtRoot))
        {
            roots.Add(ofmtRoot);
        }

        if (!string.IsNullOrWhiteSpace(unrealEditorPath))
        {
            try
            {
                var full = Path.GetFullPath(unrealEditorPath.Trim().Trim('"'));
                var directory = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    roots.Add(directory);
                    var parent = Directory.GetParent(directory);
                    if (parent is not null)
                    {
                        roots.Add(parent.FullName);
                        if (parent.Parent is not null)
                        {
                            roots.Add(parent.Parent.FullName);
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Ignore malformed configured path.
            }
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            roots.Add(Path.Combine(programFiles, "Epic Games", "UE_4.26"));
            roots.Add(Path.Combine(programFiles, "Epic Games"));
        }

        return roots.Where(root => !string.IsNullOrWhiteSpace(root)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> GameRootCandidates(string? gameBuildPath)
    {
        var roots = new List<string>();
        var fortnitePath = Environment.GetEnvironmentVariable("FORTNITE_PATH");
        if (!string.IsNullOrWhiteSpace(fortnitePath))
        {
            roots.Add(fortnitePath);
        }

        var ofmtFortnitePath = OfmtIdentity.GetEnvironmentVariable("FORTNITE_PATH");
        if (!string.IsNullOrWhiteSpace(ofmtFortnitePath))
        {
            roots.Add(ofmtFortnitePath);
        }

        if (!string.IsNullOrWhiteSpace(gameBuildPath))
        {
            roots.Add(gameBuildPath);
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            roots.Add(Path.Combine(programFiles, "Epic Games", "Fortnite"));
        }

        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortniteGame"));
        return roots.Where(root => !string.IsNullOrWhiteSpace(root)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static ExternalTool? FirstExisting(string name, IEnumerable<string> candidates)
    {
        foreach (var candidate in candidates)
        {
            try
            {
                if (File.Exists(candidate))
                {
                    return new ExternalTool(name, Path.GetFullPath(candidate));
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Ignore malformed candidates.
            }
        }

        return null;
    }
}
