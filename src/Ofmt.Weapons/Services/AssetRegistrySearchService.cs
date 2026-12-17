using System.Text;
using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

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
        if (Path.GetExtension(file).Equals(".fbkp", StringComparison.OrdinalIgnoreCase))
        {
            if (TryParseFbkp(bytes, out var fbkpPaths))
            {
                foreach (var path in fbkpPaths)
                {
                    AddPath(strings, path);
                }
            }
            else if (IsTextIndex(file, bytes))
            {
                AddTextPaths(strings, Encoding.UTF8.GetString(bytes));
            }
            else
            {
                throw new InvalidDataException(
                    $"'{Path.GetFileName(file)}' is not a readable FModel .fbkp backup (expected LZ4-compressed or plain FBKP data, JSON or a text path list).");
            }
        }
        else if (IsTextIndex(file, bytes))
        {
            AddTextPaths(strings, Encoding.UTF8.GetString(bytes));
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
        var cleanCategory = (category ?? "All").Trim();
        var entries = Search(registryPath, query, int.MaxValue).Entries;
        // Accept the legacy German category value as an alias so existing callers keep working.
        if (cleanCategory.Length == 0 || cleanCategory.Equals("All", StringComparison.OrdinalIgnoreCase) ||
            cleanCategory.Equals("Alle", StringComparison.OrdinalIgnoreCase))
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

    /// <summary>Reads FModel .fbkp path backups (LZ4 frame or plain FBKP body, JSON or text).</summary>
    public static IReadOnlyList<string> LoadFbkpPaths(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Choose a .fbkp file.", nameof(path));
        }

        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"FModel backup file not found: {full}", full);
        }

        var bytes = File.ReadAllBytes(full);
        var strings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (TryParseFbkp(bytes, out var paths))
        {
            foreach (var item in paths)
            {
                AddPath(strings, item);
            }
        }
        else if (IsTextIndex(full, bytes))
        {
            AddTextPaths(strings, Encoding.UTF8.GetString(bytes));
        }
        else
        {
            throw new InvalidDataException($"'{Path.GetFileName(full)}' is not a readable .fbkp backup.");
        }

        return strings.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void AddTextPaths(HashSet<string> strings, string text)
    {
        foreach (var rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            AddPath(strings, rawLine.Split('|')[0]);
        }

        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                     text, "(?:/Game/|/?FortniteGame/Content/)[^\\s\"',|;\\\\]+(?:\\\\[^\\s\"',|;]+)*"))
        {
            AddPath(strings, match.Value);
        }
    }

    private static bool TryParseFbkp(byte[] bytes, out List<string> paths)
    {
        paths = [];
        byte[] body;
        if (bytes.Length >= 4 && bytes[0] == 0x04 && bytes[1] == 0x22 && bytes[2] == 0x4D && bytes[3] == 0x18)
        {
            if (!Lz4Frame.TryDecompress(bytes, out body))
            {
                return false;
            }
        }
        else
        {
            body = bytes;
        }

        if (body.Length < 9 || BitConverter.ToUInt32(body, 0) != 0x504B4246)
        {
            return false;
        }

        var version = body[4];
        if (version > 2)
        {
            return false;
        }

        var count = BitConverter.ToInt32(body, 5);
        if (count < 0 || count > 5_000_000)
        {
            return false;
        }

        var offset = 9;
        for (var i = 0; i < count; i++)
        {
            if (offset + 9 > body.Length)
            {
                return false;
            }

            offset += 8; // size (int64)
            offset += 1; // encrypted flag (bool)
            if (!TryRead7BitInt(body, ref offset, out var length) || length < 0 || offset + length > body.Length)
            {
                return false;
            }

            paths.Add(Encoding.UTF8.GetString(body, offset, length));
            offset += length;
        }

        return true;
    }

    private static bool TryRead7BitInt(byte[] bytes, ref int offset, out int value)
    {
        value = 0;
        var shift = 0;
        while (offset < bytes.Length && shift < 35)
        {
            var current = bytes[offset++];
            value |= (current & 0x7F) << shift;
            if ((current & 0x80) == 0)
            {
                return true;
            }

            shift += 7;
        }

        return false;
    }

    private static void AddPath(HashSet<string> strings, string candidate)
    {
        var text = candidate.Trim().Trim('\0', '"', '\'', ' ').Replace('\\', '/');
        if (text.StartsWith("FortniteGame/Content/", StringComparison.OrdinalIgnoreCase))
        {
            text = "/Game/" + text["FortniteGame/Content/".Length..];
        }
        else if (text.StartsWith("/FortniteGame/Content/", StringComparison.OrdinalIgnoreCase))
        {
            text = "/Game/" + text["/FortniteGame/Content/".Length..];
        }
        else if (text.StartsWith("Game/Content/", StringComparison.OrdinalIgnoreCase))
        {
            text = "/Game/" + text["Game/Content/".Length..];
        }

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
        var cleanCategory = string.IsNullOrWhiteSpace(category) ? "All" : category.Trim();
        var cleanQuery = (query ?? string.Empty).Trim();
        var summary = $"{entries.Count} {cleanCategory} reference(s) for '{cleanQuery}'.";
        return new ReferencePickerResult(cleanCategory, cleanQuery, entries, summary);
    }
}

/// <summary>Minimal LZ4 frame decoder used for FModel .fbkp backups (no external dependency).</summary>
internal static class Lz4Frame
{
    public static bool TryDecompress(byte[] input, out byte[] output)
    {
        output = [];
        try
        {
            if (input.Length < 7 || input[0] != 0x04 || input[1] != 0x22 || input[2] != 0x4D || input[3] != 0x18)
            {
                return false;
            }

            var offset = 4;
            var flags = input[offset++];
            var blockDescriptor = input[offset++];
            if ((flags >> 6) != 1 || (flags & 0x02) != 0)
            {
                // Invalid version or reserved flag bit.
                return false;
            }

            if ((blockDescriptor & 0x0F) != 0)
            {
                // Reserved bits in the block descriptor must be zero.
                return false;
            }

            if ((flags & 0x08) != 0)
            {
                offset += 8;
            }

            if ((flags & 0x01) != 0)
            {
                offset += 4;
            }

            offset += 1; // header checksum
            if (offset > input.Length)
            {
                return false;
            }

            var maxBlock = (blockDescriptor >> 4) switch
            {
                4 => 64 * 1024,
                5 => 256 * 1024,
                6 => 1024 * 1024,
                7 => 4 * 1024 * 1024,
                _ => 0,
            };
            if (maxBlock == 0)
            {
                return false;
            }
            var blockChecksum = (flags & 0x10) != 0;
            using var result = new MemoryStream();
            while (true)
            {
                if (offset + 4 > input.Length)
                {
                    return false;
                }

                var blockSize = BitConverter.ToUInt32(input, offset);
                offset += 4;
                if (blockSize == 0)
                {
                    break;
                }

                var uncompressed = (blockSize & 0x80000000u) != 0;
                var size = (int)(blockSize & 0x7FFFFFFFu);
                if (size < 0 || offset + size > input.Length)
                {
                    return false;
                }

                if (uncompressed)
                {
                    if (size > maxBlock)
                    {
                        return false;
                    }

                    result.Write(input, offset, size);
                }
                else if (!TryDecompressBlock(input, offset, size, maxBlock, result))
                {
                    return false;
                }

                offset += size;
                if (blockChecksum)
                {
                    offset += 4; // block checksum
                }
            }

            if ((flags & 0x04) != 0)
            {
                offset += 4; // content checksum
                if (offset > input.Length)
                {
                    return false;
                }
            }

            output = result.ToArray();
            return true;
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentException or IOException)
        {
            output = [];
            return false;
        }
    }

    private static bool TryDecompressBlock(byte[] input, int start, int length, int maxBlock, MemoryStream result)
    {
        var end = start + length;
        var position = start;
        var blockStart = result.Position;
        while (position < end)
        {
            var token = input[position++];
            var literalLength = token >> 4;
            if (literalLength == 15)
            {
                int extra;
                do
                {
                    if (position >= end)
                    {
                        return false;
                    }

                    extra = input[position++];
                    literalLength += extra;
                }
                while (extra == 255);
            }

            if (position + literalLength > end || result.Position - blockStart + literalLength > maxBlock)
            {
                return false;
            }

            result.Write(input, position, literalLength);
            position += literalLength;
            if (position >= end)
            {
                break;
            }

            if (position + 2 > end)
            {
                return false;
            }

            var matchOffset = input[position] | (input[position + 1] << 8);
            position += 2;
            if (matchOffset == 0 || matchOffset > result.Position - blockStart)
            {
                return false;
            }

            var matchLength = token & 0x0F;
            if (matchLength == 15)
            {
                int extra;
                do
                {
                    if (position >= end)
                    {
                        return false;
                    }

                    extra = input[position++];
                    matchLength += extra;
                }
                while (extra == 255);
            }

            matchLength += 4;
            if (result.Position - blockStart + matchLength > maxBlock)
            {
                return false;
            }

            for (var i = 0; i < matchLength; i++)
            {
                var sourceIndex = result.Position - matchOffset;
                var buffer = result.GetBuffer();
                result.WriteByte(buffer[(int)sourceIndex]);
            }
        }

        return result.Position - blockStart <= maxBlock;
    }
}
