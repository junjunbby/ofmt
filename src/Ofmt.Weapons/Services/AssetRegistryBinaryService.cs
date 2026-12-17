using System.Buffers.Binary;
using System.Text;
using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

/// <summary>
/// Independent reader and writer for cooked UE 4.26 AssetRegistry.bin files (FAssetData array plus
/// a string table). The layout matches the UE4 registry format version 6: 16-byte engine version
/// GUID, uint32 version, int64 string-table offset, uint32 entry count, FAssetData entries with a
/// trailing 8-byte zero block, then the string table. Updating an existing registry preserves its
/// header/version and all existing entries. Without a base registry a fresh version-6 registry
/// using the standard UE 4.26 registry version GUID is written.
/// </summary>
public static class AssetRegistryBinaryService
{
    private const int HeaderSize = 32;
    private const int MaxEntries = 2_000_000;
    private const int MaxStringTableEntries = 2_000_000;
    private const int MaxStringLength = 1_048_576;
    private const uint DefaultVersion = 6;

    // FAssetRegistryVersion GUID used by UE 4.22-4.26 cooked registries (little-endian bytes).
    private static readonly byte[] DefaultVersionGuid =
    [
        0xE7, 0x9E, 0x7F, 0x71, 0x3A, 0x49, 0xB0, 0xE9,
        0x32, 0x91, 0xB3, 0x88, 0x07, 0x81, 0x38, 0x1B,
    ];

    private sealed record RegistryDocument(byte[] VersionGuid, uint Version, List<RegistryAssetRecord> Entries);

    public static IReadOnlyList<RegistryAssetRecord> Read(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Choose an AssetRegistry.bin file.", nameof(path));
        }

        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"AssetRegistry file not found: {full}", full);
        }

        return ReadBytes(File.ReadAllBytes(full)).Entries;
    }

    public static RegistryWriteResult Update(
        string outputPath,
        string? baseRegistryPath,
        IReadOnlyCollection<RegistryAssetRecord> assets,
        bool overwrite = false,
        string? verificationRootForSearch = null)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Choose an output AssetRegistry.bin path.", nameof(outputPath));
        }

        if (assets is null)
        {
            throw new ArgumentNullException(nameof(assets));
        }

        var fullOutput = Path.GetFullPath(outputPath.Trim().Trim('"'));
        var baseFull = string.IsNullOrWhiteSpace(baseRegistryPath)
            ? null
            : Path.GetFullPath(baseRegistryPath.Trim().Trim('"'));
        if (baseFull is not null && !File.Exists(baseFull))
        {
            throw new FileNotFoundException($"Base AssetRegistry.bin not found: {baseFull}", baseFull);
        }

        var outputExists = File.Exists(fullOutput);
        if (outputExists && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output AssetRegistry already exists: {fullOutput}. Choose a new path or enable overwrite. Nothing was written.");
        }

        RegistryDocument document;
        var createdNew = false;
        if (baseFull is not null)
        {
            var baseBytes = File.ReadAllBytes(baseFull);
            document = ReadBytes(baseBytes);
        }
        else
        {
            document = new RegistryDocument((byte[])DefaultVersionGuid.Clone(), DefaultVersion, []);
            createdNew = true;
        }

        var entries = document.Entries
            .Select(entry => entry with
            {
                Tags = entry.Tags.ToList(),
                ChunkIds = entry.ChunkIds.ToList(),
            })
            .ToList();
        var added = 0;
        var updated = 0;
        foreach (var asset in assets)
        {
            ValidateEntry(asset);
            var index = entries.FindIndex(existing =>
                string.Equals(existing.PackageName, asset.PackageName, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                entries[index] = asset;
                updated++;
            }
            else
            {
                entries.Add(asset);
                added++;
            }
        }

        var bytes = WriteBytes(document with { Entries = entries });
        var reparsed = ReadBytes(bytes);
        if (reparsed.Entries.Count != entries.Count)
        {
            throw new InvalidDataException(
                $"AssetRegistry read-back failed: wrote {entries.Count} entries, read {reparsed.Entries.Count}.");
        }

        var outputDirectory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var tempPath = fullOutput + ".ofmt-tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(tempPath, bytes);
            File.Move(tempPath, fullOutput, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }

        var verification = new List<string>
        {
            $"AssetRegistry '{Path.GetFileName(fullOutput)}' written ({(createdNew ? "fresh UE 4.26 registry" : "updated existing registry")}, header version {document.Version}).",
            $"Entries: {entries.Count} total, {added} added, {updated} updated, {document.Entries.Count - updated} existing unchanged.",
            "Binary read-back passed.",
        };

        if (assets.Count > 0)
        {
            var search = AssetRegistrySearchService.Load(fullOutput);
            var indexed = search.Select(entry => entry.PackagePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = assets
                .Select(asset => asset.PackageName)
                .Where(package => !indexed.Contains(package))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (missing.Count > 0)
            {
                throw new InvalidDataException(
                    $"AssetRegistry verification failed: AssetRegistrySearchService did not index {missing.Count} new package(s): {string.Join(", ", missing.Take(5))}.");
            }

            verification.Add(
                $"OFMT AssetRegistrySearchService finds all {assets.Select(asset => asset.PackageName).Distinct(StringComparer.OrdinalIgnoreCase).Count()} new package(s) in '{Path.GetFileName(fullOutput)}' ({search.Count} indexed entries).");
        }

        return new RegistryWriteResult(
            fullOutput,
            createdNew ? "fresh-ue4.26-v6" : $"preserved-base-v{document.Version}",
            entries.Count,
            added,
            updated,
            createdNew,
            verification);
    }

    public static RegistryAssetRecord CreateAssetRecord(
        string packageFolderPath,
        string assetName,
        string assetClass,
        IEnumerable<KeyValuePair<string, string>>? tags = null,
        IEnumerable<uint>? chunkIds = null,
        uint packageTags = 0)
    {
        var folder = NormalizePackageFolder(packageFolderPath);
        var name = ValidateAssetName(assetName);
        var packageName = folder + "/" + name;
        var record = new RegistryAssetRecord(
            packageName + "." + name,
            folder,
            string.IsNullOrWhiteSpace(assetClass) ? "Unknown" : assetClass.Trim(),
            packageName,
            name,
            tags?.ToList() ?? [],
            chunkIds?.ToList() ?? [0],
            packageTags);
        return record;
    }

    private static string NormalizePackageFolder(string packageFolderPath)
    {
        var folder = (packageFolderPath ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');
        if (!folder.StartsWith("/Game/", StringComparison.Ordinal) || folder.Length <= "/Game/".Length)
        {
            throw new InvalidDataException(
                $"Content path '{packageFolderPath}' must start with '/Game/' and contain a folder, for example '/Game/Athena/Items/Cosmetics/Characters'.");
        }

        var segments = folder["/Game/".Length..].Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment is "." or ".." ||
                !segment.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
            {
                throw new InvalidDataException(
                    $"Content path '{packageFolderPath}' contains an invalid segment '{segment}'. Only letters, digits and underscores are allowed.");
            }
        }

        return folder;
    }

    private static string ValidateAssetName(string assetName)
    {
        var name = (assetName ?? string.Empty).Trim();
        if (name.Length == 0 || name.Length > 128 ||
            !name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            throw new InvalidDataException(
                $"Asset name '{assetName}' is not a valid Unreal object name. Use letters, digits and underscores only.");
        }

        return name;
    }

    private static void ValidateEntry(RegistryAssetRecord asset)
    {
        if (string.IsNullOrWhiteSpace(asset.PackageName) ||
            string.IsNullOrWhiteSpace(asset.ObjectPath) ||
            string.IsNullOrWhiteSpace(asset.AssetName) ||
            string.IsNullOrWhiteSpace(asset.PackageFolderPath) ||
            string.IsNullOrWhiteSpace(asset.AssetClass))
        {
            throw new InvalidDataException("Every AssetRegistry entry needs ObjectPath, PackagePath, AssetClass, PackageName and AssetName.");
        }

        foreach (var pair in asset.Tags)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                throw new InvalidDataException($"Asset '{asset.AssetName}' has a registry tag with an empty name.");
            }

            if (pair.Value is null || pair.Value.Length > 4096)
            {
                throw new InvalidDataException($"Asset '{asset.AssetName}' has an invalid value for registry tag '{pair.Key}'.");
            }
        }
    }

    private static RegistryDocument ReadBytes(byte[] bytes)
    {
        if (bytes.Length < HeaderSize)
        {
            throw new InvalidDataException($"AssetRegistry file is too short ({bytes.Length} bytes; minimum {HeaderSize}).");
        }

        var versionGuid = bytes.AsSpan(0, 16).ToArray();
        var version = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16, 4));
        var stringOffset = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(20, 8));
        var entryCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(28, 4));
        if (stringOffset < HeaderSize || stringOffset > bytes.Length - 4)
        {
            throw new InvalidDataException($"AssetRegistry string table offset {stringOffset} is outside the file ({bytes.Length} bytes).");
        }

        if (entryCount > MaxEntries)
        {
            throw new InvalidDataException($"AssetRegistry entry count {entryCount} exceeds the supported limit ({MaxEntries}).");
        }

        var strings = ReadStringTable(bytes, (int)stringOffset);
        var entries = new List<RegistryAssetRecord>((int)entryCount);
        var offset = HeaderSize;
        for (var entryIndex = 0; entryIndex < entryCount; entryIndex++)
        {
            var objectPath = ReadFName(bytes, ref offset, strings);
            var packageFolder = ReadFName(bytes, ref offset, strings);
            var assetClass = ReadFName(bytes, ref offset, strings);
            var packageName = ReadFName(bytes, ref offset, strings);
            var assetName = ReadFName(bytes, ref offset, strings);

            var tagCount = ReadUInt32(bytes, ref offset);
            if (tagCount > 100_000)
            {
                throw new InvalidDataException($"AssetRegistry entry {entryIndex} has an unreasonable tag count ({tagCount}).");
            }

            var tags = new List<KeyValuePair<string, string>>((int)tagCount);
            for (var tagIndex = 0; tagIndex < tagCount; tagIndex++)
            {
                var tagNameIndex = ReadUInt64(bytes, ref offset);
                if (tagNameIndex >= (ulong)strings.Count)
                {
                    throw new InvalidDataException($"AssetRegistry tag name index {tagNameIndex} is outside the string table.");
                }

                var tagValue = ReadFString(bytes, ref offset);
                tags.Add(new KeyValuePair<string, string>(strings[(int)tagNameIndex], tagValue));
            }

            var chunkCount = ReadUInt32(bytes, ref offset);
            if (chunkCount > 100_000)
            {
                throw new InvalidDataException($"AssetRegistry entry {entryIndex} has an unreasonable chunk count ({chunkCount}).");
            }

            var chunks = new List<uint>((int)chunkCount);
            for (var chunkIndex = 0; chunkIndex < chunkCount; chunkIndex++)
            {
                chunks.Add(ReadUInt32(bytes, ref offset));
            }

            var packageTags = ReadUInt32(bytes, ref offset);
            entries.Add(new RegistryAssetRecord(
                objectPath.Value,
                packageFolder.Value,
                assetClass.Value,
                packageName.Value,
                assetName.Value,
                tags,
                chunks,
                packageTags));
        }

        return new RegistryDocument(versionGuid, version, entries);
    }

    private static List<string> ReadStringTable(byte[] bytes, int offset)
    {
        var count = ReadUInt32(bytes, ref offset);
        if (count > MaxStringTableEntries)
        {
            throw new InvalidDataException($"AssetRegistry string table count {count} exceeds the supported limit ({MaxStringTableEntries}).");
        }

        var strings = new List<string>((int)count);
        for (var index = 0; index < count; index++)
        {
            var value = ReadFString(bytes, ref offset);
            // 4-byte hash after every string-table entry.
            ReadUInt32(bytes, ref offset);
            strings.Add(value);
        }

        return strings;
    }

    private static FNameValue ReadFName(byte[] bytes, ref int offset, List<string> strings)
    {
        var index = ReadUInt32(bytes, ref offset);
        var number = ReadInt32(bytes, ref offset);
        if (index >= (uint)strings.Count)
        {
            throw new InvalidDataException($"AssetRegistry string index {index} is outside the string table ({strings.Count} entries).");
        }

        var value = strings[(int)index];
        return new FNameValue(number == 0 ? value : $"{value}_{number}", number);
    }

    private readonly record struct FNameValue(string Value, int Number);

    private static string ReadFString(byte[] bytes, ref int offset)
    {
        var length = ReadInt32(bytes, ref offset);
        if (length == 0)
        {
            return string.Empty;
        }

        if (length > 0)
        {
            if (length > MaxStringLength || offset + length > bytes.Length)
            {
                throw new InvalidDataException($"AssetRegistry string length {length} is outside the file.");
            }

            var raw = bytes.AsSpan(offset, length);
            offset += length;
            var end = raw.IndexOf((byte)0);
            if (end >= 0)
            {
                raw = raw[..end];
            }

            return Encoding.UTF8.GetString(raw);
        }

        var wideLength = -(long)length;
        if (wideLength > MaxStringLength || offset + wideLength * 2 > bytes.Length)
        {
            throw new InvalidDataException($"AssetRegistry wide string length {wideLength} is outside the file.");
        }

        var wideRaw = bytes.AsSpan(offset, (int)(wideLength * 2));
        offset += (int)(wideLength * 2);
        var text = Encoding.Unicode.GetString(wideRaw);
        var nullIndex = text.IndexOf('\0');
        return nullIndex >= 0 ? text[..nullIndex] : text;
    }

    private static uint ReadUInt32(byte[] bytes, ref int offset)
    {
        EnsureRemaining(bytes, offset, 4);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
        offset += 4;
        return value;
    }

    private static int ReadInt32(byte[] bytes, ref int offset)
    {
        EnsureRemaining(bytes, offset, 4);
        var value = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4));
        offset += 4;
        return value;
    }

    private static ulong ReadUInt64(byte[] bytes, ref int offset)
    {
        EnsureRemaining(bytes, offset, 8);
        var value = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset, 8));
        offset += 8;
        return value;
    }

    private static void EnsureRemaining(byte[] bytes, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > bytes.Length - count)
        {
            throw new InvalidDataException("AssetRegistry file ended unexpectedly.");
        }
    }

    private static byte[] WriteBytes(RegistryDocument document)
    {
        var stringIndex = new Dictionary<string, uint>(StringComparer.Ordinal);
        var strings = new List<string>();
        uint Key(string? value)
        {
            var text = value ?? string.Empty;
            if (stringIndex.TryGetValue(text, out var existing))
            {
                return existing;
            }

            var index = (uint)strings.Count;
            strings.Add(text);
            stringIndex[text] = index;
            return index;
        }

        foreach (var entry in document.Entries)
        {
            Key(entry.ObjectPath);
            Key(entry.PackageFolderPath);
            Key(entry.AssetClass);
            Key(entry.PackageName);
            Key(entry.AssetName);
            foreach (var tag in entry.Tags)
            {
                Key(tag.Key);
            }
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(document.VersionGuid);
        writer.Write(document.Version);
        writer.Write(0L); // string table offset placeholder
        writer.Write((uint)document.Entries.Count);

        foreach (var entry in document.Entries)
        {
            WriteFName(writer, stringIndex[entry.ObjectPath]);
            WriteFName(writer, stringIndex[entry.PackageFolderPath]);
            WriteFName(writer, stringIndex[entry.AssetClass]);
            WriteFName(writer, stringIndex[entry.PackageName]);
            WriteFName(writer, stringIndex[entry.AssetName]);

            writer.Write((uint)entry.Tags.Count);
            foreach (var tag in entry.Tags)
            {
                writer.Write((ulong)stringIndex[tag.Key]);
                WriteFString(writer, tag.Value);
            }

            writer.Write((uint)entry.ChunkIds.Count);
            foreach (var chunk in entry.ChunkIds)
            {
                writer.Write(chunk);
            }

            writer.Write(entry.PackageTags);
        }

        // The UE4 registry format contains an 8-byte zero block before the string table.
        writer.Write(0L);
        var stringTableOffset = stream.Position;
        writer.Write((uint)strings.Count);
        foreach (var value in strings)
        {
            WriteFString(writer, value, includeNull: true);
            writer.Write(UAssetAPI.CRCGenerator.GenerateHash(new UAssetAPI.UnrealTypes.FString(value), false));
        }

        stream.Position = 20;
        writer.Write(stringTableOffset);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteFName(BinaryWriter writer, uint index)
    {
        writer.Write(index);
        writer.Write(0); // FName number
    }

    private static void WriteFString(BinaryWriter writer, string value, bool includeNull = true)
    {
        var text = value ?? string.Empty;
        var isAscii = text.All(character => character <= 0x7F);
        if (isAscii)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            writer.Write(bytes.Length + 1);
            writer.Write(bytes);
            writer.Write((byte)0);
        }
        else
        {
            var bytes = Encoding.Unicode.GetBytes(text);
            writer.Write(-(text.Length + 1));
            writer.Write(bytes);
            writer.Write((short)0);
        }
    }
}
