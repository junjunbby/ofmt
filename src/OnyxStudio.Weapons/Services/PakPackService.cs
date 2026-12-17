using System.Security.Cryptography;
using OnyxStudio.Weapons.Models;
using UAssetAPI;

namespace OnyxStudio.Weapons.Services;

public sealed record ClassicPakBuildResult(string PakPath, IReadOnlyList<string> Entries, IReadOnlyList<string> Verification, string? RepakPath);

public static class PakPackService
{
    public const string MountPoint = "../../../";

    public static ClassicPakBuildResult CreateClassicPak(
        string stagingRoot,
        string pakFilePath,
        string? configuredRepakPath = null,
        string? configuredUnrealPakPath = null)
    {
        if (string.IsNullOrWhiteSpace(stagingRoot))
        {
            throw new ArgumentException("Choose a staging folder to pack.", nameof(stagingRoot));
        }

        if (string.IsNullOrWhiteSpace(pakFilePath))
        {
            throw new ArgumentException("Choose an output .pak path.", nameof(pakFilePath));
        }

        var stagingFull = Path.GetFullPath(stagingRoot.Trim().Trim('"'));
        if (!Directory.Exists(stagingFull))
        {
            throw new DirectoryNotFoundException($"Staging folder not found: {stagingFull}");
        }

        var files = Directory
            .EnumerateFiles(stagingFull, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            .ToList();
        if (files.Count == 0)
        {
            throw new InvalidOperationException("Staging folder is empty; nothing to pack.");
        }

        var entries = files
            .Select(file => new PakEntry(file, Path.GetRelativePath(stagingFull, file).Replace('\\', '/')))
            .ToList();
        foreach (var entry in entries)
        {
            if (entry.EntryPath.StartsWith("../", StringComparison.Ordinal) || entry.EntryPath.Contains("/../", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Refusing to pack outside staging: {entry.EntryPath}");
            }
        }

        var fullPak = Path.GetFullPath(pakFilePath.Trim().Trim('"'));
        if (Directory.Exists(fullPak))
        {
            throw new IOException($"Pak output path is a folder: {fullPak}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(fullPak)!);
        if (File.Exists(fullPak))
        {
            throw new IOException($"Pak output already exists: {fullPak}");
        }

        var verification = new List<string>();
        ExternalTool? unrealPak = null;
        if (!string.IsNullOrWhiteSpace(configuredUnrealPakPath))
        {
            unrealPak = FindUnrealPak(configuredUnrealPakPath)
                ?? throw new FileNotFoundException(
                    $"UnrealPak was not found at '{configuredUnrealPakPath}'. Set UnrealPakPath to a valid UnrealPak.exe (UE 4.26) or clear it to use the built-in packer.");
        }
        else
        {
            unrealPak = ToolAutoLocator.FindUnrealPak(null, Environment.GetEnvironmentVariable("ONYXSTUDIO_UNREAL_EDITOR"));
        }

        var createdDuringThisCall = false;
        try
        {
            if (unrealPak is not null)
            {
                createdDuringThisCall = true;
                BuildWithUnrealPak(unrealPak, stagingFull, fullPak, entries, verification);
            }
            else
            {
                using (var stream = new FileStream(fullPak, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    createdDuringThisCall = true;
                    var builder = new PakBuilder().Compression([PakCompression.Zlib]);
                    var writer = builder.Writer(stream, PakVersion.V8B, MountPoint, 0);
                    foreach (var entry in entries)
                    {
                        writer.WriteFile(entry.EntryPath, File.ReadAllBytes(entry.FilePath));
                    }

                    writer.WriteIndex();
                }

                VerifyWithBuiltInReader(fullPak, entries, verification, allowV8A: false);
            }

            var repak = FindRepak(configuredRepakPath);
            if (repak is not null)
            {
                VerifyWithRepak(repak, fullPak, entries, verification);
            }
            else
            {
                verification.Add("repak was not found; built-in PakReader verification passed. Install repak for an independent cross-check.");
            }

            return new ClassicPakBuildResult(fullPak, entries.Select(entry => entry.EntryPath).ToList(), verification, repak?.ExecutablePath);
        }
        catch
        {
            if (createdDuringThisCall && File.Exists(fullPak))
            {
                try
                {
                    File.Delete(fullPak);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Do not hide the pack/verification error; a leftover pak is reported by the caller's retry.
                }
            }

            throw;
        }
    }

    public static ExternalTool? FindUnrealPak(string? configuredPath = null)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(configuredPath.Trim().Trim('"'));
            if (File.Exists(full))
            {
                return new ExternalTool("UnrealPak", full);
            }

            if (Directory.Exists(full))
            {
                foreach (var name in new[] { "UnrealPak.exe", "UnrealPak" })
                {
                    var candidate = Path.Combine(full, name);
                    if (File.Exists(candidate))
                    {
                        return new ExternalTool("UnrealPak", candidate);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        return null;
    }

    public static ExternalTool? FindRepak(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            try
            {
                var full = Path.GetFullPath(configuredPath.Trim().Trim('"'));
                if (File.Exists(full))
                {
                    return new ExternalTool("repak", full);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Fall back to auto-detection.
            }
        }

        var bundled = BundledTools.FindBundledRepak();
        if (bundled is not null)
        {
            return new ExternalTool("repak", bundled);
        }

        return ExternalToolLocator.Find("repak",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "repak_cli", "bin"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo", "bin"));
    }

    private static void BuildWithUnrealPak(
        ExternalTool unrealPak,
        string stagingRoot,
        string pakFilePath,
        List<PakEntry> entries,
        List<string> verification)
    {
        var responseFile = Path.Combine(Path.GetTempPath(), $"onyx_unrealpak_{Guid.NewGuid():N}.txt");
        try
        {
            var lines = entries.Select(entry =>
                $"\"{entry.FilePath}\" \"{MountPoint}{entry.EntryPath}\"");
            File.WriteAllLines(responseFile, lines, new System.Text.UTF8Encoding(false));
            try
            {
                var run = ExternalToolLocator.Run(
                    unrealPak.ExecutablePath,
                    [pakFilePath, $"-Create={responseFile}", "-compress"],
                    TimeSpan.FromMinutes(5));
                if (!run.Success || !File.Exists(pakFilePath))
                {
                    if (File.Exists(pakFilePath))
                    {
                        File.Delete(pakFilePath);
                    }

                    var output = run.CombinedOutput.Trim();
                    if (output.Length > 600)
                    {
                        output = output[^600..];
                    }

                    throw new InvalidDataException(
                        $"UnrealPak failed (exit code {run.ExitCode}) while packing {Path.GetFileName(pakFilePath)}: {(output.Length == 0 ? "no output" : output)}");
                }
            }
            catch (Exception exception) when (exception is not InvalidDataException and not OutOfMemoryException)
            {
                throw new InvalidDataException($"UnrealPak could not be started ({unrealPak.ExecutablePath}): {exception.Message}", exception);
            }

            VerifyWithBuiltInReader(pakFilePath, entries, verification, allowV8A: true);
            verification.Insert(0, $"UnrealPak ({unrealPak.ExecutablePath}): created {entries.Count} entry package with {MountPoint} mount point.");
        }
        finally
        {
            try
            {
                if (File.Exists(responseFile))
                {
                    File.Delete(responseFile);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Temp response cleanup is best effort.
            }
        }
    }

    private static void VerifyWithBuiltInReader(string pakFilePath, List<PakEntry> entries, List<string> verification, bool allowV8A)
    {
        using var stream = new FileStream(pakFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = new PakBuilder().Reader(stream);
        var mountPoint = reader.GetMountPoint();
        var version = reader.GetVersion();
        if (mountPoint != MountPoint)
        {
            throw new InvalidDataException($"Pak verification failed: mount point is '{mountPoint}', expected '{MountPoint}'.");
        }

        if (allowV8A ? version is not (PakVersion.V8A or PakVersion.V8B) : version != PakVersion.V8B)
        {
            throw new InvalidDataException($"Pak verification failed: version is {version}, expected {(allowV8A ? "V8A or V8B" : "V8B")}.");
        }

        var packedFiles = reader.Files().OrderBy(path => path, StringComparer.Ordinal).ToList();
        var expectedFiles = entries.Select(entry => entry.EntryPath).OrderBy(path => path, StringComparer.Ordinal).ToList();
        if (!packedFiles.SequenceEqual(expectedFiles, StringComparer.Ordinal))
        {
            throw new InvalidDataException(
                $"Pak verification failed: entry list differs. Expected [{string.Join(", ", expectedFiles)}], got [{string.Join(", ", packedFiles)}].");
        }

        foreach (var entry in entries)
        {
            var packed = reader.Get(stream, entry.EntryPath)
                ?? throw new InvalidDataException($"Pak verification failed: cannot read back '{entry.EntryPath}'.");
            var original = File.ReadAllBytes(entry.FilePath);
            if (!packed.AsSpan().SequenceEqual(original))
            {
                throw new InvalidDataException($"Pak verification failed: content of '{entry.EntryPath}' differs after packing.");
            }
        }

        verification.Add($"Built-in PakReader: version {version}, mount point {mountPoint}, {entries.Count} file(s) read back byte-for-byte.");
    }

    private static void VerifyWithRepak(ExternalTool repak, string pakFilePath, List<PakEntry> entries, List<string> verification)
    {
        try
        {
            var info = ExternalToolLocator.Run(repak.ExecutablePath, ["info", pakFilePath], TimeSpan.FromSeconds(60));
            if (!info.Success)
            {
                throw new InvalidDataException($"repak info failed: {info.CombinedOutput}");
            }

            var list = ExternalToolLocator.Run(repak.ExecutablePath, ["list", pakFilePath], TimeSpan.FromSeconds(60));
            if (!list.Success)
            {
                throw new InvalidDataException($"repak list failed: {list.CombinedOutput}");
            }

            var listedLines = list.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var listed = listedLines.ToHashSet(StringComparer.Ordinal);
            var missing = entries
                .Where(entry => !listed.Contains(entry.EntryPath) &&
                    !listedLines.Any(line => line.EndsWith(" " + entry.EntryPath, StringComparison.Ordinal) ||
                                             line.EndsWith("\t" + entry.EntryPath, StringComparison.Ordinal)))
                .Select(entry => entry.EntryPath)
                .ToList();
            if (missing.Count > 0)
            {
                throw new InvalidDataException($"repak list did not show: {string.Join(", ", missing)}");
            }

            var infoLine = info.StdOut
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault() ?? "repak info ok";
            verification.Add($"repak ({repak.ExecutablePath}): info OK ({infoLine}); list contains all {entries.Count} file(s).");
        }
        catch (Exception exception) when (exception is not InvalidDataException)
        {
            throw new InvalidDataException($"repak verification failed: {exception.Message}", exception);
        }
    }

    public static string ComputeSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private sealed record PakEntry(string FilePath, string EntryPath);
}
