using OnyxStudio.AppLogic;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Tests;

public sealed class UiLogicTests
{
    private static UAssetTreeNode Node(string path, string name, string type, string value, bool editable = true, params UAssetTreeNode[] children) =>
        new(ExportIndex: 0, path, name, type, value, value, UAssetValueKinds.String, editable, false, UAssetAddKinds.None, false, false, string.Empty, children);

    private static List<UAssetTreeNode> Tree() =>
    [
        Node("Data[0]", "Root", "Struct", string.Empty, true,
            Node("Data[0]/Fields[0]", "Alpha", "Int", "10"),
            Node("Data[0]/Fields[1]", "Beta", "String", "hello", true,
                Node("Data[0]/Fields[1]/Fields[0]", "Nested", "Name", "needle"))),
    ];

    private static UAssetClipboardPayload Payload(string kind, string summary = "entry") => new()
    {
        Kind = kind,
        SourceAsset = "Source.uasset",
        SourceExport = "0",
        SourcePath = "Rows[0]/Fields[0]",
        Summary = summary,
        PropertyJson = kind == UAssetClipboardKinds.Property ? "{}" : null,
        KeyJson = kind == UAssetClipboardKinds.MapEntry ? "{}" : null,
        ValueJson = kind == UAssetClipboardKinds.MapEntry ? "{}" : null,
    };

    // ----------------------------------------------------------------- expansion memory

    [Fact]
    public void ExpansionMemory_ParseAndModeNames_AreCanonical()
    {
        Assert.Equal(UAssetExpandMode.Default, UAssetExpansionMemory.ParseMode(null));
        Assert.Equal(UAssetExpandMode.Default, UAssetExpansionMemory.ParseMode("something"));
        Assert.Equal(UAssetExpandMode.All, UAssetExpansionMemory.ParseMode(" ALL "));
        Assert.Equal(UAssetExpandMode.Collapsed, UAssetExpansionMemory.ParseMode("collapsed"));
        Assert.Equal("Default", UAssetExpansionMemory.ModeName(UAssetExpandMode.Default));
        Assert.Equal("All", UAssetExpansionMemory.ModeName(UAssetExpandMode.All));
        Assert.Equal("Collapsed", UAssetExpansionMemory.ModeName(UAssetExpandMode.Collapsed));
    }

    [Fact]
    public void ExpansionMemory_DefaultMode_ExpandsRootsOnly_AndFilterAlwaysExpands()
    {
        var memory = new UAssetExpansionMemory();
        memory.SetPreferences("Default", rememberExpansion: true);
        memory.RestoreForAsset("/game/table.uasset");

        Assert.Equal(UAssetExpandMode.Default, memory.CurrentMode);
        Assert.True(memory.IsRowExpanded(0, "Rows[0]", depth: 0, hasChildren: true));
        Assert.False(memory.IsRowExpanded(0, "Rows[0]/Fields[0]", depth: 1, hasChildren: true));
        Assert.False(memory.IsRowExpanded(0, "Rows[0]/Fields[0]", depth: 1, hasChildren: false));
        Assert.True(memory.IsRowExpanded(0, "Rows[0]/Fields[0]", depth: 1, hasChildren: true, filterActive: true));
    }

    [Fact]
    public void ExpansionMemory_ToggleRow_UsesPerExportPathKey_AndRejectsInvalidToggles()
    {
        var memory = new UAssetExpansionMemory();
        memory.SetPreferences("Collapsed", rememberExpansion: true);
        memory.RestoreForAsset("a.uasset");

        Assert.False(memory.IsRowExpanded(0, "Rows[0]", 0, true));
        Assert.True(memory.ToggleRow(0, "Rows[0]", currentlyExpanded: false, hasChildren: true, filterActive: false));
        Assert.True(memory.IsRowExpanded(0, "Rows[0]", 0, true));
        Assert.False(memory.IsRowExpanded(1, "Rows[0]", 0, true));
        Assert.True(memory.ToggleRow(0, "Rows[0]", currentlyExpanded: true, hasChildren: true, filterActive: false));
        Assert.False(memory.IsRowExpanded(0, "Rows[0]", 0, true));

        Assert.False(memory.ToggleRow(0, "Leaf", false, hasChildren: false, filterActive: false));
        Assert.False(memory.ToggleRow(0, "Rows[0]", false, hasChildren: true, filterActive: true));
        Assert.False(memory.ToggleRow(0, " ", false, hasChildren: true, filterActive: false));
    }

    [Fact]
    public void ExpansionMemory_ExpandAndCollapseAll_ResetOverridesAndMode()
    {
        var memory = new UAssetExpansionMemory();
        memory.SetPreferences("Default", true);
        memory.RestoreForAsset("x.uasset");
        memory.ToggleRow(0, "Rows[0]", false, true, false);

        memory.ExpandAll();
        Assert.Equal(UAssetExpandMode.All, memory.CurrentMode);
        Assert.Empty(memory.Overrides);
        Assert.True(memory.IsRowExpanded(0, "Deep", depth: 5, hasChildren: true));

        memory.ToggleRow(0, "Deep", true, true, false);
        memory.CollapseAll();
        Assert.Equal(UAssetExpandMode.Collapsed, memory.CurrentMode);
        Assert.Empty(memory.Overrides);
        Assert.False(memory.IsRowExpanded(0, "Root", depth: 0, hasChildren: true));
    }

    [Fact]
    public void ExpansionMemory_RemembersPerAsset_OnlyWhenEnabled_AndIsCaseInsensitive()
    {
        var memory = new UAssetExpansionMemory();
        memory.SetPreferences("Default", rememberExpansion: true);
        memory.RestoreForAsset("C:\\Game\\A.uasset");
        memory.ToggleRow(0, "Rows[0]", false, true, false);

        memory.SaveForAsset("C:\\Game\\A.uasset");
        Assert.Equal(1, memory.RememberedAssetCount);

        memory.RestoreForAsset("c:\\game\\a.uasset");
        Assert.True(memory.IsRowExpanded(0, "Rows[0]", 0, true));

        memory.RestoreForAsset("C:\\Game\\B.uasset");
        Assert.Equal(UAssetExpandMode.Default, memory.CurrentMode);
        Assert.True(memory.IsRowExpanded(0, "Rows[0]", 0, true));
        Assert.False(memory.IsRowExpanded(0, "Rows[0]", 1, true));
        Assert.Empty(memory.Overrides);

        memory.SetPreferences("Collapsed", rememberExpansion: false);
        memory.RestoreForAsset("C:\\Game\\A.uasset");
        Assert.False(memory.IsRowExpanded(0, "Rows[0]", 0, true));
        memory.SaveForAsset("C:\\Game\\C.uasset");
        Assert.Equal(1, memory.RememberedAssetCount);
        memory.SaveForAsset(null);
        memory.SaveForAsset(" ");
        Assert.Equal(1, memory.RememberedAssetCount);
    }

    [Fact]
    public void ExpansionMemory_RememberedModeAndOverridesSurviveRestore_AndForgetAllClears()
    {
        var memory = new UAssetExpansionMemory();
        memory.SetPreferences("Collapsed", true);
        memory.RestoreForAsset("asset-a");
        memory.ToggleRow(0, "Rows[0]", false, true, false);
        memory.SaveForAsset("asset-a");

        memory.SetPreferences("Default", true);
        memory.RestoreForAsset("asset-a");
        Assert.Equal(UAssetExpandMode.Collapsed, memory.CurrentMode);
        Assert.True(memory.IsRowExpanded(0, "Rows[0]", 0, true));
        Assert.False(memory.IsRowExpanded(0, "Other", 0, true));
        Assert.Single(memory.Overrides);

        memory.ForgetAll();
        Assert.Equal(0, memory.RememberedAssetCount);
        memory.RestoreForAsset("asset-a");
        Assert.Equal(UAssetExpandMode.Default, memory.CurrentMode);
        Assert.True(memory.IsRowExpanded(0, "Rows[0]", 0, true));
        Assert.False(memory.IsRowExpanded(0, "Rows[0]", 1, true));
        Assert.Empty(memory.Overrides);
    }

    [Fact]
    public void ExpansionMemory_FilterExpansion_AppliesAllMode()
    {
        var memory = new UAssetExpansionMemory();
        memory.SetPreferences("Collapsed", true);
        memory.RestoreForAsset("a");
        memory.ApplyFilterExpansion(filterActive: false);
        Assert.Equal(UAssetExpandMode.Collapsed, memory.CurrentMode);
        memory.ApplyFilterExpansion(filterActive: true);
        Assert.Equal(UAssetExpandMode.All, memory.CurrentMode);
    }

    // ----------------------------------------------------------------- undo history

    private sealed record Snapshot(string Id, string Description);

    private static UAssetUndoHistory<Snapshot> NewHistory(Func<Snapshot, string>? describe = null) =>
        new(limit: 20, describe ?? (snapshot => snapshot.Description));

    [Fact]
    public void UndoHistory_RejectsBadLimit_AndStartsEmpty()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UAssetUndoHistory<string>(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UAssetUndoHistory<string>(-3));
        var history = NewHistory();
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(string.Empty, history.NextUndoLabel);
        Assert.Equal(string.Empty, history.NextRedoLabel);
        Assert.False(history.TryBeginUndo(out _));
        Assert.False(history.TryBeginRedo(out _));
        Assert.Equal(20, history.Limit);
    }

    [Fact]
    public void UndoHistory_PushEdit_TrimsOldestAtLimit_AndGivesLabels()
    {
        var history = new UAssetUndoHistory<string>(limit: 3, describe: value => value);
        history.PushEdit("one");
        history.PushEdit("two");
        history.PushEdit("three");
        history.PushEdit("four");

        Assert.Equal(3, history.UndoCount);
        Assert.Equal("four", history.NextUndoLabel);
        Assert.True(history.TryBeginUndo(out var first));
        Assert.Equal("four", first);
        Assert.Equal("three", history.NextUndoLabel);
        Assert.True(history.TryBeginUndo(out var second));
        Assert.Equal("three", second);
        Assert.True(history.TryBeginUndo(out var third));
        Assert.Equal("two", third);
        Assert.False(history.TryBeginUndo(out _));

        var blank = new UAssetUndoHistory<string>(describe: _ => "  ");
        blank.PushEdit("x");
        Assert.Equal("last edit", blank.NextUndoLabel);
    }

    [Fact]
    public void UndoHistory_UndoRedoProtocol_MovesSnapshotsBetweenStacks()
    {
        var history = NewHistory();
        history.PushEdit(new Snapshot("s0", "before edit"));
        history.PushEdit(new Snapshot("s1", "edit 1"));

        Assert.True(history.TryBeginUndo(out var target));
        Assert.Equal("s1", target.Id);
        Assert.Equal("before edit", history.NextUndoLabel);
        Assert.False(history.CanRedo);

        history.CompleteUndo(new Snapshot("current", "edit 2"));
        Assert.Equal(1, history.UndoCount);
        Assert.Equal(1, history.RedoCount);
        Assert.Equal("before edit", history.NextUndoLabel);
        Assert.Equal("edit 2", history.NextRedoLabel);

        Assert.True(history.TryBeginRedo(out var redo));
        Assert.Equal("current", redo.Id);
        history.CompleteRedo(target);
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(0, history.RedoCount);
        Assert.Equal("edit 1", history.NextUndoLabel);
    }

    [Fact]
    public void UndoHistory_CancelUndoAndRedo_RestoreStacks_AndPushEditClearsRedo()
    {
        var history = NewHistory();
        history.PushEdit(new Snapshot("a", "A"));
        history.PushEdit(new Snapshot("b", "B"));
        Assert.True(history.TryBeginUndo(out var targetB));
        history.CancelUndo(targetB);
        Assert.Equal(2, history.UndoCount);
        Assert.Equal(0, history.RedoCount);

        Assert.True(history.TryBeginUndo(out var undone));
        Assert.Equal("b", undone.Id);
        history.CompleteUndo(new Snapshot("current", "C"));
        Assert.True(history.CanRedo);

        Assert.True(history.TryBeginRedo(out var redo));
        history.CancelRedo(redo);
        Assert.Equal(1, history.RedoCount);

        history.PushEdit(new Snapshot("new", "New edit"));
        Assert.False(history.CanRedo);
        Assert.Equal("New edit", history.NextUndoLabel);
    }

    [Fact]
    public void UndoHistory_RedoStackIsAlsoBounded_AndClearResetsBoth()
    {
        var history = new UAssetUndoHistory<int>(limit: 2, describe: value => value.ToString());
        history.PushEdit(1);
        history.PushEdit(2);
        history.PushEdit(3);
        Assert.True(history.TryBeginUndo(out _));
        history.CompleteUndo(10);
        Assert.True(history.TryBeginUndo(out _));
        history.CompleteUndo(11);
        history.CompleteUndo(12);
        Assert.Equal(2, history.RedoCount);
        Assert.Equal("12", history.NextRedoLabel);
        Assert.True(history.TryBeginRedo(out var newestRedo));
        Assert.Equal(12, newestRedo);
        Assert.True(history.TryBeginRedo(out var olderRedo));
        Assert.Equal(11, olderRedo);

        history.Clear();
        Assert.Equal(0, history.UndoCount);
        Assert.Equal(0, history.RedoCount);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    // ----------------------------------------------------------------- selection and clipboard target

    [Fact]
    public void SelectionLogic_ExtractAndResolvePath_HandlesMessagesAndFallbacks()
    {
        Assert.Null(UAssetSelectionLogic.ExtractPathFromMessage(null));
        Assert.Null(UAssetSelectionLogic.ExtractPathFromMessage(""));
        Assert.Null(UAssetSelectionLogic.ExtractPathFromMessage("Opened asset"));
        Assert.Null(UAssetSelectionLogic.ExtractPathFromMessage("Value updated at   "));
        Assert.Equal("Rows[0]/Fields[1]", UAssetSelectionLogic.ExtractPathFromMessage("Value updated: 1 (was 2) at Rows[0]/Fields[1]"));
        Assert.Equal("A/B", UAssetSelectionLogic.ExtractPathFromMessage("Saved at x at A/B"));
        Assert.Equal("Rows[0]", UAssetSelectionLogic.ResolveNextSelectionPath("Added row at Rows[0]", "Old/Path"));
        Assert.Equal("Old/Path", UAssetSelectionLogic.ResolveNextSelectionPath("No path here", "Old/Path"));
        Assert.Null(UAssetSelectionLogic.ResolveNextSelectionPath("No path", null));
    }

    [Fact]
    public void SelectionLogic_FindRowAndNode_MatchesExportAndPathExactly()
    {
        var rows = new[]
        {
            new { Export = 0, Path = "Rows[0]" },
            new { Export = 1, Path = "Rows[0]" },
            new { Export = 0, Path = "Rows[1]" },
        };
        var found = UAssetSelectionLogic.FindRow(rows, 1, "Rows[0]", row => row.Export, row => row.Path);
        Assert.NotNull(found);
        Assert.Equal(1, found!.Export);
        Assert.Null(UAssetSelectionLogic.FindRow(rows, 2, "Rows[0]", row => row.Export, row => row.Path));
        Assert.Null(UAssetSelectionLogic.FindRow(rows, 0, "rows[0]", row => row.Export, row => row.Path));
        Assert.Null(UAssetSelectionLogic.FindRow(rows, 0, null, row => row.Export, row => row.Path));

        var tree = Tree();
        var node = UAssetSelectionLogic.FindNode(tree, 0, "Data[0]/Fields[1]/Fields[0]");
        Assert.NotNull(node);
        Assert.Equal("Nested", node!.Name);
        Assert.Null(UAssetSelectionLogic.FindNode(tree, 1, "Data[0]"));
    }

    [Theory]
    [InlineData("Map", "Rows[0]/Fields[4]", null, "Rows[0]/Fields[4]")]
    [InlineData("MapEntry", "Rows[0]/Fields[4]/Entries[2]", null, "Rows[0]/Fields[4]")]
    [InlineData("Map", "Rows[0]/Fields[4]/Entries[2]/Key", null, "Rows[0]/Fields[4]/Entries[2]/Key")]
    [InlineData("String", "Rows[0]/Fields[4]/Entries[2]/Key", null, "Rows[0]/Fields[4]/Entries[2]")]
    [InlineData("String", "Rows[0]/Fields[4]/Entries[0]/Value", null, "Rows[0]/Fields[4]/Entries[0]")]
    [InlineData("Struct", "Rows[0]", null, "Rows[0]")]
    [InlineData("Row", "Rows[0]", null, "Rows[0]")]
    [InlineData("Array", "Data[0]/Fields[0]", null, "Data[0]/Fields[0]")]
    [InlineData("Set", "Data[0]/Fields[0]", null, "Data[0]/Fields[0]")]
    [InlineData("Number", "Rows[0]/Fields[3]", null, "Rows[0]")]
    [InlineData("Number", "Data[0]", null, null)]
    [InlineData("Number", null, null, null)]
    public void SelectionLogic_ResolveTargetPath_MapsSelectionToContainer(string? kind, string? path, string? _, string? expected)
    {
        Assert.Equal(expected, UAssetSelectionLogic.ResolveTargetPath(path, kind));
    }

    [Fact]
    public void SelectionLogic_ResolveClipboardTarget_ValidatesAssetPayloadAndKinds()
    {
        var property = Payload(UAssetClipboardKinds.Property);
        var mapEntry = Payload(UAssetClipboardKinds.MapEntry);

        var noAsset = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]", UAssetValueKinds.Row, property, hasAsset: false);
        Assert.False(noAsset.IsValid);
        Assert.Contains("Open an asset", noAsset.Error);
        Assert.Null(noAsset.TargetPath);

        var noPayload = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]", UAssetValueKinds.Row, null, hasAsset: true);
        Assert.False(noPayload.IsValid);
        Assert.Contains("COPY ENTRY", noPayload.Error);

        var rowTarget = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]", UAssetValueKinds.Row, property, hasAsset: true);
        Assert.True(rowTarget.IsValid);
        Assert.Null(rowTarget.Error);
        Assert.Equal("Rows[0]", rowTarget.TargetPath);
        Assert.Equal(0, rowTarget.ExportIndex);

        var leafTarget = UAssetSelectionLogic.ResolveClipboardTarget(2, "Rows[0]/Fields[1]", UAssetValueKinds.Number, property, hasAsset: true);
        Assert.True(leafTarget.IsValid);
        Assert.Equal("Rows[0]", leafTarget.TargetPath);
        Assert.Equal(2, leafTarget.ExportIndex);

        var mapTarget = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]/Fields[4]", UAssetValueKinds.Map, mapEntry, hasAsset: true);
        Assert.True(mapTarget.IsValid);
        Assert.Equal("Rows[0]/Fields[4]", mapTarget.TargetPath);

        var mapEntrySelection = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]/Fields[4]/Entries[0]", UAssetValueKinds.MapEntry, mapEntry, hasAsset: true);
        Assert.True(mapEntrySelection.IsValid);
        Assert.Equal("Rows[0]/Fields[4]", mapEntrySelection.TargetPath);

        var mapKeySelection = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]/Fields[4]/Entries[0]/Value", UAssetValueKinds.Number, mapEntry, hasAsset: true);
        Assert.True(mapKeySelection.IsValid);
        Assert.Equal("Rows[0]/Fields[4]/Entries[0]", mapKeySelection.TargetPath);

        var entryIntoRow = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]", UAssetValueKinds.Row, mapEntry, hasAsset: true);
        Assert.False(entryIntoRow.IsValid);
        Assert.Contains("map entry", entryIntoRow.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Nothing was changed", entryIntoRow.Error);

        var propertyIntoMap = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]/Fields[4]", UAssetValueKinds.Map, property, hasAsset: true);
        Assert.False(propertyIntoMap.IsValid);
        Assert.Contains("normal property", propertyIntoMap.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Nothing was changed", propertyIntoMap.Error);

        var propertyIntoMapEntry = UAssetSelectionLogic.ResolveClipboardTarget(0, "Rows[0]/Fields[4]/Entries[1]", UAssetValueKinds.MapEntry, property, hasAsset: true);
        Assert.False(propertyIntoMapEntry.IsValid);
        Assert.Contains("normal property", propertyIntoMapEntry.Error, StringComparison.OrdinalIgnoreCase);

        var rootPaste = UAssetSelectionLogic.ResolveClipboardTarget(0, null, UAssetValueKinds.Number, property, hasAsset: true);
        Assert.True(rootPaste.IsValid);
        Assert.Null(rootPaste.TargetPath);
    }

    // ----------------------------------------------------------------- tree filter

    [Fact]
    public void TreeFilter_Flatten_IncludesRootsAndChildrenInOrder()
    {
        var flat = UAssetTreeFilter.Flatten(Tree()).ToList();
        Assert.Equal(["Root", "Alpha", "Beta", "Nested"], flat.Select(node => node.Name));
        var withDepth = UAssetTreeFilter.FlattenWithDepth(Tree()).ToList();
        Assert.Equal([0, 1, 1, 2], withDepth.Select(item => item.Depth));
        Assert.Empty(UAssetTreeFilter.Flatten([]));
    }

    [Fact]
    public void TreeFilter_Matches_AllSearchableFields_CaseInsensitive()
    {
        var node = Node("Rows[0]/Fields[2]", "DmgPB", "Float · Example", "35.5", editable: true);
        Assert.True(UAssetTreeFilter.Matches(node, null));
        Assert.True(UAssetTreeFilter.Matches(node, "  "));
        Assert.True(UAssetTreeFilter.Matches(node, "dmgpb"));
        Assert.True(UAssetTreeFilter.Matches(node, "float"));
        Assert.True(UAssetTreeFilter.Matches(node, "EXAMPLE"));
        Assert.True(UAssetTreeFilter.Matches(node, "35.5"));
        Assert.True(UAssetTreeFilter.Matches(node, "rows[0]"));
        Assert.False(UAssetTreeFilter.Matches(node, "missing"));
    }

    [Fact]
    public void TreeFilter_Filter_KeepsAncestorsOfMatches_AndEmptyFilterReturnsOriginal()
    {
        var tree = Tree();
        var matches = UAssetTreeFilter.Filter(tree, "needle");
        var root = Assert.Single(matches);
        Assert.Equal("Root", root.Name);
        var beta = Assert.Single(root.Children);
        Assert.Equal("Beta", beta.Name);
        var nested = Assert.Single(beta.Children);
        Assert.Equal("Nested", nested.Name);
        Assert.Empty(nested.Children);

        var byType = UAssetTreeFilter.Filter(tree, "Int");
        var intRoot = Assert.Single(byType);
        var alpha = Assert.Single(intRoot.Children);
        Assert.Equal("Alpha", alpha.Name);

        var none = UAssetTreeFilter.Filter(tree, "does-not-exist");
        Assert.Empty(none);

        var unfiltered = UAssetTreeFilter.Filter(tree, "  ");
        Assert.Single(unfiltered);
        Assert.Equal(2, unfiltered[0].Children.Count);
        Assert.Single(unfiltered[0].Children[1].Children);

        var original = Tree();
        var filtered = UAssetTreeFilter.Filter(original, "needle");
        Assert.Equal(2, original[0].Children.Count);
        Assert.Equal("Beta", original[0].Children[1].Name);
        Assert.Single(original[0].Children[1].Children);
        Assert.Equal("Beta", filtered[0].Children[0].Name);
    }

    [Fact]
    public void TreeFilter_FindByPathAndSubtree_RestrictExportWhenRequested()
    {
        var tree = Tree();
        var found = UAssetTreeFilter.FindByPath(tree, "Data[0]/Fields[1]/Fields[0]");
        Assert.NotNull(found);
        Assert.Equal("Nested", found!.Name);
        Assert.Null(UAssetTreeFilter.FindByPath(tree, "Data[0]/Fields[1]/Fields[0]", exportIndex: 1));
        Assert.Null(UAssetTreeFilter.FindByPath(tree, "missing"));
        Assert.Null(UAssetTreeFilter.FindByPath(tree, null));
        Assert.Null(UAssetTreeFilter.FindByPath(tree, " "));

        var subtree = UAssetTreeFilter.FindSubtree(tree, "Data[0]/Fields[1]");
        Assert.Equal(["Beta", "Nested"], subtree.Select(node => node.Name));
        Assert.Empty(UAssetTreeFilter.FindSubtree(tree, "missing"));
    }

    [Fact]
    public void TreeFilter_FilterChangedAndFilterEntries_WorkWithAnyEntryType()
    {
        var entries = new[]
        {
            new { Id = "a", Text = "Damage 35", Changed = true },
            new { Id = "b", Text = "Rarity Rare", Changed = false },
            new { Id = "c", Text = "Damage 40", Changed = true },
        };
        Assert.Equal(3, UAssetTreeFilter.FilterChanged(entries, entry => entry.Changed, changedOnly: false).Count);
        var changed = UAssetTreeFilter.FilterChanged(entries, entry => entry.Changed, changedOnly: true);
        Assert.Equal(["a", "c"], changed.Select(entry => entry.Id));

        var damageChanged = UAssetTreeFilter.FilterEntries(entries, "damage", entry => entry.Text, entry => entry.Changed, changedOnly: true);
        Assert.Equal(["a", "c"], damageChanged.Select(entry => entry.Id));

        var damageAll = UAssetTreeFilter.FilterEntries(entries, "  ", entry => entry.Text, entry => entry.Changed, changedOnly: false);
        Assert.Equal(3, damageAll.Count);

        var noPredicate = UAssetTreeFilter.FilterEntries(entries, "rarity", entry => entry.Text, isChanged: null, changedOnly: true);
        Assert.Equal("b", Assert.Single(noPredicate).Id);
    }

    // ----------------------------------------------------------------- refresh coordinator

    [Fact]
    public void RefreshCoordinator_MutationAndUndoRedo_PlanEveryCollectionAndState()
    {
        var mutation = UAssetRefreshCoordinator.ForMutation();
        Assert.False(mutation.KeepSelection);
        foreach (var part in new[]
                 {
                     UAssetRefreshPart.Header, UAssetRefreshPart.Names, UAssetRefreshPart.Imports,
                     UAssetRefreshPart.Exports, UAssetRefreshPart.SelectedExport, UAssetRefreshPart.TableHelp,
                     UAssetRefreshPart.TableShape, UAssetRefreshPart.Tree, UAssetRefreshPart.Json,
                     UAssetRefreshPart.Container, UAssetRefreshPart.AssetState, UAssetRefreshPart.UndoState,
                 })
        {
            Assert.True(mutation.Includes(part), $"Mutation plan misses {part}");
        }

        Assert.False(mutation.Includes(UAssetRefreshPart.Tabs));
        Assert.Equal(mutation.Parts, UAssetRefreshCoordinator.ForUndoRedo().Parts);
        Assert.Equal(mutation.Parts, UAssetRefreshCoordinator.ForPaste().Parts);
        Assert.False(UAssetRefreshCoordinator.ForUndoRedo().KeepSelection);
        Assert.False(UAssetRefreshCoordinator.ForPaste().KeepSelection);
        Assert.Contains("Header", mutation.PartNames);
        Assert.Contains("UndoState", mutation.PartNames);
        Assert.DoesNotContain("Tabs", mutation.PartNames);
    }

    [Fact]
    public void RefreshCoordinator_OpenViewTreeSettingsAndSave_HaveTargetedPlans()
    {
        var open = UAssetRefreshCoordinator.ForOpen();
        Assert.True(open.Includes(UAssetRefreshCoordinator.FullState));
        Assert.True(open.Includes(UAssetRefreshPart.Tabs));
        Assert.False(open.KeepSelection);

        var view = UAssetRefreshCoordinator.ForViewRefresh();
        Assert.True(view.KeepSelection);
        Assert.True(view.Includes(UAssetRefreshPart.Tree));
        Assert.True(view.Includes(UAssetRefreshPart.Json));
        Assert.False(view.Includes(UAssetRefreshPart.Header));
        Assert.False(view.Includes(UAssetRefreshPart.Container));

        foreach (var plan in new[]
                 {
                     UAssetRefreshCoordinator.ForTreeOnly(),
                     UAssetRefreshCoordinator.ForSettingsChange(),
                 })
        {
            Assert.True(plan.KeepSelection);
            Assert.True(plan.Includes(UAssetRefreshPart.Tree));
            Assert.False(plan.Includes(UAssetRefreshPart.Json));
            Assert.Equal(["Tree"], plan.PartNames);
        }

        var save = UAssetRefreshCoordinator.ForSave();
        Assert.True(save.KeepSelection);
        Assert.True(save.Includes(UAssetRefreshPart.AssetState));
        Assert.False(save.Includes(UAssetRefreshPart.Tree));
        Assert.Contains(UAssetRefreshPart.None, Enum.GetValues<UAssetRefreshPart>());
        Assert.Equal(0, (int)UAssetRefreshPart.None);
    }
}
