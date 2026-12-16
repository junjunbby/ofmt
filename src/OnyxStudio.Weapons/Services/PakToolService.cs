using OnyxStudio.Weapons.Models;
using UAssetAPI;

namespace OnyxStudio.Weapons.Services;

public sealed record PakInfo(string Path, string MountPoint, PakVersion Version, int FileCount, long SizeBytes);

public sealed record PakVerificationResult(string Path, int FileCount, string MountPoint, PakVersion Version, IReadOnlyList<string> Checks);

/// <summary>
/// Paket-Werkzeuge: lesen, entpacken, packen und prüfen. repak wird genutzt wenn vorhanden;
/// sonst arbeiten der eingebaute PakReader/PakBuilder von UAssetAPI (keine Platzhalter).
/// </summary>
public sealed class PakToolService
{
    private readonly ExternalTool? _repak;

    public PakToolService(ExternalTool? repak = null, bool autoDetect = true, string? configuredRepakPath = null)
    {
        _repak = autoDetect && repak is null ? PakPackService.FindRepak(configuredRepakPath) : repak;
    }

    public PakInfo ReadPak(string pakPath)
    {
        var fullPath = RequirePak(pakPath);
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = new PakBuilder().Reader(stream);
        var files = reader.Files().ToList();
        return new PakInfo(fullPath, reader.GetMountPoint(), reader.GetVersion(), files.Count, new FileInfo(fullPath).Length);
    }

    public IReadOnlyList<string> ListPak(string pakPath)
    {
        var fullPath = RequirePak(pakPath);
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = new PakBuilder().Reader(stream);
        return reader.Files().OrderBy(entry => entry, StringComparer.Ordinal).ToList();
    }

    public PakVerificationResult VerifyPak(string pakPath)
    {
        var fullPath = RequirePak(pakPath);
        var checks = new List<string>();
        int count;
        string mountPoint;
        PakVersion version;

        using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var reader = new PakBuilder().Reader(stream);
            mountPoint = reader.GetMountPoint();
            version = reader.GetVersion();
            var entries = reader.Files().ToList();
            count = entries.Count;
            foreach (var entry in entries)
            {
                var bytes = reader.Get(stream, entry);
                if (bytes is null)
                {
                    throw new InvalidDataException($"Pak verification failed: entry '{entry}' could not be read.");
                }
            }

            checks.Add($"Built-in PakReader: version {version}, mount point {mountPoint}, {count} file(s) readable.");
        }

        if (_repak is not null)
        {
            var info = ExternalToolLocator.Run(_repak.ExecutablePath, ["info", fullPath], TimeSpan.FromSeconds(60));
            if (!info.Success)
            {
                throw new InvalidDataException($"repak info failed: {info.CombinedOutput}");
            }

            var list = ExternalToolLocator.Run(_repak.ExecutablePath, ["list", fullPath], TimeSpan.FromSeconds(60));
            if (!list.Success)
            {
                throw new InvalidDataException($"repak list failed: {list.CombinedOutput}");
            }

            checks.Add($"repak ({_repak.ExecutablePath}): info OK, list OK.");
        }
        else
        {
            checks.Add("repak was not found; verification used the built-in PakReader. Install repak for an independent cross-check.");
        }

        return new PakVerificationResult(fullPath, count, mountPoint, version, checks);
    }

    public IReadOnlyList<string> ExtractPak(string pakPath, string outputDirectory)
    {
        var fullPath = RequirePak(pakPath);
        var output = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(output);
        var extracted = new List<string>();

        if (_repak is not null)
        {
            var result = ExternalToolLocator.Run(_repak.ExecutablePath, ["unpack", fullPath, "--output", output], TimeSpan.FromMinutes(5));
            if (!result.Success)
            {
                throw new InvalidDataException($"repak unpack failed: {result.CombinedOutput}");
            }

            extracted.AddRange(Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
            return extracted;
        }

        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = new PakBuilder().Reader(stream);
        var outputRoot = output.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var entry in reader.Files())
        {
            var relative = entry.Replace('\\', '/').TrimStart('/');
            while (relative.StartsWith("../", StringComparison.Ordinal))
            {
                relative = relative[3..];
            }

            if (relative.Length == 0 || relative.Contains(':') || relative.Split('/').Any(part => part is ".." or "."))
            {
                throw new InvalidDataException($"Refusing unsafe pak entry path: {entry}");
            }

            var bytes = reader.Get(stream, entry)
                ?? throw new InvalidDataException($"Pak entry '{entry}' could not be read.");
            var target = Path.GetFullPath(Path.Combine(output, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(outputRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Refusing to extract outside the output folder: {entry}");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
            extracted.Add(target);
        }

        return extracted;
    }

    public ClassicPakBuildResult PackDirectory(string stagingDirectory, string outputPakPath)
    {
        var result = PakPackService.CreateClassicPak(stagingDirectory, outputPakPath, _repak?.ExecutablePath);
        if (_repak is null)
        {
            // PakPackService uses its own detector. Report this instance's state in addition.
            return result with
            {
                Verification = result.Verification
                    .Append("PakToolService: repak not configured for this instance; built-in PakBuilder/PakReader used.")
                    .ToList(),
            };
        }

        return result;
    }

    private static string RequirePak(string pakPath)
    {
        if (string.IsNullOrWhiteSpace(pakPath))
        {
            throw new ArgumentException("A .pak file path is required.", nameof(pakPath));
        }

        var fullPath = Path.GetFullPath(pakPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Pak file not found.", fullPath);
        }

        if (!fullPath.EndsWith(".pak", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Expected a .pak file.");
        }

        return fullPath;
    }
}
