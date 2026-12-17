using System.Buffers.Binary;
using System.Text;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Reads and edits Unreal Engine .locres localization files (Legacy, Compact, Optimized_CRC32 and
/// Optimized_CityHash64_UTF16). Existing keys and hashes are preserved; edited values are written
/// to a verified copy so the source file stays untouched unless overwrite is requested.
/// </summary>
public static class LocresService
{
    private static readonly byte[] Magic =
    [
        0x0E, 0x14, 0x74, 0x75, 0x67, 0x4A, 0x03, 0xFC,
        0x4A, 0x15, 0x90, 0x9D, 0xC3, 0x37, 0x7F, 0x1B,
    ];

    public static LocresDocument Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Choose a .locres file.", nameof(path));
        }

        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Locres file not found: {full}", full);
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(full);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Locres '{Path.GetFileName(full)}' could not be read: {exception.Message}", exception);
        }

        try
        {
            return Parse(full, bytes);
        }
        catch (Exception exception) when (exception is not InvalidDataException and not OutOfMemoryException)
        {
            throw new InvalidDataException($"Locres '{Path.GetFileName(full)}' is invalid or truncated: {exception.Message}", exception);
        }
    }

    public static LocresDocument Parse(string sourcePath, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        var version = (byte)0;
        if (bytes.Length >= Magic.Length + 1 && bytes.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            stream.Position = Magic.Length;
            version = reader.ReadByte();
            if (version > 3)
            {
                throw new InvalidDataException($"Locres version {version} is newer than supported (max 3).");
            }
        }
        else
        {
            stream.Position = 0;
        }

        string[] strings = [];
        if (version >= 1)
        {
            var stringTableOffset = reader.ReadInt64();
            var afterHeader = stream.Position;
            if (stringTableOffset < 0 || stringTableOffset > bytes.Length - 4)
            {
                throw new InvalidDataException($"Locres string table offset {stringTableOffset} is outside the file.");
            }

            stream.Position = stringTableOffset;
            var stringCount = reader.ReadInt32();
            if (stringCount < 0 || stringCount > 5_000_000)
            {
                throw new InvalidDataException($"Locres string table count {stringCount} is invalid.");
            }

            strings = new string[stringCount];
            for (var i = 0; i < stringCount; i++)
            {
                strings[i] = ReadFString(reader);
                if (version >= 2)
                {
                    _ = reader.ReadInt32(); // reference count
                }
            }

            stream.Position = afterHeader;
        }

        if (version >= 2)
        {
            _ = reader.ReadInt32(); // total entry count
        }

        var namespaceCount = reader.ReadInt32();
        if (namespaceCount < 0 || namespaceCount > 1_000_000)
        {
            throw new InvalidDataException($"Locres namespace count {namespaceCount} is invalid.");
        }

        var entries = new List<LocresEntry>();
        for (var i = 0; i < namespaceCount; i++)
        {
            var namespaceHash = version >= 2 ? reader.ReadUInt32() : 0u;
            var namespaceName = ReadFString(reader);
            var keyCount = reader.ReadInt32();
            if (keyCount < 0 || keyCount > 5_000_000)
            {
                throw new InvalidDataException($"Locres key count {keyCount} in namespace '{namespaceName}' is invalid.");
            }

            for (var j = 0; j < keyCount; j++)
            {
                var keyHash = version >= 2 ? reader.ReadUInt32() : 0u;
                var key = ReadFString(reader);
                var sourceHash = reader.ReadUInt32();
                string value;
                if (version >= 1)
                {
                    var index = reader.ReadInt32();
                    if (index < 0 || index >= strings.Length)
                    {
                        throw new InvalidDataException($"Locres string index {index} for '{namespaceName}/{key}' is outside the string table.");
                    }

                    value = strings[index];
                }
                else
                {
                    value = ReadFString(reader);
                }

                entries.Add(new LocresEntry(namespaceName, key, value, sourceHash, namespaceHash, keyHash));
            }
        }

        return new LocresDocument(Path.GetFullPath(sourcePath), version, entries);
    }

    public static IReadOnlyList<LocresEntry> Search(LocresDocument document, string? query, int maxResults = 200)
    {
        ArgumentNullException.ThrowIfNull(document);
        var text = (query ?? string.Empty).Trim();
        return document.Entries
            .Where(entry => text.Length == 0 ||
                            entry.Key.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                            entry.Namespace.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                            entry.Value.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Take(Math.Max(1, maxResults))
            .ToList();
    }

    public static LocresDocument WithValue(LocresDocument document, string keyOrNamespaceKey, string newValue)
    {
        ArgumentNullException.ThrowIfNull(document);
        var text = (keyOrNamespaceKey ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            throw new InvalidOperationException("Choose a Locres entry (Namespace::Key or Key).");
        }

        var matches = document.Entries.Where(entry =>
            $"{entry.Namespace}::{entry.Key}".Equals(text, StringComparison.OrdinalIgnoreCase) ||
            entry.Key.Equals(text, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0)
        {
            throw new InvalidOperationException($"Locres entry '{text}' was not found in {Path.GetFileName(document.SourcePath)}.");
        }

        if (matches.Count > 1)
        {
            throw new InvalidOperationException(
                $"Locres key '{text}' exists in several namespaces ({string.Join(", ", matches.Select(entry => entry.Namespace))}). Use Namespace::Key.");
        }

        var target = matches[0];
        var updated = document.Entries
            .Select(entry => ReferenceEquals(entry, target) || (entry.Namespace == target.Namespace && entry.Key == target.Key)
                ? entry with { Value = newValue ?? string.Empty }
                : entry)
            .ToList();
        return document with { Entries = updated };
    }

    public static LocresWriteResult Save(LocresDocument document, string outputPath, bool overwrite = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Choose an output .locres path.", nameof(outputPath));
        }

        var full = Path.GetFullPath(outputPath.Trim().Trim('"'));
        if (!full.EndsWith(".locres", StringComparison.OrdinalIgnoreCase))
        {
            full += ".locres";
        }

        var source = Path.GetFullPath(document.SourcePath);
        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (full.Equals(source, pathComparison) && !overwrite)
        {
            throw new InvalidOperationException("Refusing to overwrite the source .locres. Choose a new output path or enable overwrite for your own copy.");
        }

        if (File.Exists(full) && !overwrite)
        {
            throw new IOException($"Output already exists: {full}. Choose a new path or enable overwrite.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var bytes = Serialize(document);
        var temp = full + $".onyx-{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            var readBack = Parse(full, File.ReadAllBytes(temp));
            if (readBack.Entries.Count != document.Entries.Count)
            {
                throw new InvalidDataException($"Locres read-back count differs ({readBack.Entries.Count} vs {document.Entries.Count}).");
            }

            for (var i = 0; i < document.Entries.Count; i++)
            {
                var expected = document.Entries[i];
                var actual = readBack.Entries[i];
                if (expected.Namespace != actual.Namespace || expected.Key != actual.Key || expected.Value != actual.Value)
                {
                    throw new InvalidDataException($"Locres read-back mismatch at '{expected.Namespace}::{expected.Key}'.");
                }
            }

            File.Move(temp, full, overwrite: true);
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

        var changedCount = document.Entries.Count;
        try
        {
            if (File.Exists(source))
            {
                var original = Load(source);
                changedCount = 0;
                for (var index = 0; index < document.Entries.Count; index++)
                {
                    if (index >= original.Entries.Count)
                    {
                        changedCount++;
                        continue;
                    }

                    var expected = document.Entries[index];
                    var actual = original.Entries[index];
                    if (expected.Namespace != actual.Namespace || expected.Key != actual.Key || expected.Value != actual.Value)
                    {
                        changedCount++;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            // Changed count is informational only; saving already verified the output.
        }

        var verification = new List<string>
        {
            $"Read-back verified: {document.Entries.Count} entries, version {document.Version}.",
            $"SHA-256: {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(full))).ToLowerInvariant()}",
        };
        return new LocresWriteResult(full, changedCount, verification,
            $"Saved Locres copy '{Path.GetFileName(full)}' ({document.Entries.Count} entries, {changedCount} changed, version {document.Version}). Original untouched.");
    }

    public static byte[] Serialize(LocresDocument document)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        if (document.Version == 0)
        {
            var namespaces = GroupNamespaces(document.Entries);
            writer.Write(namespaces.Count);
            foreach (var group in namespaces)
            {
                WriteFString(writer, group.Key, forceUnicode: true);
                writer.Write(group.Value.Count);
                foreach (var entry in group.Value)
                {
                    WriteFString(writer, entry.Key);
                    writer.Write(entry.SourceHash);
                    WriteFString(writer, entry.Value);
                }
            }

            return stream.ToArray();
        }

        writer.Write(Magic);
        writer.Write(document.Version);
        var offsetPosition = stream.Position;
        writer.Write((long)0);
        var countPosition = stream.Position;
        if (document.Version >= 2)
        {
            writer.Write(document.Entries.Count);
        }

        var namespacesOrdered = GroupNamespaces(document.Entries);
        writer.Write(namespacesOrdered.Count);
        var stringTable = new List<(string Text, int RefCount)>();
        var stringIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var group in namespacesOrdered)
        {
            if (document.Version >= 2)
            {
                var hash = group.Value.FirstOrDefault()?.NamespaceHash ?? 0u;
                writer.Write(hash != 0 ? hash : Crc32(group.Key));
            }

            WriteFString(writer, group.Key);
            writer.Write(group.Value.Count);
            foreach (var entry in group.Value)
            {
                if (document.Version >= 2)
                {
                    writer.Write(entry.KeyHash != 0 ? entry.KeyHash : Crc32(entry.Key));
                }

                WriteFString(writer, entry.Key);
                writer.Write(entry.SourceHash);
                if (!stringIndex.TryGetValue(entry.Value, out var index))
                {
                    index = stringTable.Count;
                    stringIndex[entry.Value] = index;
                    stringTable.Add((entry.Value, 0));
                }

                var current = stringTable[index];
                stringTable[index] = (current.Text, current.RefCount + 1);
                writer.Write(index);
            }
        }

        var stringTableOffset = stream.Position;
        writer.Write(stringTable.Count);
        foreach (var item in stringTable)
        {
            WriteFString(writer, item.Text);
            if (document.Version >= 2)
            {
                writer.Write(item.RefCount);
            }
        }

        var end = stream.Position;
        stream.Position = offsetPosition;
        writer.Write(stringTableOffset);
        if (document.Version >= 2)
        {
            stream.Position = countPosition;
            writer.Write(document.Entries.Count);
        }

        stream.Position = end;
        writer.Flush();
        return stream.ToArray();
    }

    private static List<KeyValuePair<string, List<LocresEntry>>> GroupNamespaces(IReadOnlyList<LocresEntry> entries)
    {
        var order = new List<string>();
        var groups = new Dictionary<string, List<LocresEntry>>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!groups.TryGetValue(entry.Namespace, out var list))
            {
                list = [];
                groups[entry.Namespace] = list;
                order.Add(entry.Namespace);
            }

            list.Add(entry);
        }

        return order.Select(name => new KeyValuePair<string, List<LocresEntry>>(name, groups[name])).ToList();
    }

    private static string ReadFString(BinaryReader reader)
    {
        var length = reader.ReadInt32();
        if (length == 0)
        {
            return string.Empty;
        }

        if (length > 0)
        {
            if (length > 50_000_000)
            {
                throw new InvalidDataException($"FString length {length} is invalid.");
            }

            var bytes = reader.ReadBytes(length);
            if (bytes.Length != length)
            {
                throw new EndOfStreamException("FString is truncated.");
            }

            var text = Encoding.UTF8.GetString(bytes);
            return text.TrimEnd('\0');
        }

        if (length < -25_000_000)
        {
            throw new InvalidDataException($"FString length {length} is invalid.");
        }

        var chars = -length;

        var utf16 = reader.ReadBytes(chars * 2);
        if (utf16.Length != chars * 2)
        {
            throw new EndOfStreamException("FString is truncated.");
        }

        return Encoding.Unicode.GetString(utf16).TrimEnd('\0');
    }

    private static void WriteFString(BinaryWriter writer, string value, bool forceUnicode = false)
    {
        value ??= string.Empty;
        var unicode = forceUnicode || value.Any(character => character > 0x7F);
        if (unicode)
        {
            writer.Write(-(value.Length + 1));
            writer.Write(Encoding.Unicode.GetBytes(value));
            writer.Write((ushort)0);
        }
        else
        {
            writer.Write(value.Length + 1);
            writer.Write(Encoding.ASCII.GetBytes(value));
            writer.Write((byte)0);
        }
    }

    private static uint Crc32(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var crc = 0xFFFFFFFFu;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
