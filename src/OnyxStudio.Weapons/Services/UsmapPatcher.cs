using System.Security.Cryptography;
using OnyxStudio.Weapons.Models;
using UAssetAPI;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Safe wrapper around UAssetAPI's Usmap.PatchUsmapWithVersion (the same operation as
/// UAssetGUI "Patch .usmap with current version info"). It validates the source, writes to a
/// staging copy, reads the result back and only then replaces the output. An in-place patch
/// keeps a .bak copy; without overwrite an existing output is refused.
/// </summary>
public static class UsmapPatcher
{
    public static UsmapPatchResult PatchVersion(
        string sourcePath,
        EngineVersion version,
        string? outputPath = null,
        bool allowInPlace = false,
        bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new InvalidOperationException("Choose a .usmap file to patch.");
        }

        var source = SafeFullPath(sourcePath, "mappings");
        if (!File.Exists(source))
        {
            throw new FileNotFoundException($"Mappings file not found: {source}", source);
        }

        if (!source.EndsWith(".usmap", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(source)}' is not a .usmap file. Onyx Studio patches UAssetAPI .usmap mappings only; export or convert other mapping formats first.");
        }

        if (version == EngineVersion.UNKNOWN)
        {
            throw new InvalidOperationException(
                "Choose a concrete engine version to patch into the .usmap (for example --engine 4.26). 'auto' has no version information to write.");
        }

        Usmap sourceMappings;
        try
        {
            sourceMappings = new Usmap(source);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(source)}' could not be read as a .usmap file: {exception.Message} Check that the file is a complete, uncompressed UAssetAPI mappings file.",
                exception);
        }

        bool inPlace;
        string target;
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            if (!allowInPlace)
            {
                throw new InvalidOperationException(
                    "Patching changes the mapping file. Pass an output path (--out <copy.usmap>) or --in-place to patch the selected file (a .bak backup is created first).");
            }

            target = source;
            inPlace = true;
        }
        else
        {
            target = SafeFullPath(outputPath, "output mappings");
            if (!target.EndsWith(".usmap", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The output mappings path must end with .usmap.");
            }

            inPlace = string.Equals(source, target, StringComparison.OrdinalIgnoreCase);
            if (inPlace && !allowInPlace)
            {
                throw new InvalidOperationException(
                    "The output path equals the source .usmap. Choose a different output path or pass --in-place to patch the source (a .bak backup is created first).");
            }
        }

        if (inPlace && !overwrite)
        {
            throw new InvalidOperationException(
                "In-place patching overwrites the selected mapping file. Pass --overwrite together with --in-place; Onyx Studio writes a .bak backup before patching.");
        }

        if (!inPlace && File.Exists(target) && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output already exists: {target}. Choose a new path or pass --overwrite for your own copy. Nothing was written.");
        }

        var targetDirectory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(targetDirectory);
        var stagingDirectory = Path.Combine(Path.GetTempPath(), "onyxstudio-usmap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDirectory);
        var staged = Path.Combine(stagingDirectory, Path.GetFileName(target));
        string? backup = null;
        try
        {
            File.Copy(source, staged, overwrite: true);
            try
            {
                Usmap.PatchUsmapWithVersion(staged, version);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    $"UAssetAPI could not patch '{Path.GetFileName(source)}' to {UAssetEngineVersions.Label(version)}: {exception.Message}",
                    exception);
            }

            if (!File.Exists(staged) || new FileInfo(staged).Length == 0)
            {
                throw new InvalidDataException("UAssetAPI did not write a non-empty .usmap file.");
            }

            Usmap verified;
            try
            {
                verified = new Usmap(staged);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    $"The patched mappings could not be read back: {exception.Message}", exception);
            }

            var expectedObjectVersion = ExpectedObjectVersion(version);
            if (expectedObjectVersion is not null && verified.FileVersionUE4 != expectedObjectVersion.Value)
            {
                throw new InvalidDataException(
                    $"The patched mappings read back with UE4 object version {(int)verified.FileVersionUE4}, expected {(int)expectedObjectVersion.Value} for {UAssetEngineVersions.Label(version)}.");
            }

            if (inPlace)
            {
                backup = NextBackupPath(target);
                File.Copy(target, backup, overwrite: false);
            }

            File.Move(staged, target, overwrite: true);
        }
        finally
        {
            try
            {
                if (Directory.Exists(stagingDirectory))
                {
                    Directory.Delete(stagingDirectory, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        var summary = inPlace
            ? $"Patched {Path.GetFileName(target)} in place to {UAssetEngineVersions.Label(version)}. Backup: {Path.GetFileName(backup!)}. Read-back check passed."
            : $"Patched {Path.GetFileName(source)} to {UAssetEngineVersions.Label(version)} and wrote {Path.GetFileName(target)} ({new FileInfo(target).Length} bytes). Read-back check passed.";
        return new UsmapPatchResult(source, target, backup ?? string.Empty, UAssetEngineVersions.Label(version), summary);
    }

    /// <summary>Reads a .usmap file and returns a short description for inspection and tests.</summary>
    public static string Describe(string path)
    {
        var full = SafeFullPath(path, "mappings");
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Mappings file not found: {full}", full);
        }

        try
        {
            var mappings = new Usmap(full);
            var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full))).ToLowerInvariant();
            return $"Mappings {Path.GetFileName(full)}: format v{(int)mappings.Version}, UE4 object version {(int)mappings.FileVersionUE4}, UE5 object version {(int)mappings.FileVersionUE5}, {mappings.NameMap?.Count ?? 0} name(s), {mappings.EnumMap?.Count ?? 0} enum(s), {mappings.Schemas?.Count ?? 0} schema(s), {new FileInfo(full).Length} byte(s), SHA-256 {sha[..16]}…";
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException($"'{Path.GetFileName(full)}' could not be read as a .usmap file: {exception.Message}", exception);
        }
    }

    private static string NextBackupPath(string target)
    {
        var candidate = target + ".bak";
        for (var index = 1; File.Exists(candidate); index++)
        {
            candidate = $"{target}.bak.{index}";
        }

        return candidate;
    }

    private static ObjectVersion? ExpectedObjectVersion(EngineVersion version)
    {
        var name = Enum.GetName(typeof(EngineVersion), version);
        if (name is null || !Enum.TryParse<UE4VersionToObjectVersion>(name, ignoreCase: false, out var bridge))
        {
            return null;
        }

        return (ObjectVersion)(int)bridge;
    }

    private static string SafeFullPath(string path, string what)
    {
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidOperationException(
                $"The {what} path '{path}' is not a valid file path: {exception.Message} Choose a shorter local path without invalid characters.", exception);
        }
    }
}
