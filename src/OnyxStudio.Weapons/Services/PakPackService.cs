using System.Security.Cryptography;
using OnyxStudio.Weapons.Models;
using UAssetAPI;

namespace OnyxStudio.Weapons.Services;

public sealed record ClassicPakBuildResult(string PakPath, IReadOnlyList<string> Entries, IReadOnlyList<string> Verification, string? RepakPath);

public static class PakPackService
{
    public const string MountPoint = "../../../";

    public static ClassicPakBuildResult CreateClassicPak(string stagingRoot, string pakFilePath, string? configuredRepakPath = null)
    {
        if (!Directory.Exists(stagingRoot))
        {
            throw new DirectoryNotFoundException($"Staging folder not found: {stagingRoot}");
        }

        var files = Directory
            .EnumerateFiles(stagingRoot, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0)
        {
            throw new InvalidOperationException("Staging folder is empty; nothing to pack.");
        }

        var entries = files
            .Select(file => new PakEntry(file, Path.GetRelativePath(stagingRoot, file).Replace('\\', '/')))
            .ToList();
        foreach (var entry in entries)
        {
            if (entry.EntryPath.StartsWith("../", StringComparison.Ordinal) || entry.EntryPath.Contains("/../", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Refusing to pack outside staging: {entry.EntryPath}");
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pakFilePath))!);
        if (File.Exists(pakFilePath))
        {
            throw new IOException($"Pak output already exists: {pakFilePath}");
        }

        using (var stream = new FileStream(pakFilePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            var builder = new PakBuilder().Compression([PakCompression.Zlib]);
            var writer = builder.Writer(stream, PakVersion.V8B, MountPoint, 0);
            foreach (var entry in entries)
            {
                writer.WriteFile(entry.EntryPath, File.ReadAllBytes(entry.FilePath));
            }

            writer.WriteIndex();
        }

        var verification = new List<string>();
        VerifyWithBuiltInReader(pakFilePath, entries, verification);
        var repak = FindRepak(configuredRepakPath);
        if (repak is not null)
        {
            VerifyWithRepak(repak, pakFilePath, entries, verification);
        }
        else
        {
            verification.Add("repak was not found; built-in PakReader verification passed. Install repak for an independent cross-check.");
        }

        return new ClassicPakBuildResult(Path.GetFullPath(pakFilePath), entries.Select(entry => entry.EntryPath).ToList(), verification, repak?.ExecutablePath);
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

        return ExternalToolLocator.Find("repak",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "repak_cli", "bin"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo", "bin"));
    }

    private static void VerifyWithBuiltInReader(string pakFilePath, List<PakEntry> entries, List<string> verification)
    {
        using var stream = new FileStream(pakFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = new PakBuilder().Reader(stream);
        var mountPoint = reader.GetMountPoint();
        var version = reader.GetVersion();
        if (mountPoint != MountPoint)
        {
            throw new InvalidDataException($"Pak verification failed: mount point is '{mountPoint}', expected '{MountPoint}'.");
        }

        if (version != PakVersion.V8B)
        {
            throw new InvalidDataException($"Pak verification failed: version is {version}, expected V8B.");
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

            var listed = list.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToHashSet(StringComparer.Ordinal);
            var missing = entries.Where(entry => !listed.Contains(entry.EntryPath)).Select(entry => entry.EntryPath).ToList();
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
