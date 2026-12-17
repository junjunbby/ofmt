using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace Ofmt.Tests;

public sealed class ZenIoStoreTests
{
    private const string RealWeaponFileName = "WID_Assault_AutoHigh_Athena_VR_Ore_T03.uasset";
    private const string RealWeaponSha256 = "37b9368cdd3dd6cc60bc980bd7decb87b1ba1fed003621ccf00df05d27e58e98";
    private static string RealWeaponPath => Path.Combine(TestPaths.Root, "tests", "Fixtures", "real", RealWeaponFileName);
    private static string RealWeaponTrimmedMappingsPath => Path.Combine(TestPaths.Root, "tests", "Fixtures", "real", "fortnite-14.60-trimmed.usmap");
    private static string RealWeaponFullMappingsPath => Path.Combine(TestPaths.Root, "tests", "Fixtures", "real", "fortnite-14.60.usmap");
    private static string RealAssetPath(string fileName) => Path.Combine(TestPaths.Root, "tests", "Fixtures", "real", fileName);

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("zen");
        }

        public string Root { get; }

        public string PathOf(string relative) => System.IO.Path.Combine(Root, relative);

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private sealed record PropSpec(EPropertyType Type, string? Name = null, PropSpec? Inner = null, PropSpec? Value = null);

    private sealed record SchemaSpec(string Name, string ModulePath, string? Super, params (string Name, PropSpec Property)[] Properties);

    private sealed record EnumSpec(string Name, string ModulePath, params string[] Values);

    private sealed class ZenFixture
    {
        public required string AssetPath { get; init; }
        public required string MappingsPath { get; init; }
        public required ZenPackage Package { get; init; }
        public required byte[] ExportBlob { get; init; }
    }

    private const string ItemModule = "/Script/FortniteGame";
    private const string ItemClass = "TestZenItemDefinition";
    private const string BaseClass = "BaseZenItemDefinition";
    private const string StatsStruct = "TestZenStats";
    private const string RarityEnum = "EFortRarity";
    private const string ExportName = "TestZenItemDefinition";
    private const string PackagePathName = "/Game/Items/TestZenItemDefinition";

    private static PropSpec Prop(EPropertyType type, string? name = null, PropSpec? inner = null, PropSpec? value = null) =>
        new(type, name, inner, value);

    private static SchemaSpec[] TestSchemas() =>
    [
        new SchemaSpec(BaseClass, ItemModule, null,
            ("Rarity", Prop(EPropertyType.EnumProperty, RarityEnum, Prop(EPropertyType.ByteProperty))),
            ("Description", Prop(EPropertyType.StrProperty))),
        new SchemaSpec(ItemClass, ItemModule, BaseClass,
            ("MaxStackSize", Prop(EPropertyType.IntProperty)),
            ("Weight", Prop(EPropertyType.FloatProperty)),
            ("IsEnabled", Prop(EPropertyType.BoolProperty)),
            ("Tags", Prop(EPropertyType.ArrayProperty, inner: Prop(EPropertyType.NameProperty))),
            ("Stats", Prop(EPropertyType.StructProperty, StatsStruct)),
            ("Icon", Prop(EPropertyType.SoftObjectProperty)),
            ("Values", Prop(EPropertyType.MapProperty, inner: Prop(EPropertyType.NameProperty), value: Prop(EPropertyType.IntProperty)))),
        new SchemaSpec(StatsStruct, ItemModule, null,
            ("Damage", Prop(EPropertyType.FloatProperty)),
            ("Count", Prop(EPropertyType.IntProperty))),
    ];

    private static EnumSpec[] TestEnums() =>
    [
        new EnumSpec(RarityEnum, ItemModule, "Common", "Uncommon", "Rare", "Epic", "Legendary", "Mythic"),
    ];

    private static void WriteUsmap(string path, IReadOnlyList<SchemaSpec> schemas, IReadOnlyList<EnumSpec> enums)
    {
        var names = new List<string>();
        var lookup = new Dictionary<string, int>(StringComparer.Ordinal);
        int Intern(string? name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            if (lookup.TryGetValue(name, out var existing)) return existing;
            var index = names.Count;
            names.Add(name);
            lookup[name] = index;
            return index;
        }

        foreach (var schema in schemas)
        {
            Intern(schema.Name);
            Intern(schema.ModulePath);
            Intern(schema.Super);
        }
        foreach (var e in enums)
        {
            Intern(e.Name);
            Intern(e.ModulePath);
            foreach (var v in e.Values) Intern(v);
        }
        void Collect(PropSpec prop)
        {
            Intern(prop.Name);
            if (prop.Inner is not null) Collect(prop.Inner);
            if (prop.Value is not null) Collect(prop.Value);
        }
        foreach (var schema in schemas)
        {
            foreach (var (propName, prop) in schema.Properties)
            {
                Intern(propName);
                Collect(prop);
            }
        }

        int NameIndex(string? name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            return lookup[name];
        }

        byte[] BuildPayload()
        {
            using var payload = new MemoryStream();
            using var writer = new BinaryWriter(payload, Encoding.ASCII, leaveOpen: true);
            writer.Write(names.Count);
            foreach (var name in names)
            {
                var bytes = Encoding.ASCII.GetBytes(name);
                writer.Write((short)bytes.Length);
                writer.Write(bytes);
            }

            writer.Write(enums.Count);
            foreach (var e in enums)
            {
                writer.Write(NameIndex(e.Name));
                writer.Write((short)e.Values.Length);
                for (var i = 0; i < e.Values.Length; i++)
                {
                    writer.Write((long)i);
                    writer.Write(NameIndex(e.Values[i]));
                }
            }

            writer.Write(schemas.Count);
            foreach (var schema in schemas)
            {
                writer.Write(NameIndex(schema.Name));
                writer.Write(NameIndex(schema.Super));
                writer.Write((ushort)schema.Properties.Length);
                writer.Write((ushort)schema.Properties.Length);
                for (var i = 0; i < schema.Properties.Length; i++)
                {
                    var (propName, prop) = schema.Properties[i];
                    writer.Write((ushort)i);
                    writer.Write((byte)1);
                    writer.Write(NameIndex(propName));
                    WritePropData(writer, prop);
                }
            }

            void WritePropData(BinaryWriter w, PropSpec prop)
            {
                w.Write((byte)prop.Type);
                switch (prop.Type)
                {
                    case EPropertyType.EnumProperty:
                        WritePropData(w, prop.Inner ?? Prop(EPropertyType.ByteProperty));
                        w.Write(NameIndex(prop.Name));
                        break;
                    case EPropertyType.StructProperty:
                        w.Write(NameIndex(prop.Name));
                        break;
                    case EPropertyType.ArrayProperty:
                    case EPropertyType.SetProperty:
                    case EPropertyType.OptionalProperty:
                        WritePropData(w, prop.Inner ?? Prop(EPropertyType.IntProperty));
                        break;
                    case EPropertyType.MapProperty:
                        WritePropData(w, prop.Inner ?? Prop(EPropertyType.NameProperty));
                        WritePropData(w, prop.Value ?? Prop(EPropertyType.IntProperty));
                        break;
                }
            }

            return payload.ToArray();
        }

        var payloadBytes = BuildPayload();
        using var extensions = new MemoryStream();
        using (var writer = new BinaryWriter(extensions, Encoding.ASCII, leaveOpen: true))
        {
            var ppth = new MemoryStream();
            using (var ext = new BinaryWriter(ppth, Encoding.ASCII, leaveOpen: true))
            {
                ext.Write((byte)0);
                ext.Write(enums.Count);
                foreach (var e in enums) ext.Write(NameIndex(e.ModulePath));
                ext.Write(schemas.Count);
                foreach (var schema in schemas) ext.Write(NameIndex(schema.ModulePath));
            }
            var extBytes = ppth.ToArray();
            writer.Write(0x54584543u); // CEXT
            writer.Write((byte)0);
            writer.Write(1);
            writer.Write(Encoding.ASCII.GetBytes("PPTH"));
            writer.Write((uint)extBytes.Length);
            writer.Write(extBytes);
        }
        var extensionBytes = extensions.ToArray();

        using var stream = File.Create(path);
        using var header = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        header.Write((ushort)0x30C4);
        header.Write((byte)4); // UsmapVersion.ExplicitEnumValues
        header.Write(0); // no package versioning
        header.Write((byte)0); // no compression
        header.Write((uint)(payloadBytes.Length + extensionBytes.Length));
        header.Write((uint)(payloadBytes.Length + extensionBytes.Length));
        header.Write(payloadBytes);
        header.Write(extensionBytes);
    }

    private static FName Dummy(string value) => FName.DefineDummy(null!, value);

    private static AncestryInfo Anc(params string[] ancestors)
    {
        var info = new AncestryInfo();
        foreach (var ancestor in ancestors) info.Ancestors.Add(Dummy(ancestor));
        return info;
    }

    private static byte[] BuildExportBlob(
        ZenLayoutKind layout,
        Usmap mappings,
        IReadOnlyList<string> names,
        out ulong classHash)
    {
        var engine = layout == ZenLayoutKind.Ue4Initial ? EngineVersion.VER_UE4_26 : EngineVersion.VER_UE5_8;
        var flags = layout == ZenLayoutKind.Ue4Initial ? 0x80002200u : 0x80042200u;
        var asset = new UAsset(engine, mappings)
        {
            LegacyFileVersion = layout == ZenLayoutKind.Ue4Initial ? -7 : 0,
            PackageFlags = (EPackageFlags)flags,
        };
        asset.ClearNameIndexList();
        foreach (var name in names) asset.AddNameReference(new FString(name), true, true);

        classHash = ZenAssetAdapter.ScriptObjectHash($"{ItemModule}.{ItemClass}");
        var moduleImport = new Import(
            FName.DefineDummy(asset, "None"), FName.DefineDummy(asset, "Package"), FPackageIndex.FromRawIndex(0),
            FName.DefineDummy(asset, ItemModule), false) { PackageName = FName.DefineDummy(asset, ItemModule) };
        var classImport = new Import(
            FName.DefineDummy(asset, "None"), FName.DefineDummy(asset, "ScriptImport"), FPackageIndex.FromImport(0),
            FName.DefineDummy(asset, ItemClass), false) { PackageName = FName.DefineDummy(asset, ItemModule) };
        asset.Imports = [moduleImport, classImport];
        var classIndex = FPackageIndex.FromImport(1);

        FName Name(string value) => new(asset, value);
        const string rootAncestor = ItemModule + "." + ItemClass;
        var rootAnc = Anc(rootAncestor);

        var stats = new StructPropertyData(Name("Stats"))
        {
            StructType = Name(StatsStruct),
            Ancestry = Anc(rootAncestor),
            Value =
            [
                new FloatPropertyData(Name("Damage")) { Value = 31.5f, Ancestry = Anc(rootAncestor, StatsStruct) },
                new IntPropertyData(Name("Count")) { Value = 3, Ancestry = Anc(rootAncestor, StatsStruct) },
            ],
        };

        var tags = new ArrayPropertyData(Name("Tags"))
        {
            Ancestry = Anc(rootAncestor),
            Value =
            [
                new NamePropertyData(Name("Tags")) { Value = Name("Ammo") },
                new NamePropertyData(Name("Tags")) { Value = Name("Durability") },
            ],
        };

        var values = new MapPropertyData(Name("Values"))
        {
            Ancestry = Anc(rootAncestor),
        };
        values.Value.Add(
            new NamePropertyData(Name("Values")) { Value = Name("Ammo") },
            new IntPropertyData(Name("Values")) { Value = 120 });
        values.Value.Add(
            new NamePropertyData(Name("Values")) { Value = Name("Durability") },
            new IntPropertyData(Name("Values")) { Value = 80 });

        var softPath = new FSoftObjectPath
        {
            AssetPath = new FTopLevelAssetPath(Name("/Game/UI/Icons"), Name("T_TestIcon")),
            SubPathString = new FString(string.Empty),
        };

        var properties = new List<PropertyData>
        {
            new IntPropertyData(Name("MaxStackSize")) { Value = 42, Ancestry = rootAnc },
            new FloatPropertyData(Name("Weight")) { Value = 12.5f, Ancestry = rootAnc },
            new BoolPropertyData(Name("IsEnabled")) { Value = true, Ancestry = rootAnc },
            new StrPropertyData(Name("Description")) { Value = new FString("Base description"), Ancestry = rootAnc },
            new EnumPropertyData(Name("Rarity")) { Value = Name("Legendary"), Ancestry = rootAnc },
            tags,
            stats,
            new SoftObjectPropertyData(Name("Icon")) { Value = softPath, Ancestry = rootAnc },
            values,
        };

        var export = new NormalExport
        {
            Asset = asset,
            Extras = [],
            ObjectName = new FName(asset, 0, 0),
            ClassIndex = classIndex,
            OuterIndex = FPackageIndex.FromRawIndex(0),
            SuperIndex = FPackageIndex.FromRawIndex(0),
            TemplateIndex = FPackageIndex.FromRawIndex(0),
            ObjectFlags = EObjectFlags.RF_Public,
            Data = properties,
        };
        asset.Exports = [export];

        using var stream = new MemoryStream();
        var writer = new AssetBinaryWriter(stream, asset);
        export.Write(writer);
        writer.Flush();
        return stream.ToArray();
    }

    private static List<string> BuildNames()
    {
        var names = new List<string>
        {
            ExportName,
            PackagePathName,
            ItemClass,
            ItemModule,
            BaseClass,
            RarityEnum,
            StatsStruct,
            "MaxStackSize",
            "Weight",
            "IsEnabled",
            "Tags",
            "Stats",
            "Icon",
            "Values",
            "Rarity",
            "Description",
            "Damage",
            "Count",
            "Ammo",
            "Durability",
            "Legendary",
            "/Game/UI/Icons",
            "T_TestIcon",
            "TestZenChildExport",
        };
        return names;
    }

    private static ZenFixture BuildFixture(TempWorkspace workspace, ZenLayoutKind layout, string fixtureName = "TestZenItemDefinition", ulong? classHashOverride = null, bool withChildRawExport = false)
    {
        var mappingsPath = workspace.PathOf(fixtureName + ".usmap");
        WriteUsmap(mappingsPath, TestSchemas(), TestEnums());
        var mappings = new Usmap(mappingsPath);
        var names = BuildNames();
        var blob = BuildExportBlob(layout, mappings, names, out var classHash);
        if (classHashOverride is not null) classHash = classHashOverride.Value;
        var flags = layout == ZenLayoutKind.Ue4Initial ? 0x80002200u : 0x80042200u;
        var bytes = layout == ZenLayoutKind.Ue4Initial
            ? BuildLegacyContainer(names, blob, classHash, flags)
            : BuildModernContainer(names, blob, classHash, flags, withChildRawExport);
        var assetPath = workspace.PathOf(fixtureName + ".uasset");
        File.WriteAllBytes(assetPath, bytes);
        var package = ZenPackage.TryRead(assetPath, out var error) ?? throw new InvalidOperationException("Fixture could not be parsed: " + error);
        return new ZenFixture
        {
            AssetPath = assetPath,
            MappingsPath = mappingsPath,
            Package = package,
            ExportBlob = blob,
        };
    }

    private static ulong NameHash(string name)
    {
        var bytes = Encoding.ASCII.GetBytes(name.ToLowerInvariant());
        return ZenPackage.CityHash64(bytes);
    }

    private static byte[] BuildModernContainer(IReadOnlyList<string> names, byte[] exportBlob, ulong classHash, uint packageFlags, bool withChildRawExport)
    {
        int exportCount = withChildRawExport ? 2 : 1;
        byte[][] blobs = withChildRawExport
            ? [exportBlob, [0xAA, 0xBB, 0xCC]]
            : [exportBlob];
        using var ms = new MemoryStream();
        var summaryPositions = new Dictionary<string, int>();
        void WriteU32(uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); ms.Write(b); }
        void WriteI32(int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); ms.Write(b); }
        void WriteU64(ulong v) { Span<byte> b = stackalloc byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(b, v); ms.Write(b); }
        void WriteI64(long v) { Span<byte> b = stackalloc byte[8]; BinaryPrimitives.WriteInt64LittleEndian(b, v); ms.Write(b); }

        // Summary (52 bytes), no versioning info.
        WriteU32(0); // hasVersioningInfo
        WriteU32(0); // headerSize, patched below
        WriteU32(1); // summary name index (package path)
        WriteU32(0); // summary name number
        WriteU32(packageFlags);
        WriteU32(0x1248); // cookedHeaderSize
        summaryPositions["hashes"] = (int)ms.Position; WriteI32(0);
        summaryPositions["importMap"] = (int)ms.Position; WriteI32(0);
        summaryPositions["exportMap"] = (int)ms.Position; WriteI32(0);
        summaryPositions["bundles"] = (int)ms.Position; WriteI32(0);
        summaryPositions["depHeaders"] = (int)ms.Position; WriteI32(0);
        summaryPositions["depEntries"] = (int)ms.Position; WriteI32(0);
        summaryPositions["importedPackages"] = (int)ms.Position; WriteI32(0);

        // Cell map offsets (cell import map offset, cell export map offset), patched below.
        var cellOffsetsPos = (int)ms.Position;
        WriteI32(0);
        WriteI32(0);

        // New name batch format.
        int stringBytes = 0;
        var encoded = new byte[names.Count][];
        var lengths = new short[names.Count];
        for (var i = 0; i < names.Count; i++)
        {
            var bytes = Encoding.ASCII.GetBytes(names[i]);
            encoded[i] = bytes;
            lengths[i] = checked((short)bytes.Length);
            stringBytes += bytes.Length;
        }
        WriteU32((uint)names.Count);
        WriteU32((uint)stringBytes);
        WriteU64(0xC1640000);
        foreach (var name in names) WriteU64(NameHash(name));
        for (var i = 0; i < names.Count; i++)
        {
            ms.WriteByte((byte)(lengths[i] >> 8));
            ms.WriteByte((byte)lengths[i]);
        }
        foreach (var bytes in encoded) ms.Write(bytes);

        // UE5.4+ padded bulk data section (empty data).
        long padding = (8 - (ms.Position % 8)) % 8;
        WriteU64((ulong)padding);
        for (int i = 0; i < padding; i++) ms.WriteByte(0);
        WriteI64(0);

        var hashesOffset = (int)ms.Position;
        WriteU64(0x1122334455667788UL);
        var importMapOffset = (int)ms.Position;
        WriteU64(classHash);
        var exportMapOffset = (int)ms.Position;
        ms.Write(new byte[72 * exportCount]);
        // Cell maps empty: cellImportOffset == cellExportOffset == bundle entries offset.
        var cellImportOffset = (int)ms.Position;
        var cellExportOffset = (int)ms.Position;
        var bundleEntriesOffset = (int)ms.Position;
        for (int i = 0; i < exportCount; i++)
        {
            WriteU32((uint)i); WriteU32(0); // Create export i
            WriteU32((uint)i); WriteU32(1); // Serialize export i
        }
        var depHeadersOffset = (int)ms.Position;
        ms.Write(new byte[20 * exportCount]); // dependency bundle headers
        var depEntriesOffset = (int)ms.Position;
        WriteI32(-2); // one dependency bundle entry
        var importedPackagesOffset = (int)ms.Position;
        var headerSize = (int)ms.Position;

        int dataLength = blobs.Sum(blob => blob.Length);
        var header = ms.ToArray();
        var full = new byte[headerSize + dataLength + 4];
        header.CopyTo(full, 0);
        int dataPos = headerSize;
        foreach (var blob in blobs)
        {
            blob.CopyTo(full, dataPos);
            dataPos += blob.Length;
        }
        // UE5.2+ Zen packages end with the legacy package tag.
        full[dataPos] = 0xC1;
        full[dataPos + 1] = 0x83;
        full[dataPos + 2] = 0x2A;
        full[dataPos + 3] = 0x9E;

        void PatchI32(Dictionary<string, int> map, string key, int value) =>
            BinaryPrimitives.WriteInt32LittleEndian(full.AsSpan(map[key], 4), value);
        BinaryPrimitives.WriteUInt32LittleEndian(full.AsSpan(4, 4), (uint)headerSize);
        PatchI32(summaryPositions, "hashes", hashesOffset);
        PatchI32(summaryPositions, "importMap", importMapOffset);
        PatchI32(summaryPositions, "exportMap", exportMapOffset);
        PatchI32(summaryPositions, "bundles", bundleEntriesOffset);
        PatchI32(summaryPositions, "depHeaders", depHeadersOffset);
        PatchI32(summaryPositions, "depEntries", depEntriesOffset);
        PatchI32(summaryPositions, "importedPackages", importedPackagesOffset);
        BinaryPrimitives.WriteInt32LittleEndian(full.AsSpan(cellOffsetsPos, 4), cellImportOffset);
        BinaryPrimitives.WriteInt32LittleEndian(full.AsSpan(cellOffsetsPos + 4, 4), cellExportOffset);

        ulong dataCursor = 0;
        for (int i = 0; i < exportCount; i++)
        {
            bool isChild = withChildRawExport && i == exportCount - 1;
            var entry = new ZenExportMapEntry
            {
                CookedSerialOffset = dataCursor,
                CookedSerialSize = (ulong)blobs[i].Length,
                ObjectNameIndexAndType = isChild ? (uint)(names.Count - 1) : 0,
                ObjectNameNumber = 0,
                OuterIndex = withChildRawExport && i == 0 ? 1UL : ulong.MaxValue,
                ClassIndex = classHash,
                SuperIndex = ulong.MaxValue,
                TemplateIndex = ulong.MaxValue,
                PublicExportHash = 0xABCDEF,
                ObjectFlags = 1,
                FilterFlags = 0,
            };
            entry.WriteTo(full.AsSpan(exportMapOffset + i * 72, 72));
            dataCursor += (ulong)blobs[i].Length;
        }
        return full;
    }

    private static byte[] BuildLegacyContainer(IReadOnlyList<string> names, byte[] exportBlob, ulong classHash, uint packageFlags)
    {
        using var namesStream = new MemoryStream();
        using (var writer = new BinaryWriter(namesStream, Encoding.ASCII, leaveOpen: true))
        {
            foreach (var name in names)
            {
                var bytes = Encoding.ASCII.GetBytes(name);
                var header = BinaryPrimitives.ReverseEndianness((ushort)(short)bytes.Length);
                writer.Write(header);
                writer.Write(bytes);
            }
        }
        var namesPart = namesStream.ToArray();
        int hashesOffset = 64 + ((namesPart.Length + 7) & ~7);
        var hashesPart = new byte[(names.Count + 1) * 8];
        BinaryPrimitives.WriteUInt64LittleEndian(hashesPart, 0xC1640000UL);
        for (var i = 0; i < names.Count; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(hashesPart.AsSpan((i + 1) * 8, 8), NameHash(names[i]));
        }
        int importMapOffset = hashesOffset + hashesPart.Length;
        int exportMapOffset = importMapOffset + 8;
        int exportBundlesOffset = exportMapOffset + 72;
        // Legacy bundles: one header (first=0,count=2) + two entries (Create, Serialize).
        int graphDataOffset = exportBundlesOffset + 8 + 16;
        const int graphDataSize = 4;
        int headerSize = graphDataOffset + graphDataSize;
        const uint cookedHeaderSize = 0x529;

        var output = new byte[headerSize + exportBlob.Length];
        void WU32(int off, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(off, 4), v);
        void WI32(int off, int v) => BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(off, 4), v);
        WU32(0, 1); // summary name index
        WU32(4, 0);
        WU32(8, 0); // source name index
        WU32(12, 0);
        WU32(16, packageFlags);
        WU32(20, cookedHeaderSize);
        WI32(24, 64);
        WI32(28, namesPart.Length);
        WI32(32, hashesOffset);
        WI32(36, hashesPart.Length);
        WI32(40, importMapOffset);
        WI32(44, exportMapOffset);
        WI32(48, exportBundlesOffset);
        WI32(52, graphDataOffset);
        WI32(56, graphDataSize);

        namesPart.CopyTo(output, 64);
        hashesPart.CopyTo(output, hashesOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(output.AsSpan(importMapOffset, 8), classHash);

        var entry = new ZenExportMapEntry
        {
            CookedSerialOffset = cookedHeaderSize,
            CookedSerialSize = (ulong)exportBlob.Length,
            ObjectNameIndexAndType = 0,
            ObjectNameNumber = 0,
            OuterIndex = ulong.MaxValue,
            ClassIndex = classHash,
            SuperIndex = ulong.MaxValue,
            TemplateIndex = ulong.MaxValue,
            PublicExportHash = ulong.MaxValue,
            ObjectFlags = 1,
            FilterFlags = 0,
        };
        entry.WriteTo(output.AsSpan(exportMapOffset, 72));
        WU32(exportBundlesOffset, 0); // first entry index
        WU32(exportBundlesOffset + 4, 2); // entry count
        WU32(exportBundlesOffset + 8, 0); WU32(exportBundlesOffset + 12, 0); // create
        WU32(exportBundlesOffset + 16, 0); WU32(exportBundlesOffset + 20, 1); // serialize
        exportBlob.CopyTo(output, headerSize);
        return output;
    }

    private static IEnumerable<UAssetTreeNode> Flatten(IEnumerable<UAssetTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children)) yield return child;
        }
    }

    private static UAssetTreeNode Find(IEnumerable<UAssetTreeNode> nodes, string name) =>
        Flatten(nodes).First(node => node.Name == name);

    [Fact]
    public void CityHash64_AndScriptObjectHash_MatchKnownVectors()
    {
        Assert.Equal(16436542438370751598UL, ZenPackage.CityHash64(Encoding.ASCII.GetBytes("world")));
        Assert.Equal(0x5cf0a448b1c0c89cUL, ZenAssetAdapter.ScriptObjectHash("/Script/FortniteGame.FortWeaponRangedItemDefinition"));
        Assert.Equal(0x71e24a29987bd1edUL, ZenAssetAdapter.ScriptObjectHash("/Script/Engine.DataTable"));
    }

    [Theory]
    [InlineData(ZenLayoutKind.Ue5Modern)]
    [InlineData(ZenLayoutKind.Ue4Initial)]
    public void Zen_Open_Edit_Save_Reopen_PersistsValues(ZenLayoutKind layout)
    {
        using var workspace = new TempWorkspace();
        var fixture = BuildFixture(workspace, layout, layout == ZenLayoutKind.Ue5Modern ? "TestZen_UE5" : "TestZen_UE4");

        Assert.False(ZenPackage.HasLegacySignature(File.ReadAllBytes(fixture.AssetPath)));
        Assert.Equal(layout, fixture.Package.Layout);
        Assert.Contains("Zen-IoStore asset detected", fixture.Package.DetectionMessage);
        Assert.Equal((ulong)fixture.ExportBlob.Length, fixture.Package.ExportMap[0].CookedSerialSize);
        Assert.Equal(fixture.ExportBlob, fixture.Package.ExportBlobs[0]);

        UAssetOpenGuard.ValidateAssetFile(fixture.AssetPath);
        UAssetOpenGuard.ValidatePreflight(fixture.AssetPath);

        var open = UAssetWorkbench.Open(fixture.AssetPath, EngineVersion.UNKNOWN, fixture.MappingsPath);
        Assert.True(open.IsZenIoStore);
        Assert.False(open.IsZenRawMode);
        Assert.Contains("Zen-IoStore asset detected", open.ContainerFormat);
        Assert.Equal(1, open.ExportCount);
        Assert.Equal(1, open.ImportCount);
        Assert.Equal(layout == ZenLayoutKind.Ue5Modern ? EngineVersion.VER_UE5_8 : EngineVersion.VER_UE4_26, open.DetectedEngineVersion);

        var header = open.ReadHeaderFields();
        Assert.Contains(header, field => field.Label == "Container format" && field.Value.Contains("Zen-IoStore asset detected"));
        Assert.Contains(header, field => field.Group == "Zen" && field.Label == "Layout");
        var imports = open.ReadImports();
        Assert.Single(imports);
        Assert.Equal(ItemClass, imports[0].ObjectName);
        var exports = open.ReadExports();
        Assert.Single(exports);
        Assert.Equal(ItemClass, exports[0].ClassName);
        Assert.Equal(ExportName, exports[0].ObjectName);

        var tree = open.BuildExportTree(0);
        var flat = Flatten(tree).ToList();
        foreach (var expected in new[] { "MaxStackSize", "Weight", "IsEnabled", "Description", "Rarity", "Tags", "Stats", "Icon", "Values", "Damage", "Count" })
        {
            Assert.Contains(flat, node => node.Name == expected);
        }
        var maxStack = Find(tree, "MaxStackSize");
        Assert.True(maxStack.Editable);
        Assert.Equal("42", maxStack.Value);
        Assert.Equal("12.5", Find(tree, "Weight").Value);
        Assert.Equal("true", Find(tree, "IsEnabled").Value);
        Assert.Equal("Base description", Find(tree, "Description").Value);
        Assert.Equal("Legendary", Find(tree, "Rarity").Value);
        var statsNode = Find(tree, "Stats");
        Assert.Contains(Flatten(statsNode.Children), node => node.Name == "Damage" && node.Value == "31.5");
        Assert.Contains(Flatten(statsNode.Children), node => node.Name == "Count" && node.Value == "3");
        Assert.Contains(Flatten(Find(tree, "Tags").Children), node => node.Value == "Ammo");
        Assert.Contains(Flatten(Find(tree, "Values").Children), node => node.Value == "Ammo");

        open.SetValue(0, maxStack.Path, "99");
        open.SetValue(0, Find(tree, "Weight").Path, "27.25");
        open.SetValue(0, Find(tree, "IsEnabled").Path, "false");
        open.SetValue(0, Find(tree, "Description").Path, "Edited zen description");
        open.SetValue(0, Find(tree, "Rarity").Path, "Epic");

        var outputPath = workspace.PathOf(Path.Combine("out", "Edited.uasset"));
        var saved = open.SaveBinary(outputPath, splitExports: true);
        Assert.False(saved.SplitExports);
        Assert.Contains("Zen-IoStore", saved.Summary);
        Assert.Contains("read-back check passed", saved.Summary);
        Assert.True(File.Exists(outputPath));
        Assert.False(File.Exists(Path.ChangeExtension(outputPath, ".uexp")));
        var savedBytes = File.ReadAllBytes(outputPath);
        Assert.False(ZenPackage.HasLegacySignature(savedBytes));
        if (layout == ZenLayoutKind.Ue5Modern)
        {
            Assert.Equal(new byte[] { 0xC1, 0x83, 0x2A, 0x9E }, savedBytes[^4..]);
        }

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.UNKNOWN, fixture.MappingsPath);
        Assert.True(reopened.IsZenIoStore);
        var reopenedTree = reopened.BuildExportTree(0);
        Assert.Equal("99", Find(reopenedTree, "MaxStackSize").Value);
        Assert.Equal("27.25", Find(reopenedTree, "Weight").Value);
        Assert.Equal("false", Find(reopenedTree, "IsEnabled").Value);
        Assert.Equal("Edited zen description", Find(reopenedTree, "Description").Value);
        Assert.Equal("Epic", Find(reopenedTree, "Rarity").Value);
        Assert.Equal("31.5", Flatten(Find(reopenedTree, "Stats").Children).First(node => node.Name == "Damage").Value);
    }

    [Fact]
    public void Zen_WithoutMappings_OpensReadableRawAndPreservesBytesOnSave()
    {
        using var workspace = new TempWorkspace();
        var fixture = BuildFixture(workspace, ZenLayoutKind.Ue5Modern, "TestZen_Raw");

        var workbench = UAssetWorkbench.Open(fixture.AssetPath);
        Assert.True(workbench.IsZenIoStore);
        Assert.True(workbench.IsZenRawMode);
        Assert.Contains("Zen-IoStore asset detected", workbench.ContainerFormat);
        Assert.Contains("No mappings loaded", workbench.ZenRawModeReason);
        var header = workbench.ReadHeaderFields();
        Assert.Contains(header, field => field.Label == "Write support" && field.Value.Contains("raw mode"));
        Assert.Contains(header, field => field.Label == "Raw mode note" && field.Value.Contains(".usmap"));

        var tree = workbench.BuildExportTree(0);
        var raw = Flatten(tree).First(node => node.Type == "RawExport");
        Assert.False(raw.Editable);
        Assert.Contains("Raw binary export", raw.Hint);

        var outputPath = workspace.PathOf(Path.Combine("out", "RawCopy.uasset"));
        var saved = workbench.SaveBinary(outputPath, splitExports: false);
        Assert.Contains("Zen-IoStore", saved.Summary);
        var copy = ZenPackage.TryRead(outputPath, out var error);
        Assert.NotNull(copy);
        Assert.Null(error);
        Assert.Equal(fixture.ExportBlob, copy!.ExportBlobs[0]);
    }

    [Fact]
    public void Zen_RawMode_TranslatesExportReferences()
    {
        using var workspace = new TempWorkspace();
        var fixture = BuildFixture(workspace, ZenLayoutKind.Ue5Modern, "TestZen_Refs", withChildRawExport: true);
        Assert.Equal(2, fixture.Package.ExportMap.Count);
        Assert.Equal(1UL, fixture.Package.ExportMap[0].OuterIndex);
        Assert.Equal(ulong.MaxValue, fixture.Package.ExportMap[1].OuterIndex);

        var workbench = UAssetWorkbench.Open(fixture.AssetPath);
        Assert.True(workbench.IsZenRawMode);
        var exports = workbench.ReadExports();
        Assert.Equal(2, exports.Count);
        Assert.Equal("TestZenChildExport (export)", exports[0].Outer);
        Assert.Equal("(package)", exports[1].Outer);

        var outputPath = workspace.PathOf(Path.Combine("out", "Refs.uasset"));
        workbench.SaveBinary(outputPath, splitExports: false);
        var reopened = UAssetWorkbench.Open(outputPath);
        var reopenedExports = reopened.ReadExports();
        Assert.Equal(2, reopenedExports.Count);
        Assert.Equal("TestZenChildExport (export)", reopenedExports[0].Outer);
        Assert.Equal("(package)", reopenedExports[1].Outer);
        Assert.Equal(new byte[] { 0xC1, 0x83, 0x2A, 0x9E }, File.ReadAllBytes(outputPath)[^4..]);
    }

    [Fact]
    public void Zen_UnmatchedClassHash_ReportsHashAndMissingMappings()
    {
        using var workspace = new TempWorkspace();
        var unrelated = new SchemaSpec(BaseClass, ItemModule, null, ("OnlyField", Prop(EPropertyType.IntProperty)));
        var unknownHash = ZenAssetAdapter.ScriptObjectHash($"{ItemModule}.UnknownZenClass");
        var fixture = BuildFixture(workspace, ZenLayoutKind.Ue5Modern, "TestZen_Unknown", classHashOverride: unknownHash);
        var unrelatedPath = workspace.PathOf("Unrelated.usmap");
        WriteUsmap(unrelatedPath, [unrelated], TestEnums());

        var error = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(fixture.AssetPath, EngineVersion.UNKNOWN, unrelatedPath));
        Assert.Contains("Zen-IoStore asset detected", error.Message);
        Assert.Contains($"0x{unknownHash:x16}", error.Message);
        Assert.Contains("does not appear in the loaded mappings", error.Message);
        Assert.Contains(".usmap", error.Message);
    }

    [Fact]
    public void Zen_OpenGuard_AcceptsZenAndGivesZenSpecificRejectionForCorruptFiles()
    {
        using var workspace = new TempWorkspace();
        var fixture = BuildFixture(workspace, ZenLayoutKind.Ue5Modern, "TestZen_Guard");
        UAssetOpenGuard.ValidateAssetFile(fixture.AssetPath);
        UAssetOpenGuard.ValidatePreflight(fixture.AssetPath);

        var corruptPath = workspace.PathOf("CorruptZen.uasset");
        var corrupt = new byte[128];
        corrupt[0] = 0x7F; // not the legacy signature
        File.WriteAllBytes(corruptPath, corrupt);
        var error = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateAssetFile(corruptPath));
        Assert.Contains("no legacy UAsset signature (C1 83 2A 9E)", error.Message);
        Assert.Contains("not a valid Zen-IoStore package", error.Message);
        Assert.Contains("FModel", error.Message);
        Assert.DoesNotContain("does not start with the UAsset signature", error.Message);
    }

    [Fact]
    public void Zen_ItemStudio_RequiresMappingsAndReadsPropertiesWithMappings()
    {
        using var workspace = new TempWorkspace();
        var fixture = BuildFixture(workspace, ZenLayoutKind.Ue5Modern, "TestZen_Item");

        var rawWorkbench = UAssetWorkbench.Open(fixture.AssetPath);
        Assert.True(rawWorkbench.IsZenRawMode);
        Assert.Contains("Zen-IoStore asset detected", rawWorkbench.ContainerFormat);
        Assert.False(string.IsNullOrWhiteSpace(rawWorkbench.RawModeReason));
        var rawTree = ItemJsonService.ReadPropertyTree(fixture.AssetPath);
        Assert.Contains(rawTree, node => node.Type == "RawExport" && !node.Editable);
        Assert.NotEmpty(rawTree[0].Children);

        var tree = ItemJsonService.ReadPropertyTree(fixture.AssetPath, fixture.MappingsPath);
        Assert.Contains(tree, node => node.Name == "MaxStackSize" && node.DisplayValue == "42");
        Assert.Contains(tree, node => node.Name == "Description" && node.DisplayValue == "Base description");

        var jsonPath = workspace.PathOf("item.json");
        var exported = ItemJsonService.ExportJson(fixture.AssetPath, jsonPath, EngineVersion.UNKNOWN, fixture.MappingsPath);
        Assert.True(exported.Bytes > 100);
        var json = File.ReadAllText(jsonPath);
        Assert.Contains("MaxStackSize", json);
        Assert.Contains("Base description", json);
    }

    [Fact]
    public void RealFortnite1460ZenWeapon_WithModulelessMappings_ReadsTypedPropertiesAndResolvesImports()
    {
        Assert.True(File.Exists(RealWeaponPath), "Missing real fixture: " + RealWeaponPath);
        Assert.True(File.Exists(RealWeaponTrimmedMappingsPath), "Missing trimmed mappings: " + RealWeaponTrimmedMappingsPath);
        var sourceBytes = File.ReadAllBytes(RealWeaponPath);
        Assert.Equal(6432, sourceBytes.Length);
        Assert.Equal(RealWeaponSha256, Convert.ToHexString(SHA256.HashData(sourceBytes)).ToLowerInvariant());
        Assert.False(ZenPackage.HasLegacySignature(sourceBytes));

        // The trimmed 14.60 usmap keeps the real v0 format without PPTH module paths (the original bug trigger).
        var mappings = new Usmap(RealWeaponTrimmedMappingsPath);
        Assert.Null(mappings.Schemas["FortWeaponRangedItemDefinition"].ModulePath);
        var package = ZenPackage.TryRead(RealWeaponPath, out var zenError);
        Assert.NotNull(package);
        Assert.Null(zenError);
        Assert.Equal(ZenLayoutKind.Ue4Initial, package!.Layout);
        Assert.Equal(0x5cf0a448b1c0c89cUL, package.ExportMap[0].ClassIndex);

        var workbench = UAssetWorkbench.Open(RealWeaponPath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        Assert.True(workbench.IsZenIoStore);
        Assert.False(workbench.IsZenRawMode);
        Assert.Equal(1, workbench.ExportCount);
        Assert.Equal(11, workbench.ImportCount);

        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("FortWeaponRangedItemDefinition", export.ClassName);
        Assert.Equal("WID_Assault_AutoHigh_Athena_VR_Ore_T03", export.ObjectName);
        Assert.Equal(41, export.PropertyCount);

        var imports = workbench.ReadImports();
        Assert.Equal(11, imports.Count);
        var statImport = Assert.Single(imports, entry => entry.ObjectName == "AthenaRangedWeapons");
        Assert.Equal("PackageImport", statImport.ClassName);
        Assert.Equal("/Game/Athena/Items/Weapons/AthenaRangedWeapons", statImport.PackageName);
        Assert.Equal("/Game/Athena/Items/Weapons/AthenaRangedWeapons (import)", statImport.Outer);
        var lootImport = Assert.Single(imports, entry => entry.ObjectName == "LootLevelData");
        Assert.Equal("/Game/Items/Datatables/LootLevelData", lootImport.PackageName);
        var iconImport = Assert.Single(imports, entry => entry.ObjectName == "WID_Assault_Auto_SR_Ore_T06");
        Assert.Equal("/Game/Items/Weapons/Ranged/Assault/Auto_High/WID_Assault_Auto_SR_Ore_T06", iconImport.PackageName);
        Assert.Contains(imports, entry => entry.ClassName == "ScriptImport" && entry.ObjectName == "FortWeaponRangedItemDefinition" && entry.PackageName == "/Script/FortniteGame");
        Assert.Contains(imports, entry => entry.ClassName == "ScriptImport" && entry.ObjectName == "Default__FortWeaponRangedItemDefinition" && entry.PackageName == "/Script/FortniteGame");
        Assert.Contains(imports, entry => entry.ClassName == "ScriptImport" && entry.ObjectName == "GameplayTag" && entry.PackageName == "/Script/GameplayTags");
        Assert.Contains(imports, entry => entry.ClassName == "Package" && entry.ObjectName == "/Script/FortniteGame");
        Assert.Contains(imports, entry => entry.ClassName == "Package" && entry.ObjectName == "/Script/GameplayTags");

        var tree = workbench.BuildExportTree(0);
        Assert.Equal(41, tree.Count);
        var flat = Flatten(tree).ToList();
        foreach (var expected in new[]
                 {
                     "WeaponActorClass", "WeaponMeshOverride", "WeaponStatHandle", "BaseAlteration", "BaseCosmeticAlteration",
                     "PrimaryFireAbility", "AmmoData", "TriggerType", "ReticleCornerAngles", "AnalyticTags", "ActualAnalyticFNames",
                     "CreativeTagsHelper", "MiniMapViewableDistance", "MiniMapIconBrush", "LootLevelData", "PickupSkeletalMesh",
                     "PickupSound", "DropSound", "DisassembleDurabilityDegradeMinLootPercent", "DisassembleDurabilityDegradeMaxLootPercent",
                     "MinLevel", "Rarity", "Tier", "DisplayName", "Description", "SearchTags", "GameplayTags", "FrontendPreviewScale",
                     "StatList", "SmallPreviewImage", "LargePreviewImage", "FrontendPreviewPivotOffset", "FrontendPreviewInitialRotation",
                 })
        {
            Assert.Contains(flat, node => node.Name == expected);
        }

        Assert.Equal("AthenaRangedWeapons  [/Game/Athena/Items/Weapons/AthenaRangedWeapons] (import)", Find(tree, "DataTable").Value);
        Assert.Equal("Assault_Auto_Athena_VR_Ore_T03", Find(tree, "RowName").Value);
        Assert.Equal("Automatic", Find(tree, "TriggerType").Value);
        Assert.Equal("Epic", Find(tree, "Rarity").Value);
        Assert.Equal("IV", Find(tree, "Tier").Value);
        Assert.Equal("-1", Find(tree, "MinLevel").Value);
        Assert.True(Find(tree, "MinLevel").Editable);
        Assert.True(Find(tree, "Rarity").Editable);
        Assert.Equal(["0", "89", "179", "270"], Find(tree, "ReticleCornerAngles").Children.Select(child => child.Value).ToArray());
        Assert.Contains("Assault Rifle", Find(tree, "DisplayName").Value);
        Assert.Equal("1.01999998", Find(tree, "FrontendPreviewScale").Value);
        Assert.Contains("Gameplay.DamageSource.Weapon", Find(tree, "GameplayTags").Children.First().Value);

        var propertyTree = ItemJsonService.ReadPropertyTree(RealWeaponPath, RealWeaponTrimmedMappingsPath);
        Assert.Equal(41, propertyTree.Count);
        var statNode = Assert.Single(propertyTree, node => node.Name == "WeaponStatHandle");
        Assert.Contains(statNode.Children, child => child.Name == "DataTable" && child.DisplayValue == "AthenaRangedWeapons  [/Game/Athena/Items/Weapons/AthenaRangedWeapons]");
        Assert.Contains(statNode.Children, child => child.Name == "RowName" && child.DisplayValue == "Assault_Auto_Athena_VR_Ore_T03");
        var rarityNode = Assert.Single(propertyTree, node => node.Name == "Rarity");
        Assert.Equal("Epic", rarityNode.DisplayValue);
        Assert.True(rarityNode.Editable);
        var minLevelNode = Assert.Single(propertyTree, node => node.Name == "MinLevel");
        Assert.Equal("-1", minLevelNode.DisplayValue);
        Assert.True(minLevelNode.Editable);
        var tagsNode = Assert.Single(propertyTree, node => node.Name == "GameplayTags");
        Assert.Contains(tagsNode.Children, child => child.RawValue.Contains("phoebe.weapon.ranged.rifle"));
        var iconNode = Assert.Single(propertyTree, node => node.Name == "MiniMapIconBrush");
        Assert.Contains(iconNode.Children, child => child.Name == "ResourceObject" && child.DisplayValue == "WID_Assault_Auto_SR_Ore_T06  [/Game/Items/Weapons/Ranged/Assault/Auto_High/WID_Assault_Auto_SR_Ore_T06]");

        // Item Studio-style read: the real AthenaRangedWeapons fixture sits next to the weapon,
        // so WeaponStatHandle resolves and all 164 linked stat values are loaded.
        var record = WeaponAssetReader.ReadSingleForValidation(RealWeaponPath, RealWeaponTrimmedMappingsPath);
        Assert.Equal("FortWeaponRangedItemDefinition", record.ClassName);
        Assert.Equal("AthenaRangedWeapons", record.StatTableName);
        Assert.Equal("Assault_Auto_Athena_VR_Ore_T03", record.StatRowName);
        Assert.Equal("/Game/Athena/Items/Weapons/AthenaRangedWeapons", record.StatTableImportPath);
        Assert.True(record.HasLinkedStats);
        Assert.Equal(RealAssetPath("AthenaRangedWeapons.uasset"), record.StatTablePath);
        Assert.Equal("DataTable", record.StatTableClassName);
        Assert.DoesNotContain(record.Warnings, warning => warning.Contains("not in the scanned folder"));
        Assert.Equal(41 + 164, record.RawPropertyCount);
        var statProperties = record.Properties.Where(property => property.AssetRole == WeaponRoles.Stats).ToList();
        Assert.Equal(164, statProperties.Count);
        Assert.Equal("35", Assert.Single(statProperties, property => property.RawName == "DmgPB").RawValue);
        Assert.Equal("28", Assert.Single(statProperties, property => property.RawName == "DmgMid").RawValue);
        Assert.Equal("30", Assert.Single(statProperties, property => property.RawName == "ClipSize").RawValue);
        Assert.Equal(5.5, Assert.Single(statProperties, property => property.RawName == "FiringRate").NumericValue!.Value, 3);
        Assert.Equal(28, record.Stats.DamageMid!.Value, 3);
        var gameplayTagsProperty = Assert.Single(record.Properties, property => property.RawName == "GameplayTags");
        Assert.Contains("9 tag(s)", gameplayTagsProperty.DisplayValue);
        Assert.Contains(record.Properties, property => property.RawName == "AnalyticTags" && property.DisplayValue.Contains("2 tag(s)"));

        // Without a nearby table the handle stays unresolved and the warning explains why.
        using var isolatedWorkspace = new TempWorkspace();
        var isolatedPath = isolatedWorkspace.PathOf(Path.Combine("isolated", RealWeaponFileName));
        Directory.CreateDirectory(Path.GetDirectoryName(isolatedPath)!);
        File.Copy(RealWeaponPath, isolatedPath);
        var isolated = WeaponAssetReader.ReadSingleForValidation(isolatedPath, RealWeaponTrimmedMappingsPath);
        Assert.False(isolated.HasLinkedStats);
        Assert.Null(isolated.StatTablePath);
        Assert.Equal(41, isolated.RawPropertyCount);
        Assert.Contains(isolated.Warnings, warning =>
            warning.Contains("AthenaRangedWeapons") &&
            warning.Contains("/Game/Athena/Items/Weapons/AthenaRangedWeapons") &&
            warning.Contains("not in the scanned folder"));
    }

    [Fact]
    public void RealFortnite1460ZenWeapon_UnchangedSave_IsByteIdentical()
    {
        var sourceBytes = File.ReadAllBytes(RealWeaponPath);
        using var workspace = new TempWorkspace();
        foreach (var splitExports in new[] { false, true })
        {
            var workbench = UAssetWorkbench.Open(RealWeaponPath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
            var outputPath = workspace.PathOf($"unchanged-{splitExports}.uasset");
            var saved = workbench.SaveBinary(outputPath, splitExports);
            Assert.False(saved.SplitExports);
            Assert.Equal(RealWeaponSha256, saved.Sha256);
            Assert.Equal(sourceBytes, File.ReadAllBytes(outputPath));
            Assert.False(File.Exists(Path.ChangeExtension(outputPath, ".uexp")));
        }

        Assert.Equal(sourceBytes, File.ReadAllBytes(RealWeaponPath));
    }

    [Fact]
    public void RealFortnite1460ZenWeapon_EditSaveReopen_PersistsChangedValues()
    {
        var sourceBytes = File.ReadAllBytes(RealWeaponPath);
        var workbench = UAssetWorkbench.Open(RealWeaponPath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        var tree = workbench.BuildExportTree(0);
        var minLevel = Find(tree, "MinLevel");
        Assert.True(minLevel.Editable);
        Assert.Equal("-1", minLevel.Value);
        var rarity = Find(tree, "Rarity");
        Assert.True(rarity.Editable);
        Assert.Equal("Epic", rarity.Value);

        workbench.SetValue(0, minLevel.Path, "42");
        workbench.SetValue(0, rarity.Path, "Legendary");

        using var workspace = new TempWorkspace();
        var outputPath = workspace.PathOf(Path.Combine("out", "EditedWeapon.uasset"));
        var saved = workbench.SaveBinary(outputPath, splitExports: false);
        Assert.Contains("read-back check passed", saved.Summary);
        Assert.True(File.Exists(outputPath));
        Assert.False(File.Exists(Path.ChangeExtension(outputPath, ".uexp")));
        Assert.Equal(sourceBytes, File.ReadAllBytes(RealWeaponPath));
        Assert.NotEqual(sourceBytes, File.ReadAllBytes(outputPath));

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        Assert.True(reopened.IsZenIoStore);
        Assert.False(reopened.IsZenRawMode);
        Assert.Equal("FortWeaponRangedItemDefinition", Assert.Single(reopened.ReadExports()).ClassName);
        var reopenedTree = reopened.BuildExportTree(0);
        Assert.Equal(41, reopenedTree.Count);
        Assert.Equal("42", Find(reopenedTree, "MinLevel").Value);
        Assert.Equal("Legendary", Find(reopenedTree, "Rarity").Value);
        Assert.Equal("IV", Find(reopenedTree, "Tier").Value);
        Assert.Equal("Assault_Auto_Athena_VR_Ore_T03", Find(reopenedTree, "RowName").Value);
        Assert.Equal("AthenaRangedWeapons  [/Game/Athena/Items/Weapons/AthenaRangedWeapons] (import)", Find(reopenedTree, "DataTable").Value);

        var record = WeaponAssetReader.ReadSingleForValidation(outputPath, RealWeaponTrimmedMappingsPath);
        Assert.Equal("FortWeaponRangedItemDefinition", record.ClassName);
        Assert.Equal("Legendary", record.Rarity);
        Assert.Equal("AthenaRangedWeapons", record.StatTableName);
        Assert.Equal("Assault_Auto_Athena_VR_Ore_T03", record.StatRowName);
        var minLevelProperty = Assert.Single(record.Properties, property => property.RawName == "MinLevel");
        Assert.Equal("42", minLevelProperty.RawValue);
    }

    [Fact]
    public void RealFortnite1460ZenWeapon_WeaponModBuilder_EditStagesZenCopyAndReadsBack()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = Directory.CreateDirectory(workspace.PathOf("source")).FullName;
        var sourcePath = Path.Combine(sourceDir, RealWeaponFileName);
        File.Copy(RealWeaponPath, sourcePath);

        var reader = new WeaponAssetReader { MappingsPath = RealWeaponTrimmedMappingsPath };
        var scan = reader.Scan(sourceDir);
        Assert.Empty(scan.Issues);
        var target = Assert.Single(scan.Weapons);
        Assert.Equal("FortWeaponRangedItemDefinition", target.ClassName);
        Assert.Equal("AthenaRangedWeapons", target.StatTableName);
        Assert.False(target.HasLinkedStats);

        var changes = new List<WeaponChange>
        {
            WeaponModPlanner.PrepareChange(target, new WeaponPropertyEdit(WeaponRoles.Weapon, "MinLevel", "42")),
            WeaponModPlanner.PrepareChange(target, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary")),
        };
        Assert.Equal("Legendary", changes.Single(change => change.PropertyName == "Rarity").NewRaw);
        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = target,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = changes,
            ModName = "ZenEdit",
            WorkspaceRoot = workspace.PathOf("workspace"),
            MappingsPath = RealWeaponTrimmedMappingsPath,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.NotNull(result.PakPath);
        Assert.True(File.Exists(result.PakPath));
        Assert.Contains(result.Verification, line => line.Contains("Roundtrip weapon") && line.Contains("MinLevel=42") && line.Contains("Rarity=Legendary"));
        var stagedPath = WeaponModBuilder.GetStagePath(result.StagingDirectory, target.ContentRelativePath);
        Assert.True(File.Exists(stagedPath));
        Assert.False(File.Exists(Path.ChangeExtension(stagedPath, ".uexp")));
        Assert.NotNull(ZenPackage.TryRead(stagedPath, out _));

        var staged = UAssetWorkbench.Open(stagedPath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        Assert.True(staged.IsZenIoStore);
        Assert.Equal("FortWeaponRangedItemDefinition", Assert.Single(staged.ReadExports()).ClassName);
        var stagedTree = staged.BuildExportTree(0);
        Assert.Equal(41, stagedTree.Count);
        Assert.Equal("42", Find(stagedTree, "MinLevel").Value);
        Assert.Equal("Legendary", Find(stagedTree, "Rarity").Value);
        Assert.Equal("Assault_Auto_Athena_VR_Ore_T03", Find(stagedTree, "RowName").Value);
        Assert.Equal(File.ReadAllBytes(RealWeaponPath), File.ReadAllBytes(sourcePath));
    }

    [Theory]
    [InlineData("AthenaAmmoDataShells.uasset", "e393995670284ed5bc123a7cc46a25785cf04f3f44364cfce43e1df2f7703e0b", "FortAmmoItemDefinition", 23)]
    [InlineData("MI_Donut_Flag.uasset", "4456031af6f3a2c463a6b512b910a3945fda9349c4ca013e81110a20e1129c00", "MaterialInstanceConstant", 9)]
    [InlineData("m_monsterIntro_logo.uasset", "bebe766db71f6be6f5f384776a36dd37ba5a5d6f6ef4eeacf44514d052545ea5", "Material", 7)]
    [InlineData(RealWeaponFileName, RealWeaponSha256, "FortWeaponRangedItemDefinition", 41)]
    [InlineData("WID_Shotgun_Standard_Athena_SR_Ore_T03.uasset", "b1af003a80c5229c177611c2fdc752fa95a052ab369a3ac17c4a59d3f7b1ad37", "FortWeaponRangedItemDefinition", 45)]
    [InlineData("WID_Sniper_Auto_Suppressed_Scope_Athena_UC.uasset", "22cd2c49b271b685dc2b210856f111bf25d568ee18774a18c221becb92834a53", "FortWeaponRangedItemDefinition", 39)]
    public void RealFortnite1460ZenAssetPack_ReadsTypedPropertiesWithTrimmedMappings(
        string fileName, string expectedSha256, string expectedClass, int expectedProperties)
    {
        var sourcePath = RealAssetPath(fileName);
        Assert.True(File.Exists(sourcePath), "Missing real fixture: " + sourcePath);
        var sourceBytes = File.ReadAllBytes(sourcePath);
        Assert.Equal(expectedSha256, Convert.ToHexString(SHA256.HashData(sourceBytes)).ToLowerInvariant());

        var workbench = UAssetWorkbench.Open(sourcePath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        Assert.True(workbench.IsZenIoStore);
        Assert.False(workbench.IsZenRawMode);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal(expectedClass, export.ClassName);
        Assert.Equal(expectedProperties, export.PropertyCount);

        var imports = workbench.ReadImports();
        Assert.DoesNotContain(imports, entry => entry.ObjectName.StartsWith("PackageImport_0x", StringComparison.Ordinal));

        var tree = workbench.BuildExportTree(0);
        Assert.Equal(expectedProperties, tree.Count);
        Assert.DoesNotContain(Flatten(tree), node => node.Value.Contains("PackageImport_0x", StringComparison.Ordinal));

        var propertyTree = ItemJsonService.ReadPropertyTree(sourcePath, RealWeaponTrimmedMappingsPath);
        Assert.Equal(expectedProperties, propertyTree.Count);
        Assert.Equal(sourceBytes, File.ReadAllBytes(sourcePath));
    }

    [Theory]
    [InlineData("AthenaAmmoDataShells.uasset", "e393995670284ed5bc123a7cc46a25785cf04f3f44364cfce43e1df2f7703e0b")]
    [InlineData("MI_Donut_Flag.uasset", "4456031af6f3a2c463a6b512b910a3945fda9349c4ca013e81110a20e1129c00")]
    [InlineData("m_monsterIntro_logo.uasset", "bebe766db71f6be6f5f384776a36dd37ba5a5d6f6ef4eeacf44514d052545ea5")]
    [InlineData(RealWeaponFileName, RealWeaponSha256)]
    [InlineData("WID_Shotgun_Standard_Athena_SR_Ore_T03.uasset", "b1af003a80c5229c177611c2fdc752fa95a052ab369a3ac17c4a59d3f7b1ad37")]
    [InlineData("WID_Sniper_Auto_Suppressed_Scope_Athena_UC.uasset", "22cd2c49b271b685dc2b210856f111bf25d568ee18774a18c221becb92834a53")]
    public void RealFortnite1460ZenAssetPack_UnmodifiedSaveIsByteIdentical(string fileName, string expectedSha256)
    {
        using var workspace = new TempWorkspace();
        var sourcePath = RealAssetPath(fileName);
        Assert.True(File.Exists(sourcePath), "Missing real fixture: " + sourcePath);
        var sourceBytes = File.ReadAllBytes(sourcePath);
        Assert.Equal(expectedSha256, Convert.ToHexString(SHA256.HashData(sourceBytes)).ToLowerInvariant());

        var workbench = UAssetWorkbench.Open(sourcePath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        var outputPath = workspace.PathOf(Path.Combine("out", "Unchanged_" + fileName));
        var saved = workbench.SaveBinary(outputPath, splitExports: false);
        Assert.Equal(expectedSha256, saved.Sha256);
        Assert.True(File.Exists(outputPath));
        Assert.False(File.Exists(Path.ChangeExtension(outputPath, ".uexp")));
        Assert.Equal(sourceBytes, File.ReadAllBytes(outputPath));
        Assert.Equal(expectedSha256, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sourcePath))).ToLowerInvariant());
    }

    [Theory]
    [InlineData("AthenaAmmoDataShells.uasset", "Data[6]", "7", "7", 0)]
    [InlineData("m_monsterIntro_logo.uasset", "Data[1]", "BLEND_Opaque", "BLEND_Opaque", 5747)]
    [InlineData("MI_Donut_Flag.uasset", "Data[2]/Elements[0]/Fields[1]", "0.75", "0.75", 26059)]
    [InlineData(RealWeaponFileName, "Data[27]", "42", "42", 0)]
    [InlineData("WID_Shotgun_Standard_Athena_SR_Ore_T03.uasset", "Data[31]", "42", "42", 0)]
    [InlineData("WID_Sniper_Auto_Suppressed_Scope_Athena_UC.uasset", "Data[27]", "42", "42", 0)]
    public void RealFortnite1460ZenAssetPack_EditSaveReadBackPreservesSourceAndTrailer(
        string fileName, string editPath, string newValue, string expectedValue, int expectedTrailerBytes)
    {
        using var workspace = new TempWorkspace();
        var sourcePath = RealAssetPath(fileName);
        Assert.True(File.Exists(sourcePath), "Missing real fixture: " + sourcePath);
        var sourceBytes = File.ReadAllBytes(sourcePath);

        var workbench = UAssetWorkbench.Open(sourcePath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        Assert.Equal(expectedTrailerBytes, Assert.Single(workbench.ReadExports()).TrailingDataBytes);
        var tree = workbench.BuildExportTree(0);
        var target = Flatten(tree).First(node => node.Path == editPath);
        Assert.True(target.Editable);
        workbench.SetValue(0, editPath, newValue);

        var outputPath = workspace.PathOf(Path.Combine("out", "Edited_" + fileName));
        var saved = workbench.SaveBinary(outputPath, splitExports: false);
        Assert.Contains("read-back check passed", saved.Summary);
        Assert.True(File.Exists(outputPath));
        Assert.False(File.Exists(Path.ChangeExtension(outputPath, ".uexp")));
        Assert.NotEqual(sourceBytes, File.ReadAllBytes(outputPath));
        Assert.Equal(sourceBytes, File.ReadAllBytes(sourcePath));

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        Assert.Equal(expectedValue, Flatten(reopened.BuildExportTree(0)).First(node => node.Path == editPath).Value);

        var sourcePackage = ZenPackage.TryRead(sourcePath, out var sourceError);
        var editedPackage = ZenPackage.TryRead(outputPath, out var editedError);
        Assert.NotNull(sourcePackage);
        Assert.Null(sourceError);
        Assert.NotNull(editedPackage);
        Assert.Null(editedError);
        var mappings = new Usmap(RealWeaponTrimmedMappingsPath);
        var sourceTrailing = Assert.Single(ZenAssetAdapter.Bind(sourcePackage!, mappings, EngineVersion.UNKNOWN).ExportTrailingData);
        var editedTrailing = Assert.Single(ZenAssetAdapter.Bind(editedPackage!, mappings, EngineVersion.UNKNOWN).ExportTrailingData);
        Assert.Equal(expectedTrailerBytes, sourceTrailing.Length);
        Assert.Equal(sourceTrailing, editedTrailing);
    }

    [Fact]
    public void RealFortnite1460ZenAmmo_IsTypedItemDefinitionWithEditableValues()
    {
        var sourcePath = RealAssetPath("AthenaAmmoDataShells.uasset");
        var workbench = UAssetWorkbench.Open(sourcePath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("FortAmmoItemDefinition", export.ClassName);
        Assert.Equal("AthenaAmmoDataShells", export.ObjectName);
        Assert.Equal(23, export.PropertyCount);
        var tree = workbench.BuildExportTree(0);
        Assert.Equal("4", Find(tree, "DropCount").Value);
        Assert.True(Find(tree, "DropCount").Editable);
        Assert.Equal("5000", Find(tree, "MiniMapViewableDistance").Value);
        Assert.Equal("Common", Find(tree, "Rarity").Value);
        Assert.True(Find(tree, "Rarity").Editable);
        Assert.Contains("Ammo: Shells", Find(tree, "DisplayName").Value);
        Assert.Contains("Ammo_Shotgun01", Find(tree, "PickupStaticMesh").Value);
    }

    [Fact]
    public void RealFortnite1460ZenMaterial_ReadsReadableMaterialInputsAndPreservesOpaqueTrailer()
    {
        var sourcePath = RealAssetPath("m_monsterIntro_logo.uasset");
        var workbench = UAssetWorkbench.Open(sourcePath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("Material", export.ClassName);
        Assert.Equal(7, export.PropertyCount);
        Assert.Equal(5747, export.TrailingDataBytes);
        var tree = workbench.BuildExportTree(0);
        var materialInput = Assert.Single(Flatten(tree), node => node.Path == "Data[0]/Fields[0]");
        Assert.StartsWith("Struct · ColorMaterialInput", materialInput.Type);
        Assert.Contains("ExpressionName=MaterialExpressionMultiply_0", materialInput.Value);
        Assert.Contains("OutputIndex=0", materialInput.Value);
        Assert.Contains("InputName=None", materialInput.Value);
        Assert.Contains("Mask=0 (R=0, G=0, B=0, A=0)", materialInput.Value);
        Assert.Contains("Constant=Color(R=0, G=0, B=0, A=0)", materialInput.Value);
        Assert.False(materialInput.Editable);
        Assert.Equal("BLEND_Translucent", Find(tree, "BlendMode").Value);
        Assert.True(Find(tree, "BlendMode").Editable);
        Assert.Contains(Flatten(tree), node => node.Value.Contains("Smasher_Logo", StringComparison.Ordinal));

        var itemStudioTree = ItemJsonService.ReadPropertyTree(sourcePath, RealWeaponTrimmedMappingsPath);
        var emissive = Assert.Single(itemStudioTree, node => node.Name == "EmissiveColor");
        Assert.Contains(emissive.Children, node =>
            node.DisplayValue.Contains("ExpressionName=MaterialExpressionMultiply_0", StringComparison.Ordinal) &&
            node.DisplayValue.Contains("OutputIndex=0", StringComparison.Ordinal) &&
            node.DisplayValue.Contains("Constant=Color(R=0, G=0, B=0, A=0)", StringComparison.Ordinal));
    }

    [Fact]
    public void RealFortnite1460ZenMaterialInstance_ResolvesAllImportsAndListsParameters()
    {
        var sourcePath = RealAssetPath("MI_Donut_Flag.uasset");
        var workbench = UAssetWorkbench.Open(sourcePath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("MaterialInstanceConstant", export.ClassName);
        Assert.Equal(9, export.PropertyCount);
        Assert.Equal(26059, export.TrailingDataBytes);

        var imports = workbench.ReadImports();
        Assert.Contains(imports, entry => entry.ObjectName == "Black" && entry.PackageName == "/Engine/EngineResources/Black_Low");
        Assert.Contains(imports, entry => entry.ObjectName == "windsock_rgb_PivotPos_a_ParentIndexInt_UV_2" && entry.PackageName == "/Game/Environments/Props/ArcticBase/Textures/windsock_rgb_PivotPos_a_ParentIndexInt_UV_2");
        Assert.Contains(imports, entry => entry.ObjectName == "windsock_rgb_XVector_a_XExtentDividedby2048reaches2048_UV_2" && entry.PackageName == "/Game/Environments/Props/ArcticBase/Textures/windsock_rgb_XVector_a_XExtentDividedby2048reaches2048_UV_2");
        Assert.DoesNotContain(imports, entry => entry.ObjectName.StartsWith("PackageImport_0x", StringComparison.Ordinal));

        var tree = workbench.BuildExportTree(0);
        Assert.Equal(25, Find(tree, "ScalarParameterValues").Children.Count);
        Assert.Equal(2, Find(tree, "VectorParameterValues").Children.Count);
        Assert.Equal(8, Find(tree, "TextureParameterValues").Children.Count);
        var flat = Flatten(tree).ToList();
        Assert.Contains(flat, node => node.Value.Contains("Black  [/Engine/EngineResources/Black_Low]", StringComparison.Ordinal));
        Assert.Contains(flat, node => node.Value.Contains("windsock_rgb_PivotPos_a_ParentIndexInt_UV_2", StringComparison.Ordinal));
        Assert.Contains(flat, node => node.Value.Contains("windsock_rgb_XVector_a_XExtentDividedby2048reaches2048_UV_2", StringComparison.Ordinal));
        Assert.Contains(flat, node => node.Name == "Name" && node.Value == "BaseColorFresnelAmount");
        Assert.Equal("0.119999997", Flatten(tree).First(node => node.Path == "Data[2]/Elements[0]/Fields[1]").Value);
        Assert.True(Flatten(tree).First(node => node.Path == "Data[2]/Elements[0]/Fields[1]").Editable);
        Assert.Equal("Fortress_BaseMaterial_WithNormal  [/Game/Packages/Fortress_SharedMaterials/MaterialInstances/Fortress_BaseMaterial_WithNormal] (import)", Find(tree, "Parent").Value);
    }

    [Theory]
    [InlineData("WID_Shotgun_Standard_Athena_SR_Ore_T03.uasset", "Shotgun_Standard_Athena_SR_Ore_T03", 45)]
    [InlineData("WID_Sniper_Auto_Suppressed_Scope_Athena_UC.uasset", "Sniper_Auto_Scope_Suppressed_Athena_UC_Ore_T03", 39)]
    public void RealFortnite1460ZenWeapon_WeaponModBuilder_EditBuildsPakAndReadsBack(
        string fileName, string expectedRowName, int expectedProperties)
    {
        using var workspace = new TempWorkspace();
        var sourcePath = RealAssetPath(fileName);
        var sourceDir = Directory.CreateDirectory(workspace.PathOf("source")).FullName;
        var copiedSourcePath = Path.Combine(sourceDir, fileName);
        File.Copy(sourcePath, copiedSourcePath);

        var reader = new WeaponAssetReader { MappingsPath = RealWeaponTrimmedMappingsPath };
        var scan = reader.Scan(sourceDir);
        Assert.Empty(scan.Issues);
        var target = Assert.Single(scan.Weapons);
        Assert.Equal("FortWeaponRangedItemDefinition", target.ClassName);
        Assert.Equal(expectedRowName, target.StatRowName);

        var changes = new List<WeaponChange>
        {
            WeaponModPlanner.PrepareChange(target, new WeaponPropertyEdit(WeaponRoles.Weapon, "MinLevel", "42")),
        };
        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = target,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = changes,
            ModName = "ZenEdit",
            WorkspaceRoot = workspace.PathOf("workspace"),
            MappingsPath = RealWeaponTrimmedMappingsPath,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.NotNull(result.PakPath);
        Assert.True(File.Exists(result.PakPath));
        Assert.Contains(result.Verification, line => line.Contains("Roundtrip weapon") && line.Contains("MinLevel=42"));
        Assert.Contains(result.Verification, line => line.Contains("PakReader") && line.Contains("byte-for-byte"));
        var stagedPath = WeaponModBuilder.GetStagePath(result.StagingDirectory, target.ContentRelativePath);
        Assert.True(File.Exists(stagedPath));
        Assert.False(File.Exists(Path.ChangeExtension(stagedPath, ".uexp")));
        Assert.NotNull(ZenPackage.TryRead(stagedPath, out _));

        var staged = UAssetWorkbench.Open(stagedPath, EngineVersion.UNKNOWN, RealWeaponTrimmedMappingsPath);
        Assert.True(staged.IsZenIoStore);
        var stagedTree = staged.BuildExportTree(0);
        Assert.Equal(expectedProperties, stagedTree.Count);
        Assert.Equal("42", Find(stagedTree, "MinLevel").Value);
        var record = WeaponAssetReader.ReadSingleForValidation(stagedPath, RealWeaponTrimmedMappingsPath);
        Assert.Equal(expectedRowName, record.StatRowName);
        Assert.Equal(File.ReadAllBytes(sourcePath), File.ReadAllBytes(copiedSourcePath));
    }

    [RealFixtureFact("fortnite-14.60.usmap")]
    public void RealFortnite1460ZenWeapon_WithFullFortniteUsmap_ReadsAllProperties()
    {
        var workbench = UAssetWorkbench.Open(RealWeaponPath, EngineVersion.UNKNOWN, RealWeaponFullMappingsPath);
        Assert.True(workbench.IsZenIoStore);
        Assert.False(workbench.IsZenRawMode);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("FortWeaponRangedItemDefinition", export.ClassName);
        Assert.Equal(41, export.PropertyCount);
        var tree = workbench.BuildExportTree(0);
        Assert.Equal(41, tree.Count);
        Assert.Equal("-1", Find(tree, "MinLevel").Value);
        Assert.Equal("Assault_Auto_Athena_VR_Ore_T03", Find(tree, "RowName").Value);
        var record = WeaponAssetReader.ReadSingleForValidation(RealWeaponPath, RealWeaponFullMappingsPath);
        Assert.Equal("AthenaRangedWeapons", record.StatTableName);
        Assert.Equal("/Game/Athena/Items/Weapons/AthenaRangedWeapons", record.StatTableImportPath);
    }
}
