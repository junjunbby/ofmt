using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Tests;

/// <summary>
/// UAssetGUI parity fixture: one DataTable row that contains every property kind from
/// <see cref="UAssetPropertyTypeCatalog"/>. The fixture is written and read through UAssetAPI,
/// then opened/saved through UAssetWorkbench so the real binary reader/writer is exercised.
/// </summary>
public sealed class AllPropertyTypesTests
{
    private const string TableName = "WID_AllPropertyTypes";
    private const string RowName = "AllTypesRow";

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("all-property-types");
        }

        public string Root { get; }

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

    private static string CreateFixture(string root)
    {
        var baseDir = Path.Combine(root, "base");
        var outDir = Path.Combine(root, "fixture");
        Directory.CreateDirectory(baseDir);
        Directory.CreateDirectory(outDir);
        var basePath = Path.Combine(baseDir, "AllPropertyTypesBase.uasset");
        var outPath = Path.Combine(outDir, TableName + ".uasset");

        UAssetWorkbench.CreateDataTable(
            basePath,
            TableName,
            "FortItemRow",
            RowName,
            splitExports: false,
            overwrite: true);

        var workbench = UAssetWorkbench.Open(basePath, EngineVersion.VER_UE4_26);
        var asset = workbench.Asset;
        var row = asset.Exports.OfType<DataTableExport>().Single().Table.Data.Single();

        FName N(string value)
        {
            asset.AddNameReference(new FString(value));
            return new FName(asset, value);
        }

        row.Value.Add(new BoolPropertyData(N("Flag")) { Value = true });
        row.Value.Add(new BytePropertyData(N("ByteValue"))
        {
            ByteType = BytePropertyType.Byte,
            EnumType = N("None"),
            Value = 7,
        });
        row.Value.Add(new BytePropertyData(N("ByteEnum"))
        {
            ByteType = BytePropertyType.FName,
            EnumType = N("EFortItemTier"),
            EnumValue = N("EFortItemTier::III"),
        });
        row.Value.Add(new IntPropertyData(N("IntValue")) { Value = 42 });
        row.Value.Add(new Int8PropertyData(N("Int8Value")) { Value = -8 });
        row.Value.Add(new Int16PropertyData(N("Int16Value")) { Value = -1234 });
        row.Value.Add(new Int64PropertyData(N("Int64Value")) { Value = 9876543210L });
        row.Value.Add(new UInt16PropertyData(N("UInt16Value")) { Value = 65000 });
        row.Value.Add(new UInt32PropertyData(N("UInt32Value")) { Value = 4000000000u });
        row.Value.Add(new UInt64PropertyData(N("UInt64Value")) { Value = 18000000000000000000UL });
        row.Value.Add(new FloatPropertyData(N("FloatValue")) { Value = 1.5f });
        row.Value.Add(new DoublePropertyData(N("DoubleValue")) { Value = 3.14159265358979 });
        row.Value.Add(new EnumPropertyData(N("Rarity"))
        {
            EnumType = N("EFortRarity"),
            Value = N("EFortRarity::Rare"),
        });
        row.Value.Add(new NamePropertyData(N("TagName")) { Value = N("Weapon.Rarity.Legendary") });
        row.Value.Add(new StrPropertyData(N("StrLabel")) { Value = new FString("Hello OFMT") });

        row.Value.Add(new TextPropertyData(N("PlainText"))
        {
            HistoryType = TextHistoryType.None,
            Value = new FString("Plain text value"),
            CultureInvariantString = new FString("Plain text value"),
            Flags = 0,
        });
        row.Value.Add(new TextPropertyData(N("TableLabel"))
        {
            HistoryType = TextHistoryType.StringTableEntry,
            TableId = N("WeaponTable"),
            Value = new FString("Rifle_Desc"),
            Flags = ETextFlag.Transient,
        });

        var importCount = asset.Imports?.Count ?? 0;
        row.Value.Add(new ObjectPropertyData(N("ObjectRef"))
        {
            Value = importCount > 0 ? FPackageIndex.FromImport(1) : FPackageIndex.FromRawIndex(0),
        });
        row.Value.Add(new SoftObjectPropertyData(N("SoftAsset"))
        {
            Value = new FSoftObjectPath(null, N("/Game/Items/SoftAsset.SoftAsset"), new FString(string.Empty)),
        });
        row.Value.Add(new SoftObjectPathPropertyData(N("SoftTarget"))
        {
            Value = new FSoftObjectPath(null, N("/Game/Items/TestRifle.TestRifle"), new FString(string.Empty)),
        });
        row.Value.Add(new StructPropertyData(N("NestedStats"))
        {
            StructType = N("TestDamageStats"),
            Value =
            [
                new FloatPropertyData(N("Damage")) { Value = 25.5f },
                new IntPropertyData(N("MagazineSize")) { Value = 30 },
            ],
        });
        row.Value.Add(new RawStructPropertyData(N("RawBlob"))
        {
            StructType = N("RawPayloadStruct"),
            Value = [0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02, 0x03, 0x04],
        });

        row.Value.Add(new ArrayPropertyData(N("Numbers"))
        {
            ArrayType = N("IntProperty"),
            Value =
            [
                new IntPropertyData(N("0")) { Value = 10 },
                new IntPropertyData(N("1")) { Value = 20 },
            ],
        });
        row.Value.Add(new SetPropertyData(N("NameSet"))
        {
            ArrayType = N("NameProperty"),
            Value =
            [
                new NamePropertyData(N("0")) { Value = N("Alpha") },
                new NamePropertyData(N("1")) { Value = N("Beta") },
            ],
        });
        var map = new MapPropertyData(N("NameToInt"))
        {
            KeyType = N("NameProperty"),
            ValueType = N("IntProperty"),
            KeysToRemove = [],
            Value = new TMap<PropertyData, PropertyData>(),
        };
        map.Value.Add(
            new NamePropertyData(N("Alpha")) { Value = N("Alpha") },
            new IntPropertyData(N("0")) { Value = 5 });
        row.Value.Add(map);

        row.Value.Add(new GameplayTagContainerPropertyData(N("GameplayTags"))
        {
            Value = [N("Damage.Type.Physical"), N("Weapon.Rarity.Legendary")],
        });
        row.Value.Add(new DelegatePropertyData(N("OnHit"))
        {
            Value = new FDelegate(FPackageIndex.FromRawIndex(0), N("HandleHit")),
        });
        row.Value.Add(new MulticastDelegatePropertyData(N("OnEvents"))
        {
            Value =
            [
                new FDelegate(FPackageIndex.FromRawIndex(0), N("HandleOne")),
                new FDelegate(FPackageIndex.FromRawIndex(-1), N("HandleTwo")),
            ],
        });
        row.Value.Add(new FieldPathPropertyData(N("FieldRef"))
        {
            Value = new FFieldPath([N("Damage")], FPackageIndex.FromRawIndex(-1)),
        });

        workbench.SaveBinary(outPath, splitExports: false, overwrite: true);
        return outPath;
    }

    private static IEnumerable<UAssetTreeNode> Flatten(IEnumerable<UAssetTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static UAssetTreeNode RowNode(UAssetWorkbench workbench) =>
        workbench.BuildExportTree(0).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == RowName);

    private static UAssetTreeNode Child(UAssetTreeNode row, string name) =>
        row.Children.Single(child => child.Name == name);

    [Fact]
    public void AllTypesFixture_CoversEveryCatalogKind_AndReadsEveryPropertyNode()
    {
        using var workspace = new TempWorkspace();
        var path = CreateFixture(workspace.Root);

        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
        var row = RowNode(workbench);
        var actualNames = row.Children.Select(child => child.Name).ToList();

        // Every kind in the single-source-of-truth catalog is present in the fixture row.
        var catalogKinds = UAssetPropertyTypeCatalog.AddPropertyKindList;
        var coveredKinds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var export = workbench.Asset.Exports.OfType<DataTableExport>().Single();
        foreach (var property in export.Table.Data.Single().Value)
        {
            var kind = UAssetPropertyTypeCatalog.KindFromPropertyType(property.PropertyType?.ToString());
            if (kind is not null)
            {
                coveredKinds.Add(kind);
            }
        }

        Assert.Equal(
            catalogKinds.OrderBy(kind => kind, StringComparer.OrdinalIgnoreCase),
            coveredKinds.OrderBy(kind => kind, StringComparer.OrdinalIgnoreCase));

        Assert.Equal("true", Child(row, "Flag").Value);
        Assert.Equal("7", Child(row, "ByteValue").Value);
        Assert.Equal("EFortItemTier::III", Child(row, "ByteEnum").RawValue);
        Assert.Equal("III", Child(row, "ByteEnum").Value);
        Assert.Equal("42", Child(row, "IntValue").Value);
        Assert.Equal("-8", Child(row, "Int8Value").Value);
        Assert.Equal("-1234", Child(row, "Int16Value").Value);
        Assert.Equal("9876543210", Child(row, "Int64Value").Value);
        Assert.Equal("65000", Child(row, "UInt16Value").Value);
        Assert.Equal("4000000000", Child(row, "UInt32Value").Value);
        Assert.Equal("18000000000000000000", Child(row, "UInt64Value").Value);
        Assert.Equal("1.5", Child(row, "FloatValue").Value);
        Assert.Equal("3.14159265358979", Child(row, "DoubleValue").Value);
        Assert.Equal("Rare", Child(row, "Rarity").Value);
        Assert.Equal("EFortRarity::Rare", Child(row, "Rarity").RawValue);
        Assert.Equal("Weapon.Rarity.Legendary", Child(row, "TagName").Value);
        Assert.Equal("Hello OFMT", Child(row, "StrLabel").Value);
        Assert.Contains("Plain text value", Child(row, "PlainText").Value);
        Assert.Contains("Rifle_Desc", Child(row, "TableLabel").Value);
        Assert.NotNull(Child(row, "ObjectRef"));
        Assert.Contains("/Game/Items/SoftAsset", Child(row, "SoftAsset").Value);
        Assert.Contains("/Game/Items/TestRifle.TestRifle", Child(row, "SoftTarget").Value);

        var nested = Child(row, "NestedStats");
        Assert.Equal("25.5", nested.Children.Single(child => child.Name == "Damage").Value);
        Assert.Equal("30", nested.Children.Single(child => child.Name == "MagazineSize").Value);

        var raw = Child(row, "RawBlob");
        Assert.Equal("8 byte(s)", raw.Value);
        Assert.Equal("DE AD BE EF 01 02 03 04", raw.RawValue);

        var array = Child(row, "Numbers");
        Assert.Equal(2, array.Children.Count);
        Assert.Equal("10", array.Children[0].Value);
        Assert.Equal("20", array.Children[1].Value);
        var set = Child(row, "NameSet");
        Assert.Equal(2, set.Children.Count);
        Assert.Equal("Alpha", set.Children[0].Value);
        Assert.Equal("Beta", set.Children[1].Value);
        var mapNode = Child(row, "NameToInt");
        var entry = Assert.Single(mapNode.Children);
        Assert.Equal("Alpha", entry.Children.Single(child => child.Name == "Key").Value);
        Assert.Equal("5", entry.Children.Single(child => child.Name == "Value").Value);

        Assert.Contains("Damage.Type.Physical", Child(row, "GameplayTags").RawValue);
        Assert.Contains("Weapon.Rarity.Legendary", Child(row, "GameplayTags").RawValue);
        Assert.Contains("HandleHit", Child(row, "OnHit").Value);
        Assert.Equal(2, Child(row, "OnEvents").RawValue.Split('|').Length);
        Assert.Contains("Damage", Child(row, "FieldRef").Value);
        Assert.All(actualNames, name => Assert.False(string.IsNullOrWhiteSpace(name)));
    }

    [Fact]
    public void AllTypesFixture_UnchangedSaveIsByteIdentical()
    {
        using var workspace = new TempWorkspace();
        var path = CreateFixture(workspace.Root);
        var original = File.ReadAllBytes(path);

        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
        Assert.False(workbench.IsDirty);
        var outputDir = Path.Combine(workspace.Root, "roundtrip");
        var outputPath = Path.Combine(outputDir, Path.GetFileName(path));
        workbench.SaveBinary(outputPath, splitExports: false, overwrite: true);

        var saved = File.ReadAllBytes(outputPath);
        Assert.Equal(original.Length, saved.Length);
        Assert.True(original.AsSpan().SequenceEqual(saved), "Unchanged UAsset save changed at least one byte.");

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.VER_UE4_26);
        var reopenedRow = reopened.BuildExportTree(0).Single(node => node.ValueKind == UAssetValueKinds.Row);
        Assert.True(reopenedRow.Children.Count >= UAssetPropertyTypeCatalog.AddPropertyKindList.Count);
    }

    [Fact]
    public void AllTypesFixture_EditsEveryEditableKind_AndReopens()
    {
        using var workspace = new TempWorkspace();
        var path = CreateFixture(workspace.Root);
        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
        var row = RowNode(workbench);

        void Set(string name, string value) => workbench.SetValue(0, Child(row, name).Path, value);

        Set("Flag", "false");
        Set("ByteValue", "255");
        Set("ByteEnum", "EFortItemTier::V");
        Set("IntValue", "-42");
        Set("Int8Value", "127");
        Set("Int16Value", "32767");
        Set("Int64Value", "1234567890123");
        Set("UInt16Value", "65535");
        Set("UInt32Value", "4294967295");
        Set("UInt64Value", "18446744073709551615");
        Set("FloatValue", "2.25");
        Set("DoubleValue", "2.5");
        Set("Rarity", "EFortRarity::Legendary");
        Set("TagName", "Updated.Name");
        Set("StrLabel", "Updated string");
        Set("PlainText", "Updated plain text");
        Set("TableLabel", "WeaponTable::UpdatedKey");
        Set("ObjectRef", "0");
        Set("SoftAsset", "/Game/Items/Updated.Updated");
        Set("SoftTarget", "/Game/Items/UpdatedPath.UpdatedPath:Sub");
        Set("RawBlob", "0A 0B 0C");
        Set("GameplayTags", "Tag.One, Tag.Two");
        Set("OnHit", "Object=0; Delegate=HandleNewHit");
        Set("OnEvents", "Object=-1; Delegate=A | Object=0; Delegate=B");
        Set("FieldRef", "Owner=0; Current:Health");

        var nested = Child(row, "NestedStats");
        workbench.SetValue(0, nested.Children.Single(child => child.Name == "Damage").Path, "42.25");
        workbench.SetValue(0, nested.Children.Single(child => child.Name == "MagazineSize").Path, "60");
        var array = Child(row, "Numbers");
        workbench.SetValue(0, array.Children[0].Path, "33");
        var set = Child(row, "NameSet");
        workbench.SetValue(0, set.Children[0].Path, "Gamma");
        var mapEntry = Assert.Single(Child(row, "NameToInt").Children);
        workbench.SetValue(0, mapEntry.Children.Single(child => child.Name == "Value").Path, "99");

        Assert.True(workbench.IsDirty);
        var outputPath = Path.Combine(workspace.Root, "out", TableName + ".uasset");
        workbench.SaveBinary(outputPath, splitExports: false, overwrite: true);

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.VER_UE4_26);
        var rowAfter = RowNode(reopened);
        Assert.Equal("false", Child(rowAfter, "Flag").Value);
        Assert.Equal("255", Child(rowAfter, "ByteValue").Value);
        Assert.Equal("V", Child(rowAfter, "ByteEnum").Value);
        Assert.Equal("-42", Child(rowAfter, "IntValue").Value);
        Assert.Equal("127", Child(rowAfter, "Int8Value").Value);
        Assert.Equal("32767", Child(rowAfter, "Int16Value").Value);
        Assert.Equal("1234567890123", Child(rowAfter, "Int64Value").Value);
        Assert.Equal("65535", Child(rowAfter, "UInt16Value").Value);
        Assert.Equal("4294967295", Child(rowAfter, "UInt32Value").Value);
        Assert.Equal("18446744073709551615", Child(rowAfter, "UInt64Value").Value);
        Assert.Equal("2.25", Child(rowAfter, "FloatValue").Value);
        Assert.Equal("2.5", Child(rowAfter, "DoubleValue").Value);
        Assert.Equal("EFortRarity::Legendary", Child(rowAfter, "Rarity").RawValue);
        Assert.Equal("Updated.Name", Child(rowAfter, "TagName").Value);
        Assert.Equal("Updated string", Child(rowAfter, "StrLabel").Value);
        Assert.Contains("Updated plain text", Child(rowAfter, "PlainText").Value);
        Assert.Contains("UpdatedKey", Child(rowAfter, "TableLabel").Value);
        Assert.Equal("0", Child(rowAfter, "ObjectRef").RawValue);
        Assert.Contains("/Game/Items/Updated.Updated", Child(rowAfter, "SoftAsset").Value);
        Assert.Contains("/Game/Items/UpdatedPath.UpdatedPath", Child(rowAfter, "SoftTarget").Value);
        Assert.Equal("3 byte(s)", Child(rowAfter, "RawBlob").Value);
        Assert.Equal("0A 0B 0C", Child(rowAfter, "RawBlob").RawValue);
        Assert.Contains("Tag.One", Child(rowAfter, "GameplayTags").RawValue);
        Assert.Contains("Tag.Two", Child(rowAfter, "GameplayTags").RawValue);
        Assert.Contains("HandleNewHit", Child(rowAfter, "OnHit").Value);
        Assert.Contains("Delegate=A", Child(rowAfter, "OnEvents").RawValue);
        Assert.Contains("Delegate=B", Child(rowAfter, "OnEvents").RawValue);
        Assert.Contains("Owner 0", Child(rowAfter, "FieldRef").Value);
        Assert.Contains("Current", Child(rowAfter, "FieldRef").Value);
        Assert.Contains("Health", Child(rowAfter, "FieldRef").Value);
        var nestedAfter = Child(rowAfter, "NestedStats");
        Assert.Equal("42.25", nestedAfter.Children.Single(child => child.Name == "Damage").Value);
        Assert.Equal("60", nestedAfter.Children.Single(child => child.Name == "MagazineSize").Value);
        Assert.Equal("33", Child(rowAfter, "Numbers").Children[0].Value);
        Assert.Equal("Gamma", Child(rowAfter, "NameSet").Children[0].Value);
        var mapAfter = Assert.Single(Child(rowAfter, "NameToInt").Children);
        Assert.Equal("99", mapAfter.Children.Single(child => child.Name == "Value").Value);
    }

    [Fact]
    public void FilterEditorOnlyTable_RoundTripsAndReopensThroughPreflight()
    {
        using var workspace = new TempWorkspace();
        var path = CreateFixture(workspace.Root);
        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
        workbench.Asset.PackageFlags |= EPackageFlags.PKG_FilterEditorOnly;
        workbench.Asset.LocalizationId = new FString(string.Empty);
        var flaggedPath = Path.Combine(workspace.Root, "flagged", TableName + ".uasset");
        workbench.SaveBinary(flaggedPath, splitExports: false, overwrite: true);

        var reopened = UAssetWorkbench.Open(flaggedPath, EngineVersion.VER_UE4_26);
        var row = RowNode(reopened);
        Assert.Equal("true", Child(row, "Flag").Value);
        Assert.Equal("Rare", Child(row, "Rarity").Value);
        Assert.True(reopened.Asset.IsFilterEditorOnly);

        var unchangedOut = Path.Combine(workspace.Root, "flagged-roundtrip", TableName + ".uasset");
        reopened.SaveBinary(unchangedOut, splitExports: false, overwrite: true);
        Assert.True(
            File.ReadAllBytes(flaggedPath).AsSpan().SequenceEqual(File.ReadAllBytes(unchangedOut)),
            "FilterEditorOnly asset changed bytes on an unchanged save.");
    }
}
