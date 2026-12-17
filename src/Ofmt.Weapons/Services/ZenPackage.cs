using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using UAssetAPI;
using UAssetAPI.CustomVersions;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

public enum ZenLayoutKind
{
    Ue4Initial,
    Ue5Modern
}

public sealed record ZenVersionInfo(uint ZenVersion, int FileVersionUe4, int FileVersionUe5, int LicenseeVersion, IReadOnlyList<(Guid Key, int Version)> CustomVersions);

public sealed class ZenExportMapEntry
{
    public ulong CookedSerialOffset;
    public ulong CookedSerialSize;
    public uint ObjectNameIndexAndType;
    public uint ObjectNameNumber;
    public ulong OuterIndex;
    public ulong ClassIndex;
    public ulong SuperIndex;
    public ulong TemplateIndex;
    public ulong PublicExportHash;
    public uint ObjectFlags;
    public byte FilterFlags;

    public uint ObjectNameIndex => ObjectNameIndexAndType & 0x3FFF_FFFFu;

    public string ObjectNameText(IReadOnlyList<string> names)
    {
        var index = (int)ObjectNameIndex;
        if (index < 0 || index >= names.Count) return $"<name #{index}>";
        return ObjectNameNumber == 0
            ? names[index]
            : $"{names[index]}_{ObjectNameNumber - 1}";
    }

    public ZenExportMapEntry Clone() => (ZenExportMapEntry)MemberwiseClone();

    public void WriteTo(Span<byte> target)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(target[0..], CookedSerialOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(target[8..], CookedSerialSize);
        BinaryPrimitives.WriteUInt32LittleEndian(target[16..], ObjectNameIndexAndType);
        BinaryPrimitives.WriteUInt32LittleEndian(target[20..], ObjectNameNumber);
        BinaryPrimitives.WriteUInt64LittleEndian(target[24..], OuterIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(target[32..], ClassIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(target[40..], SuperIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(target[48..], TemplateIndex);
        BinaryPrimitives.WriteUInt64LittleEndian(target[56..], PublicExportHash);
        BinaryPrimitives.WriteUInt32LittleEndian(target[64..], ObjectFlags);
        target[68] = FilterFlags;
        target[69] = 0;
        target[70] = 0;
        target[71] = 0;
    }

    public static ZenExportMapEntry ReadFrom(ReadOnlySpan<byte> source)
    {
        return new ZenExportMapEntry
        {
            CookedSerialOffset = BinaryPrimitives.ReadUInt64LittleEndian(source[0..]),
            CookedSerialSize = BinaryPrimitives.ReadUInt64LittleEndian(source[8..]),
            ObjectNameIndexAndType = BinaryPrimitives.ReadUInt32LittleEndian(source[16..]),
            ObjectNameNumber = BinaryPrimitives.ReadUInt32LittleEndian(source[20..]),
            OuterIndex = BinaryPrimitives.ReadUInt64LittleEndian(source[24..]),
            ClassIndex = BinaryPrimitives.ReadUInt64LittleEndian(source[32..]),
            SuperIndex = BinaryPrimitives.ReadUInt64LittleEndian(source[40..]),
            TemplateIndex = BinaryPrimitives.ReadUInt64LittleEndian(source[48..]),
            PublicExportHash = BinaryPrimitives.ReadUInt64LittleEndian(source[56..]),
            ObjectFlags = BinaryPrimitives.ReadUInt32LittleEndian(source[64..]),
            FilterFlags = source[68]
        };
    }
}

public readonly record struct ZenBundleEntry(uint LocalExportIndex, uint CommandType);

public readonly record struct ZenBundleHeader(uint FirstEntryIndex, uint EntryCount);

/// <summary>
/// Compact reader/writer for cooked Zen/IoStore packages that FModel exports as single .uasset files
/// (UE4.26 initial layout and UE5.3+ modern layout). The legacy UE5.0-5.2 layout is not supported yet.
/// </summary>
public sealed class ZenPackage
{
    public const uint LegacyMagic = 0x9E2A83C1u;
    public const uint DefaultNameHashVersion = 0xC1640000u;

    public string SourcePath { get; private set; } = string.Empty;
    public ZenLayoutKind Layout { get; private set; }
    public uint SummaryNameIndex { get; private set; }
    public uint SummaryNameNumber { get; private set; }
    public uint SourceNameIndex { get; private set; }
    public uint SourceNameNumber { get; private set; }
    public uint PackageFlags { get; private set; }
    public uint CookedHeaderSize { get; private set; }
    public int HeaderSize { get; private set; }

    // UE5 modern layout offsets
    public bool HasVersioningInfo { get; private set; }
    public bool HasCellOffsets { get; private set; }
    public ZenVersionInfo? VersionInfo { get; private set; }
    public int ImportedPublicExportHashesOffset { get; private set; }
    public int ImportMapOffset { get; private set; }
    public int ExportMapOffset { get; private set; }
    public int ExportBundleEntriesOffset { get; private set; }
    public int DependencyBundleHeadersOffset { get; private set; }
    public int DependencyBundleEntriesOffset { get; private set; }
    public int ImportedPackageNamesOffset { get; private set; }

    // UE4 legacy layout offsets
    public int NameMapNamesOffset { get; private set; }
    public int NameMapNamesSize { get; private set; }
    public int NameMapHashesOffset { get; private set; }
    public int NameMapHashesSize { get; private set; }
    public int ExportBundlesOffset { get; private set; }
    public int GraphDataOffset { get; private set; }
    public int GraphDataSize { get; private set; }

    public List<string> Names { get; private set; } = [];
    public List<ulong> ImportMap { get; private set; } = [];
    public List<ZenExportMapEntry> ExportMap { get; private set; } = [];
    public List<ZenBundleEntry> BundleEntries { get; private set; } = [];
    public List<ZenBundleHeader> LegacyBundleHeaders { get; private set; } = [];
    public byte[][] ExportBlobs { get; private set; } = [];
    public byte[] TrailingData { get; private set; } = [];

    // Raw sections preserved for byte-stable roundtrips.
    public byte[] VersioningInfoRaw { get; private set; } = [];
    public byte[] PublicExportHashesRaw { get; private set; } = [];
    public byte[] ImportMapRaw { get; private set; } = [];
    public byte[] CellImportMapRaw { get; private set; } = [];
    public byte[] CellExportMapRaw { get; private set; } = [];
    public byte[] DependencyBundleHeadersRaw { get; private set; } = [];
    public byte[] DependencyBundleEntriesRaw { get; private set; } = [];
    public byte[] ImportedPackageNamesRaw { get; private set; } = [];
    public byte[] GraphDataRaw { get; private set; } = [];
    private byte[] _bulkSectionRaw = [];
    private BulkSectionKind _bulkKind;

    private enum BulkSectionKind
    {
        None,
        Raw,
        LegacySizeOnly,
        PaddedSize
    }

    public string LayoutLabel => Layout switch
    {
        ZenLayoutKind.Ue4Initial => "UE4.26/4.27 initial layout",
        _ => HasVersioningInfo && VersionInfo is not null
            ? $"UE5 modern layout, file version UE5 {VersionInfo.FileVersionUe5}"
            : "UE5 modern layout"
    };

    public string DetectionMessage => $"Zen-IoStore asset detected ({LayoutLabel})";

    public string PackagePath
    {
        get
        {
            if (Names.Count == 0) return string.Empty;
            var index = (int)SummaryNameIndex;
            if (index < 0 || index >= Names.Count) return string.Empty;
            return SummaryNameNumber == 0 ? Names[index] : $"{Names[index]}_{SummaryNameNumber - 1}";
        }
    }

    public void AttachSourcePath(string path) => SourcePath = path;

    public static bool HasLegacySignature(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == LegacyMagic;

    public static ZenPackage? TryRead(string path, out string? error)
    {
        error = null;
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return null;
        }

        var package = TryParse(bytes, out error);
        if (package != null) package.SourcePath = path;
        return package;
    }

    public static ZenPackage? TryParse(byte[] bytes, out string? error)
    {
        error = null;
        if (bytes.Length < 64 || HasLegacySignature(bytes)) return null;

        try
        {
            var modern = TryParseUe5Modern(bytes, out var modernError);
            if (modern != null) return modern;

            var legacy = TryParseUe4Initial(bytes, out var legacyError);
            if (legacy != null) return legacy;

            error = modernError ?? legacyError;
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or ArgumentOutOfRangeException or OverflowException or FormatException)
        {
            error = ex.Message;
            return null;
        }
        catch (IndexOutOfRangeException)
        {
            error = "unexpected end of Zen package data";
            return null;
        }
    }

    // ------------------------------------------------------------------ UE5 modern layout

    private static ZenPackage? TryParseUe5Modern(byte[] data, out string? error)
    {
        error = null;
        if (data.Length < 52) return null;

        uint hasVersioningRaw = ReadU32(data, 0);
        uint headerSize = ReadU32(data, 4);
        if (hasVersioningRaw > 1 || headerSize < 52 || headerSize > (uint)data.Length) return null;

        var package = new ZenPackage
        {
            Layout = ZenLayoutKind.Ue5Modern,
            HasVersioningInfo = hasVersioningRaw != 0,
            HeaderSize = (int)headerSize,
            SummaryNameIndex = ReadU32(data, 8) & 0x3FFF_FFFFu,
            SummaryNameNumber = ReadU32(data, 12),
            PackageFlags = ReadU32(data, 16),
            CookedHeaderSize = ReadU32(data, 20),
            ImportedPublicExportHashesOffset = ReadI32(data, 24),
            ImportMapOffset = ReadI32(data, 28),
            ExportMapOffset = ReadI32(data, 32),
            ExportBundleEntriesOffset = ReadI32(data, 36),
            DependencyBundleHeadersOffset = ReadI32(data, 40),
            DependencyBundleEntriesOffset = ReadI32(data, 44),
            ImportedPackageNamesOffset = ReadI32(data, 48)
        };

        int pos = 52;
        if (package.HasVersioningInfo)
        {
            Require(data, pos, 20);
            uint zenVersion = ReadU32(data, pos);
            int fileVersionUe4 = ReadI32(data, pos + 4);
            int fileVersionUe5 = ReadI32(data, pos + 8);
            int licenseeVersion = ReadI32(data, pos + 12);
            uint customCount = ReadU32(data, pos + 16);
            if (customCount > 100_000) return null;
            Require(data, pos + 20, checked((int)customCount * 20));
            var customVersions = new List<(Guid, int)>((int)customCount);
            int cursor = pos + 20;
            for (int i = 0; i < customCount; i++)
            {
                var guid = new Guid(data.AsSpan(cursor, 16));
                int version = ReadI32(data, cursor + 16);
                customVersions.Add((guid, version));
                cursor += 20;
            }
            package.VersionInfo = new ZenVersionInfo(zenVersion, fileVersionUe4, fileVersionUe5, licenseeVersion, customVersions);
            package.VersioningInfoRaw = data.AsSpan(pos, cursor - pos).ToArray();
            pos = cursor;
        }

        // Cell offsets exist from UE5.3+ (mapped to file version 1015/1016 by retoc heuristics).
        // Without versioning info, try both with and without the 8-byte cell-offset block.
        int[] cellCandidates = package.HasVersioningInfo
            ? (package.VersionInfo!.FileVersionUe5 >= 1015 ? [8, 0] : [0, 8])
            : [8, 0];

        int nameBatchPos = -1;
        List<string>? parsedNames = null;
        int parsedNameEnd = 0;
        foreach (int cellBytes in cellCandidates)
        {
            int candidate = pos + cellBytes;
            if (TryReadNewNameBatch(data, candidate, (int)headerSize, out var names, out int end))
            {
                nameBatchPos = candidate;
                parsedNames = names;
                parsedNameEnd = end;
                package.HasCellOffsets = cellBytes == 8;
                break;
            }
        }
        if (parsedNames is null) return null;

        package.Names = parsedNames;
        if (package.Names.Count == 0 || package.SummaryNameIndex >= (uint)package.Names.Count) return null;
        if (package.SummaryNameNumber > 1_000_000) return null;

        // Header table offsets must form a valid monotonically increasing chain.
        int importHashesOffset = package.ImportedPublicExportHashesOffset;
        int importMapOffset = package.ImportMapOffset;
        int exportMapOffset = package.ExportMapOffset;
        int exportBundleEntriesOffset = package.ExportBundleEntriesOffset;
        int depHeadersOffset = package.DependencyBundleHeadersOffset;
        int depEntriesOffset = package.DependencyBundleEntriesOffset;
        int importedPackagesOffset = package.ImportedPackageNamesOffset;
        if (depHeadersOffset <= 0 || depEntriesOffset <= 0 || importedPackagesOffset <= 0) return null;
        if (importHashesOffset < parsedNameEnd || importMapOffset < importHashesOffset ||
            exportMapOffset < importMapOffset || exportBundleEntriesOffset < exportMapOffset ||
            depHeadersOffset < exportBundleEntriesOffset || depEntriesOffset < depHeadersOffset ||
            importedPackagesOffset < depEntriesOffset || importedPackagesOffset > package.HeaderSize)
        {
            return null;
        }

        // Bulk data section between name batch and import hashes (UE5.4+: u64 pad + pad zeros + i64 size + data).
        int bulkLength = importHashesOffset - parsedNameEnd;
        if (bulkLength > 0)
        {
            package._bulkSectionRaw = data.AsSpan(parsedNameEnd, bulkLength).ToArray();
            if (bulkLength >= 16 && TryParsePaddedBulkSection(data.AsSpan(parsedNameEnd, bulkLength), out _))
            {
                package._bulkKind = BulkSectionKind.PaddedSize;
            }
            else if (bulkLength >= 8)
            {
                long onlySize = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(parsedNameEnd, 8));
                if (onlySize >= 0 && onlySize <= bulkLength - 8 && onlySize % 32 == 0 && 8 + onlySize == bulkLength)
                {
                    package._bulkKind = BulkSectionKind.LegacySizeOnly;
                }
                else
                {
                    package._bulkKind = BulkSectionKind.Raw;
                }
            }
            else
            {
                package._bulkKind = BulkSectionKind.Raw;
            }
        }
        else
        {
            package._bulkKind = BulkSectionKind.None;
        }

        package.PublicExportHashesRaw = data.AsSpan(importHashesOffset, importMapOffset - importHashesOffset).ToArray();
        if (package.PublicExportHashesRaw.Length % 8 != 0) return null;

        package.ImportMapRaw = data.AsSpan(importMapOffset, exportMapOffset - importMapOffset).ToArray();
        if (package.ImportMapRaw.Length % 8 != 0) return null;
        for (int i = 0; i < package.ImportMapRaw.Length; i += 8)
        {
            package.ImportMap.Add(BinaryPrimitives.ReadUInt64LittleEndian(package.ImportMapRaw.AsSpan(i, 8)));
        }

        int exportMapEnd = exportBundleEntriesOffset;
        if (package.HasCellOffsets)
        {
            int cellCursor = pos;
            Require(data, cellCursor, 8);
            int cellImportOffset = ReadI32(data, cellCursor);
            int cellExportOffset = ReadI32(data, cellCursor + 4);
            if (cellImportOffset < exportMapOffset || cellExportOffset < cellImportOffset ||
                cellExportOffset > exportBundleEntriesOffset)
            {
                return null;
            }
            int cellImportLength = cellExportOffset - cellImportOffset;
            int cellExportLength = exportBundleEntriesOffset - cellExportOffset;
            if (cellImportLength % 8 != 0 || cellExportLength % 40 != 0) return null;
            package.CellImportMapRaw = data.AsSpan(cellImportOffset, cellImportLength).ToArray();
            package.CellExportMapRaw = data.AsSpan(cellExportOffset, cellExportLength).ToArray();
            exportMapEnd = cellImportOffset;
        }

        int exportMapLength = exportMapEnd - exportMapOffset;
        if (exportMapLength < 0 || exportMapLength % 72 != 0) return null;
        int exportCount = exportMapLength / 72;
        if (exportCount == 0) return null;
        if (exportCount > 1_000_000) return null;
        for (int i = 0; i < exportCount; i++)
        {
            var entry = ZenExportMapEntry.ReadFrom(data.AsSpan(exportMapOffset + i * 72, 72));
            if ((entry.ObjectNameIndexAndType & 0x3FFF_FFFFu) >= (uint)package.Names.Count) return null;
            package.ExportMap.Add(entry);
        }

        int bundleEntriesLength = depHeadersOffset - exportBundleEntriesOffset;
        if (bundleEntriesLength < 0 || bundleEntriesLength % 8 != 0) return null;
        int bundleEntryCount = bundleEntriesLength / 8;
        if (bundleEntryCount < exportCount * 2 || bundleEntryCount > 2_000_000) return null;
        for (int i = 0; i < bundleEntryCount; i++)
        {
            int at = exportBundleEntriesOffset + i * 8;
            package.BundleEntries.Add(new ZenBundleEntry(ReadU32(data, at), ReadU32(data, at + 4)));
        }

        int depHeadersLength = depEntriesOffset - depHeadersOffset;
        if (depHeadersLength < 0 || depHeadersLength % 20 != 0) return null;
        int depHeaderCount = depHeadersLength / 20;
        if (depHeaderCount != exportCount) return null;
        package.DependencyBundleHeadersRaw = data.AsSpan(depHeadersOffset, depHeadersLength).ToArray();

        int depEntriesLength = importedPackagesOffset - depEntriesOffset;
        if (depEntriesLength < 0 || depEntriesLength % 4 != 0) return null;
        package.DependencyBundleEntriesRaw = data.AsSpan(depEntriesOffset, depEntriesLength).ToArray();

        package.ImportedPackageNamesRaw = data.AsSpan(importedPackagesOffset, package.HeaderSize - importedPackagesOffset).ToArray();

        // Export blobs are addressed relative to HeaderSize.
        package.ExportBlobs = new byte[exportCount][];
        long maxExportEnd = 0;
        for (int i = 0; i < exportCount; i++)
        {
            var entry = package.ExportMap[i];
            if (entry.CookedSerialSize > int.MaxValue) return null;
            long start = (long)package.HeaderSize + (long)entry.CookedSerialOffset;
            if (start < 0 || start > data.Length || start + (long)entry.CookedSerialSize > data.Length) return null;
            package.ExportBlobs[i] = data.AsSpan((int)start, (int)entry.CookedSerialSize).ToArray();
            maxExportEnd = Math.Max(maxExportEnd, (long)entry.CookedSerialOffset + (long)entry.CookedSerialSize);
        }

        long trailingStart = (long)package.HeaderSize + maxExportEnd;
        if (trailingStart < data.Length)
        {
            package.TrailingData = data.AsSpan((int)trailingStart).ToArray();
        }

        return package;
    }

    private static bool TryParsePaddedBulkSection(ReadOnlySpan<byte> section, out int consumed)
    {
        consumed = 0;
        if (section.Length < 16) return false;
        ulong padding = BinaryPrimitives.ReadUInt64LittleEndian(section);
        if (padding > 64) return false;
        int afterPadding = 8 + (int)padding + 8;
        if (afterPadding > section.Length) return false;
        long size = BinaryPrimitives.ReadInt64LittleEndian(section.Slice(8 + (int)padding, 8));
        if (size < 0 || size > int.MaxValue || size % 32 != 0) return false;
        if (afterPadding + size != section.Length) return false;
        consumed = section.Length;
        return true;
    }

    private static bool TryReadNewNameBatch(byte[] data, int position, int limit, out List<string> names, out int endPosition)
    {
        names = [];
        endPosition = position;
        if (position < 0 || position + 16 > limit) return false;
        uint count = ReadU32(data, position);
        uint numStringBytes = ReadU32(data, position + 4);
        ulong hashVersion = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(position + 8, 8));
        if (count == 0)
        {
            if (hashVersion != DefaultNameHashVersion) return false;
            endPosition = position + 16;
            return true;
        }
        if (count > 1_000_000 || hashVersion != DefaultNameHashVersion) return false;
        long headerBytes = (long)position + 16 + (long)count * 8 + (long)count * 2;
        if (headerBytes > limit) return false;
        long stringBytes = numStringBytes;
        if (numStringBytes > (uint)limit || headerBytes + stringBytes > limit) return false;

        var result = new List<string>((int)count);
        int cursor = checked((int)headerBytes);
        int limitOfStrings = cursor + (int)stringBytes;
        for (int i = 0; i < count; i++)
        {
            short len = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan((int)(position + 16 + (long)count * 8 + (long)i * 2), 2));
            if (len >= 0)
            {
                if (len > 4096 || cursor + len > limitOfStrings) return false;
                var name = Encoding.ASCII.GetString(data, cursor, len);
                cursor += len;
                result.Add(name);
            }
            else
            {
                int chars = len - short.MinValue;
                if (chars <= 0 || chars > 4096) return false;
                int byteLen = chars * 2;
                if (cursor + byteLen > limitOfStrings) return false;
                var name = Encoding.Unicode.GetString(data, cursor, byteLen);
                cursor += byteLen;
                result.Add(name);
            }
        }
        if (cursor != limitOfStrings) return false;
        names = result;
        endPosition = cursor;
        return true;
    }

    // ------------------------------------------------------------------ UE4.26 initial layout

    private static ZenPackage? TryParseUe4Initial(byte[] data, out string? error)
    {
        error = null;
        if (data.Length < 64) return null;

        var package = new ZenPackage
        {
            Layout = ZenLayoutKind.Ue4Initial,
            SummaryNameIndex = ReadU32(data, 0) & 0x3FFF_FFFFu,
            SummaryNameNumber = ReadU32(data, 4),
            SourceNameIndex = ReadU32(data, 8) & 0x3FFF_FFFFu,
            SourceNameNumber = ReadU32(data, 12),
            PackageFlags = ReadU32(data, 16),
            CookedHeaderSize = ReadU32(data, 20),
            NameMapNamesOffset = ReadI32(data, 24),
            NameMapNamesSize = ReadI32(data, 28),
            NameMapHashesOffset = ReadI32(data, 32),
            NameMapHashesSize = ReadI32(data, 36),
            ImportMapOffset = ReadI32(data, 40),
            ExportMapOffset = ReadI32(data, 44),
            ExportBundlesOffset = ReadI32(data, 48),
            GraphDataOffset = ReadI32(data, 52),
            GraphDataSize = ReadI32(data, 56)
        };

        if (package.NameMapNamesOffset < 64 || package.NameMapNamesSize <= 0 ||
            package.NameMapHashesOffset < package.NameMapNamesOffset ||
            package.NameMapHashesSize < 8 || package.NameMapHashesSize % 8 != 0 ||
            package.ImportMapOffset < package.NameMapHashesOffset ||
            package.ExportMapOffset < package.ImportMapOffset ||
            package.ExportBundlesOffset < package.ExportMapOffset ||
            package.GraphDataOffset < package.ExportBundlesOffset ||
            package.GraphDataSize < 0)
        {
            return null;
        }

        long headerEndLong = (long)package.GraphDataOffset + package.GraphDataSize;
        if (headerEndLong > data.Length) return null;
        package.HeaderSize = (int)headerEndLong;
        if ((long)package.NameMapNamesOffset + package.NameMapNamesSize > data.Length) return null;
        if ((long)package.NameMapHashesOffset + package.NameMapHashesSize > data.Length) return null;
        if ((long)package.NameMapHashesOffset + package.NameMapHashesSize > package.ImportMapOffset) return null;

        int nameCount = package.NameMapHashesSize / 8 - 1;
        if (nameCount <= 0 || nameCount > 1_000_000) return null;
        var names = ReadLegacyNameParts(data.AsSpan(package.NameMapNamesOffset, package.NameMapNamesSize));
        if (names is null || names.Count != nameCount) return null;
        package.Names = names;
        if (package.SummaryNameIndex >= (uint)names.Count || package.SummaryNameNumber > 1_000_000) return null;
        if (package.SourceNameIndex >= (uint)names.Count && package.SourceNameIndex != 0) return null;

        // Validate name hash table header version.
        ulong hashVersion = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(package.NameMapHashesOffset, 8));
        if (hashVersion != DefaultNameHashVersion) return null;

        int importMapLength = package.ExportMapOffset - package.ImportMapOffset;
        if (importMapLength < 0 || importMapLength % 8 != 0) return null;
        package.ImportMapRaw = data.AsSpan(package.ImportMapOffset, importMapLength).ToArray();
        for (int i = 0; i < importMapLength; i += 8)
        {
            package.ImportMap.Add(BinaryPrimitives.ReadUInt64LittleEndian(package.ImportMapRaw.AsSpan(i, 8)));
        }

        int exportMapLength = package.ExportBundlesOffset - package.ExportMapOffset;
        if (exportMapLength <= 0 || exportMapLength % 72 != 0) return null;
        int exportCount = exportMapLength / 72;
        if (exportCount > 1_000_000) return null;
        for (int i = 0; i < exportCount; i++)
        {
            var entry = ZenExportMapEntry.ReadFrom(data.AsSpan(package.ExportMapOffset + i * 72, 72));
            if (entry.ObjectNameIndex >= (uint)names.Count) return null;
            package.ExportMap.Add(entry);
        }

        // Export bundles: bundle headers followed by bundle entries. Headers are discovered by
        // walking them until all slots in the region are accounted for (same logic as CUE4Parse).
        int bundleRegionLength = package.GraphDataOffset - package.ExportBundlesOffset;
        if (bundleRegionLength < 0 || bundleRegionLength % 8 != 0) return null;
        int totalSlots = bundleRegionLength / 8;
        var rawSlots = new List<(uint A, uint B)>(totalSlots);
        for (int i = 0; i < totalSlots; i++)
        {
            int at = package.ExportBundlesOffset + i * 8;
            rawSlots.Add((ReadU32(data, at), ReadU32(data, at + 4)));
        }
        int remaining = totalSlots;
        int found = 0;
        int headerSlots = 0;
        var headers = new List<ZenBundleHeader>();
        while (found < remaining)
        {
            if (headerSlots >= remaining) return null;
            var header = new ZenBundleHeader(rawSlots[headerSlots].A, rawSlots[headerSlots].B);
            remaining--;
            headers.Add(header);
            headerSlots++;
            if (header.EntryCount > (uint)remaining) return null;
            found += (int)header.EntryCount;
        }
        if (found != remaining) return null;
        if (headerSlots + found != totalSlots) return null;
        package.LegacyBundleHeaders = headers;
        for (int i = 0; i < found; i++)
        {
            var slot = rawSlots[headerSlots + i];
            package.BundleEntries.Add(new ZenBundleEntry(slot.A, slot.B));
        }
        foreach (var header in headers)
        {
            if ((ulong)header.FirstEntryIndex + header.EntryCount > (ulong)package.BundleEntries.Count) return null;
        }

        package.GraphDataRaw = data.AsSpan(package.GraphDataOffset, package.GraphDataSize).ToArray();

        // Export data follows the header sequentially in bundle Serialize entry order.
        package.ExportBlobs = new byte[exportCount][];
        int cursor = package.HeaderSize;
        var assigned = new bool[exportCount];
        foreach (var header in headers)
        {
            for (int i = 0; i < header.EntryCount; i++)
            {
                var entry = package.BundleEntries[(int)header.FirstEntryIndex + i];
                if (entry.CommandType != 1) continue;
                if (entry.LocalExportIndex >= (uint)exportCount) return null;
                if (assigned[entry.LocalExportIndex]) return null;
                var export = package.ExportMap[(int)entry.LocalExportIndex];
                if (export.CookedSerialSize > int.MaxValue) return null;
                long start = (long)cursor;
                if (start + (long)export.CookedSerialSize > data.Length) return null;
                package.ExportBlobs[entry.LocalExportIndex] = data.AsSpan((int)start, (int)export.CookedSerialSize).ToArray();
                assigned[entry.LocalExportIndex] = true;
                cursor += (int)export.CookedSerialSize;
                if (cursor < 0) return null;
            }
        }
        for (int i = 0; i < exportCount; i++)
        {
            if (!assigned[i]) return null;
        }
        if (cursor > data.Length) return null;
        if (cursor < data.Length)
        {
            package.TrailingData = data.AsSpan(cursor).ToArray();
        }
        package._bulkKind = BulkSectionKind.None;
        return package;
    }

    private static List<string>? ReadLegacyNameParts(ReadOnlySpan<byte> buffer)
    {
        var names = new List<string>();
        int pos = 0;
        while (pos < buffer.Length)
        {
            if (pos + 2 > buffer.Length) return null;
            short len = BinaryPrimitives.ReadInt16BigEndian(buffer.Slice(pos, 2));
            pos += 2;
            if (len > 0)
            {
                if (len > 4096 || pos + len > buffer.Length) return null;
                names.Add(Encoding.ASCII.GetString(buffer.Slice(pos, len)));
                pos += len;
            }
            else if (len < 0)
            {
                if ((pos & 1) != 0)
                {
                    if (pos + 1 > buffer.Length) return null;
                    pos++;
                }
                int chars = len - short.MinValue;
                if (chars <= 0 || chars > 4096) return null;
                int byteLen = chars * 2;
                if (pos + byteLen > buffer.Length) return null;
                names.Add(Encoding.Unicode.GetString(buffer.Slice(pos, byteLen)));
                pos += byteLen;
            }
            else
            {
                names.Add(string.Empty);
            }
        }
        return names;
    }

    // ------------------------------------------------------------------ raw export inspection

    public sealed record ZenRawHeaderInfo(
        int FragmentCount,
        int ZeroMaskBits,
        int ZeroMaskOffset,
        int ValuesOffset,
        IReadOnlyList<int> PresentSchemaIndices,
        string? Error);

    /// <summary>
    /// Reads the FUnversionedHeader at the start of an export blob without needing schema mappings.
    /// This lets raw-mode trees show which schema properties are present instead of hiding the blob
    /// behind a single byte count.
    /// </summary>
    public static ZenRawHeaderInfo InspectUnversionedHeader(ReadOnlySpan<byte> blob)
    {
        var indices = new List<int>();
        int pos = 0;
        int zeroMaskBits = 0;
        int fragmentCount = 0;
        bool last = false;
        int nextSchemaIndex = 0;
        while (pos + 2 <= blob.Length)
        {
            if (++fragmentCount > 4096)
            {
                return new ZenRawHeaderInfo(fragmentCount, zeroMaskBits, 0, pos, indices, "unversioned header fragment chain exceeds 4096 entries");
            }
            ushort raw = BinaryPrimitives.ReadUInt16LittleEndian(blob[pos..]);
            pos += 2;
            int skip = raw & 0x7F;
            bool hasZeroes = (raw & 0x80) != 0;
            int valueNum = (raw >> 9) & 0x7F;
            bool isLast = (raw & 0x100) != 0;
            int first = nextSchemaIndex + skip;
            for (int i = 0; i < valueNum; i++) indices.Add(first + i);
            nextSchemaIndex = first + valueNum;
            if (hasZeroes) zeroMaskBits += valueNum;
            if (isLast)
            {
                last = true;
                break;
            }
        }

        if (!last)
        {
            return new ZenRawHeaderInfo(fragmentCount, zeroMaskBits, 0, pos, indices, "unversioned header has no end fragment (truncated or not an unversioned export)");
        }

        int zeroMaskOffset = pos;
        int zeroMaskBytes = zeroMaskBits <= 0 ? 0 : zeroMaskBits <= 8 ? 1 : zeroMaskBits <= 16 ? 2 : ((zeroMaskBits + 31) / 32) * 4;
        if (pos + zeroMaskBytes > blob.Length)
        {
            return new ZenRawHeaderInfo(fragmentCount, zeroMaskBits, zeroMaskOffset, pos, indices, $"zero mask ({zeroMaskBytes} byte(s)) extends past the export end");
        }

        return new ZenRawHeaderInfo(fragmentCount, zeroMaskBits, zeroMaskOffset, pos + zeroMaskBytes, indices, null);
    }

    public sealed record ZenRawNameReference(int NameIndex, string Name, int FirstOffset, int Occurrences);

    /// <summary>Heuristically finds FName references (index + number pairs) inside an export blob.</summary>
    public static List<ZenRawNameReference> FindRawNameReferences(ReadOnlySpan<byte> blob, IReadOnlyList<string> names)
    {
        var found = new Dictionary<int, (int Offset, int Count)>();
        for (int i = 0; i + 8 <= blob.Length; i++)
        {
            uint index = BinaryPrimitives.ReadUInt32LittleEndian(blob[i..]);
            if (index == 0 || index >= (uint)names.Count) continue;
            uint number = BinaryPrimitives.ReadUInt32LittleEndian(blob[(i + 4)..]);
            if (number > 1_000_000) continue;
            if (found.TryGetValue((int)index, out var entry))
            {
                found[(int)index] = (entry.Offset, entry.Count + 1);
            }
            else
            {
                found[(int)index] = (i, 1);
            }
        }

        return found
            .Select(pair => new ZenRawNameReference(pair.Key, names[pair.Key], pair.Value.Offset, pair.Value.Count))
            .OrderBy(item => item.FirstOffset)
            .ThenBy(item => item.NameIndex)
            .ToList();
    }

    public sealed record ZenRawString(int Offset, string Text);

    /// <summary>Extracts readable ASCII/UTF-16 strings from raw export bytes as a visible hex fallback.</summary>
    public static List<ZenRawString> ExtractRawStrings(ReadOnlySpan<byte> blob, int maxResults = 256)
    {
        var results = new List<ZenRawString>();
        int i = 0;
        while (i < blob.Length && results.Count < maxResults)
        {
            if (blob[i] >= 0x20 && blob[i] < 0x7F)
            {
                int start = i;
                while (i < blob.Length && blob[i] >= 0x20 && blob[i] < 0x7F) i++;
                int len = i - start;
                if (len >= 4)
                {
                    var text = Encoding.ASCII.GetString(blob.Slice(start, Math.Min(len, 512)));
                    results.Add(new ZenRawString(start, text));
                }
                continue;
            }
            i++;
        }

        // UTF-16LE runs (for example localized text) that ASCII scanning cannot see.
        int u = 0;
        while (u + 8 <= blob.Length && results.Count < maxResults)
        {
            if (blob[u] >= 0x20 && blob[u] < 0x7F && blob[u + 1] == 0)
            {
                int start = u;
                int chars = 0;
                while (u + 2 <= blob.Length && blob[u] >= 0x20 && blob[u] < 0x7F && blob[u + 1] == 0)
                {
                    u += 2;
                    chars++;
                }
                if (chars >= 4 && !results.Any(item => start >= item.Offset && start < item.Offset + item.Text.Length))
                {
                    var text = Encoding.Unicode.GetString(blob.Slice(start, Math.Min(chars, 256) * 2));
                    results.Add(new ZenRawString(start, text));
                }
                continue;
            }
            u++;
        }

        return results.OrderBy(item => item.Offset).ToList();
    }

    // ------------------------------------------------------------------ reading helpers

    public EngineVersion ResolveEngineVersion(EngineVersion requested)
    {
        if (requested != EngineVersion.UNKNOWN) return requested;
        if (Layout == ZenLayoutKind.Ue4Initial) return EngineVersion.VER_UE4_26;
        if (VersionInfo is { FileVersionUe5: > 0 } info)
        {
            int v = info.FileVersionUe5;
            if (v >= 1018) return EngineVersion.VER_UE5_8;
            if (v >= 1017) return EngineVersion.VER_UE5_6;
            if (v >= 1013) return EngineVersion.VER_UE5_5;
            if (v >= 1012) return EngineVersion.VER_UE5_4;
            if (v >= 1010) return EngineVersion.VER_UE5_3;
            if (v >= 1009) return EngineVersion.VER_UE5_2;
            if (v >= 1008) return EngineVersion.VER_UE5_1;
            if (v >= 1004) return EngineVersion.VER_UE5_0;
            if (v >= 1002) return EngineVersion.VER_UE5_0EA;
        }
        // FModel exports of current Fortnite builds carry no versioning info in the summary.
        return EngineVersion.VER_UE5_8;
    }

    public List<CustomVersion> BuildCustomVersions()
    {
        var result = new List<CustomVersion>();
        if (VersionInfo is null) return result;
        foreach (var (key, version) in VersionInfo.CustomVersions)
        {
            result.Add(new CustomVersion(key, version));
        }
        return result;
    }

    // ------------------------------------------------------------------ writing

    /// <summary>
    /// Keeps the Zen export map in sync with renamed exports of the synthetic UAssetAPI package
    /// (for example when a replacement WID is staged under the target item export name).
    /// </summary>
    public void ApplyExportObjectNames(UAsset asset, IReadOnlyList<string> names)
    {
        var count = Math.Min(ExportMap.Count, asset.Exports.Count);
        for (var i = 0; i < count; i++)
        {
            var wanted = asset.Exports[i].ObjectName?.ToString();
            if (string.IsNullOrWhiteSpace(wanted) || ExportMap[i].ObjectNameText(names).Equals(wanted, StringComparison.Ordinal))
            {
                continue;
            }

            var index = -1;
            for (var n = 0; n < names.Count; n++)
            {
                if (names[n].Equals(wanted, StringComparison.Ordinal))
                {
                    index = n;
                    break;
                }
            }

            if (index < 0)
            {
                throw new InvalidDataException(
                    $"Zen export #{i} cannot be renamed to '{wanted}': the name is missing from the name map.");
            }

            var oldIndex = ExportMap[i].ObjectNameIndex;
            var oldNumber = ExportMap[i].ObjectNameNumber;
            var wantedNumber = 0u;
            if (wanted.Length > names[index].Length + 1 && wanted.StartsWith(names[index] + "_", StringComparison.Ordinal))
            {
                var suffix = wanted[(names[index].Length + 1)..];
                if (uint.TryParse(suffix, out var parsed) && parsed > 0 && parsed < 1_000_000)
                {
                    wantedNumber = parsed + 1;
                }
            }

            ExportMap[i].ObjectNameIndexAndType = (ExportMap[i].ObjectNameIndexAndType & 0xC000_0000u) | (uint)index;
            ExportMap[i].ObjectNameNumber = wantedNumber;
            if (i == 0 && SummaryNameIndex == oldIndex && SummaryNameNumber == oldNumber)
            {
                SummaryNameIndex = (uint)index;
                SummaryNameNumber = wantedNumber;
            }
        }
    }

    public byte[] Rebuild(IReadOnlyList<string> names, IReadOnlyList<byte[]> exportBlobs)
    {
        if (names.Count == 0) throw new InvalidDataException("Zen package cannot be written without names.");
        if (exportBlobs.Count != ExportMap.Count)
        {
            throw new InvalidDataException($"Zen package expects {ExportMap.Count} export blob(s), got {exportBlobs.Count}.");
        }
        for (int i = 0; i < names.Count; i++)
        {
            UAssetOpenGuard.ValidateName(names[i], $"Zen name map entry #{i}");
        }

        return Layout == ZenLayoutKind.Ue4Initial
            ? RebuildUe4Initial(names, exportBlobs)
            : RebuildUe5Modern(names, exportBlobs);
    }

    private byte[] RebuildUe5Modern(IReadOnlyList<string> names, IReadOnlyList<byte[]> exportBlobs)
    {
        using var header = new MemoryStream();
        using var writer = new BinaryWriter(header, Encoding.UTF8, leaveOpen: true);

        writer.Write(HasVersioningInfo ? 1u : 0u);
        writer.Write(0u); // header size, patched below
        writer.Write(SummaryNameIndex);
        writer.Write(SummaryNameNumber);
        writer.Write(PackageFlags);
        writer.Write(CookedHeaderSize);
        int importedHashesOffsetPos = (int)header.Position; writer.Write(0);
        int importMapOffsetPos = (int)header.Position; writer.Write(0);
        int exportMapOffsetPos = (int)header.Position; writer.Write(0);
        int bundleEntriesOffsetPos = (int)header.Position; writer.Write(0);
        int depHeadersOffsetPos = (int)header.Position; writer.Write(0);
        int depEntriesOffsetPos = (int)header.Position; writer.Write(0);
        int importedPackagesOffsetPos = (int)header.Position; writer.Write(0);

        if (HasVersioningInfo) writer.Write(VersioningInfoRaw);

        int cellOffsetsPos = -1;
        if (HasCellOffsets)
        {
            cellOffsetsPos = (int)header.Position;
            writer.Write(0);
            writer.Write(0);
        }

        WriteNewNameBatch(writer, names);

        switch (_bulkKind)
        {
            case BulkSectionKind.PaddedSize:
                {
                    long position = header.Position;
                    long padding = (8 - (position % 8)) % 8;
                    writer.Write((ulong)padding);
                    for (int i = 0; i < padding; i++) writer.Write((byte)0);
                    if (!TryParsePaddedBulkSection(_bulkSectionRaw, out _))
                    {
                        throw new InvalidDataException("Zen bulk data section is invalid.");
                    }
                    // Recover the bulk data payload from the preserved section.
                    ulong oldPadding = BinaryPrimitives.ReadUInt64LittleEndian(_bulkSectionRaw);
                    int newHeaderBytes = 8 + (int)padding + 8;
                    int oldHeaderBytes = 8 + (int)oldPadding + 8;
                    writer.Write((long)(_bulkSectionRaw.Length - oldHeaderBytes));
                    writer.Write(_bulkSectionRaw.AsSpan(oldHeaderBytes));
                    break;
                }
            case BulkSectionKind.LegacySizeOnly:
                if (_bulkSectionRaw.Length < 8) throw new InvalidDataException("Zen bulk data section is invalid.");
                writer.Write(_bulkSectionRaw);
                break;
            case BulkSectionKind.Raw:
                writer.Write(_bulkSectionRaw);
                break;
        }

        int importedHashesOffset = (int)header.Position;
        writer.Write(PublicExportHashesRaw);
        int importMapOffset = (int)header.Position;
        writer.Write(ImportMapRaw);
        int exportMapOffset = (int)header.Position;
        writer.Write(new byte[ExportMap.Count * 72]); // patched below
        int cellImportOffset = (int)header.Position;
        if (HasCellOffsets)
        {
            writer.Write(CellImportMapRaw);
        }
        int cellExportOffset = (int)header.Position;
        if (HasCellOffsets)
        {
            writer.Write(CellExportMapRaw);
        }
        else if (CellImportMapRaw.Length != 0 || CellExportMapRaw.Length != 0)
        {
            throw new InvalidDataException("Zen cell map data exists without cell offsets.");
        }
        int bundleEntriesOffset = (int)header.Position;
        foreach (var entry in BundleEntries)
        {
            writer.Write(entry.LocalExportIndex);
            writer.Write(entry.CommandType);
        }
        int depHeadersOffset = (int)header.Position;
        writer.Write(DependencyBundleHeadersRaw);
        int depEntriesOffset = (int)header.Position;
        writer.Write(DependencyBundleEntriesRaw);
        int importedPackagesOffset = (int)header.Position;
        writer.Write(ImportedPackageNamesRaw);

        int headerSize = (int)header.Position;

        // Lay out export blobs sequentially from HeaderSize in export map order.
        var entries = ExportMap.Select(entry => entry.Clone()).ToList();
        ulong cursor = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var blob = exportBlobs[i] ?? [];
            entries[i].CookedSerialOffset = cursor;
            entries[i].CookedSerialSize = (ulong)blob.Length;
            cursor = checked(cursor + (ulong)blob.Length);
        }

        // Patch export map in the header buffer.
        byte[] headerBytes = header.ToArray();
        for (int i = 0; i < entries.Count; i++)
        {
            entries[i].WriteTo(headerBytes.AsSpan(exportMapOffset + i * 72, 72));
        }

        BinaryPrimitives.WriteUInt32LittleEndian(headerBytes.AsSpan(4, 4), (uint)headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(importedHashesOffsetPos, 4), importedHashesOffset);
        BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(importMapOffsetPos, 4), importMapOffset);
        BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(exportMapOffsetPos, 4), exportMapOffset);
        BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(bundleEntriesOffsetPos, 4), bundleEntriesOffset);
        BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(depHeadersOffsetPos, 4), depHeadersOffset);
        BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(depEntriesOffsetPos, 4), depEntriesOffset);
        BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(importedPackagesOffsetPos, 4), importedPackagesOffset);
        if (HasCellOffsets)
        {
            BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(cellOffsetsPos, 4), cellImportOffset);
            BinaryPrimitives.WriteInt32LittleEndian(headerBytes.AsSpan(cellOffsetsPos + 4, 4), cellExportOffset);
        }

        using var output = new MemoryStream(checked(headerSize + (int)Math.Min(cursor, int.MaxValue) + TrailingData.Length));
        output.Write(headerBytes);
        foreach (var blob in exportBlobs)
        {
            output.Write(blob ?? []);
        }
        output.Write(TrailingData);
        return output.ToArray();
    }

    private byte[] RebuildUe4Initial(IReadOnlyList<string> names, IReadOnlyList<byte[]> exportBlobs)
    {
        byte[] namesPart = WriteLegacyNameParts(names);
        int namesOffset = 64;
        int hashesOffset = namesOffset + Align8(namesPart.Length);
        var hashesPart = new byte[(names.Count + 1) * 8];
        BinaryPrimitives.WriteUInt64LittleEndian(hashesPart, (ulong)DefaultNameHashVersion);
        for (int i = 0; i < names.Count; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(hashesPart.AsSpan((i + 1) * 8, 8), CityHash64(NameHashBytes(names[i])));
        }

        int importMapOffset = hashesOffset + hashesPart.Length;
        byte[] importMapRaw = BuildImportMapRaw();
        int exportMapOffset = importMapOffset + importMapRaw.Length;
        int exportBundlesOffset = exportMapOffset + ExportMap.Count * 72;

        using var bundleStream = new MemoryStream();
        using (var bw = new BinaryWriter(bundleStream, Encoding.UTF8, leaveOpen: true))
        {
            foreach (var header in LegacyBundleHeaders)
            {
                bw.Write(header.FirstEntryIndex);
                bw.Write(header.EntryCount);
            }
            foreach (var entry in BundleEntries)
            {
                bw.Write(entry.LocalExportIndex);
                bw.Write(entry.CommandType);
            }
        }
        byte[] bundleBytes = bundleStream.ToArray();
        int graphDataOffset = exportBundlesOffset + bundleBytes.Length;

        // Compute the relative layout of export blobs in bundle Serialize order.
        var entries = ExportMap.Select(entry => entry.Clone()).ToList();
        var assigned = new bool[entries.Count];
        long dataCursor = 0;
        foreach (var header in LegacyBundleHeaders)
        {
            for (int i = 0; i < header.EntryCount; i++)
            {
                var bundleEntry = BundleEntries[(int)header.FirstEntryIndex + i];
                if (bundleEntry.CommandType != 1) continue;
                if (bundleEntry.LocalExportIndex >= (uint)entries.Count ||
                    assigned[bundleEntry.LocalExportIndex])
                {
                    throw new InvalidDataException("Zen export bundles reference an invalid export.");
                }
                int localIndex = (int)bundleEntry.LocalExportIndex;
                var blob = exportBlobs[localIndex] ?? [];
                entries[localIndex].CookedSerialOffset = (ulong)(CookedHeaderSize + (ulong)dataCursor);
                entries[localIndex].CookedSerialSize = (ulong)blob.Length;
                dataCursor += blob.Length;
                assigned[localIndex] = true;
            }
        }
        for (int i = 0; i < entries.Count; i++)
        {
            if (!assigned[i]) throw new InvalidDataException($"Zen export #{i} has no Serialize bundle entry.");
        }

        int graphDataSize = GraphDataRaw.Length;
        int fileLength = checked(graphDataOffset + graphDataSize + (int)dataCursor + TrailingData.Length);
        var output = new byte[fileLength];
        var span = output.AsSpan();

        BinaryPrimitives.WriteUInt32LittleEndian(span[0..], SummaryNameIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], SummaryNameNumber);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], SourceNameIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], SourceNameNumber);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], PackageFlags);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], CookedHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], namesOffset);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], namesPart.Length);
        BinaryPrimitives.WriteInt32LittleEndian(span[32..], hashesOffset);
        BinaryPrimitives.WriteInt32LittleEndian(span[36..], hashesPart.Length);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], importMapOffset);
        BinaryPrimitives.WriteInt32LittleEndian(span[44..], exportMapOffset);
        BinaryPrimitives.WriteInt32LittleEndian(span[48..], exportBundlesOffset);
        BinaryPrimitives.WriteInt32LittleEndian(span[52..], graphDataOffset);
        BinaryPrimitives.WriteInt32LittleEndian(span[56..], graphDataSize);

        namesPart.CopyTo(span[namesOffset..]);
        hashesPart.CopyTo(span[hashesOffset..]);
        importMapRaw.CopyTo(span[importMapOffset..]);
        for (int i = 0; i < entries.Count; i++)
        {
            entries[i].WriteTo(span.Slice(exportMapOffset + i * 72, 72));
        }
        bundleBytes.CopyTo(span[exportBundlesOffset..]);
        GraphDataRaw.CopyTo(span[graphDataOffset..]);

        int dataPos = graphDataOffset + graphDataSize;
        foreach (var header in LegacyBundleHeaders)
        {
            for (int i = 0; i < header.EntryCount; i++)
            {
                var bundleEntry = BundleEntries[(int)header.FirstEntryIndex + i];
                if (bundleEntry.CommandType != 1) continue;
                var blob = exportBlobs[(int)bundleEntry.LocalExportIndex] ?? [];
                blob.CopyTo(span[dataPos..]);
                dataPos += blob.Length;
            }
        }
        if (TrailingData.Length > 0)
        {
            TrailingData.CopyTo(span[dataPos..]);
        }
        return output;
    }

    private byte[] BuildImportMapRaw()
    {
        var raw = new byte[ImportMap.Count * 8];
        for (int i = 0; i < ImportMap.Count; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(i * 8, 8), ImportMap[i]);
        }
        return raw;
    }

    private static byte[] WriteLegacyNameParts(IReadOnlyList<string> names)
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
        foreach (var name in names)
        {
            if (IsAscii(name))
            {
                var bytes = Encoding.ASCII.GetBytes(name);
                WriteInt16BigEndian(writer, checked((short)bytes.Length));
                writer.Write(bytes);
            }
            else
            {
                if ((ms.Position & 1) != 0) writer.Write((byte)0);
                int chars = name.Length;
                ushort header = unchecked((ushort)(short.MinValue + chars));
                writer.Write(BinaryPrimitives.ReverseEndianness(header));
                writer.Write(Encoding.Unicode.GetBytes(name));
            }
        }
        return ms.ToArray();
    }

    private static void WriteNewNameBatch(BinaryWriter writer, IReadOnlyList<string> names)
    {
        writer.Write((uint)names.Count);
        uint stringBytes = 0;
        var encoded = new byte[names.Count][];
        var lengths = new short[names.Count];
        for (int i = 0; i < names.Count; i++)
        {
            string name = names[i];
            if (IsAscii(name))
            {
                var bytes = Encoding.ASCII.GetBytes(name);
                encoded[i] = bytes;
                lengths[i] = checked((short)bytes.Length);
                stringBytes = checked(stringBytes + (uint)bytes.Length);
            }
            else
            {
                var bytes = Encoding.Unicode.GetBytes(name);
                encoded[i] = bytes;
                lengths[i] = unchecked((short)(short.MinValue + name.Length));
                stringBytes = checked(stringBytes + (uint)bytes.Length);
            }
            if (name.Length > 4096) throw new InvalidDataException("Zen name is too long.");
        }
        writer.Write(stringBytes);
        writer.Write((ulong)DefaultNameHashVersion);
        for (int i = 0; i < names.Count; i++)
        {
            writer.Write(CityHash64(NameHashBytes(names[i])));
        }
        for (int i = 0; i < names.Count; i++)
        {
            writer.Write(BinaryPrimitives.ReverseEndianness(unchecked((ushort)lengths[i])));
        }
        for (int i = 0; i < names.Count; i++)
        {
            writer.Write(encoded[i]);
        }
    }

    private static void WriteInt16BigEndian(BinaryWriter writer, short value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteInt16BigEndian(bytes, value);
        writer.Write(bytes);
    }

    private static byte[] NameHashBytes(string name)
    {
        if (IsAscii(name))
        {
            var bytes = new byte[name.Length];
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c >= 'A' && c <= 'Z') c = (char)(c + 32);
                bytes[i] = (byte)c;
            }
            return bytes;
        }
        var lowered = new string(name.Select(c => c >= 'A' && c <= 'Z' ? (char)(c + 32) : c).ToArray());
        return Encoding.Unicode.GetBytes(lowered);
    }

    private static bool IsAscii(string value)
    {
        foreach (char c in value)
        {
            if (c > 0x7F) return false;
        }
        return true;
    }

    private static int Align8(int value) => (value + 7) & ~7;

    private static uint ReadU32(byte[] data, int offset)
    {
        Require(data, offset, 4);
        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
    }

    private static int ReadI32(byte[] data, int offset)
    {
        Require(data, offset, 4);
        return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
    }

    private static void Require(byte[] data, int offset, int length)
    {
        if (offset < 0 || length < 0 || (long)offset + length > data.Length)
        {
            throw new InvalidDataException("unexpected end of Zen package data");
        }
    }

    // ------------------------------------------------------------------ CityHash64 (reference implementation)

    private const ulong K0 = 0xc3a5c85c97cb3127uL;
    private const ulong K1 = 0xb492b66fbe98f273uL;
    private const ulong K2 = 0x9ae16a3b2f90404fuL;

    private static ulong Fetch64(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt64LittleEndian(data);

    private static ulong Fetch32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);

    private static ulong Rotate64(ulong value, int shift) => shift == 0 ? value : (value >> shift) | (value << (64 - shift));

    private static ulong ShiftMix(ulong value) => value ^ (value >> 47);

    private const ulong KMul = 0x9ddfea08eb382d69uL;

    private static ulong HashLen16(ulong u, ulong v) => Hash128To64(u, v, KMul);

    private static ulong HashLen16(ulong u, ulong v, ulong mul) => Hash128To64(u, v, mul);

    private static ulong Hash128To64(ulong u, ulong v, ulong mul)
    {
        unchecked
        {
            ulong a = (u ^ v) * mul;
            a ^= a >> 47;
            ulong b = (v ^ a) * mul;
            b ^= b >> 47;
            b *= mul;
            return b;
        }
    }

    private static ulong HashLen0To16(ReadOnlySpan<byte> s)
    {
        unchecked
        {
            int len = s.Length;
            if (len >= 8)
            {
                ulong mul = K2 + (ulong)len * 2;
                ulong a = Fetch64(s) + K2;
                ulong b = Fetch64(s[(len - 8)..]);
                ulong c = Rotate64(b, 37) * mul + a;
                ulong d = (Rotate64(a, 25) + b) * mul;
                return HashLen16(c, d, mul);
            }
            if (len >= 4)
            {
                ulong mul = K2 + (ulong)len * 2;
                ulong a = Fetch32(s);
                return HashLen16((ulong)len + (a << 3), Fetch32(s[(len - 4)..]), mul);
            }
            if (len > 0)
            {
                byte a = s[0];
                byte b = s[len >> 1];
                byte c = s[len - 1];
                uint y = (uint)(a + ((uint)b << 8));
                uint z = (uint)(len + ((uint)c << 2));
                return ShiftMix((ulong)y * K2 ^ (ulong)z * K0) * K2;
            }
            return K2;
        }
    }

    private static ulong HashLen17To32(ReadOnlySpan<byte> s)
    {
        unchecked
        {
            int len = s.Length;
            ulong mul = K2 + (ulong)len * 2;
            ulong a = Fetch64(s) * K1;
            ulong b = Fetch64(s[8..]);
            ulong c = Fetch64(s[(len - 8)..]) * mul;
            ulong d = Fetch64(s[(len - 16)..]) * K2;
            return HashLen16(Rotate64(a + b, 43) + Rotate64(c, 30) + d,
                a + Rotate64(b + K2, 18) + c, mul);
        }
    }

    private static (ulong, ulong) WeakHashLen32WithSeeds(ReadOnlySpan<byte> s, ulong a, ulong b)
    {
        unchecked
        {
            ulong w = Fetch64(s);
            ulong x = Fetch64(s[8..]);
            ulong y = Fetch64(s[16..]);
            ulong z = Fetch64(s[24..]);
            a += w;
            b = Rotate64(b + a + z, 21);
            ulong c = a;
            a += x;
            a += y;
            b += Rotate64(a, 44);
            return (a + z, b + c);
        }
    }

    private static ulong HashLen33To64(ReadOnlySpan<byte> s)
    {
        unchecked
        {
            int len = s.Length;
            ulong mul = K2 + (ulong)len * 2;
            ulong a = Fetch64(s) * K2;
            ulong b = Fetch64(s[8..]);
            ulong c = Fetch64(s[(len - 24)..]);
            ulong d = Fetch64(s[(len - 32)..]);
            ulong e = Fetch64(s[16..]) * K2;
            ulong f = Fetch64(s[24..]) * 9;
            ulong g = Fetch64(s[(len - 8)..]);
            ulong h = Fetch64(s[(len - 16)..]) * mul;
            ulong u = Rotate64(a + g, 43) + (Rotate64(b, 30) + c) * 9;
            ulong v = ((a + g) ^ d) + f + 1;
            ulong w = SwapBytes64((u + v) * mul) + h;
            ulong x = Rotate64(e + f, 42) + c;
            ulong y = (SwapBytes64((v + w) * mul) + g) * mul;
            ulong z = e + f + c;
            a = SwapBytes64((x + z) * mul + y) + b;
            b = ShiftMix((z + a) * mul + d + h) * mul;
            return b + x;
        }
    }

    private static ulong SwapBytes64(ulong x) => BinaryPrimitives.ReverseEndianness(x);

    public static ulong CityHash64(ReadOnlySpan<byte> s)
    {
        unchecked
        {
            int len = s.Length;
            if (len <= 32)
            {
                if (len <= 16) return HashLen0To16(s);
                return HashLen17To32(s);
            }
            if (len <= 64) return HashLen33To64(s);

            ulong x = Fetch64(s[(len - 40)..]);
            ulong y = Fetch64(s[(len - 16)..]) + Fetch64(s[(len - 56)..]);
            ulong z = HashLen16(Fetch64(s[(len - 48)..]) + (ulong)len, Fetch64(s[(len - 24)..]));
            var v1 = WeakHashLen32WithSeeds(s[(len - 64)..], (ulong)len, z);
            var v2 = WeakHashLen32WithSeeds(s[(len - 32)..], y + K1, x);
            x = x * K1 + Fetch64(s);

            int pos = 0;
            int remaining = (len - 1) & ~63;
            do
            {
                x = Rotate64(x + y + v1.Item1 + Fetch64(s[(pos + 8)..]), 37) * K1;
                y = Rotate64(y + v1.Item2 + Fetch64(s[(pos + 48)..]), 42) * K1;
                x ^= v2.Item2;
                y += v1.Item1 + Fetch64(s[(pos + 40)..]);
                z = Rotate64(z + v2.Item1, 33) * K1;
                var newV = WeakHashLen32WithSeeds(s[pos..], v1.Item2 * K1, x + v2.Item1);
                var newW = WeakHashLen32WithSeeds(s[(pos + 32)..], z + v2.Item2, y + Fetch64(s[(pos + 16)..]));
                v1 = newV;
                v2 = newW;
                (x, z) = (z, x);
                pos += 64;
                remaining -= 64;
            } while (remaining != 0);

            return HashLen16(
                HashLen16(v1.Item1, v2.Item1) + ShiftMix(y) * K1 + z,
                HashLen16(v1.Item2, v2.Item2) + x);
        }
    }
}
