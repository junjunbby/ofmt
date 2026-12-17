using System.Text;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Immediate asset search over AssetRegistry.bin without extracting packages. The reader scans
/// FName/FString path entries ("/Game/...") inside the binary registry and also accepts plain
/// path lists for scripted indexes. Classes and reference categories are inferred from names.
/// </summary>
public static class AssetRegistrySearchService
{
    private static readonly string[] KnownExtensions = [".uasset", ".uexp", ".umap", ".pak", ".utoc", ".ucas"];

    public static IReadOnlyList<ReferencePickerCategory> Categories { get; } =
    [
        new("Weapon", ["WID_", "Weapon"]),
        new("Mesh", ["SM_", "SK_", "SkeletalMesh", "StaticMesh"]),
        new("Material", ["M_", "MI_", "Material"]),
        new("Texture", ["T_", "Texture"]),
        new("Sound", ["S_", "SW_", "Sound", "Audio"]),
    ];

    public static string LocateRegistryFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Choose an AssetRegistry.bin file or a folder that contains it.", nameof(path));
        }

        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (File.Exists(full))
        {
            return full;
        }

        if (!Directory.Exists(full))
        {
            throw new FileNotFoundException($"AssetRegistry file or folder not found: {full}", full);
        }

        var candidates = new[]
        {
            Path.Combine(full, "AssetRegistry.bin"),
            Path.Combine(full, "Content", "AssetRegistry.bin"),
            Path.Combine(full, "FortniteGame", "Content", "AssetRegistry.bin"),
        };
        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        try
        {
            var found = Directory.EnumerateFiles(full, "AssetRegistry.bin", SearchOption.AllDirectories).Take(2).ToList();
            if (found.Count > 0)
            {
                return found[0];
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Fall through to clear error.
        }

        throw new FileNotFoundException($"No AssetRegistry.bin found in '{full}'. Export the registry from the game build or choose the file directly.", full);
    }

    public static IReadOnlyList<AssetRegistryEntry> Load(string registryPath)
    {
        var file = LocateRegistryFile(registryPath);
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Asset registry '{Path.GetFileName(file)}' could not be read: {exception.Message}", exception);
        }

        var strings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (IsTextIndex(file, bytes))
        {
            var text = Encoding.UTF8.GetString(bytes);
            foreach (var rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                AddPath(strings, rawLine.Split('|')[0]);
            }
        }
        else
        {
            foreach (var value in ExtractAsciiRuns(bytes))
            {
                AddPath(strings, value);
            }

            foreach (var value in ExtractUtf16Runs(bytes))
            {
                AddPath(strings, value);
            }
        }

        var entries = strings
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Select(path => new AssetRegistryEntry(path, DeriveAssetName(path), InferClass(path), file))
            .ToList();
        return entries;
    }

    public static AssetSearchResult Search(string registryPath, string? query = null, int maxResults = 200)
    {
        var entries = Load(registryPath);
        var text = (query ?? string.Empty).Trim();
        var matches = entries
            .Where(entry => text.Length == 0 ||
                            entry.PackagePath.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                            entry.AssetName.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                            entry.ClassName.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Take(Math.Max(1, maxResults))
            .ToList();
        var source = entries.Count > 0 ? entries[0].SourceFile : LocateRegistryFile(registryPath);
        var summary = $"{matches.Count} asset(s) for '{text}' from {entries.Count} registry entries ({Path.GetFileName(source)}).";
        return new AssetSearchResult(matches, source, summary);
    }

    public static IReadOnlyList<AssetRegistryEntry> PickReference(
        string registryPath,
        string category,
        string? query = null,
        int maxResults = 60)
    {
        var cleanCategory = (category ?? "Alle").Trim();
        var entries = Search(registryPath, query, int.MaxValue).Entries;
        if (cleanCategory.Length == 0 || cleanCategory.Equals("All", StringComparison.OrdinalIgnoreCase) || cleanCategory.Equals("Alle", StringComparison.OrdinalIgnoreCase))
        {
            return entries.Take(maxResults).ToList();
        }

        return entries
            .Where(entry => MatchesCategory(entry, cleanCategory))
            .Take(maxResults)
            .ToList();
    }

    public static bool MatchesCategory(AssetRegistryEntry entry, string category)
    {
        var clean = category.Trim();
        var name = entry.AssetName;
        var cls = entry.ClassName;
        return clean.ToLowerInvariant() switch
        {
            "mesh" => cls is "StaticMesh" or "SkeletalMesh" ||
                      name.StartsWith("SM_", StringComparison.OrdinalIgnoreCase) ||
                      name.StartsWith("SK_", StringComparison.OrdinalIgnoreCase),
            "material" => cls is "Material" or "MaterialInstance" or "MaterialInstanceConstant" ||
                          name.StartsWith("M_", StringComparison.OrdinalIgnoreCase) ||
                          name.StartsWith("MI_", StringComparison.OrdinalIgnoreCase),
            "texture" => cls == "Texture2D" ||
                         name.StartsWith("T_", StringComparison.OrdinalIgnoreCase) ||
                         name.EndsWith("_Tex", StringComparison.OrdinalIgnoreCase),
            "sound" => cls is "SoundWave" or "SoundCue" ||
                       name.StartsWith("S_", StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("SW_", StringComparison.OrdinalIgnoreCase) ||
                       name.Contains("Sound", StringComparison.OrdinalIgnoreCase),
            "weapon" => cls == "FortWeaponRangedItemDefinition" || cls == "FortWeaponMeleeItemDefinition" ||
                        name.StartsWith("WID_", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("WID_", StringComparison.OrdinalIgnoreCase),
            _ => entry.PackagePath.Contains(clean, StringComparison.OrdinalIgnoreCase) ||
                 entry.ClassName.Contains(clean, StringComparison.OrdinalIgnoreCase),
        };
    }

    public static string InferClass(string packagePath)
    {
        var name = DeriveAssetName(packagePath);
        if (name.StartsWith("WID_", StringComparison.OrdinalIgnoreCase) && name.Contains("Melee", StringComparison.OrdinalIgnoreCase))
        {
            return "FortWeaponMeleeItemDefinition";
        }

        if (name.StartsWith("WID_", StringComparison.OrdinalIgnoreCase))
        {
            return "FortWeaponRangedItemDefinition";
        }

        if (name.StartsWith("SK_", StringComparison.OrdinalIgnoreCase))
        {
            return "SkeletalMesh";
        }

        if (name.StartsWith("SM_", StringComparison.OrdinalIgnoreCase))
        {
            return "StaticMesh";
        }

        if (name.StartsWith("MI_", StringComparison.OrdinalIgnoreCase))
        {
            return "MaterialInstanceConstant";
        }

        if (name.StartsWith("M_", StringComparison.OrdinalIgnoreCase))
        {
            return "Material";
        }

        if (name.StartsWith("T_", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_Tex", StringComparison.OrdinalIgnoreCase))
        {
            return "Texture2D";
        }

        if (name.StartsWith("SW_", StringComparison.OrdinalIgnoreCase) || name.IndexOf("Sound", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "SoundWave";
        }

        if (packagePath.Contains("/Ammo/", StringComparison.OrdinalIgnoreCase))
        {
            return "FortAmmoItemDefinition";
        }

        return "Unknown";
    }

    public static string DeriveAssetName(string packagePath)
    {
        var path = packagePath.Replace('\\', '/');
        var slash = path.LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        var dot = name.IndexOf('.');
        if (dot >= 0)
        {
            name = name[..dot];
        }

        return name;
    }

    private static void AddPath(HashSet<string> strings, string candidate)
    {
        var text = candidate.Trim().Trim('\0', '"', '\'', ' ');
        if (text.Length < 5 || !text.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var extension in KnownExtensions)
        {
            if (text.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                text = text[..^extension.Length];
            }
        }

        var dot = text.IndexOf('.');
        if (dot > 0 && dot > text.LastIndexOf('/'))
        {
            // Keep package path only; the object name is derived from the last segment.
            text = text[..dot];
        }

        if (text.Length < 6 || text.Contains(' ') || text.Any(character => character < 0x20 || character == '\uFFFD'))
        {
            return;
        }

        strings.Add(text);
    }

    private static bool IsTextIndex(string file, byte[] bytes)
    {
        var extension = Path.GetExtension(file);
        if (extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) || extension.Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (bytes.Length == 0)
        {
            return false;
        }

        return !bytes.Contains((byte)0);
    }

    private static IEnumerable<string> ExtractAsciiRuns(byte[] bytes)
    {
        var builder = new StringBuilder();
        foreach (var value in bytes)
        {
            if (value is >= 0x20 and <= 0x7E)
            {
                builder.Append((char)value);
            }
            else
            {
                if (builder.Length >= 5)
                {
                    yield return builder.ToString();
                }

                builder.Clear();
            }
        }

        if (builder.Length >= 5)
        {
            yield return builder.ToString();
        }
    }

    private static IEnumerable<string> ExtractUtf16Runs(byte[] bytes)
    {
        var builder = new StringBuilder();
        for (var index = 0; index + 1 < bytes.Length; index += 2)
        {
            var low = bytes[index];
            var high = bytes[index + 1];
            if (high == 0 && low is >= 0x20 and <= 0x7E)
            {
                builder.Append((char)low);
            }
            else
            {
                if (builder.Length >= 5)
                {
                    yield return builder.ToString();
                }

                builder.Clear();
            }
        }

        if (builder.Length >= 5)
        {
            yield return builder.ToString();
        }
    }
}

/// <summary>Reference picker for Mesh, Material, Texture and Sound replacements.</summary>
public static class ReferencePicker
{
    public static ReferencePickerResult Pick(string registryPath, string category, string? query = null, int maxResults = 60)
    {
        var entries = AssetRegistrySearchService.PickReference(registryPath, category, query, maxResults);
        var cleanCategory = string.IsNullOrWhiteSpace(category) ? "Alle" : category.Trim();
        var cleanQuery = (query ?? string.Empty).Trim();
        var summary = $"{entries.Count} {cleanCategory} reference(s) for '{cleanQuery}'.";
        return new ReferencePickerResult(cleanCategory, cleanQuery, entries, summary);
    }
}
