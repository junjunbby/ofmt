using System.Text.Json;
using OnyxStudio.Core.Text;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class UAssetWorkbenchTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace(bool splitExports = true, bool includeGameplayExtras = false)
        {
            Root = TestPaths.NewOutput("workbench");
            Fixture = ItemFixtureSet.Generate(Path.Combine(Root, "source"), splitExports, includeGameplayExtras);
        }

        public string Root { get; }
        public ItemFixtureSet.GeneratedItemFixtureSet Fixture { get; }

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

    private static UAssetTreeNode Find(IEnumerable<UAssetTreeNode> nodes, string name) =>
        Flatten(nodes).First(node => node.Name == name);

    private static int FindExportIndex(UAssetWorkbench workbench, string kind) =>
        workbench.ReadExports().First(item => item.Kind == kind).Index;

    [Fact]
    public void NumberHighlighter_FindsStandaloneNumbers_AndIgnoresIdentifiersHashesAndVersions()
    {
        var runs = NumberHighlighter.Split("Damage: 31 → 35 (was 25.07, +4.5%)");
        Assert.Equal("Damage: 31 → 35 (was 25.07, +4.5%)", string.Concat(runs.Select(run => run.Text)));
        Assert.Equal(["31", "35", "25.07", "+4.5%"], runs.Where(run => run.IsNumber).Select(run => run.Text).ToList());

        Assert.Equal(["1,500"], NumberHighlighter.ExtractNumbers("1,500 rounds"));
        Assert.Equal(["5", "10"], NumberHighlighter.ExtractNumbers("Phase 5: 10 Items"));
        Assert.Equal(["-4.5"], NumberHighlighter.ExtractNumbers("Offset -4.5 m"));
        Assert.True(NumberHighlighter.ContainsNumber("MaxStackSize = 99"));

        Assert.False(NumberHighlighter.ContainsNumber("WID_Assault_Auto_Athena_R_Ore_T03"));
        Assert.False(NumberHighlighter.ContainsNumber("EFortItemTier::III"));
        Assert.False(NumberHighlighter.ContainsNumber("v14.60"));
        Assert.False(NumberHighlighter.ContainsNumber("785df3879c3a4b1e"));
        Assert.False(NumberHighlighter.ContainsNumber("Rarity: Rare"));
        Assert.False(NumberHighlighter.ContainsNumber(""));
        Assert.False(NumberHighlighter.ContainsNumber(null));
        Assert.Empty(NumberHighlighter.Split(null));

        foreach (var sample in new[] { "0", "A1 B22", "x-12 y", "3.14.15", "no numbers", "%50 50%" })
        {
            Assert.Equal(sample, string.Concat(NumberHighlighter.Split(sample).Select(run => run.Text)));
        }
    }

    [Fact]
    public void EngineVersions_ParseDottedLabelsEnumNamesNumbers_AndRejectGarbage()
    {
        Assert.Equal(EngineVersion.UNKNOWN, UAssetEngineVersions.Parse("auto"));
        Assert.Equal(EngineVersion.UNKNOWN, UAssetEngineVersions.Parse(""));
        Assert.Equal(EngineVersion.VER_UE4_26, UAssetEngineVersions.Parse("4.26"));
        Assert.Equal(EngineVersion.VER_UE4_26, UAssetEngineVersions.Parse("UE 4.26"));
        Assert.Equal(EngineVersion.VER_UE5_1, UAssetEngineVersions.Parse("UE5.1"));
        Assert.Equal(EngineVersion.VER_UE4_27, UAssetEngineVersions.Parse("VER_UE4_27"));
        Assert.Equal(EngineVersion.VER_UE5_4, UAssetEngineVersions.Parse(((int)EngineVersion.VER_UE5_4).ToString()));
        Assert.True(UAssetEngineVersions.TryParse("5.7", out var ue57));
        Assert.Equal(EngineVersion.VER_UE5_7, ue57);

        Assert.Equal("UE 4.26", UAssetEngineVersions.Label(EngineVersion.VER_UE4_26));
        Assert.Equal("UE 5.1", UAssetEngineVersions.Label(EngineVersion.VER_UE5_1));
        Assert.Equal("Auto", UAssetEngineVersions.Label(EngineVersion.UNKNOWN));
        Assert.Contains(UAssetEngineVersions.Options, option => option.Label == "UE 4.26" && !option.IsAuto);
        Assert.Contains(UAssetEngineVersions.Options, option => option.IsAuto);

        Assert.False(UAssetEngineVersions.TryParse("4.24x", out _));
        Assert.False(UAssetEngineVersions.TryParse("banana", out _));
        Assert.Throws<InvalidOperationException>(() => UAssetEngineVersions.Parse("banana"));
    }

    [Fact]
    public void Open_ReadsSplitAndSingleAssets_HeaderNameMapImportsExports_AndResolvesUexp()
    {
        using var workspace = new TempWorkspace(splitExports: true);
        var split = UAssetWorkbench.Open(workspace.Fixture.RiflePath);
        Assert.True(split.HasSeparateUexp);
        Assert.NotNull(split.SourceUexpPath);
        Assert.Equal("UE 4.26", UAssetEngineVersions.Label(split.DetectedEngineVersion));
        Assert.Equal(Path.GetFileName(workspace.Fixture.RiflePath), split.SourceFileName);

        var header = split.ReadHeaderFields();
        Assert.Contains(header, field => field.Label == "Legacy file version");
        Assert.Contains(header, field => field.Label == "Detected engine" && field.Value == "UE 4.26");
        Assert.Contains(header, field => field.Label == "Asset bytes" && field.IsNumeric);
        Assert.Contains(header, field => field.Label == "SHA-256" && field.Value.Length == 64 && !field.IsNumeric);
        Assert.Contains(header, field => field.Group == "Custom versions" && field.IsNumeric);

        var names = split.ReadNameMap();
        Assert.True(names.Count > 10);
        Assert.Equal(Enumerable.Range(0, names.Count), names.Select(entry => entry.Index));
        Assert.Contains(names, entry => entry.Value == "None");

        var imports = split.ReadImports();
        Assert.NotEmpty(imports);
        Assert.All(imports, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Summary)));
        Assert.Contains(imports, entry => entry.Index == 0 && entry.Summary.Contains("Outer:", StringComparison.Ordinal));

        var exports = split.ReadExports();
        Assert.NotEmpty(exports);
        Assert.All(exports, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Kind)));
        Assert.All(exports, entry => Assert.True(entry.SerialSize >= 0));

        var tree = split.BuildExportTree(0);
        Assert.NotEmpty(tree);
        Assert.Contains(Flatten(tree), node => node.Type.StartsWith("Struct", StringComparison.Ordinal));

        var viaUexp = UAssetWorkbench.Open(split.SourceUexpPath!);
        Assert.Equal(split.SourceAssetPath, viaUexp.SourceAssetPath);
        Assert.True(viaUexp.HasSeparateUexp);

        var explicitVersion = UAssetWorkbench.Open(workspace.Fixture.RiflePath, EngineVersion.VER_UE4_26);
        Assert.Equal(EngineVersion.VER_UE4_26, explicitVersion.RequestedEngineVersion);
        Assert.Throws<FileNotFoundException>(() => UAssetWorkbench.Open(Path.Combine(workspace.Root, "missing.uasset")));
        var textFile = Path.Combine(workspace.Root, "notes.txt");
        File.WriteAllText(textFile, "not an asset");
        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.Open(textFile));
        var orphanUexp = Path.Combine(workspace.Root, "Orphan.uexp");
        File.WriteAllBytes(orphanUexp, [1, 2, 3]);
        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.Open(orphanUexp));
        Assert.Throws<FileNotFoundException>(() => UAssetWorkbench.Open(workspace.Fixture.RiflePath, EngineVersion.UNKNOWN, Path.Combine(workspace.Root, "missing.usmap")));

        using var singleWorkspace = new TempWorkspace(splitExports: false);
        var single = UAssetWorkbench.Open(singleWorkspace.Fixture.RiflePath);
        Assert.False(single.HasSeparateUexp);
        Assert.True(single.AssetBytes > 0);
        Assert.Equal(0, single.UexpBytes);
    }

    [Fact]
    public void Workbench_AddsEditsDuplicatesDeletesEveryCoreType_AndRoundTripsJsonAndBinary()
    {
        using var workspace = new TempWorkspace();
        var copyDir = Path.Combine(workspace.Root, "copy");
        Directory.CreateDirectory(copyDir);
        var copyAsset = Path.Combine(copyDir, Path.GetFileName(workspace.Fixture.PickaxePath));
        File.Copy(workspace.Fixture.PickaxePath, copyAsset);
        File.Copy(Path.ChangeExtension(workspace.Fixture.PickaxePath, ".uexp"), Path.ChangeExtension(copyAsset, ".uexp"));

        var workbench = UAssetWorkbench.Open(copyAsset);
        var sourceHashBefore = workbench.SourceSha256;
        Assert.Contains("Float", UAssetWorkbench.AddPropertyKinds);
        Assert.Contains("Map", UAssetWorkbench.AddPropertyKinds);
        Assert.Contains("SoftObjectPath", UAssetWorkbench.AddPropertyKinds);
        Assert.Contains("RawStruct", UAssetWorkbench.AddPropertyKinds);
        Assert.Contains("Delegate", UAssetWorkbench.AddPropertyKinds);
        Assert.Contains("MulticastDelegate", UAssetWorkbench.AddPropertyKinds);
        Assert.Contains("FieldPath", UAssetWorkbench.AddPropertyKinds);
        Assert.Equal(27, UAssetWorkbench.AddPropertyKinds.Count);
        const int exportIndex = 0;

        workbench.AddProperty(exportIndex, "WBBool", "Bool", "true");
        workbench.AddProperty(exportIndex, "WBByte", "Byte", "200");
        workbench.AddProperty(exportIndex, "WBInt", "Int", "42");
        workbench.AddProperty(exportIndex, "WBI8", "Int8", "-5");
        workbench.AddProperty(exportIndex, "WBI16", "Int16", "1234");
        workbench.AddProperty(exportIndex, "WBI64", "Int64", "9000000000");
        workbench.AddProperty(exportIndex, "WBU16", "UInt16", "65000");
        workbench.AddProperty(exportIndex, "WBU32", "UInt32", "4000000000");
        workbench.AddProperty(exportIndex, "WBU64", "UInt64", "18000000000000000000");
        workbench.AddProperty(exportIndex, "WBFloat", "Float", "12.5");
        workbench.AddProperty(exportIndex, "WBDouble", "Double", "3.5");
        workbench.AddProperty(exportIndex, "WBEnum", "Enum", "EFortRarity::Rare", "EFortRarity");
        workbench.AddProperty(exportIndex, "WBName", "Name", "Rare");
        workbench.AddProperty(exportIndex, "WBString", "String", "Hello 42");
        workbench.AddProperty(exportIndex, "WBText", "Text", "Hello text");
        workbench.AddProperty(exportIndex, "WBObject", "Object", "-1");
        workbench.AddProperty(exportIndex, "WBSoft", "SoftObject", "/Game/Weapons/WID_Test.WID_Test");
        workbench.AddProperty(exportIndex, "WBStruct", "Struct", null, "WIDItemDefinition");
        workbench.AddProperty(exportIndex, "WBArray", "Array", null, "IntProperty");
        workbench.AddProperty(exportIndex, "WBSet", "Set", null, "NameProperty");
        workbench.AddProperty(exportIndex, "WBMap", "Map", null, "NameProperty:IntProperty");
        workbench.AddProperty(exportIndex, "WBTags", "GameplayTagContainer", "Weapon.Rarity.Rare, Damage.Physical");
        Assert.True(workbench.IsDirty);
        Assert.Throws<NotSupportedException>(() => workbench.AddProperty(exportIndex, "BadKind", "Unknown", "1"));
        Assert.Throws<InvalidOperationException>(() => workbench.AddProperty(exportIndex, "WBInt", "Int", "1"));

        string PathOf(string name) => Find(workbench.BuildExportTree(exportIndex), name).Path;

        // Existing fixture properties: edit a Text (HistoryType.None) and an Enum in place.
        var existingText = Find(workbench.BuildExportTree(exportIndex), "DisplayName");
        Assert.Equal(UAssetValueKinds.Text, existingText.ValueKind);
        Assert.True(existingText.Editable);
        workbench.SetValue(exportIndex, existingText.Path, "Edited Pickaxe 99");
        Assert.Equal("Edited Pickaxe 99", Find(workbench.BuildExportTree(exportIndex), "DisplayName").Value);

        workbench.AddStructField(exportIndex, PathOf("WBStruct"), "NestedInt", "Int", "7");
        workbench.AddStructField(exportIndex, PathOf("WBStruct"), "Inner", "Struct", null, "InnerStruct");
        var innerPath = Flatten(workbench.BuildExportTree(exportIndex)).Single(node => node.Name == "Inner" && node.Type == "Struct · InnerStruct").Path;
        workbench.AddStructField(exportIndex, innerPath, "DeepFloat", "Float", "2.5");

        workbench.AddArrayElement(exportIndex, PathOf("WBArray"), "10");
        workbench.AddArrayElement(exportIndex, PathOf("WBArray"), "20");
        workbench.AddArrayElement(exportIndex, PathOf("WBArray"), "30");
        workbench.AddArrayElement(exportIndex, PathOf("WBSet"), "Alpha");
        workbench.AddMapEntry(exportIndex, PathOf("WBMap"), "Damage", "35");

        var tree = workbench.BuildExportTree(exportIndex);
        var all = Flatten(tree).ToList();
        Assert.Equal("Float", Find(tree, "WBFloat").Type);
        Assert.True(Find(tree, "WBFloat").Editable && Find(tree, "WBFloat").IsNumeric);
        Assert.Equal("true", Find(tree, "WBBool").Value);
        Assert.Equal("200", Find(tree, "WBByte").Value);
        Assert.Equal("42", Find(tree, "WBInt").Value);
        Assert.Equal("-5", Find(tree, "WBI8").Value);
        Assert.Equal("9000000000", Find(tree, "WBI64").Value);
        Assert.Equal("18000000000000000000", Find(tree, "WBU64").Value);
        Assert.Equal("12.5", Find(tree, "WBFloat").Value);
        Assert.Equal("3.5", Find(tree, "WBDouble").Value);
        Assert.Equal("Rare", Find(tree, "WBEnum").Value);
        Assert.Equal("EFortRarity::Rare", Find(tree, "WBEnum").RawValue);
        Assert.Equal("Rare", Find(tree, "WBName").Value);
        Assert.Equal("Hello 42", Find(tree, "WBString").Value);
        Assert.Equal("Hello text", Find(tree, "WBText").Value);
        Assert.Equal("Object", Find(tree, "WBObject").ValueKind);
        Assert.Equal("-1", Find(tree, "WBObject").RawValue);
        Assert.Equal("/Game/Weapons/WID_Test.WID_Test", Find(tree, "WBSoft").Value);
        Assert.Equal("Struct · WIDItemDefinition", Find(tree, "WBStruct").Type);
        Assert.Equal("Array · IntProperty", Find(tree, "WBArray").Type);
        Assert.Equal("Set · NameProperty", Find(tree, "WBSet").Type);
        Assert.Equal("Map · NameProperty → IntProperty", Find(tree, "WBMap").Type);
        Assert.Contains("Weapon.Rarity.Rare", Find(tree, "WBTags").Value);
        Assert.Equal("3 element(s)", Find(tree, "WBArray").Value);
        Assert.Contains(all, node => node.Name == "DeepFloat" && node.Value == "2.5" && node.IsNumeric);
        var mapEntry = all.Single(node => node.Path == PathOf("WBMap") + "/Entries[0]");
        Assert.Equal(UAssetValueKinds.MapEntry, mapEntry.ValueKind);
        Assert.True(mapEntry.CanDelete && mapEntry.CanDuplicate);
        Assert.Equal("Key", mapEntry.Children[0].Name);
        Assert.Equal("Damage", mapEntry.Children[0].Value);
        Assert.Equal("Value", mapEntry.Children[1].Name);
        Assert.Equal("35", mapEntry.Children[1].Value);

        workbench.SetValue(exportIndex, PathOf("WBFloat"), "99.5");
        workbench.SetValue(exportIndex, PathOf("WBBool"), "false");
        workbench.SetValue(exportIndex, PathOf("WBByte"), "17");
        workbench.SetValue(exportIndex, PathOf("WBEnum"), "Epic");
        workbench.SetValue(exportIndex, PathOf("WBName"), "Legendary");
        workbench.SetValue(exportIndex, PathOf("WBString"), "Hello 99");
        workbench.SetValue(exportIndex, PathOf("WBText"), "Hello text 99");
        workbench.SetValue(exportIndex, PathOf("WBObject"), "0");
        workbench.SetValue(exportIndex, PathOf("WBSoft"), "/Game/Other/Asset.Asset:Sub");
        workbench.SetValue(exportIndex, PathOf("WBTags"), "Weapon.Rarity.Legendary");
        workbench.SetValue(exportIndex, PathOf("WBStruct") + "/Fields[0]", "8");
        workbench.SetValue(exportIndex, innerPath + "/Fields[0]", "4.25");
        workbench.SetValue(exportIndex, PathOf("WBArray") + "/Elements[1]", "25");
        workbench.SetValue(exportIndex, PathOf("WBSet") + "/Elements[0]", "Beta");
        workbench.SetValue(exportIndex, PathOf("WBMap") + "/Entries[0]/Value", "40");
        Assert.Throws<InvalidOperationException>(() => workbench.SetValue(exportIndex, PathOf("WBFloat"), "abc"));
        Assert.Throws<InvalidOperationException>(() => workbench.SetValue(exportIndex, PathOf("WBByte"), "300"));
        Assert.Throws<InvalidOperationException>(() => workbench.SetValue(exportIndex, PathOf("WBObject"), "9999"));
        Assert.Throws<ArgumentOutOfRangeException>(() => workbench.SetValue(exportIndex, PathOf("WBArray") + "/Elements[9]", "1"));
        Assert.Throws<NotSupportedException>(() => workbench.SetValue(exportIndex, PathOf("WBStruct"), "x"));
        Assert.Throws<NotSupportedException>(() => workbench.SetValue(exportIndex, PathOf("WBArray"), "x"));
        Assert.Throws<NotSupportedException>(() => workbench.SetValue(exportIndex, PathOf("WBMap"), "x"));
        Assert.Throws<NotSupportedException>(() => workbench.DuplicateNode(exportIndex, PathOf("WBMap") + "/Entries[0]/Value"));
        Assert.Throws<NotSupportedException>(() => workbench.DeleteNode(exportIndex, PathOf("WBMap") + "/Entries[0]/Key"));

        var treeAfterEdit = workbench.BuildExportTree(exportIndex);
        Assert.Equal("99.5", Find(treeAfterEdit, "WBFloat").Value);
        Assert.Equal("false", Find(treeAfterEdit, "WBBool").Value);
        Assert.Equal("17", Find(treeAfterEdit, "WBByte").Value);
        Assert.Equal("Epic", Find(treeAfterEdit, "WBEnum").Value);
        Assert.Equal("EFortRarity::Epic", Find(treeAfterEdit, "WBEnum").RawValue);
        Assert.Equal("Legendary", Find(treeAfterEdit, "WBName").Value);
        Assert.Equal("Hello 99", Find(treeAfterEdit, "WBString").Value);
        Assert.Equal("Hello text 99", Find(treeAfterEdit, "WBText").Value);
        Assert.Equal("0", Find(treeAfterEdit, "WBObject").RawValue);
        Assert.Equal("/Game/Other/Asset.Asset:Sub", Find(treeAfterEdit, "WBSoft").Value);
        Assert.Equal("Weapon.Rarity.Legendary", Find(treeAfterEdit, "WBTags").Value);
        Assert.Equal("25", Find(treeAfterEdit, "WBArray").Children[1].Value);
        Assert.Equal("Beta", Find(treeAfterEdit, "WBSet").Children[0].Value);
        Assert.Equal("40", Find(treeAfterEdit, "WBMap").Children[0].Children[1].Value);
        Assert.Equal("8", Flatten(treeAfterEdit).Single(node => node.Path == PathOf("WBStruct") + "/Fields[0]").Value);
        Assert.Equal("4.25", Flatten(treeAfterEdit).Single(node => node.Path == innerPath + "/Fields[0]").Value);

        workbench.DuplicateNode(exportIndex, innerPath + "/Fields[0]");
        var duplicatePath = innerPath + "/Fields[1]";
        Assert.Equal("DeepFloat_Copy", Flatten(workbench.BuildExportTree(exportIndex)).Single(node => node.Path == duplicatePath).Name);
        workbench.SetValue(exportIndex, duplicatePath, "9.75");
        Assert.Equal("4.25", Flatten(workbench.BuildExportTree(exportIndex)).Single(node => node.Path == innerPath + "/Fields[0]").Value);
        workbench.DeleteNode(exportIndex, duplicatePath);
        Assert.DoesNotContain(Flatten(workbench.BuildExportTree(exportIndex)), node => node.Path == duplicatePath);

        workbench.DuplicateNode(exportIndex, PathOf("WBArray") + "/Elements[0]");
        Assert.Equal("10", Find(workbench.BuildExportTree(exportIndex), "WBArray").Children[1].Value);
        workbench.DeleteNode(exportIndex, PathOf("WBArray") + "/Elements[1]");
        Assert.Equal("25", Find(workbench.BuildExportTree(exportIndex), "WBArray").Children[1].Value);

        workbench.DuplicateNode(exportIndex, PathOf("WBMap") + "/Entries[0]");
        var mapChildren = Find(workbench.BuildExportTree(exportIndex), "WBMap").Children;
        Assert.Equal(2, mapChildren.Count);
        workbench.SetValue(exportIndex, mapChildren[1].Children[1].Path, "77");
        mapChildren = Find(workbench.BuildExportTree(exportIndex), "WBMap").Children;
        Assert.Equal("40", mapChildren[0].Children[1].Value);
        Assert.Equal("77", mapChildren[1].Children[1].Value);
        workbench.DeleteNode(exportIndex, mapChildren[1].Path);
        Assert.Single(Find(workbench.BuildExportTree(exportIndex), "WBMap").Children);

        workbench.AddProperty(exportIndex, "WBTemp", "Int", "1");
        workbench.DeleteNode(exportIndex, PathOf("WBTemp"));
        Assert.DoesNotContain(Flatten(workbench.BuildExportTree(exportIndex)), node => node.Name == "WBTemp");

        var jsonPath = Path.Combine(workspace.Root, "out", "pickaxe.json");
        var jsonResult = workbench.ExportJson(jsonPath);
        Assert.True(File.Exists(jsonResult.JsonPath));
        Assert.True(jsonResult.Bytes > 0);
        Assert.Equal(64, jsonResult.Sha256.Length);
        var jsonText = File.ReadAllText(jsonResult.JsonPath);
        Assert.Contains("WBStruct", jsonText);
        Assert.Contains("DeepFloat", jsonText);
        using (var document = JsonDocument.Parse(jsonText))
        {
            Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
        }

        Assert.Throws<InvalidOperationException>(() => workbench.ExportJson(Path.Combine(workspace.Root, "copy", Path.GetFileNameWithoutExtension(copyAsset) + ".json")));

        var splitOut = Path.Combine(workspace.Root, "out", "EditedSplit", Path.GetFileName(copyAsset));
        var splitResult = workbench.SaveBinary(splitOut, splitExports: true);
        Assert.False(workbench.IsDirty);
        Assert.Equal(splitOut, splitResult.OutputAssetPath);
        Assert.Contains(splitOut, splitResult.OutputFiles);
        Assert.Contains(Path.ChangeExtension(splitOut, ".uexp"), splitResult.OutputFiles);
        Assert.True(File.Exists(Path.ChangeExtension(splitOut, ".uexp")));
        Assert.True(splitResult.TotalBytes >= splitResult.AssetBytes);
        Assert.Equal(64, splitResult.Sha256.Length);
        Assert.Contains("read-back check passed", splitResult.Summary);
        Assert.Contains("split", splitResult.Summary);
        Assert.Equal(sourceHashBefore, UAssetWorkbench.Open(copyAsset).SourceSha256);

        Assert.Throws<InvalidOperationException>(() => workbench.SaveBinary(splitOut, splitExports: true, overwrite: false));
        var overwriteResult = workbench.SaveBinary(splitOut, splitExports: true, overwrite: true);
        Assert.True(File.Exists(overwriteResult.OutputAssetPath));

        Assert.Throws<InvalidOperationException>(() => workbench.SaveBinary(copyAsset, splitExports: true, overwrite: true));
        Assert.Equal(sourceHashBefore, UAssetWorkbench.Open(copyAsset).SourceSha256);

        var reopened = UAssetWorkbench.Open(splitOut);
        Assert.True(reopened.HasSeparateUexp);
        var reopenedTree = reopened.BuildExportTree(exportIndex);
        Assert.Equal("99.5", Find(reopenedTree, "WBFloat").Value);
        Assert.Equal("Edited Pickaxe 99", Find(reopenedTree, "DisplayName").Value);
        Assert.Equal("false", Find(reopenedTree, "WBBool").Value);
        Assert.Equal("Epic", Find(reopenedTree, "WBEnum").Value);
        Assert.Equal("Hello 99", Find(reopenedTree, "WBString").Value);
        Assert.Equal("Hello text 99", Find(reopenedTree, "WBText").Value);
        Assert.Equal("4.25", Flatten(reopenedTree).Single(node => node.Path == innerPath + "/Fields[0]").Value);
        Assert.Equal("25", Find(reopenedTree, "WBArray").Children[1].Value);
        Assert.Equal("Beta", Find(reopenedTree, "WBSet").Children[0].Value);
        Assert.Equal("40", Find(reopenedTree, "WBMap").Children[0].Children[1].Value);
        Assert.Equal("/Game/Other/Asset.Asset:Sub", Find(reopenedTree, "WBSoft").Value);

        var singleOut = Path.Combine(workspace.Root, "out", "EditedSingle", Path.GetFileName(copyAsset));
        var singleResult = reopened.SaveBinary(singleOut, splitExports: false);
        Assert.Single(singleResult.OutputFiles);
        Assert.False(File.Exists(Path.ChangeExtension(singleOut, ".uexp")));
        Assert.Contains("single", singleResult.Summary);
        var reopenedSingle = UAssetWorkbench.Open(singleOut);
        Assert.False(reopenedSingle.HasSeparateUexp);
        Assert.Equal("99.5", Find(reopenedSingle.BuildExportTree(exportIndex), "WBFloat").Value);

        var importedOut = Path.Combine(workspace.Root, "out", "Imported", Path.GetFileName(copyAsset));
        var importResult = UAssetWorkbench.ImportJson(jsonResult.JsonPath, importedOut, splitExports: true);
        Assert.Equal(importedOut, importResult.OutputAssetPath);
        Assert.Contains(Path.ChangeExtension(importedOut, ".uexp"), importResult.OutputFiles);
        Assert.True(File.Exists(importedOut));
        Assert.True(File.Exists(Path.ChangeExtension(importedOut, ".uexp")));
        var imported = UAssetWorkbench.Open(importedOut);
        Assert.Equal("4.25", Flatten(imported.BuildExportTree(exportIndex)).Single(node => node.Path == innerPath + "/Fields[0]").Value);
        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.ImportJson(jsonResult.JsonPath, importedOut, splitExports: true, overwrite: false));
        var importOverwrite = UAssetWorkbench.ImportJson(jsonResult.JsonPath, importedOut, splitExports: false, overwrite: true);
        Assert.Single(importOverwrite.OutputFiles);
        Assert.False(File.Exists(Path.ChangeExtension(importedOut, ".uexp")));

        var singleImportOut = Path.Combine(workspace.Root, "out", "ImportedSingle", Path.GetFileName(copyAsset));
        var singleImport = UAssetWorkbench.ImportJson(jsonResult.JsonPath, singleImportOut, splitExports: false);
        Assert.Single(singleImport.OutputFiles);
        Assert.False(File.Exists(Path.ChangeExtension(singleImportOut, ".uexp")));

        var badJson = Path.Combine(workspace.Root, "out", "bad.json");
        File.WriteAllText(badJson, "{ not json");
        Assert.Throws<InvalidDataException>(() => UAssetWorkbench.ImportJson(badJson, Path.Combine(workspace.Root, "out", "Bad", "bad.uasset")));
        var emptyJson = Path.Combine(workspace.Root, "out", "empty.json");
        File.WriteAllText(emptyJson, "{}");
        Assert.Throws<InvalidDataException>(() => UAssetWorkbench.ImportJson(emptyJson, Path.Combine(workspace.Root, "out", "Bad", "empty.uasset")));
    }

    [Fact]
    public void DataTable_EditsRows_AddsCopiesDuplicatesDeletes_AndFiltersTree()
    {
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(workspace.Fixture.ItemsTablePath);
        var tableIndex = FindExportIndex(workbench, "DataTableExport");
        var tree = workbench.BuildExportTree(tableIndex);
        var rows = tree.Where(node => node.ValueKind == UAssetValueKinds.Row).ToList();
        Assert.Equal(7, rows.Count);
        var pickaxeRow = rows.Single(node => node.Name == ItemFixtureSet.PickaxeRow);
        var maxStackNode = pickaxeRow.Children.Single(child => child.Name == "MaxStackSize");
        Assert.True(maxStackNode.IsNumeric);

        workbench.SetValue(tableIndex, maxStackNode.Path, "99");
        var editedTree = workbench.BuildExportTree(tableIndex);
        var editedPickaxe = editedTree.Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == ItemFixtureSet.PickaxeRow);
        Assert.Equal("99", editedPickaxe.Children.Single(child => child.Name == "MaxStackSize").Value);

        var filtered = workbench.BuildExportTree(tableIndex, "99");
        var filteredFlat = Flatten(filtered).ToList();
        Assert.Contains(filteredFlat, node => node.Name == "MaxStackSize" && node.Value == "99");
        Assert.Contains(filteredFlat, node => node.ValueKind == UAssetValueKinds.Row && node.Name == ItemFixtureSet.PickaxeRow);
        Assert.DoesNotContain(filteredFlat, node => node.Name == "UseDuration");
        var byRowName = workbench.BuildExportTree(tableIndex, ItemFixtureSet.PickaxeRow);
        var onlyRow = Assert.Single(byRowName);
        Assert.Equal(ItemFixtureSet.PickaxeRow, onlyRow.Name);
        Assert.Empty(onlyRow.Children);
        Assert.Empty(workbench.BuildExportTree(tableIndex, "zzz-no-match"));

        var addMessage = workbench.AddTableRow(tableIndex, "Test_Row_Copy", pickaxeRow.Path);
        Assert.Contains("Test_Row_Copy", addMessage);
        var withNewRow = workbench.BuildExportTree(tableIndex);
        var newRow = withNewRow.Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == "Test_Row_Copy");
        Assert.Equal("99", newRow.Children.Single(child => child.Name == "MaxStackSize").Value);
        Assert.Throws<InvalidOperationException>(() => workbench.AddTableRow(tableIndex, "Test_Row_Copy"));
        Assert.Throws<InvalidOperationException>(() => workbench.AddTableRow(tableIndex, "Bad/Name"));

        workbench.AddTableRow(tableIndex, "Test_Empty", null, "FortItemRow");
        var emptyRow = workbench.BuildExportTree(tableIndex).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == "Test_Empty");
        Assert.Empty(emptyRow.Children);
        workbench.AddStructField(tableIndex, emptyRow.Path, "MaxStackSize", "Int", "5");
        var filledRow = workbench.BuildExportTree(tableIndex).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == "Test_Empty");
        workbench.SetValue(tableIndex, filledRow.Children[0].Path, "6");
        Assert.Equal("6", workbench.BuildExportTree(tableIndex).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == "Test_Empty").Children[0].Value);

        workbench.DuplicateNode(tableIndex, newRow.Path);
        var duplicated = workbench.BuildExportTree(tableIndex).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == "Test_Row_Copy_Copy");
        Assert.Equal("99", duplicated.Children.Single(child => child.Name == "MaxStackSize").Value);
        workbench.SetValue(tableIndex, duplicated.Children.Single(child => child.Name == "MaxStackSize").Path, "123");
        Assert.Equal("99", workbench.BuildExportTree(tableIndex).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == "Test_Row_Copy").Children.Single(child => child.Name == "MaxStackSize").Value);
        workbench.DeleteNode(tableIndex, duplicated.Path);
        Assert.DoesNotContain(workbench.BuildExportTree(tableIndex), node => node.Name == "Test_Row_Copy_Copy");
        workbench.DeleteNode(tableIndex, emptyRow.Path);
        Assert.DoesNotContain(workbench.BuildExportTree(tableIndex), node => node.Name == "Test_Empty");

        var outPath = Path.Combine(workspace.Root, "out", "AthenaItems_Edit", "AthenaItems.uasset");
        var saved = workbench.SaveBinary(outPath, splitExports: true);
        Assert.Contains(outPath, saved.OutputFiles);
        var reopened = UAssetWorkbench.Open(outPath);
        var reopenedRows = reopened.BuildExportTree(tableIndex).Where(node => node.ValueKind == UAssetValueKinds.Row).ToList();
        Assert.Equal("99", reopenedRows.Single(node => node.Name == ItemFixtureSet.PickaxeRow).Children.Single(child => child.Name == "MaxStackSize").Value);
        Assert.Equal("99", reopenedRows.Single(node => node.Name == "Test_Row_Copy").Children.Single(child => child.Name == "MaxStackSize").Value);
        Assert.DoesNotContain(reopenedRows, node => node.Name == "Test_Empty");
    }

    [Fact]
    public void ExportJson_RefusesToOverwriteSourceCompanionJson()
    {
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(workspace.Fixture.RiflePath);
        var sourceJson = Path.ChangeExtension(workbench.SourceAssetPath, ".json");
        Assert.Throws<InvalidOperationException>(() => workbench.ExportJson(sourceJson));
        Assert.False(File.Exists(sourceJson));
    }

    [Fact]
    public void NumberDiff_MarksOldAndNewNumbers_KeepsLabelNumbersNeutral_AndRoundTripsText()
    {
        const string raw = "raw 25.07 → 99.5";
        var rawRuns = NumberDiff.Split(raw);
        Assert.Equal(raw, string.Concat(rawRuns.Select(run => run.Text)));
        var rawNumbers = rawRuns.Where(run => run.IsNumber).ToList();
        Assert.Equal(["25.07", "99.5"], rawNumbers.Select(run => run.Text).ToList());
        Assert.Equal([NumberDiffSide.Old, NumberDiffSide.New], rawNumbers.Select(run => run.Side).ToList());
        Assert.All(rawRuns.Where(run => !run.IsNumber), run => Assert.Equal(NumberDiffSide.None, run.Side));

        const string labelled = "Property 3 (Slot 2): 31 → 35";
        var labelledRuns = NumberDiff.Split(labelled);
        Assert.Equal(labelled, string.Concat(labelledRuns.Select(run => run.Text)));
        var labelledNumbers = labelledRuns.Where(run => run.IsNumber).ToList();
        Assert.Equal(["3", "2", "31", "35"], labelledNumbers.Select(run => run.Text).ToList());
        Assert.Equal([NumberDiffSide.None, NumberDiffSide.None, NumberDiffSide.Old, NumberDiffSide.New], labelledNumbers.Select(run => run.Side).ToList());

        const string single = "Damage (DmgPB): 31";
        Assert.All(NumberDiff.Split(single), run => Assert.Equal(NumberDiffSide.None, run.Side));
        Assert.All(NumberDiff.Split("raw aaaa → bbbb"), run => Assert.False(run.IsNumber));
        Assert.Empty(NumberDiff.Split(null));
        Assert.Empty(NumberDiff.Split(string.Empty));
    }

    [Fact]
    public void Workbench_AddPropertyKinds_CoverEveryRequiredTypeFamily()
    {
        foreach (var kind in new[]
                 {
                     "Float", "Double", "Int", "Int8", "Int16", "Int64", "UInt16", "UInt32", "UInt64",
                     "Bool", "Byte", "Enum", "Name", "String", "Text", "Object", "SoftObject", "Struct",
                     "Array", "Set", "Map", "GameplayTagContainer"
                 })
        {
            Assert.Contains(kind, UAssetWorkbench.AddPropertyKinds);
        }
    }

    [Fact]
    public void Tree_MarksOnlyNumericValues_AndKeepsRowsNamesAndContainersQuietForTheNumberSystem()
    {
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(workspace.Fixture.ItemsTablePath);
        var tableIndex = FindExportIndex(workbench, "DataTableExport");
        var flat = Flatten(workbench.BuildExportTree(tableIndex)).ToList();
        var maxStack = flat.First(node => node.Name == "MaxStackSize");
        Assert.True(maxStack.IsNumeric);
        Assert.True(maxStack.Editable);
        Assert.Equal(UAssetValueKinds.Number, maxStack.ValueKind);
        Assert.Equal("Int", maxStack.Type);

        var row = flat.First(node => node.ValueKind == UAssetValueKinds.Row && node.Name == ItemFixtureSet.PickaxeRow);
        Assert.False(row.IsNumeric);
        Assert.False(row.Editable);
        Assert.Contains("MaxStackSize", string.Join("|", row.Children.Select(child => child.Name)));
        Assert.All(flat.Where(node => node.ValueKind is UAssetValueKinds.Name or UAssetValueKinds.String or UAssetValueKinds.Row), node => Assert.False(node.IsNumeric));
        Assert.All(flat.Where(node => node.ValueKind == UAssetValueKinds.Number && node.Editable), node => Assert.True(node.IsNumeric));
        Assert.True(UAssetWorkbench.IsNumericKind("Object"));
        Assert.True(UAssetWorkbench.IsNumericKind("ObjectProperty"));
        Assert.True(UAssetWorkbench.IsNumericKind("FloatProperty"));
        Assert.False(UAssetWorkbench.IsNumericKind("NameProperty"));
        Assert.False(UAssetWorkbench.IsNumericKind("StructProperty"));

        var rifle = UAssetWorkbench.Open(workspace.Fixture.RiflePath);
        var objectNode = Flatten(rifle.BuildExportTree(0)).First(node => node.ValueKind == UAssetValueKinds.Object);
        Assert.True(objectNode.IsNumeric);
        Assert.True(int.TryParse(objectNode.RawValue, out _));
    }

    [Fact]
    public void SpecialProperties_AreEditable_AndSurviveBinaryRoundTrip()
    {
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(workspace.Fixture.RiflePath);
        var export = workbench.Asset.Exports.OfType<NormalExport>().First();
        foreach (var name in new[] { "RawPayload", "Vector", "LegacyDelegate", "OnLegacy", "LegacyField", "LegacySoft", "AthenaAmmoDataRifles", "FakeSoftPath" })
        {
            workbench.Asset.AddNameReference(new FString(name));
        }

        var readOnlyProperties = new PropertyData[]
        {
            new RawStructPropertyData(new FName(workbench.Asset, "RawPayload"))
            {
                StructType = new FName(workbench.Asset, "RawPayloadStruct"),
                Value = [1, 2, 3, 4, 5, 6],
            },
            new DelegatePropertyData(new FName(workbench.Asset, "LegacyDelegate"))
            {
                Value = new FDelegate(FPackageIndex.FromRawIndex(0), new FName(workbench.Asset, "OnLegacy")),
            },
            new MulticastDelegatePropertyData(new FName(workbench.Asset, "LegacyMulticast"))
            {
                Value = [new FDelegate(FPackageIndex.FromRawIndex(0), new FName(workbench.Asset, "OnLegacy"))],
            },
            new FieldPathPropertyData(new FName(workbench.Asset, "LegacyField"))
            {
                Value = new FFieldPath(),
            },
        };
        workbench.Asset.AddNameReference(new FString("LegacyMulticast"));
        export.Data.AddRange(readOnlyProperties);
        var softPath = new SoftObjectPathPropertyData(new FName(workbench.Asset, "LegacySoft"))
        {
            Value = new FSoftObjectPath(null, new FName(workbench.Asset, "AthenaAmmoDataRifles"), new FString("")),
        };
        export.Data.Add(softPath);

        var tree = workbench.BuildExportTree(0);
        var rawNode = tree.Single(item => item.Name == "RawPayload");
        Assert.Equal(UAssetValueKinds.RawStruct, rawNode.ValueKind);
        Assert.True(rawNode.Editable);
        Assert.False(rawNode.IsNumeric);
        Assert.Contains("6 byte", rawNode.Value);
        Assert.Equal("01 02 03 04 05 06", rawNode.RawValue);
        foreach (var name in new[] { "LegacyDelegate", "LegacyMulticast", "LegacyField", "LegacySoft" })
        {
            var editableNode = tree.Single(item => item.Name == name);
            Assert.True(editableNode.Editable);
            Assert.False(editableNode.IsNumeric);
        }
        Assert.Equal(UAssetValueKinds.SoftObjectPath, tree.Single(item => item.Name == "LegacySoft").ValueKind);
        Assert.Equal(UAssetValueKinds.Delegate, tree.Single(item => item.Name == "LegacyDelegate").ValueKind);
        Assert.Equal(UAssetValueKinds.Delegate, tree.Single(item => item.Name == "LegacyMulticast").ValueKind);
        Assert.Equal(UAssetValueKinds.FieldPath, tree.Single(item => item.Name == "LegacyField").ValueKind);

        // New editable values: raw bytes (hex), delegates, field path and legacy soft object path.
        Assert.Throws<InvalidOperationException>(() => workbench.SetValue(0, rawNode.Path, "0A 0B 0"));
        Assert.Throws<InvalidOperationException>(() => workbench.SetValue(0, rawNode.Path, "ZZ"));
        workbench.SetValue(0, rawNode.Path, "0A 0B FF");
        workbench.SetValue(0, tree.Single(item => item.Name == "LegacyDelegate").Path, "Object=0; Delegate=ChangedFn");
        workbench.SetValue(0, tree.Single(item => item.Name == "LegacyMulticast").Path, "Object=0; Delegate=First | Object=0; Delegate=Second");
        workbench.SetValue(0, tree.Single(item => item.Name == "LegacyField").Path, "Owner=0; Alpha:Beta");
        workbench.SetValue(0, tree.Single(item => item.Name == "LegacySoft").Path, "/Game/Test/NewSoft.NewSoft");
        Assert.Throws<InvalidOperationException>(() => workbench.SetValue(0, tree.Single(item => item.Name == "LegacyDelegate").Path, "not a delegate"));
        Assert.Throws<InvalidOperationException>(() => workbench.SetValue(0, tree.Single(item => item.Name == "LegacyDelegate").Path, "Object=999; Delegate=Bad"));

        var editedTree = workbench.BuildExportTree(0);
        Assert.Contains("3 byte", editedTree.Single(item => item.Name == "RawPayload").Value);
        Assert.Equal("0A 0B FF", editedTree.Single(item => item.Name == "RawPayload").RawValue);
        Assert.Contains("Object=0", editedTree.Single(item => item.Name == "LegacyDelegate").Value);
        Assert.Contains("ChangedFn", editedTree.Single(item => item.Name == "LegacyDelegate").Value);
        Assert.Equal("2 delegate(s)", editedTree.Single(item => item.Name == "LegacyMulticast").Value);
        Assert.Contains("Alpha:Beta", editedTree.Single(item => item.Name == "LegacyField").Value);
        Assert.Contains("NewSoft", editedTree.Single(item => item.Name == "LegacySoft").Value);

        var outPath = Path.Combine(workspace.Root, "out", "Rifle_SoftPath", "WID_Rifle.uasset");
        var saved = workbench.SaveBinary(outPath, splitExports: true);
        Assert.Contains(outPath, saved.OutputFiles);
        var reopened = UAssetWorkbench.Open(outPath);
        var reopenedNodes = reopened.BuildExportTree(0);
        var again = reopenedNodes.Single(item => item.Name == "LegacySoft");
        Assert.Equal(UAssetValueKinds.SoftObjectPath, again.ValueKind);
        Assert.True(again.Editable);
        Assert.False(again.IsNumeric);
        Assert.Contains("NewSoft", again.Value);
        Assert.Contains("ChangedFn", reopenedNodes.Single(item => item.Name == "LegacyDelegate").Value);
        Assert.Equal("2 delegate(s)", reopenedNodes.Single(item => item.Name == "LegacyMulticast").Value);
        Assert.Contains("Alpha:Beta", reopenedNodes.Single(item => item.Name == "LegacyField").Value);
        Assert.Contains("3 byte", reopenedNodes.Single(item => item.Name == "RawPayload").Value);
        Assert.Contains(reopenedNodes, item => item.Name == "Rarity" && item.Editable);
    }

    [Fact]
    public void SaveBinary_FailedOverwrite_KeepsPreviousVerifiedOutputIntact()
    {
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(workspace.Fixture.RiflePath);
        var outPath = Path.Combine(workspace.Root, "out", "Rifle_Overwrite", "WID_Rifle.uasset");
        workbench.SaveBinary(outPath, splitExports: true);
        var uexpPath = Path.ChangeExtension(outPath, ".uexp");
        var assetBefore = File.ReadAllBytes(outPath);
        var uexpBefore = File.ReadAllBytes(uexpPath);

        // Force a serialization failure while overwrite is enabled: the previous output must stay intact.
        workbench.Asset.Exports.Add(null!);
        Assert.ThrowsAny<Exception>(() => workbench.SaveBinary(outPath, splitExports: true, overwrite: true));
        Assert.Equal(assetBefore, File.ReadAllBytes(outPath));
        Assert.Equal(uexpBefore, File.ReadAllBytes(uexpPath));

        workbench.Asset.Exports.RemoveAt(workbench.Asset.Exports.Count - 1);
        workbench.SaveBinary(outPath, splitExports: false, overwrite: true);
        Assert.True(File.Exists(outPath));
        Assert.False(File.Exists(uexpPath));
        Assert.Contains(UAssetWorkbench.Open(outPath).BuildExportTree(0), item => item.Name == "Rarity");
    }

    [Fact]
    public void CreateDataTable_AddsRowsAndColumns_AndRoundTripsThroughBinarySave()
    {
        using var workspace = new TempWorkspace();
        var tablePath = Path.Combine(workspace.Root, "out", "CustomWeaponTable.uasset");
        var created = UAssetWorkbench.CreateDataTable(tablePath, "CustomWeaponTable", "CustomWeaponRow", "Row_One", splitExports: true);
        Assert.Equal(tablePath, created.OutputAssetPath);
        Assert.True(File.Exists(tablePath));
        Assert.True(File.Exists(Path.ChangeExtension(tablePath, ".uexp")));
        Assert.Contains("Created DataTable 'CustomWeaponTable'", created.Summary);

        var workbench = UAssetWorkbench.Open(tablePath);
        Assert.Contains(workbench.ReadExports(), export => export.Kind == "DataTableExport");
        Assert.Contains(workbench.BuildExportTree(0), node => node.Name == "Row_One" && node.ValueKind == UAssetValueKinds.Row);

        workbench.AddTableRow(0, "Row_Two", structType: "CustomWeaponRow");
        workbench.AddTableColumn(0, "DmgPB", "Float", "35");
        workbench.AddTableColumn(0, "Notes", "String", "added column");
        var rows = workbench.BuildExportTree(0);
        foreach (var rowName in new[] { "Row_One", "Row_Two" })
        {
            var row = rows.Single(node => node.Name == rowName);
            Assert.Contains(row.Children, field => field.Name == "DmgPB" && field.Value == "35");
            Assert.Contains(row.Children, field => field.Name == "Notes" && field.Value == "added column");
        }

        var secondRow = rows.Single(node => node.Name == "Row_Two");
        var dmgField = secondRow.Children.Single(field => field.Name == "DmgPB");
        workbench.SetValue(0, dmgField.Path, "42.5");
        Assert.Throws<InvalidOperationException>(() => workbench.AddTableColumn(0, "DmgPB", "Float", "1"));
        Assert.Throws<InvalidOperationException>(() => workbench.AddTableColumn(0, "BadKind", "Struct", null));

        var outPath = Path.Combine(workspace.Root, "out", "CustomWeaponTable_build", "CustomWeaponTable.uasset");
        workbench.SaveBinary(outPath, splitExports: true);
        var reopened = UAssetWorkbench.Open(outPath);
        var reopenedRows = reopened.BuildExportTree(0);
        Assert.Equal("35", reopenedRows.Single(row => row.Name == "Row_One").Children.Single(field => field.Name == "DmgPB").Value);
        Assert.Equal("42.5", reopenedRows.Single(row => row.Name == "Row_Two").Children.Single(field => field.Name == "DmgPB").Value);
        Assert.Equal("added column", reopenedRows.Single(row => row.Name == "Row_Two").Children.Single(field => field.Name == "Notes").Value);

        var emptyPath = Path.Combine(workspace.Root, "out", "EmptyTable.uasset");
        UAssetWorkbench.CreateDataTable(emptyPath, "EmptyTable", "FortItemRow", firstRowName: null, splitExports: false);
        var empty = UAssetWorkbench.Open(emptyPath);
        Assert.DoesNotContain(empty.BuildExportTree(0), node => node.ValueKind == UAssetValueKinds.Row);
        Assert.Throws<InvalidOperationException>(() => empty.AddTableColumn(0, "DmgPB", "Float", "10"));
        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.CreateDataTable(emptyPath, "EmptyTable", "FortItemRow", splitExports: false));
    }

    [Fact]
    public void LinkDataTableRow_UpdatesExistingHandleAndCanCreateANewHandle()
    {
        using var workspace = new TempWorkspace();
        var tablePath = Path.Combine(workspace.Root, "out", "CustomTable", "MyWeaponTable.uasset");
        UAssetWorkbench.CreateDataTable(tablePath, "MyWeaponTable", "FortWeaponRow", "WID_Rifle_Custom", splitExports: true);

        var sourceHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(workspace.Fixture.RiflePath)));
        var workbench = UAssetWorkbench.Open(workspace.Fixture.RiflePath);
        var message = workbench.LinkDataTableRow(0, tablePath, "WID_Rifle_Custom", "WeaponStatHandle", "/Game/Custom/Weapons");
        Assert.Contains("Linked 'WeaponStatHandle'", message);
        Assert.Contains("MyWeaponTable", message);
        var tree = workbench.BuildExportTree(0);
        var handle = tree.Single(node => node.Name == "WeaponStatHandle");
        Assert.Contains(handle.Children, field => field.Name == "RowName" && field.Value == "WID_Rifle_Custom");
        var tableField = handle.Children.Single(field => field.Name == "DataTable");
        Assert.Contains("MyWeaponTable", tableField.Value);
        Assert.Contains(workbench.ReadImports(), import => import.ClassName == "DataTable" && import.ObjectName == "MyWeaponTable");
        Assert.Contains(workbench.ReadImports(), import => import.PackageName == "/Game/Custom/Weapons/MyWeaponTable");
        Assert.Throws<InvalidOperationException>(() => workbench.LinkDataTableRow(0, tablePath, "Missing_Row", "WeaponStatHandle"));
        Assert.Throws<InvalidOperationException>(() => workbench.LinkDataTableRow(0, tablePath, "WID_Rifle_Custom", "Rarity"));

        workbench.LinkDataTableRow(0, tablePath, "WID_Rifle_Custom", "SecondaryTable");
        var createdHandle = workbench.BuildExportTree(0).Single(node => node.Name == "SecondaryTable");
        Assert.Equal("Struct", handle.ValueKind);
        Assert.Contains(createdHandle.Children, field => field.Name == "RowName" && field.Value == "WID_Rifle_Custom");
        Assert.Throws<InvalidOperationException>(() => workbench.LinkDataTableRow(0, tablePath, "WID_Rifle_Custom", "SecondaryTable", null, forceNewHandle: true));
        workbench.LinkDataTableRow(0, tablePath, "WID_Rifle_Custom", "ThirdTable", null, forceNewHandle: true);
        Assert.Contains(workbench.BuildExportTree(0), node => node.Name == "ThirdTable" && node.ValueKind == UAssetValueKinds.Struct);

        var outPath = Path.Combine(workspace.Root, "out", "Rifle_Linked", "WID_Rifle.uasset");
        workbench.SaveBinary(outPath, splitExports: true);
        var reopened = UAssetWorkbench.Open(outPath);
        var reopenedHandle = reopened.BuildExportTree(0).Single(node => node.Name == "WeaponStatHandle");
        Assert.Contains(reopenedHandle.Children, field => field.Name == "RowName" && field.Value == "WID_Rifle_Custom");
        Assert.Contains(reopened.BuildExportTree(0), node => node.Name == "SecondaryTable");
        Assert.Equal(sourceHash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(workspace.Fixture.RiflePath))));
    }
}
