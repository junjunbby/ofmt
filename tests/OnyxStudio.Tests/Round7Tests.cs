using System.Diagnostics;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Tests;

public sealed class Round7Tests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("round7");
            Directory.CreateDirectory(Root);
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

    private static string CreateTableWithRow(string root, string name, string rowName = "Row_01")
    {
        var path = Path.Combine(root, name + ".uasset");
        UAssetWorkbench.CreateDataTable(path, name, "FortItemRow", rowName, splitExports: true, overwrite: false);
        return path;
    }

    private static void WriteMinimalUsmap(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x30C4);
        writer.Write((byte)0); // v0, no versioning header
        writer.Write((byte)0); // no compression
        writer.Write((uint)12);
        writer.Write((uint)12);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
    }

    [Fact]
    public void MapStructOverrides_ParseFormatApplyAndNormalize()
    {
        var parsed = UAssetWorkbench.ParseMapStructOverrides("""
            # comment
            Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier
            Ids=:LinearColor; Flags=Guid
            // another comment
            """);

        Assert.Equal(3, parsed.Count);
        Assert.Equal("MovieSceneTrackIdentifier:MovieSceneTrackIdentifier", parsed["Tracks"]);
        Assert.Equal(":LinearColor", parsed["Ids"]);
        Assert.Equal("Guid:", parsed["Flags"]);
        var formatted = UAssetWorkbench.FormatMapStructOverrides(parsed);
        Assert.Contains("Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier", formatted);
        Assert.Contains("Ids=:LinearColor", formatted);
        var roundTrip = UAssetWorkbench.ParseMapStructOverrides(formatted);
        Assert.Equal(parsed.OrderBy(pair => pair.Key), roundTrip.OrderBy(pair => pair.Key));

        var bad = Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.ParseMapStructOverrides("NoSeparator"));
        Assert.Contains("MapPropertyName=KeyStruct:ValueStruct", bad.Message);
        var badName = Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.ParseMapStructOverrides("=Key:Value"));
        Assert.Contains("MapPropertyName=KeyStruct:ValueStruct", badName.Message);

        using var workspace = new TempWorkspace();
        var table = CreateTableWithRow(workspace.Root, "OverrideTable");
        var workbench = UAssetWorkbench.Open(table, EngineVersion.VER_UE4_26, null, parsed);
        Assert.Equal(3, workbench.MapStructTypeOverrides.Count);
        Assert.Equal(":LinearColor", workbench.MapStructTypeOverrides["Ids"]);
        Assert.True(workbench.Asset.MapStructTypeOverride.ContainsKey("Tracks"));
        Assert.Equal("MovieSceneTrackIdentifier", workbench.Asset.MapStructTypeOverride["Tracks"].Item1.ToString());
    }

    [Fact]
    public void ReplaceAllReferences_RenamesEveryFName_AndRoundTrips()
    {
        using var workspace = new TempWorkspace();
        var table = CreateTableWithRow(workspace.Root, "RefTable", "OldRow");
        var workbench = UAssetWorkbench.Open(table, EngineVersion.VER_UE4_26);
        workbench.AddStructField(0, "Rows[0]", "OldField", "Int", "5", null);
        var longName = Assert.Throws<InvalidOperationException>(() =>
            workbench.AddStructField(0, "Rows[0]", new string('N', 1025), "Int", "1", null));
        Assert.Contains("1024", longName.Message);
        var none = workbench.ReplaceAllReferences("MissingName", "OtherName");
        Assert.Equal(0, none.ReplacedCount);
        Assert.Throws<InvalidOperationException>(() => workbench.ReplaceAllReferences("OldField", "OldField"));
        Assert.Throws<InvalidOperationException>(() => workbench.ReplaceAllReferences("", "New"));
        Assert.Throws<InvalidOperationException>(() => workbench.ReplaceAllReferences("OldField", ""));
        var tooLong = Assert.Throws<InvalidOperationException>(() => workbench.ReplaceAllReferences("OldField", new string('A', 1025)));
        Assert.Contains("1024", tooLong.Message);

        var result = workbench.ReplaceAllReferences("OldField", "NewField");
        Assert.True(result.ReplacedCount >= 1);
        Assert.Contains("OldField", result.Summary);
        Assert.Contains("NewField", result.Summary);
        Assert.True(workbench.IsDirty);
        var row = workbench.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
        Assert.Contains(row.Children, child => child.Name == "NewField" && child.Value == "5");
        Assert.DoesNotContain(row.Children, child => child.Name == "OldField");
        Assert.Contains(workbench.ReadNameMap(), entry => entry.Value == "NewField");

        var rowResult = workbench.ReplaceAllReferences("OldRow", "NewRow");
        Assert.True(rowResult.ReplacedCount >= 1);
        var rowAfter = workbench.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
        Assert.Equal("NewRow", rowAfter.Name);

        var outPath = Path.Combine(workspace.Root, "out", "RefTable-fixed.uasset");
        workbench.SaveBinary(outPath, splitExports: false);
        var reopened = UAssetWorkbench.Open(outPath, EngineVersion.VER_UE4_26);
        var reopenedRow = reopened.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
        Assert.Equal("NewRow", reopenedRow.Name);
        Assert.Contains(reopenedRow.Children, child => child.Name == "NewField" && child.Value == "5");
    }

    [Fact]
    public void Clipboard_CopiesPastesRowsFieldsAndMapEntries_AcrossAssets()
    {
        using var workspace = new TempWorkspace();
        var sourcePath = CreateTableWithRow(workspace.Root, "ClipSource");
        var targetPath = CreateTableWithRow(workspace.Root, "ClipTarget", "Row_02");
        var source = UAssetWorkbench.Open(sourcePath, EngineVersion.VER_UE4_26);
        source.AddStructField(0, "Rows[0]", "CopiedInt", "Int", "42", null);
        source.AddStructField(0, "Rows[0]", "CopiedMap", "Map", null, "NameProperty:IntProperty");
        source.AddMapEntry(0, "Rows[0]/Fields[1]", "KeyA", "7");
        source.AddStructField(0, "Rows[0]", "CopiedText", "Text", "Hello clipboard", null);

        var fieldPayload = source.CopyNodeToClipboard(0, "Rows[0]/Fields[0]");
        Assert.Equal(UAssetClipboardKinds.Property, fieldPayload.Kind);
        Assert.Contains("CopiedInt", fieldPayload.Summary);
        var fieldJson = UAssetWorkbench.SerializeClipboard(fieldPayload);
        var fieldRoundTrip = UAssetWorkbench.ParseClipboard(fieldJson);
        Assert.Equal(fieldPayload.SourcePath, fieldRoundTrip.SourcePath);
        Assert.Equal(fieldPayload.PropertyJson, fieldRoundTrip.PropertyJson);
        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.ParseClipboard("not json"));
        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.ParseClipboard("   "));

        var entryPayload = source.CopyNodeToClipboard(0, "Rows[0]/Fields[1]/Entries[0]");
        Assert.Equal(UAssetClipboardKinds.MapEntry, entryPayload.Kind);
        Assert.NotNull(entryPayload.KeyJson);
        Assert.NotNull(entryPayload.ValueJson);

        var target = UAssetWorkbench.Open(targetPath, EngineVersion.VER_UE4_26);
        var pasted = target.PasteClipboard(0, "Rows[0]", fieldRoundTrip);
        Assert.Contains("Rows[0]/Fields[0]", pasted);
        Assert.Contains("Rows[0]/Fields[0]", target.BuildExportTree(0).Single(node => node.Path == "Rows[0]").Children.Select(child => child.Path).ToArray()[0]);

        // Paste the map entry into a map created in the target asset through the same clipboard mechanism.
        target.AddStructField(0, "Rows[0]", "TargetMap", "Map", null, "NameProperty:IntProperty");
        var mapPath = target.BuildExportTree(0).Single(node => node.Path == "Rows[0]").Children
            .Single(child => child.Name == "TargetMap").Path;
        var mapPasted = target.PasteClipboard(0, mapPath, entryPayload);
        Assert.Contains("Entries[0]", mapPasted);
        var mapNode = Flatten(target.BuildExportTree(0)).Single(node => node.Path == mapPath);
        Assert.Equal("KeyA", mapNode.Children[0].Children[0].Value);
        Assert.Equal("7", mapNode.Children[0].Children[1].Value);

        var rowPayload = source.CopyNodeToClipboard(0, "Rows[0]");
        var rootPasted = target.PasteClipboard(0, null, rowPayload);
        Assert.Contains("Rows[1]", rootPasted);
        var row2 = target.BuildExportTree(0).Single(node => node.Path == "Rows[1]");
        Assert.Contains(row2.Children, child => child.Name == "CopiedInt" && child.Value == "42");
        Assert.Contains(row2.Children, child => child.Name == "CopiedText" && child.Value == "Hello clipboard");
        Assert.Contains(row2.Children, child => child.Name == "CopiedMap");

        var textPayload = source.CopyNodeToClipboard(0, "Rows[0]/Fields[2]");
        var rootProperty = Assert.Throws<InvalidOperationException>(() => target.PasteClipboard(0, null, textPayload));
        Assert.Contains("root of a DataTable", rootProperty.Message);
        var wrongKind = Assert.Throws<InvalidOperationException>(() => target.PasteClipboard(0, "Rows[0]", entryPayload));
        Assert.Contains("map entry", wrongKind.Message, StringComparison.OrdinalIgnoreCase);
        var wrongKind2 = Assert.Throws<InvalidOperationException>(() => target.PasteClipboard(0, mapPath, fieldRoundTrip));
        Assert.Contains("map entry", wrongKind2.Message, StringComparison.OrdinalIgnoreCase);

        var sourceSaved = Path.Combine(workspace.Root, "out", "ClipSource-saved.uasset");
        source.SaveBinary(sourceSaved, splitExports: false);
        var targetSaved = Path.Combine(workspace.Root, "out", "ClipTarget-saved.uasset");
        target.SaveBinary(targetSaved, splitExports: false);

        var reopenedSource = UAssetWorkbench.Open(sourceSaved, EngineVersion.VER_UE4_26);
        var savedRow = reopenedSource.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
        Assert.Contains(savedRow.Children, child => child.Name == "CopiedInt" && child.Value == "42");
        Assert.Contains(Flatten(savedRow.Children), child => child.Name == "Value" && child.Value == "7");
        var reopenedTarget = UAssetWorkbench.Open(targetSaved, EngineVersion.VER_UE4_26);
        var targetRow = reopenedTarget.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
        Assert.Contains(targetRow.Children, child => child.Name == "CopiedInt" && child.Value == "42");
        Assert.Contains(targetRow.Children, child => child.Name == "TargetMap");
        Assert.Contains(reopenedTarget.BuildExportTree(0).Single(node => node.Path == "Rows[1]").Children,
            child => child.Name == "CopiedText" && child.Value == "Hello clipboard");
        Assert.Contains(reopenedTarget.BuildExportTree(0).Single(node => node.Path == "Rows[1]").Children,
            child => child.Name == "CopiedInt" && child.Value == "42");
    }

    [Fact]
    public void UndoSnapshots_RestorePreviousAndLaterStates_AfterSave()
    {
        using var workspace = new TempWorkspace();
        var table = CreateTableWithRow(workspace.Root, "UndoTable");
        var workbench = UAssetWorkbench.Open(table, EngineVersion.VER_UE4_26);
        var before = workbench.CaptureUndoSnapshot("before add");
        Assert.False(before.IsDirty);
        workbench.AddStructField(0, "Rows[0]", "UndoField", "Int", "11", null);
        workbench.SetValue(0, "Rows[0]/Fields[0]", "12");
        var after = workbench.CaptureUndoSnapshot("after edit");
        Assert.True(after.IsDirty);

        var restored = workbench.RestoreUndoSnapshot(before);
        Assert.Contains("before add", restored);
        Assert.False(workbench.IsDirty);
        Assert.Empty(workbench.BuildExportTree(0).Single(node => node.Path == "Rows[0]").Children);

        workbench.RestoreUndoSnapshot(after);
        Assert.True(workbench.IsDirty);
        var row = workbench.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
        Assert.Contains(row.Children, child => child.Name == "UndoField" && child.Value == "12");

        var outPath = Path.Combine(workspace.Root, "out", "UndoTable-restored.uasset");
        workbench.SaveBinary(outPath, splitExports: false);
        var reopened = UAssetWorkbench.Open(outPath, EngineVersion.VER_UE4_26);
        Assert.Contains(reopened.BuildExportTree(0).Single(node => node.Path == "Rows[0]").Children,
            child => child.Name == "UndoField" && child.Value == "12");
        Assert.Throws<InvalidOperationException>(() => workbench.RestoreUndoSnapshot(new UAssetUndoSnapshot(string.Empty, false, "empty")));
    }

    [Fact]
    public void ContainerTree_SoftObjectPaths_DataTableShape_AndHideReadOnly()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: true);
        var table = UAssetWorkbench.Open(fixture.ItemsTablePath);
        var exportIndex = table.ReadExports().First(export => export.Kind == "DataTableExport").Index;
        var shape = table.GetDataTableShape(exportIndex);
        Assert.True(shape.RowCount > 0);
        Assert.True(shape.ColumnCount > 0);
        Assert.NotEmpty(shape.ColumnNames);
        Assert.Contains(shape.ColumnNames, name => name.Length > 0);
        Assert.Throws<InvalidOperationException>(() => table.GetDataTableShape(table.ReadExports().First(export => export.Kind != "DataTableExport").Index));

        var container = table.BuildContainerTree();
        Assert.Equal("Package", container[0].Kind);
        Assert.Contains(container, row => row.Kind == "Name" && row.Label == "#0");
        Assert.Contains(container, row => row.Kind == "Import" && row.Label.StartsWith("-#1 "));
        Assert.Contains(container, row => row.Kind == "Export" && row.Value.Contains("DataTable"));
        Assert.Contains(container, row => row.Label.StartsWith("Soft Object Path List"));
        Assert.All(container, row => Assert.InRange(row.Depth, 0, 1));
        Assert.Equal(table.NameCount, container.Count(row => row.Kind == "Name"));
        Assert.Equal(table.ImportCount, container.Count(row => row.Kind == "Import"));
        Assert.Equal(table.ExportCount, container.Count(row => row.Kind == "Export"));
        Assert.Equal(table.NameCount, table.ReadNameMap().Count);

        // RawExport trees have a read-only Raw row; hiding read-only rows removes it but keeps editable rows.
        var rawExport = table.ReadExports().FirstOrDefault(export => export.Kind == "RawExport");
        var textTable = CreateTableWithRow(workspace.Root, "ReadOnlyTable");
        var textWorkbench = UAssetWorkbench.Open(textTable, EngineVersion.VER_UE4_26);
        var dataTable = textWorkbench.Asset.Exports.OfType<DataTableExport>().Single();
        textWorkbench.Asset.AddNameReference(new FString("FormatText"));
        dataTable.Table.Data[0].Value.Add(new TextPropertyData(new FName(textWorkbench.Asset, "FormatText"))
        {
            HistoryType = TextHistoryType.OrderedFormat,
        });
        var normalTree = textWorkbench.BuildExportTree(0);
        Assert.Contains(Flatten(normalTree), node => node.Name == "FormatText" && !node.Editable);
        var hiddenTree = textWorkbench.BuildExportTree(0, null, hideReadOnly: true);
        Assert.DoesNotContain(Flatten(hiddenTree), node => node.Name == "FormatText");
        Assert.Contains(Flatten(hiddenTree), node => node.ValueKind == UAssetValueKinds.Row);
        Assert.All(Flatten(hiddenTree), node => Assert.True(node.Editable || node.Children.Count > 0 || node.ValueKind == UAssetValueKinds.Row));
        if (rawExport is not null)
        {
            Assert.NotEmpty(table.BuildExportTree(rawExport.Index, null, hideReadOnly: true));
        }
    }

    [Fact]
    public void SoftObjectProperty_UpdatesSharedSoftObjectPathListEntry()
    {
        using var workspace = new TempWorkspace();
        var table = CreateTableWithRow(workspace.Root, "SoftListTable");
        var workbench = UAssetWorkbench.Open(table, EngineVersion.VER_UE4_26);
        var first = new FSoftObjectPath(null, new FName(workbench.Asset, "/Game/Old/First.First"), new FString(string.Empty));
        var second = new FSoftObjectPath(null, new FName(workbench.Asset, "/Game/Old/Second.Second"), new FString(string.Empty));
        workbench.Asset.SoftObjectPathList = [first, second];
        workbench.Asset.AddNameReference(new FString("SharedSoft"));
        var export = workbench.Asset.Exports.First();
        SoftObjectPropertyData propertyData = new(new FName(workbench.Asset, "SharedSoft")) { Value = first };
        if (export is DataTableExport dataTableExport)
        {
            dataTableExport.Table.Data[0].Value.Add(propertyData);
        }
        else if (export is NormalExport normal)
        {
            normal.Data.Add(propertyData);
        }

        var tree = workbench.BuildExportTree(0);
        var softNode = Node(tree, "SharedSoft");
        Assert.True(softNode.Editable);
        Assert.Contains("/Game/Old/First.First", softNode.Value);
        Assert.Equal(2, workbench.ReadSoftObjectPaths().Count);
        Assert.Contains(workbench.BuildContainerTree(), row => row.Kind == "SoftObjectPath" && row.Value.Contains("/Game/Old/First.First"));
        Assert.Contains(workbench.BuildContainerTree(), row => row.Kind == "SoftObjectPath" && row.Value.Contains("/Game/Old/Second.Second"));

        workbench.SetValue(0, softNode.Path, "/Game/New/Replaced.Replaced:Sub");
        var paths = workbench.ReadSoftObjectPaths();
        Assert.Equal(2, paths.Count);
        Assert.Contains("/Game/New/Replaced.Replaced", paths[0].Path);
        Assert.Contains("Sub", paths[0].Path);
        Assert.Contains("/Game/Old/Second.Second", paths[1].Path);
        Assert.Contains("/Game/New/Replaced.Replaced", Node(workbench.BuildExportTree(0), "SharedSoft").Value);

        // A populated SoftObjectPathList makes UAssetAPI write an index for every FSoftObjectPath. For UE4
        // packages that list is not part of the header, so a saved UE4 file would read the index as an FName.
        // Shared-list editing is therefore in-memory only (UE5 assets with ADD_SOFTOBJECTPATH_LIST persist it).
        var outPath = Path.Combine(workspace.Root, "out", "SoftListTable-saved.uasset");
        workbench.Asset.SoftObjectPathList = null;
        workbench.SetValue(0, softNode.Path, "/Game/New/Replaced.Replaced:Sub");
        workbench.SaveBinary(outPath, splitExports: false);
        var reopened = UAssetWorkbench.Open(outPath, EngineVersion.VER_UE4_26);
        var reopenedTree = reopened.BuildExportTree(0);
        Assert.True(Flatten(reopenedTree).Any(node => node.Name == "SharedSoft"), string.Join(" | ", Flatten(reopenedTree).Select(node => node.Name + "=" + node.Value)));
        Assert.Contains("/Game/New/Replaced.Replaced", Node(reopenedTree, "SharedSoft").Value);
        Assert.Contains("Sub", Node(reopenedTree, "SharedSoft").Value);
    }

    [Fact]
    public void UsmapPatcher_CopyInPlaceBackupAndGuards()
    {
        using var workspace = new TempWorkspace();
        var source = Path.Combine(workspace.Root, "source.usmap");
        var output = Path.Combine(workspace.Root, "out", "patched.usmap");
        WriteMinimalUsmap(source);
        var sourceBytes = File.ReadAllBytes(source);
        var before = UsmapPatcher.Describe(source);
        Assert.Contains("format v0", before);
        Assert.Contains("0 name(s)", before);

        var result = UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_26, output);
        Assert.Equal(Path.GetFullPath(output), result.OutputPath);
        Assert.Equal(string.Empty, result.BackupPath);
        Assert.Contains("Read-back check passed", result.Summary);
        Assert.Equal(sourceBytes, File.ReadAllBytes(source));
        var patched = new Usmap(output);
        var expected = (ObjectVersion)(int)UE4VersionToObjectVersion.VER_UE4_26;
        Assert.Equal(expected, patched.FileVersionUE4);
        Assert.Contains("UE4 object version " + (int)expected, UsmapPatcher.Describe(output));

        var exists = Assert.Throws<InvalidOperationException>(() => UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_26, output));
        Assert.Contains("already exists", exists.Message);
        var guard = Assert.Throws<InvalidOperationException>(() => UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_26));
        Assert.Contains("--out", guard.Message);
        var auto = Assert.Throws<InvalidOperationException>(() => UsmapPatcher.PatchVersion(source, EngineVersion.UNKNOWN, output + "2"));
        Assert.Contains("concrete engine version", auto.Message);
        var missing = Assert.Throws<FileNotFoundException>(() => UsmapPatcher.PatchVersion(Path.Combine(workspace.Root, "missing.usmap"), EngineVersion.VER_UE4_26, output + "2"));
        Assert.Contains("not found", missing.Message);
        var notUsmap = Path.Combine(workspace.Root, "notes.txt");
        File.WriteAllText(notUsmap, "text");
        var extension = Assert.Throws<InvalidOperationException>(() => UsmapPatcher.PatchVersion(notUsmap, EngineVersion.VER_UE4_26, output + "2"));
        Assert.Contains(".usmap", extension.Message);
        var broken = Path.Combine(workspace.Root, "broken.usmap");
        File.WriteAllBytes(broken, [1, 2, 3, 4]);
        var bad = Assert.Throws<InvalidDataException>(() => UsmapPatcher.PatchVersion(broken, EngineVersion.VER_UE4_26, output + "2"));
        Assert.Contains("could not be read", bad.Message, StringComparison.OrdinalIgnoreCase);

        var inPlace = UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_27, outputPath: null, allowInPlace: true, overwrite: true);
        Assert.Equal(source + ".bak", inPlace.BackupPath);
        Assert.Equal(sourceBytes, File.ReadAllBytes(inPlace.BackupPath));
        Assert.Equal((ObjectVersion)(int)UE4VersionToObjectVersion.VER_UE4_27, new Usmap(source).FileVersionUE4);
        Assert.Contains("in place", inPlace.Summary);
        var patched27Bytes = File.ReadAllBytes(source);
        var secondInPlace = UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_26, outputPath: null, allowInPlace: true, overwrite: true);
        Assert.Equal(source + ".bak.1", secondInPlace.BackupPath);
        Assert.Equal(patched27Bytes, File.ReadAllBytes(secondInPlace.BackupPath));
        Assert.Equal(sourceBytes, File.ReadAllBytes(source + ".bak"));
        Assert.Equal((ObjectVersion)(int)UE4VersionToObjectVersion.VER_UE4_26, new Usmap(source).FileVersionUE4);
        var noOverwrite = Path.Combine(workspace.Root, "inplace2.usmap");
        WriteMinimalUsmap(noOverwrite);
        var inPlaceGuard = Assert.Throws<InvalidOperationException>(() => UsmapPatcher.PatchVersion(noOverwrite, EngineVersion.VER_UE4_26, outputPath: null, allowInPlace: true, overwrite: false));
        Assert.Contains("--overwrite", inPlaceGuard.Message);
    }

    [Fact]
    public void FriendlyErrors_EmptyGarbageUmapAndMissingPaths()
    {
        using var workspace = new TempWorkspace();
        var empty = Path.Combine(workspace.Root, "empty.uasset");
        File.WriteAllBytes(empty, []);
        var emptyError = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(empty));
        Assert.Contains("empty", emptyError.Message);
        Assert.Contains("0 bytes", emptyError.Message);
        Assert.Contains("Export the asset again", emptyError.Message);

        var garbage = Path.Combine(workspace.Root, "garbage.uasset");
        File.WriteAllBytes(garbage, [1, 2, 3, 4, 5, 6, 7, 8]);
        var garbageError = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(garbage, EngineVersion.VER_UE4_26));
        Assert.Contains("Could not read", garbageError.Message);
        Assert.Contains("very small", garbageError.Message);

        var map = Path.Combine(workspace.Root, "level.umap");
        File.WriteAllBytes(map, [1, 2, 3, 4]);
        var mapError = Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.Open(map));
        Assert.Contains(".umap", mapError.Message);
        Assert.Contains("does not parse or modify maps", mapError.Message);
        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.Open(map + ".bak.umap"));
        Assert.Throws<FileNotFoundException>(() => UAssetWorkbench.Open(Path.Combine(workspace.Root, "missing.uasset")));

        var text = Path.Combine(workspace.Root, "notes.txt");
        File.WriteAllText(text, "hello");
        var typeError = Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.Open(text));
        Assert.Contains(".uasset or .uexp", typeError.Message);

        var orphanUexp = Path.Combine(workspace.Root, "orphan.uexp");
        File.WriteAllBytes(orphanUexp, [1, 2, 3]);
        var orphanError = Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.Open(orphanUexp));
        Assert.Contains(".uasset", orphanError.Message);
        Assert.Contains("same folder", orphanError.Message);

        Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.Open(" "));
        var badOverride = Assert.Throws<InvalidOperationException>(() => UAssetWorkbench.ParseMapStructOverrides("NoEquals"));
        Assert.Contains("not valid", badOverride.Message);
        Assert.Contains("MapPropertyName=KeyStruct:ValueStruct", badOverride.Message);
    }

    [Fact]
    public void LargeTable_ShapeSearchAndTreeStayResponsive()
    {
        using var workspace = new TempWorkspace();
        var table = CreateTableWithRow(workspace.Root, "LargeTable");
        var workbench = UAssetWorkbench.Open(table, EngineVersion.VER_UE4_26);
        workbench.AddTableColumn(0, "Col_A", "Int", "1");
        workbench.AddTableColumn(0, "Col_B", "Float", "2.5");
        workbench.AddTableColumn(0, "Col_C", "String", "text");
        for (var i = 2; i <= 120; i++)
        {
            workbench.AddTableRow(0, $"Row_{i:000}", "Rows[0]");
        }

        var stopwatch = Stopwatch.StartNew();
        var shape = workbench.GetDataTableShape(0);
        Assert.Equal(120, shape.RowCount);
        Assert.Equal(3, shape.ColumnCount);
        Assert.Equal(["Col_A", "Col_B", "Col_C"], shape.ColumnNames);
        var filtered = workbench.BuildExportTree(0, "Col_C", hideReadOnly: true);
        Assert.Equal(120, filtered.Count);
        Assert.All(filtered, row => Assert.Contains(row.Children, child => child.Name == "Col_C" && child.Value == "text"));
        stopwatch.Stop();
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"Large table shape/search took {stopwatch.Elapsed}.");

        var savedPath = Path.Combine(workspace.Root, "out", "LargeTable-saved.uasset");
        var save = Stopwatch.StartNew();
        workbench.SaveBinary(savedPath, splitExports: false);
        save.Stop();
        Assert.True(File.Exists(savedPath));
        Assert.True(save.Elapsed < TimeSpan.FromSeconds(60), $"Saving 120 rows took {save.Elapsed}.");
        var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26);
        Assert.Equal(120, reopened.GetDataTableShape(0).RowCount);
    }

    [Fact]
    public void UiSettings_NewUAssetOptions_DefaultNormalizeRoundTripAndChanges()
    {
        var settings = new UiSettings();
        Assert.Equal("Default", settings.UAssetExpandOnOpen);
        Assert.True(settings.UAssetRememberExpansion);
        Assert.False(settings.UAssetHideReadOnly);
        Assert.Contains("Default", UiSettings.UAssetExpandModes);
        Assert.Contains("All", UiSettings.UAssetExpandModes);
        Assert.Contains("Collapsed", UiSettings.UAssetExpandModes);

        var invalid = new UiSettings { UAssetExpandOnOpen = "Everything", UAssetRememberExpansion = false, UAssetHideReadOnly = true };
        invalid.Normalize();
        Assert.Equal("Default", invalid.UAssetExpandOnOpen);
        Assert.False(invalid.UAssetRememberExpansion);
        Assert.True(invalid.UAssetHideReadOnly);
        invalid.UAssetExpandOnOpen = "collapsed";
        invalid.Normalize();
        Assert.Equal("Collapsed", invalid.UAssetExpandOnOpen);

        var directory = TestPaths.NewOutput("round7-settings");
        var path = Path.Combine(directory, "settings.json");
        var app = new AppSettings
        {
            MapStructTypeOverrides = new Dictionary<string, string>
            {
                ["Tracks"] = "MovieSceneTrackIdentifier:MovieSceneTrackIdentifier",
                ["Ids"] = " : LinearColor ",
            },
            Ui = new UiSettings
            {
                UAssetExpandOnOpen = "All",
                UAssetRememberExpansion = false,
                UAssetHideReadOnly = true,
            },
        };
        app.Save(path);
        var loaded = AppSettings.Load(path);
        Assert.Equal("All", loaded.Ui.UAssetExpandOnOpen);
        Assert.False(loaded.Ui.UAssetRememberExpansion);
        Assert.True(loaded.Ui.UAssetHideReadOnly);
        Assert.Equal("MovieSceneTrackIdentifier:MovieSceneTrackIdentifier", loaded.MapStructTypeOverrides["Tracks"]);
        Assert.Equal(":LinearColor", loaded.MapStructTypeOverrides["Ids"]);

        var left = new UiSettings { UAssetExpandOnOpen = "All" };
        var right = left.Clone();
        Assert.True(left.ContentEquals(right));
        right.UAssetHideReadOnly = true;
        Assert.False(left.ContentEquals(right));
        right = left.Clone();
        right.UAssetRememberExpansion = false;
        Assert.False(left.ContentEquals(right));
        right = left.Clone();
        right.UAssetExpandOnOpen = "Collapsed";
        Assert.False(left.ContentEquals(right));
    }

    [Fact]
    public void TypeDescriptions_CoverAllAddKinds_AndNewTypesAreEditable()
    {
        foreach (var kind in UAssetWorkbench.AddPropertyKinds)
        {
            Assert.False(string.IsNullOrWhiteSpace(StudioDescriptions.TypeDescription(kind)), $"Missing type description: {kind}");
        }

        foreach (var name in new[] { "SoftObjectPath", "RawStruct", "Delegate", "MulticastDelegate", "FieldPath", "StringTableEntry", "AssetObject" })
        {
            var description = StudioDescriptions.TypeDescription(name);
            Assert.False(string.IsNullOrWhiteSpace(description), $"Missing type description: {name}");
            Assert.DoesNotContain("read-only", description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("UAssetGUI or JSON", description, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("hex", StudioDescriptions.TypeDescription("RawStruct"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AssetObject", StudioDescriptions.KnownTypeNames);
    }

    [Fact]
    public void Round7_WorkbenchFeatures_AreWiredInAppCliScriptsAndDocs()
    {
        var appPath = Path.Combine(TestPaths.Root, "src", "OnyxStudio.App");
        var window = File.ReadAllText(Path.Combine(appPath, "MainWindow.xaml"));
        var codeBehind = File.ReadAllText(Path.Combine(appPath, "MainWindow.xaml.cs"));
        var viewModel = File.ReadAllText(Path.Combine(appPath, "ViewModels", "UAssetWorkbenchViewModel.cs"));
        var settingsVm = File.ReadAllText(Path.Combine(appPath, "ViewModels", "UiSettingsViewModel.cs"));
        var assetCli = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "AssetCommands.cs"));
        var selfTest = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "SelfTestCommands.cs"));
        var program = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "Program.cs"));

        foreach (var key in new[]
                 {
                     "AssetMapOverridesButton", "AssetReplaceReferencesButton", "AssetPatchUsmapButton",
                     "AssetCopyEntryButton", "AssetPasteEntryButton", "AssetUndoButton", "AssetRedoButton",
                     "AssetHideReadOnlyCheck", "AssetTabContainer", "AssetContainerList",
                     "AssetMapOverrides_Click", "AssetReplaceReferences_Click", "AssetPatchUsmap_Click",
                     "AssetCopyEntry_Click", "AssetPasteEntry_Click", "AssetUndo_Click", "AssetRedo_Click",
                     "AssetTabContainer_Click", "SettingsUAssetExpandCombo", "SettingsUAssetRememberExpansionCheck",
                     "SettingsUAssetHideReadOnlyCheck",
                 })
        {
            Assert.Contains(key, window);
        }

        Assert.Contains("Key=\"Z\"", window);
        Assert.Contains("Key=\"Y\"", window);
        Assert.Contains("AssetTabContainer_Click", window);
        Assert.Contains("ShowAssetReplaceReferencesDialogAsync", codeBehind);
        Assert.Contains("ShowAssetMapOverridesDialogAsync", codeBehind);
        Assert.Contains("ShowAssetPatchUsmapDialogAsync", codeBehind);
        Assert.Contains("UsmapPatcher.PatchVersion(", codeBehind);
        Assert.Contains("UAssetViewModel.SetMapOverrides(_settings.MapStructTypeOverrides)", codeBehind);
        Assert.Contains("UAssetViewModel.Configure(_settings.Ui)", codeBehind);
        Assert.Contains("RefreshAfterStateChange();", viewModel);
        Assert.Contains("UAssetViewModel.Undo()", codeBehind);
        Assert.Contains("UAssetViewModel.Redo()", codeBehind);
        Assert.Contains("UAssetViewModel.CopySelectedNode()", codeBehind);
        Assert.Contains("UAssetViewModel.PasteClipboard(", codeBehind);
        Assert.Contains("_settings.MapStructTypeOverrides = stored;", codeBehind);

        Assert.Contains("CaptureUndoSnapshot", viewModel);
        Assert.Contains("RestoreUndoSnapshot", viewModel);
        Assert.Contains("UndoLimit = 20", viewModel);
        Assert.Contains("CopyNodeToClipboard", viewModel);
        Assert.Contains("PasteClipboard", viewModel);
        Assert.Contains("ReplaceAllReferences", viewModel);
        Assert.Contains("BuildContainerTree", viewModel);
        Assert.Contains("_expansionMemory", viewModel);
        Assert.Contains("UAssetWorkbench.Open(path, engine, mappings, overrides)", viewModel);
        Assert.Contains("UAssetExpandOnOpen", settingsVm);
        Assert.Contains("UAssetRememberExpansion", settingsVm);
        Assert.Contains("UAssetHideReadOnly", settingsVm);

        foreach (var token in new[]
                 {
                     "\"replace-references\" or \"replace-all\" => ReplaceReferences(rest)",
                     "\"copy-node\" => CopyNode(rest)",
                     "\"paste-node\" => PasteNode(rest)",
                     "\"patch-usmap\" => PatchUsmap(rest)",
                     "\"usmap-info\" => UsmapInfo(rest)",
                     "\"map-overrides\"",
                     "workbench.ReplaceAllReferences(",
                     "workbench.CopyNodeToClipboard(",
                     "workbench.PasteClipboard(",
                     "UsmapPatcher.PatchVersion(",
                     "\"no-schema\"",
                     "BuildExportTree(exportIndex, filter, parsed.Flags.Contains(\"hide-readonly\"))",
                 })
        {
            Assert.Contains(token, assetCli);
        }

        Assert.Contains("\"selftest\" or \"self-test\" => OnyxStudio.Cli.SelfTestCommands.Run(", program);
        Assert.Contains("CreateMinimalUsmap", selfTest);
        Assert.Contains("clipboard-paste-cross-asset", selfTest);
        Assert.Contains("usmap-in-place-backup", selfTest);
        Assert.Contains("friendly-errors", selfTest);

        var smokePs1 = Path.Combine(TestPaths.Root, "scripts", "windows-smoke.ps1");
        var smokeCmd = Path.Combine(TestPaths.Root, "scripts", "windows-smoke.cmd");
        var smokeDoc = Path.Combine(TestPaths.Root, "docs", "WINDOWS_SMOKE_TEST.md");
        Assert.True(File.Exists(smokePs1));
        Assert.True(File.Exists(smokeCmd));
        Assert.True(File.Exists(smokeDoc));
        var ps1 = File.ReadAllText(smokePs1);
        foreach (var token in new[] { "dotnet build", "selftest", "items tools", "cook", "dry-run", "smoke-report", "OnyxStudio.App", "$ErrorActionPreference = \"Continue\"" })
        {
            Assert.Contains(token, ps1);
        }

        var guide = File.ReadAllText(Path.Combine(TestPaths.Root, "docs", "COMPLETE_GUIDE.md"));
        var features = File.ReadAllText(Path.Combine(TestPaths.Root, "docs", "UASSET_WORKBENCH_FEATURES.md"));
        var smoke = File.ReadAllText(smokeDoc);
        foreach (var token in new[] { "Replace all references", "Map-Struct-Type", "Zwischenablage", ".usmap", "RawStruct", "SoftObjectPath", "Undo", "Redo", "CONTAINER" })
        {
            Assert.Contains(token, features);
        }

        Assert.Contains("scripts\\windows-smoke", guide);
        Assert.Contains("windows-smoke.ps1", smoke);
        Assert.Contains("Was danach in der App", smoke);
    }
}
