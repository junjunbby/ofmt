using System.Buffers.Binary;
using System.Text;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Tests;

public sealed class UsmapToolsTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("round8-usmap");
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public string Path(string name) => System.IO.Path.Combine(Root, name);

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private sealed record PropSpec(
        EPropertyType Type,
        string? Name = null,
        EPropertyType? InnerType = null,
        EPropertyType? ValueType = null);

    private sealed record SchemaSpec(string Name, string? Super, params (string Name, PropSpec Property)[] Properties);

    private static PropSpec IntProp() => new(EPropertyType.IntProperty);
    private static PropSpec FloatProp() => new(EPropertyType.FloatProperty);
    private static PropSpec StringProp() => new(EPropertyType.StrProperty);
    private static PropSpec StructProp(string structName) => new(EPropertyType.StructProperty, structName);
    private static PropSpec EnumProp(string enumName) => new(EPropertyType.EnumProperty, enumName, EPropertyType.ByteProperty);

    private static void WriteUsmap(
        string path,
        IReadOnlyList<string> names,
        IReadOnlyList<(string Name, string[] Values)> enums,
        IReadOnlyList<SchemaSpec> schemas)
    {
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < names.Count; i++)
        {
            if (names[i].Length > 255)
            {
                throw new InvalidOperationException("Synthetic usmap names must fit one byte in format v0.");
            }

            index[names[i]] = i;
        }

        int NameIndex(string name)
        {
            if (!index.TryGetValue(name, out var value))
            {
                throw new InvalidOperationException($"Synthetic usmap name '{name}' is missing from the name list.");
            }

            return value;
        }

        using var payloadStream = new MemoryStream();
        using (var writer = new BinaryWriter(payloadStream, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write(names.Count);
            foreach (var name in names)
            {
                var bytes = Encoding.ASCII.GetBytes(name);
                writer.Write((byte)bytes.Length);
                writer.Write(bytes);
            }

            writer.Write(enums.Count);
            foreach (var (enumName, values) in enums)
            {
                writer.Write(NameIndex(enumName));
                writer.Write((byte)values.Length);
                foreach (var value in values)
                {
                    writer.Write(NameIndex(value));
                }
            }

            writer.Write(schemas.Count);
            foreach (var schema in schemas)
            {
                writer.Write(NameIndex(schema.Name));
                writer.Write(schema.Super is null ? -1 : NameIndex(schema.Super));
                writer.Write((ushort)schema.Properties.Length);
                writer.Write((ushort)schema.Properties.Length);
                for (var i = 0; i < schema.Properties.Length; i++)
                {
                    var (propertyName, property) = schema.Properties[i];
                    writer.Write((ushort)i);
                    writer.Write((byte)1); // ArraySize
                    writer.Write(NameIndex(propertyName));
                    WritePropData(writer, property);
                }
            }
        }

        void WritePropData(BinaryWriter writer, PropSpec property)
        {
            writer.Write((byte)property.Type);
            switch (property.Type)
            {
                case EPropertyType.EnumProperty:
                    WritePropData(writer, new PropSpec(property.InnerType ?? EPropertyType.ByteProperty));
                    writer.Write(NameIndex(property.Name ?? throw new InvalidOperationException("Enum property needs a name.")));
                    break;
                case EPropertyType.StructProperty:
                    writer.Write(NameIndex(property.Name ?? throw new InvalidOperationException("Struct property needs a name.")));
                    break;
                case EPropertyType.ArrayProperty:
                case EPropertyType.SetProperty:
                case EPropertyType.OptionalProperty:
                    WritePropData(writer, new PropSpec(property.InnerType ?? EPropertyType.IntProperty));
                    break;
                case EPropertyType.MapProperty:
                    WritePropData(writer, new PropSpec(property.InnerType ?? EPropertyType.NameProperty));
                    WritePropData(writer, new PropSpec(property.ValueType ?? EPropertyType.IntProperty));
                    break;
                case EPropertyType.ByteProperty:
                case EPropertyType.BoolProperty:
                case EPropertyType.IntProperty:
                case EPropertyType.FloatProperty:
                case EPropertyType.ObjectProperty:
                case EPropertyType.NameProperty:
                case EPropertyType.DoubleProperty:
                case EPropertyType.StrProperty:
                case EPropertyType.TextProperty:
                case EPropertyType.SoftObjectProperty:
                case EPropertyType.Int64Property:
                case EPropertyType.UInt32Property:
                case EPropertyType.Int16Property:
                case EPropertyType.Int8Property:
                    break;
                default:
                    throw new InvalidOperationException($"Synthetic writer does not implement property data for {property.Type}.");
            }
        }

        var payload = payloadStream.ToArray();
        using var stream = File.Create(path);
        using var header = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        header.Write((ushort)0x30C4);
        header.Write((byte)UsmapVersion.Initial);
        header.Write((byte)ECompressionMethod.None);
        header.Write((uint)payload.Length);
        header.Write((uint)payload.Length);
        header.Write(payload);
    }

    private static string[] NamesFor(params SchemaSpec[] schemas) =>
        schemas.SelectMany(schema => new[] { schema.Name, schema.Super ?? string.Empty }
                .Concat(schema.Properties.Select(property => property.Name))
                .Concat(schema.Properties.SelectMany(property => ExtraNames(property.Property))))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private static IEnumerable<string> ExtraNames(PropSpec property)
    {
        if (property.Name is not null)
        {
            yield return property.Name;
        }

        if (property.InnerType is not null)
        {
            foreach (var name in ExtraNames(new PropSpec(property.InnerType.Value)))
            {
                yield return name;
            }
        }

        if (property.ValueType is not null)
        {
            foreach (var name in ExtraNames(new PropSpec(property.ValueType.Value)))
            {
                yield return name;
            }
        }
    }

    private static string[] Merge(params object[] groups) =>
        groups.SelectMany(group => group switch
        {
            string[] array => array,
            string value => [value],
            _ => throw new InvalidOperationException("Unsupported group."),
        }).Distinct(StringComparer.Ordinal).ToArray();

    private static void WriteUnversionedHeader(string path, int ue4 = 0, int ue5 = 0)
    {
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(0x9E2A83C1u);
        writer.Write(-9); // LegacyFileVersion <= -8: header contains UE5 version
        writer.Write(0);  // LegacyUE3Version
        writer.Write(ue4);
        writer.Write(ue5);
        writer.Write(0); // padding so the file is not only a header fragment
    }

    [Fact]
    public void SyntheticUsmap_WithNamesEnumsSchemas_IsParsedByUAssetApi()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.Path("synthetic.usmap");
        var enums = new (string, string[])[]
        {
            ("EFortRarity", ["Common", "Rare", "Legendary"]),
        };
        var schemas = new[]
        {
            new SchemaSpec("FortItemRow", null,
                ("MaxStackSize", IntProp()),
                ("Name", StringProp()),
                ("Rarity", EnumProp("EFortRarity")),
                ("Vector", StructProp("Vector"))),
            new SchemaSpec("FortRangedWeaponStats", "FortItemRow", ("DmgPB", FloatProp())),
        };
        WriteUsmap(path, Merge(NamesFor(schemas), enums[0].Item2), enums, schemas);

        var mappings = new Usmap(path);
        Assert.Equal(UsmapVersion.Initial, mappings.Version);
        Assert.Contains("FortRangedWeaponStats", mappings.NameMap);
        Assert.Contains("EFortRarity", mappings.NameMap);
        Assert.Equal(3, mappings.EnumMap["EFortRarity"].Values.Count);
        Assert.Equal("Legendary", mappings.EnumMap["EFortRarity"].Values[2]);
        Assert.Equal(2, mappings.Schemas.Count);

        var row = mappings.Schemas["FortItemRow"];
        Assert.Equal(4, row.Properties.Count);
        Assert.Equal("MaxStackSize", row.Properties[0].Name);
        Assert.Equal("EnumProperty", row.Properties[2].PropertyData.Type.ToString());
        Assert.Equal("EFortRarity", ((UsmapEnumData)row.Properties[2].PropertyData).Name);
        Assert.Equal("Vector", ((UsmapStructData)row.Properties[3].PropertyData).StructType);

        var weapon = mappings.Schemas["FortRangedWeaponStats"];
        Assert.Equal("FortItemRow", weapon.SuperType);
        Assert.Equal("DmgPB", weapon.Properties[0].Name);

        var description = UsmapTools.DescribeMappings(path);
        Assert.Contains("format v0", description);
        Assert.Contains("11 name(s)", description);
        Assert.Contains("1 enum(s)", description);
        Assert.Contains("2 schema(s)", description);
    }

    [Fact]
    public void Compare_IdenticalFiles_ReportsNoDifferences()
    {
        using var workspace = new TempWorkspace();
        var left = workspace.Path("left.usmap");
        var right = workspace.Path("right.usmap");
        var schemas = new[] { new SchemaSpec("Row", null, ("Count", IntProp())) };
        var names = Merge(NamesFor(schemas), "EMode", "EnumValue");
        WriteUsmap(left, names, [("EMode", ["EnumValue"])], schemas);
        File.Copy(left, right);

        var result = UsmapTools.Compare(left, right);
        Assert.True(result.VersionsMatch);
        Assert.Contains("format v0", result.LeftVersionLabel);
        Assert.Equal(0, result.AddedCount);
        Assert.Equal(0, result.RemovedCount);
        Assert.Equal(0, result.ChangedCount);
        Assert.Empty(result.AllChanges);
        Assert.Contains("identical versions and entries", result.Summary);
    }

    [Fact]
    public void Compare_ContentDifferences_ListsAddedRemovedAndChangedEntries()
    {
        using var workspace = new TempWorkspace();
        var left = workspace.Path("left.usmap");
        var right = workspace.Path("right.usmap");

        var leftSchemas = new[]
        {
            new SchemaSpec("SharedSchema", null, ("SharedProp", IntProp()), ("ChangedProp", IntProp())),
            new SchemaSpec("OnlyLeftSchema", null, ("LeftProp", IntProp())),
        };
        var rightSchemas = new[]
        {
            new SchemaSpec("SharedSchema", null, ("SharedProp", IntProp()), ("ChangedProp", FloatProp())),
            new SchemaSpec("OnlyRightSchema", null, ("RightProp", StringProp())),
        };

        var leftNames = Merge(NamesFor(leftSchemas), new[] { "LeftOnlyName", "SharedEnum", "RemovedEnum", "SharedEnumValue", "LeftEnumValue" });
        var rightNames = Merge(NamesFor(rightSchemas), new[] { "RightOnlyName", "SharedEnum", "AddedEnum", "SharedEnumValue", "RightEnumValue", "AddedEnumValue" });
        var leftEnums = new (string, string[])[]
        {
            ("SharedEnum", ["SharedEnumValue", "LeftEnumValue"]),
            ("RemovedEnum", ["LeftEnumValue"]),
        };
        var rightEnums = new (string, string[])[]
        {
            ("SharedEnum", ["SharedEnumValue", "RightEnumValue"]),
            ("AddedEnum", ["AddedEnumValue"]),
        };
        WriteUsmap(left, leftNames, leftEnums, leftSchemas);
        WriteUsmap(right, rightNames, rightEnums, rightSchemas);

        var result = UsmapTools.Compare(left, right);
        Assert.True(result.VersionsMatch);

        Assert.Contains(result.NameChanges, change => change.Kind == "Name" && change.Name == "LeftOnlyName" && change.Change == "Removed");
        Assert.Contains(result.NameChanges, change => change.Kind == "Name" && change.Name == "RightOnlyName" && change.Change == "Added");
        Assert.Contains(result.NameChanges, change => change.Name == "RemovedEnum" && change.Change == "Removed");

        Assert.Contains(result.EnumChanges, change => change.Kind == "Enum" && change.Name == "SharedEnum" && change.Change == "Changed" && change.LeftValue.Contains("LeftEnumValue") && change.RightValue.Contains("RightEnumValue"));
        Assert.Contains(result.EnumChanges, change => change.Name == "AddedEnum" && change.Change == "Added");
        Assert.Contains(result.EnumChanges, change => change.Name == "RemovedEnum" && change.Change == "Removed");

        Assert.Contains(result.SchemaChanges, change => change.Kind == "Schema" && change.Name == "SharedSchema" && change.Change == "Changed" && change.LeftValue.Contains("ChangedProp:IntProperty") && change.RightValue.Contains("ChangedProp:FloatProperty"));
        Assert.Contains(result.SchemaChanges, change => change.Name == "OnlyRightSchema" && change.Change == "Added" && change.RightValue.Contains("RightProp:StrProperty"));
        Assert.Contains(result.SchemaChanges, change => change.Name == "OnlyLeftSchema" && change.Change == "Removed");

        // OnlyLeftSchema/RightOnlySchema add schema/property names on the right and remove names on the left.
        Assert.True(result.AddedCount >= 3, $"AddedCount was {result.AddedCount}");
        Assert.True(result.RemovedCount >= 3, $"RemovedCount was {result.RemovedCount}");
        Assert.True(result.ChangedCount >= 2, $"ChangedCount was {result.ChangedCount}");
        Assert.Equal(result.NameChanges.Count + result.EnumChanges.Count + result.SchemaChanges.Count, result.AllChanges.Count);
        Assert.Contains("entries +", result.Summary);
        Assert.Contains("added", result.Summary);
        Assert.Contains("removed", result.Summary);
        Assert.Contains("changed", result.Summary);
    }

    [Fact]
    public void Compare_VersionDifferences_AreReported()
    {
        using var workspace = new TempWorkspace();
        var left = workspace.Path("left.usmap");
        var right = workspace.Path("right.usmap");
        var schemas = new[] { new SchemaSpec("Row", null, ("Count", IntProp())) };
        var names = NamesFor(schemas);
        WriteUsmap(left, names, Array.Empty<(string, string[])>(), schemas);
        File.Copy(left, right);

        Usmap.PatchUsmapWithVersion(left, EngineVersion.VER_UE4_26);
        Usmap.PatchUsmapWithVersion(right, EngineVersion.VER_UE4_27);

        var result = UsmapTools.Compare(left, right);
        Assert.False(result.VersionsMatch);
        Assert.Contains(result.VersionDifferences, line => line.Contains("UE4 object version") && line.Contains("519") && line.Contains("522"));
        Assert.Contains("519", result.LeftVersionLabel);
        Assert.Contains("522", result.RightVersionLabel);
        Assert.Empty(result.AllChanges);
        Assert.Contains("versions differ", result.Summary);
        Assert.Contains("entries are identical", result.Summary);
    }

    [Fact]
    public void CheckAsset_VersionedAsset_MatchesAndMismatchesByHeaderVersion()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: true);
        var schemas = new[] { new SchemaSpec("Row", null, ("Count", IntProp())) };
        var map426 = workspace.Path("map426.usmap");
        WriteUsmap(map426, NamesFor(schemas), Array.Empty<(string, string[])>(), schemas);
        Usmap.PatchUsmapWithVersion(map426, EngineVersion.VER_UE4_26);
        var map427 = workspace.Path("map427.usmap");
        File.Copy(map426, map427);
        Usmap.PatchUsmapWithVersion(map427, EngineVersion.VER_UE4_27);

        var good = UsmapTools.CheckAsset(map426, fixture.ItemsTablePath);
        Assert.True(good.Compatible, good.Summary);
        Assert.False(good.AssetIsUnversioned);
        Assert.Equal(519, good.MappingObjectVersionUE4);
        Assert.Equal(519, good.AssetObjectVersionUE4);
        Assert.Empty(good.Issues);
        Assert.Contains("Mappings fit", good.Summary);
        Assert.Contains("No version mismatch", good.Summary);

        var bad = UsmapTools.CheckAsset(map427, fixture.ItemsTablePath);
        Assert.False(bad.Compatible);
        Assert.Contains(bad.Issues, issue => issue.Contains("522") && issue.Contains("519"));
        Assert.Contains("do NOT fit", bad.Summary);
        Assert.Contains("Fix:", bad.Summary);
        Assert.Contains("patch-usmap", bad.Summary);

        var engineChecked = UsmapTools.CheckAsset(map426, fixture.ItemsTablePath, EngineVersion.VER_UE4_27);
        Assert.False(engineChecked.Compatible);
        Assert.Contains(engineChecked.Issues, issue => issue.Contains("needs UE4 object version 522"));
    }

    [Fact]
    public void CheckAsset_UnversionedAsset_NeedsVersionedMappingsAndUsesRequestedEngine()
    {
        using var workspace = new TempWorkspace();
        var asset = workspace.Path("unversioned.uasset");
        WriteUnversionedHeader(asset);

        var v0 = workspace.Path("v0.usmap");
        var schemas = new[] { new SchemaSpec("Row", null, ("Count", IntProp())) };
        WriteUsmap(v0, NamesFor(schemas), Array.Empty<(string, string[])>(), schemas);

        var unpatched = UsmapTools.CheckAsset(v0, asset);
        Assert.False(unpatched.Compatible);
        Assert.True(unpatched.AssetIsUnversioned);
        Assert.Contains(unpatched.Issues, issue => issue.Contains("no UE4 object version"));
        Assert.Contains("patch-usmap", unpatched.Summary);

        var map426 = workspace.Path("map426.usmap");
        File.Copy(v0, map426);
        Usmap.PatchUsmapWithVersion(map426, EngineVersion.VER_UE4_26);
        var patched = UsmapTools.CheckAsset(map426, asset);
        Assert.True(patched.Compatible, patched.Summary);
        Assert.True(patched.AssetIsUnversioned);
        Assert.Equal(519, patched.MappingObjectVersionUE4);
        Assert.Equal(0, patched.AssetObjectVersionUE4);
        Assert.Contains("unversioned asset", patched.Summary);

        var wrongEngine = UsmapTools.CheckAsset(map426, asset, EngineVersion.VER_UE4_27);
        Assert.False(wrongEngine.Compatible);
        Assert.Contains(wrongEngine.Issues, issue => issue.Contains("needs UE4 object version 522"));

        var splitUexp = Path.ChangeExtension(asset, ".uexp");
        File.WriteAllBytes(splitUexp, [1, 2, 3, 4]);
        var viaUexp = UsmapTools.CheckAsset(map426, splitUexp);
        Assert.True(viaUexp.Compatible);
        Assert.EndsWith("unversioned.uasset", viaUexp.AssetPath);
    }

    [Fact]
    public void Errors_MissingAndCorruptFiles_AreClear()
    {
        using var workspace = new TempWorkspace();
        var missingUsmap = workspace.Path("missing.usmap");
        var missingError = Assert.Throws<FileNotFoundException>(() => UsmapTools.Compare(missingUsmap, missingUsmap));
        Assert.Contains("not found", missingError.Message);

        var notUsmap = workspace.Path("notes.txt");
        File.WriteAllText(notUsmap, "hello");
        var extensionError = Assert.Throws<InvalidOperationException>(() => UsmapTools.Compare(notUsmap, notUsmap));
        Assert.Contains(".usmap", extensionError.Message);

        var corrupt = workspace.Path("corrupt.usmap");
        File.WriteAllBytes(corrupt, [1, 2, 3, 4]);
        var corruptError = Assert.Throws<InvalidDataException>(() => UsmapTools.Compare(corrupt, corrupt));
        Assert.Contains("could not be read as a left .usmap file", corruptError.Message);
        Assert.Contains("complete, uncompressed", corruptError.Message);

        var validMap = workspace.Path("valid.usmap");
        var schemas = new[] { new SchemaSpec("Row", null, ("Count", IntProp())) };
        WriteUsmap(validMap, NamesFor(schemas), Array.Empty<(string, string[])>(), schemas);
        Usmap.PatchUsmapWithVersion(validMap, EngineVersion.VER_UE4_26);

        var missingAsset = Assert.Throws<FileNotFoundException>(() => UsmapTools.CheckAsset(validMap, workspace.Path("missing.uasset")));
        Assert.Contains("Asset file not found", missingAsset.Message);

        var corruptAsset = workspace.Path("corrupt.uasset");
        File.WriteAllBytes(corruptAsset, [0xAA, 0xBB, 0xCC, 0xDD]);
        var corruptAssetError = Assert.Throws<InvalidDataException>(() => UsmapTools.CheckAsset(validMap, corruptAsset));
        Assert.Contains("only 4 bytes long", corruptAssetError.Message);
        Assert.Contains("Export the asset again", corruptAssetError.Message);

        var badMagic = workspace.Path("badmagic.uasset");
        File.WriteAllBytes(badMagic, new byte[32]);
        var badMagicError = Assert.Throws<InvalidDataException>(() => UsmapTools.CheckAsset(validMap, badMagic));
        Assert.Contains("does not start with the UAsset package signature", badMagicError.Message);

        var textAsset = workspace.Path("asset.txt");
        File.WriteAllText(textAsset, "not an asset");
        var textError = Assert.Throws<InvalidOperationException>(() => UsmapTools.CheckAsset(validMap, textAsset));
        Assert.Contains(".uasset", textError.Message);

        var umap = workspace.Path("level.umap");
        File.WriteAllBytes(umap, [1, 2, 3]);
        var umapError = Assert.Throws<InvalidOperationException>(() => UsmapTools.CheckAsset(validMap, umap));
        Assert.Contains(".umap", umapError.Message);

        var orphanUexp = workspace.Path("orphan.uexp");
        File.WriteAllBytes(orphanUexp, [1, 2, 3]);
        var orphanError = Assert.Throws<InvalidOperationException>(() => UsmapTools.CheckAsset(validMap, orphanUexp));
        Assert.Contains("has no matching", orphanError.Message);

        var emptyAsset = workspace.Path("empty.uasset");
        File.WriteAllBytes(emptyAsset, []);
        var emptyError = Assert.Throws<InvalidDataException>(() => UsmapTools.CheckAsset(validMap, emptyAsset));
        Assert.Contains("empty (0 bytes)", emptyError.Message);
    }
}
