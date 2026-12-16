using System.Text;
using System.Text.Json;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public static class WeaponContainerInspector
{
    private static readonly string[] VersionFileNames =
    [
        "Build.version",
        "FortniteGame.uproject",
        "FortniteGame.txt",
    ];

    public static WeaponContainerInfo Inspect(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A source path is required.", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        var evidence = new List<string>();
        var notes = new List<string>();
        string root;
        string[] files;

        if (File.Exists(fullPath))
        {
            root = Path.GetDirectoryName(fullPath)!;
            files = Directory.EnumerateFiles(root, "*", SearchOption.TopDirectoryOnly).ToArray();
            if (Path.GetExtension(fullPath).Equals(".pak", StringComparison.OrdinalIgnoreCase) ||
                Path.GetExtension(fullPath).Equals(".utoc", StringComparison.OrdinalIgnoreCase))
            {
                files = [.. files, fullPath];
            }
        }
        else if (Directory.Exists(fullPath))
        {
            root = fullPath;
            files = Directory.EnumerateFiles(fullPath, "*", SearchOption.AllDirectories).ToArray();
        }
        else
        {
            throw new FileNotFoundException("Source path not found.", fullPath);
        }

        var uassetCount = files.Count(file => file.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase));
        var pakCount = files.Count(file => file.EndsWith(".pak", StringComparison.OrdinalIgnoreCase));
        var utocCount = files.Count(file => file.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase));
        var ucasCount = files.Count(file => file.EndsWith(".ucas", StringComparison.OrdinalIgnoreCase));
        var sigCount = files.Count(file => file.EndsWith(".sig", StringComparison.OrdinalIgnoreCase));
        var looseWeaponCandidates = files.Count(file =>
            file.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase) &&
            (Path.GetFileName(file).StartsWith("WID_", StringComparison.OrdinalIgnoreCase) ||
             Path.GetFileName(file).Contains("Weapon", StringComparison.OrdinalIgnoreCase)));

        var usesIoStore = utocCount > 0 || ucasCount > 0;
        var hasClassicPak = pakCount > 0;

        ReadVersionEvidence(root, files, evidence);

        if (usesIoStore)
        {
            notes.Add("IoStore containers (.utoc/.ucas) were found. IoStore assets need a matching key or an export with retoc/FModel; Onyx Studio only reads loose .uasset files and unencrypted classic .pak files.");
        }

        if (hasClassicPak)
        {
            notes.Add("Classic .pak files were found. Onyx Studio tries to read unencrypted paks directly when no loose weapon assets are present. Encrypted or signed paks need exported .uasset/.uexp files.");
        }

        if (uassetCount > 0 && looseWeaponCandidates == 0)
        {
            notes.Add("Loose .uasset files exist, but none are named WID_* or contain 'Weapon'. Onyx Studio will still check .uasset files if the folder is small.");
        }

        if (evidence.Count == 0)
        {
            notes.Add("No Build.version or .uproject was found. The engine/build version is not proven by files; confirm it is a Fortnite 14.60 (UE 4.26) build.");
        }

        return new WeaponContainerInfo(
            root,
            uassetCount,
            pakCount,
            utocCount,
            ucasCount,
            sigCount,
            looseWeaponCandidates,
            usesIoStore,
            hasClassicPak,
            evidence,
            notes);
    }

    public static string? ResolvePaksFolder(string? buildFolder)
    {
        if (string.IsNullOrWhiteSpace(buildFolder))
        {
            return null;
        }

        var full = Path.GetFullPath(buildFolder);
        if (File.Exists(full))
        {
            full = Path.GetDirectoryName(full)!;
        }

        if (Path.GetFileName(full).Equals("Paks", StringComparison.OrdinalIgnoreCase))
        {
            return full;
        }

        var candidates = new[]
        {
            Path.Combine(full, "FortniteGame", "Content", "Paks"),
            Path.Combine(full, "Content", "Paks"),
            Path.Combine(full, "Paks"),
        };

        return candidates.FirstOrDefault(Directory.Exists);
    }

    private static void ReadVersionEvidence(string root, string[] files, List<string> evidence)
    {
        foreach (var name in VersionFileNames)
        {
            var candidates = files
                .Where(file => Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase))
                .Take(2);
            foreach (var file in candidates)
            {
                try
                {
                    var text = File.ReadAllText(file, Encoding.UTF8);
                    if (name.Equals("Build.version", StringComparison.OrdinalIgnoreCase))
                    {
                        using var document = JsonDocument.Parse(text);
                        var element = document.RootElement;
                        var major = ReadInt(element, "MajorVersion");
                        var minor = ReadInt(element, "MinorVersion");
                        var patch = ReadInt(element, "PatchVersion");
                        var changelist = ReadInt(element, "Changelist");
                        var branch = ReadString(element, "BranchName");
                        var display = $"Build.version: {major}.{minor}.{patch} (CL {changelist})";
                        if (!string.IsNullOrWhiteSpace(branch))
                        {
                            display += $" branch={branch}";
                        }

                        evidence.Add(display);
                    }
                    else if (name.EndsWith(".uproject", StringComparison.OrdinalIgnoreCase))
                    {
                        using var document = JsonDocument.Parse(text);
                        if (document.RootElement.TryGetProperty("EngineAssociation", out var association))
                        {
                            evidence.Add($"uproject EngineAssociation: {association}");
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
                {
                    evidence.Add($"{Path.GetFileName(file)}: unreadable ({exception.Message})");
                }
            }
        }

        var pathHint = root.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .FirstOrDefault(part =>
                part.Contains("14.60", StringComparison.OrdinalIgnoreCase) ||
                part.Contains("14_60", StringComparison.OrdinalIgnoreCase));
        if (pathHint is not null)
        {
            evidence.Add($"Path name contains: {pathHint}");
        }
    }

    private static int ReadInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var parsed) ? parsed : 0;

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;
}
