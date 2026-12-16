using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class RealisticFixtureTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("realistic-fixtures");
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

    private static UAssetTreeNode Node(IEnumerable<UAssetTreeNode> nodes, string name) =>
        Flatten(nodes).First(node => node.Name == name);

    private static UAssetTreeNode NodeAt(UAssetTreeNode root, params string[] segments)
    {
        var current = root;
        foreach (var segment in segments)
        {
            current = current.Children.First(child => child.Name == segment);
        }

        return current;
    }

    private static UAssetTreeNode FindByName(UAssetTreeNode root, string name) =>
        Flatten([root]).First(node => node.Name == name);

    private static UAssetTreeNode RowNode(UAssetWorkbench workbench) =>
        workbench.BuildExportTree(0).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == RealisticFixtureFactory.RowName);

    [Fact]
    public void RichFixture_ReadsAllTypesAndMapStructValues()
    {
        using var workspace = new TempWorkspace();
        var path = RealisticFixtureFactory.CreateRichTableFixture(workspace.Root);
        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        Assert.Equal("OnyxTrackKey:OnyxTrackSettings", workbench.MapStructTypeOverrides["OnyxTracks"]);

        var row = RowNode(workbench);
        var stats = FindByName(row, "Stats");
        Assert.Equal("Struct · TestDamageStats", stats.Type);
        Assert.Equal("25.5", stats.Children.Single(child => child.Name == "Damage").Value);
        Assert.Equal("30", stats.Children.Single(child => child.Name == "MagazineSize").Value);
        Assert.Equal(UAssetValueKinds.Struct, stats.ValueKind);

        var tracks = FindByName(row, "OnyxTracks");
        Assert.Equal(UAssetValueKinds.Map, tracks.ValueKind);
        var entry = Assert.Single(tracks.Children);
        Assert.Equal(UAssetValueKinds.MapEntry, entry.ValueKind);
        var key = entry.Children.Single(child => child.Name == "Key");
        Assert.Equal("Struct · OnyxTrackKey", key.Type);
        Assert.True(key.Children.Any(child => child.Name == "Identifier"), $"Key node had: {key.Type} | {string.Join(", ", Flatten([key]).Select(n => n.Name + "=" + n.Value + " (" + n.Type + ")"))}");
        Assert.Equal("7", key.Children.Single(child => child.Name == "Identifier").Value);
        var value = entry.Children.Single(child => child.Name == "Value");
        Assert.Equal("Struct · OnyxTrackSettings", value.Type);
        Assert.Equal("0.75", value.Children.Single(child => child.Name == "Volume").Value);
        Assert.Equal("Intro", value.Children.Single(child => child.Name == "Label").Value);

        var soft = FindByName(row, "SoftTarget");
        Assert.Equal(UAssetValueKinds.SoftObjectPath, soft.ValueKind);
        Assert.Contains("/Game/Weapons/TestRifle.TestRifle", soft.Value);

        var fieldPath = FindByName(row, "FieldRef");
        Assert.Equal(UAssetValueKinds.FieldPath, fieldPath.ValueKind);
        Assert.Contains("Owner -1", fieldPath.Value);
        Assert.Contains("Damage", fieldPath.Value);

        var onHit = FindByName(row, "OnHit");
        Assert.Equal(UAssetValueKinds.Delegate, onHit.ValueKind);
        Assert.Contains("Object=0", onHit.Value);
        Assert.Contains("HandleHit", onHit.Value);

        var onEvents = FindByName(row, "OnEvents");
        Assert.Equal(UAssetValueKinds.Delegate, onEvents.ValueKind);
        Assert.Contains("HandleOne", onEvents.RawValue);
        Assert.Contains("HandleTwo", onEvents.RawValue);

        var raw = FindByName(row, "RawBlob");
        Assert.Equal(UAssetValueKinds.RawStruct, raw.ValueKind);
        Assert.Equal("8 byte(s)", raw.Value);
        Assert.Equal("RawStruct · RawPayloadStruct", raw.Type);
        Assert.Equal("DE AD BE EF 01 02 03 04", raw.RawValue);

        var label = FindByName(row, "TableLabel");
        Assert.Equal(UAssetValueKinds.Text, label.ValueKind);
        Assert.Contains("WeaponTable", label.Value);
        Assert.Contains("Rifle_Desc", label.Value);
        Assert.Contains("StringTableEntry", label.Type);

        var legacy = FindByName(row, "LegacyObject");
        Assert.Equal(UAssetValueKinds.AssetObject, legacy.ValueKind);
        Assert.Equal("/Game/Legacy/OldAsset.OldAsset", legacy.Value);
        Assert.All(new[] { soft, fieldPath, onHit, onEvents, raw, label, legacy }, node => Assert.True(node.Editable));
    }

    [Fact]
    public void RichFixture_EditsRoundTripThroughBinarySaveAndReopen()
    {
        using var workspace = new TempWorkspace();
        var path = RealisticFixtureFactory.CreateRichTableFixture(workspace.Root);
        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);

        workbench.SetValue(0, FindByName(RowNode(workbench), "Damage").Path, "42.25");
        workbench.SetValue(0, FindByName(RowNode(workbench), "Identifier").Path, "11");
        workbench.SetValue(0, FindByName(RowNode(workbench), "Volume").Path, "0.5");
        workbench.SetValue(0, FindByName(RowNode(workbench), "Label").Path, "Outro");
        workbench.SetValue(0, FindByName(RowNode(workbench), "SoftTarget").Path, "/Game/Weapons/Replacement.Replacement:Scope");
        workbench.SetValue(0, FindByName(RowNode(workbench), "FieldRef").Path, "Owner=0; Current:Health");
        workbench.SetValue(0, FindByName(RowNode(workbench), "OnHit").Path, "Object=0; Delegate=HandleNewHit");
        workbench.SetValue(0, FindByName(RowNode(workbench), "OnEvents").Path, "Object=-1; Delegate=A | Object=0; Delegate=B");
        workbench.SetValue(0, FindByName(RowNode(workbench), "RawBlob").Path, "0A 0B 0C 0D 0E");
        workbench.SetValue(0, FindByName(RowNode(workbench), "TableLabel").Path, "WeaponTable::Rifle_Desc_New");
        workbench.SetValue(0, FindByName(RowNode(workbench), "LegacyObject").Path, "/Game/Legacy/NewAsset.NewAsset");
        Assert.True(workbench.IsDirty);

        var edited = RowNode(workbench);
        Assert.Equal("42.25", FindByName(edited, "Damage").Value);
        Assert.Equal("11", FindByName(edited, "Identifier").Value);
        Assert.Equal("0.5", FindByName(edited, "Volume").Value);
        Assert.Equal("Outro", FindByName(edited, "Label").Value);
        Assert.Contains("Replacement", FindByName(edited, "SoftTarget").Value);
        Assert.Contains("Health", FindByName(edited, "FieldRef").Value);
        Assert.Contains("HandleNewHit", FindByName(edited, "OnHit").Value);
        Assert.Contains("Delegate=A", FindByName(edited, "OnEvents").RawValue);
        Assert.Equal("5 byte(s)", FindByName(edited, "RawBlob").Value);
        Assert.Equal("0A 0B 0C 0D 0E", FindByName(edited, "RawBlob").RawValue);
        Assert.Contains("Rifle_Desc_New", FindByName(edited, "TableLabel").Value);
        Assert.Equal("/Game/Legacy/NewAsset.NewAsset", FindByName(edited, "LegacyObject").Value);

        var savedPath = Path.Combine(workspace.Root, "out", "RealisticTable-saved.uasset");
        workbench.SaveBinary(savedPath, splitExports: false);
        Assert.False(workbench.IsDirty);

        var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        var row = RowNode(reopened);
        Assert.Equal("42.25", FindByName(row, "Damage").Value);
        Assert.Equal("11", FindByName(row, "Identifier").Value);
        Assert.Equal("0.5", FindByName(row, "Volume").Value);
        Assert.Equal("Outro", FindByName(row, "Label").Value);
        Assert.Contains("/Game/Weapons/Replacement.Replacement", FindByName(row, "SoftTarget").Value);
        Assert.Contains("Scope", FindByName(row, "SoftTarget").Value);
        Assert.Contains("Owner 0", FindByName(row, "FieldRef").Value);
        Assert.Contains("Current", FindByName(row, "FieldRef").Value);
        Assert.Contains("Health", FindByName(row, "FieldRef").Value);
        Assert.Contains("HandleNewHit", FindByName(row, "OnHit").Value);
        Assert.Contains("Delegate=A", FindByName(row, "OnEvents").RawValue);
        Assert.Contains("Delegate=B", FindByName(row, "OnEvents").RawValue);
        Assert.Equal("5 byte(s)", FindByName(row, "RawBlob").Value);
        Assert.Equal("0A 0B 0C 0D 0E", FindByName(row, "RawBlob").RawValue);
        Assert.Contains("Rifle_Desc_New", FindByName(row, "TableLabel").Value);
        Assert.Equal("/Game/Legacy/NewAsset.NewAsset", FindByName(row, "LegacyObject").Value);
        Assert.Equal("Struct · OnyxTrackSettings", FindByName(row, "Value").Type);
    }

    [Fact]
    public void RichFixture_MapOverrideIsRequiredForTypedStructValues_AndSurvivesParseFormat()
    {
        using var workspace = new TempWorkspace();
        var path = RealisticFixtureFactory.CreateRichTableFixture(workspace.Root);
        var parsed = UAssetWorkbench.ParseMapStructOverrides(
            UAssetWorkbench.FormatMapStructOverrides(RealisticFixtureFactory.MapOverrides));
        Assert.Equal("OnyxTrackKey:OnyxTrackSettings", parsed["OnyxTracks"]);

        var withOverride = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, parsed);
        var withTree = RowNode(withOverride);
        var valueWith = FindByName(withTree, "Value");
        Assert.Equal("Struct · OnyxTrackSettings", valueWith.Type);
        Assert.Equal("0.75", valueWith.Children.Single(child => child.Name == "Volume").Value);

        // Without the override UAssetAPI reads the same bytes with the fallback "Generic" struct type;
        // the values are still readable, which is why the override is optional but keeps the schema name.
        var withoutOverride = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
        Assert.Empty(withoutOverride.MapStructTypeOverrides);
        var valueWithout = FindByName(RowNode(withoutOverride), "Value");
        Assert.True(valueWithout.Type.Contains("Generic"), $"Value type was: {valueWithout.Type}");
        Assert.Equal("0.75", valueWithout.Children.Single(child => child.Name == "Volume").Value);
    }

    [Fact]
    public void RichFixture_JsonExportImportRoundTripPreservesValues()
    {
        using var workspace = new TempWorkspace();
        var path = RealisticFixtureFactory.CreateRichTableFixture(workspace.Root);
        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        workbench.SetValue(0, FindByName(RowNode(workbench), "SoftTarget").Path, "/Game/Weapons/JsonRifle.JsonRifle");

        var jsonPath = Path.Combine(workspace.Root, "json", "RealisticTable.json");
        var export = workbench.ExportJson(jsonPath, formatted: true);
        Assert.True(export.Bytes > 0);
        Assert.True(File.Exists(jsonPath));
        var jsonText = File.ReadAllText(jsonPath);
        Assert.Contains("StringTableEntry", jsonText);
        Assert.Contains("OnyxTrackKey", jsonText);

        var importedPath = Path.Combine(workspace.Root, "imported", "RealisticTable-imported.uasset");
        var import = UAssetWorkbench.ImportJson(jsonPath, importedPath, splitExports: false, overwrite: true);
        Assert.True(import.AssetBytes > 0);
        Assert.True(File.Exists(importedPath));

        var reopened = UAssetWorkbench.Open(importedPath, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        var row = RowNode(reopened);
        Assert.Equal("25.5", FindByName(row, "Damage").Value);
        Assert.Equal("7", FindByName(row, "Identifier").Value);
        Assert.Equal("0.75", FindByName(row, "Volume").Value);
        Assert.Contains("/Game/Weapons/JsonRifle.JsonRifle", FindByName(row, "SoftTarget").Value);
        Assert.Contains("Owner -1", FindByName(row, "FieldRef").Value);
        Assert.Contains("HandleHit", FindByName(row, "OnHit").Value);
        Assert.Contains("HandleTwo", FindByName(row, "OnEvents").RawValue);
        Assert.Equal("8 byte(s)", FindByName(row, "RawBlob").Value);
        Assert.Equal("DE AD BE EF 01 02 03 04", FindByName(row, "RawBlob").RawValue);
        Assert.Contains("Rifle_Desc", FindByName(row, "TableLabel").Value);
        Assert.Equal("/Game/Legacy/OldAsset.OldAsset", FindByName(row, "LegacyObject").Value);
    }
}
