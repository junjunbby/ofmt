using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class DiffBatchTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("diff-batch");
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

    private static UAssetWorkbench CreateTable(string path, string tableName, string rowName, bool splitExports)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        UAssetWorkbench.CreateDataTable(path, tableName, "FortItemRow", rowName, splitExports, overwrite: false);
        return UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
    }

    private static string RowPath(UAssetWorkbench workbench, string rowName) =>
        workbench.BuildExportTree(0).Single(node => node.Name == rowName && node.ValueKind == UAssetValueKinds.Row).Path;

    private static string FieldPath(UAssetWorkbench workbench, string rowName, string fieldName) =>
        workbench.BuildExportTree(0)
            .Single(node => node.Name == rowName && node.ValueKind == UAssetValueKinds.Row)
            .Children.Single(child => child.Name == fieldName)
            .Path;

    [Fact]
    public void CompareFiles_ReportsChangedAddedRemovedAndUnchangedEntries()
    {
        using var workspace = new TempWorkspace();
        var baseTable = Path.Combine(workspace.Root, "base", "BaseTable.uasset");
        var baseWorkbench = CreateTable(baseTable, "BaseTable", "Row_One", splitExports: false);
        baseWorkbench.AddTableColumn(0, "Score", "Int", "1");
        baseWorkbench.AddTableColumn(0, "Label", "String", "alpha");
        baseWorkbench.AddTableRow(0, "Row_Two", RowPath(baseWorkbench, "Row_One"));

        var originalPath = Path.Combine(workspace.Root, "original", "DiffTable.uasset");
        baseWorkbench.SaveBinary(originalPath, splitExports: false);

        var original = UAssetWorkbench.Open(originalPath, EngineVersion.VER_UE4_26);
        original.SetValue(0, FieldPath(original, "Row_One", "Score"), "42");
        original.AddTableRow(0, "Row_Three", RowPath(original, "Row_One"));
        original.DeleteNode(0, FieldPath(original, "Row_One", "Label"));
        var editedPath = Path.Combine(workspace.Root, "edited", "DiffTable.uasset");
        original.SaveBinary(editedPath, splitExports: false);

        var diff = UAssetDiffService.CompareFiles(originalPath, editedPath, EngineVersion.VER_UE4_26);
        Assert.True(diff.HasChanges);
        Assert.Contains("changed", diff.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(diff.Entries, entry =>
            entry.Scope == "Property" &&
            entry.Path == "Rows[0]/Fields[0]" &&
            entry.Name == "Score" &&
            entry.ChangeKind == UAssetDiffChangeKinds.Changed &&
            entry.LeftValue == "1" &&
            entry.RightValue == "42");
        Assert.Contains(diff.Entries, entry =>
            entry.Path == "Rows[0]/Fields[1]" &&
            entry.Name == "Label" &&
            entry.ChangeKind == UAssetDiffChangeKinds.Removed &&
            entry.LeftValue == "alpha");
        Assert.Contains(diff.Entries, entry =>
            entry.Path == "Rows[2]" &&
            entry.Name == "Row_Three" &&
            entry.ChangeKind == UAssetDiffChangeKinds.Added);
        Assert.Contains(diff.Entries, entry =>
            entry.Path == "Rows[1]/Fields[1]" &&
            entry.Name == "Label" &&
            entry.LeftValue == "alpha" &&
            entry.RightValue == "alpha" &&
            entry.ChangeKind == UAssetDiffChangeKinds.Unchanged);
        Assert.True(diff.ChangedCount >= 1);
        Assert.True(diff.AddedCount >= 1);
        Assert.True(diff.RemovedCount >= 1);
        Assert.True(diff.UnchangedCount >= 1);
        Assert.Equal(diff.ChangedCount, diff.Entries.Count(entry => entry.ChangeKind == UAssetDiffChangeKinds.Changed));

        var changedOnly = UAssetDiffService.CompareFiles(originalPath, editedPath, EngineVersion.VER_UE4_26, changedOnly: true);
        Assert.All(changedOnly.Entries, entry => Assert.True(entry.IsChanged));
        Assert.DoesNotContain(changedOnly.Entries, entry => entry.ChangeKind == UAssetDiffChangeKinds.Unchanged);
        Assert.Equal(diff.ChangedCount, changedOnly.ChangedCount);
        Assert.Equal(diff.AddedCount, changedOnly.AddedCount);
        Assert.Equal(diff.RemovedCount, changedOnly.RemovedCount);
        Assert.Equal(diff.UnchangedCount, changedOnly.UnchangedCount);
        Assert.True(changedOnly.Entries.Count < diff.Entries.Count);
        Assert.Contains("Showing", changedOnly.Summary);

        var filtered = UAssetDiffService.Compare(original, original, changedOnly: false, filter: "Score");
        Assert.NotEmpty(filtered.Entries);
        Assert.All(filtered.Entries, entry =>
            Assert.Contains("Score", $"{entry.Path} {entry.Name} {entry.Type} {entry.LeftValue} {entry.RightValue} {entry.Group}", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(filtered.Entries, entry => entry.Name == "Label");

        var byValue = UAssetDiffService.Compare(original, original, changedOnly: false, filter: "42");
        Assert.NotEmpty(byValue.Entries);
        Assert.All(byValue.Entries, entry =>
            Assert.Contains("42", $"{entry.Path} {entry.Name} {entry.Type} {entry.LeftValue} {entry.RightValue} {entry.Summary}", StringComparison.OrdinalIgnoreCase));

        var none = UAssetDiffService.CompareFiles(originalPath, originalPath, EngineVersion.VER_UE4_26);
        Assert.False(none.HasChanges);
        Assert.Equal(0, none.ChangedCount);
        Assert.Equal(0, none.AddedCount);
        Assert.Equal(0, none.RemovedCount);
        Assert.NotEmpty(none.Entries);
        Assert.All(none.Entries, entry => Assert.Equal(UAssetDiffChangeKinds.Unchanged, entry.ChangeKind));
        Assert.Empty(none.ChangedEntries);

        var noneChanged = UAssetDiffService.Compare(original, original, changedOnly: true);
        Assert.Empty(noneChanged.Entries);
        Assert.Contains("0 changed", noneChanged.Summary);
    }

    [Fact]
    public void CompareFiles_ReportsMissingAndUnreadableAssetsClearly()
    {
        using var workspace = new TempWorkspace();
        var valid = Path.Combine(workspace.Root, "valid.uasset");
        CreateTable(valid, "ValidTable", "Row_One", splitExports: false);
        var missing = Path.Combine(workspace.Root, "missing.uasset");

        var leftMissing = Assert.Throws<FileNotFoundException>(() => UAssetDiffService.CompareFiles(missing, valid, EngineVersion.VER_UE4_26));
        Assert.Contains("Left asset", leftMissing.Message);
        Assert.Contains("not found", leftMissing.Message, StringComparison.OrdinalIgnoreCase);
        var rightMissing = Assert.Throws<FileNotFoundException>(() => UAssetDiffService.CompareFiles(valid, missing, EngineVersion.VER_UE4_26));
        Assert.Contains("Right asset", rightMissing.Message);

        var garbage = Path.Combine(workspace.Root, "garbage.uasset");
        File.WriteAllBytes(garbage, [1, 2, 3, 4]);
        var unreadable = Assert.Throws<InvalidDataException>(() => UAssetDiffService.CompareFiles(valid, garbage, EngineVersion.VER_UE4_26));
        Assert.Contains("Right asset for the comparison could not be read", unreadable.Message);

        Assert.Throws<InvalidOperationException>(() => UAssetDiffService.CompareFiles(" ", valid, EngineVersion.VER_UE4_26));
        Assert.Throws<InvalidOperationException>(() => UAssetDiffService.CompareFiles(valid, "", EngineVersion.VER_UE4_26));
    }

    [Fact]
    public void BatchReplace_WritesChangedCopies_PreservesPaths_SkipsUnchanged_AndReportsErrors()
    {
        using var workspace = new TempWorkspace();
        var source = Path.Combine(workspace.Root, "source");
        var output = Path.Combine(workspace.Root, "out");
        var tableA = Path.Combine(source, "TableA.uasset");
        var tableB = Path.Combine(source, "nested", "TableB.uasset");
        var unrelated = Path.Combine(source, "nested", "Unrelated.uasset");
        var corrupt = Path.Combine(source, "Corrupt.uasset");
        var a = CreateTable(tableA, "TableA", "OldName", splitExports: true);
        CreateTable(tableB, "TableB", "OldName", splitExports: false);
        CreateTable(unrelated, "Unrelated", "OtherRow", splitExports: false);
        Directory.CreateDirectory(Path.GetDirectoryName(corrupt)!);
        File.WriteAllBytes(corrupt, [9, 9, 9, 9, 9, 9, 9, 9]);
        var originalBytesA = File.ReadAllBytes(tableA);
        var originalBytesB = File.ReadAllBytes(tableB);
        Assert.True(a.HasSeparateUexp);

        var result = UAssetDiffService.ReplaceReferencesInFolder(
            source,
            "OldName",
            "NewName",
            output,
            new UAssetBatchReplaceOptions { EngineVersion = EngineVersion.VER_UE4_26 });
        Assert.Equal(4, result.FileCount);
        Assert.Equal(2, result.SavedCount);
        Assert.Equal(1, result.NoMatchCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Equal(2, result.TotalReplaced);
        Assert.Contains("saved 2", result.Summary);
        Assert.Contains("1 failed", result.Summary);
        Assert.Equal(2, result.SavedItems.Count);
        Assert.Single(result.FailedItems);
        Assert.Contains("Corrupt.uasset", result.FailedItems[0].Message);
        Assert.Contains("Could not open", result.FailedItems[0].Message);

        var outA = Path.Combine(output, "TableA.uasset");
        var outB = Path.Combine(output, "nested", "TableB.uasset");
        Assert.True(File.Exists(outA));
        Assert.True(File.Exists(Path.ChangeExtension(outA, ".uexp")));
        Assert.True(File.Exists(outB));
        Assert.False(File.Exists(Path.ChangeExtension(outB, ".uexp")));
        Assert.False(File.Exists(Path.Combine(output, "nested", "Unrelated.uasset")));
        Assert.False(File.Exists(Path.Combine(output, "Corrupt.uasset")));

        var savedA = result.SavedItems.Single(item => item.RelativePath == "TableA.uasset");
        Assert.Equal(outA, savedA.OutputPath);
        Assert.Equal(1, savedA.ReplacedCount);
        Assert.Contains("NewName", savedA.Message);
        var savedB = result.SavedItems.Single(item => item.RelativePath == Path.Combine("nested", "TableB.uasset"));
        Assert.Equal(outB, savedB.OutputPath);
        var noMatch = result.Items.Single(item => item.RelativePath == Path.Combine("nested", "Unrelated.uasset"));
        Assert.True(noMatch.IsNoMatch);
        Assert.Null(noMatch.OutputPath);
        Assert.Contains("No FName reference", noMatch.Message);

        var reopenedA = UAssetWorkbench.Open(outA, EngineVersion.VER_UE4_26);
        Assert.Contains(reopenedA.BuildExportTree(0), node => node.Name == "NewName" && node.ValueKind == UAssetValueKinds.Row);
        Assert.DoesNotContain(reopenedA.BuildExportTree(0), node => node.Name == "OldName");
        var reopenedB = UAssetWorkbench.Open(outB, EngineVersion.VER_UE4_26);
        Assert.Contains(reopenedB.BuildExportTree(0), node => node.Name == "NewName" && node.ValueKind == UAssetValueKinds.Row);
        Assert.Equal(originalBytesA, File.ReadAllBytes(tableA));
        Assert.Equal(originalBytesB, File.ReadAllBytes(tableB));

        var sourceA = UAssetWorkbench.Open(tableA, EngineVersion.VER_UE4_26);
        Assert.Contains(sourceA.BuildExportTree(0), node => node.Name == "OldName" && node.ValueKind == UAssetValueKinds.Row);
        var bytesOutA = File.ReadAllBytes(outA);

        // Second run without overwrite must fail per changed file and leave the copies untouched.
        var second = UAssetDiffService.ReplaceReferencesInFolder(
            source,
            "OldName",
            "NewName",
            output,
            new UAssetBatchReplaceOptions { EngineVersion = EngineVersion.VER_UE4_26 });
        Assert.Equal(0, second.SavedCount);
        Assert.Equal(3, second.FailedCount);
        Assert.Equal(1, second.NoMatchCount);
        Assert.Equal(0, second.TotalReplaced);
        Assert.All(second.FailedItems.Where(item => item.RelativePath != "Corrupt.uasset"), item =>
        {
            Assert.Contains("already exists", item.Message, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(item.OutputPath);
        });
        Assert.Equal(bytesOutA, File.ReadAllBytes(outA));

        // With overwrite the changed copies are rewritten.
        var third = UAssetDiffService.ReplaceReferencesInFolder(
            source,
            "OldName",
            "NewName",
            output,
            new UAssetBatchReplaceOptions { EngineVersion = EngineVersion.VER_UE4_26, Overwrite = true });
        Assert.Equal(2, third.SavedCount);
        Assert.Equal(1, third.FailedCount);
        Assert.Equal(1, third.NoMatchCount);
        Assert.Equal(2, third.TotalReplaced);
        Assert.Equal(bytesOutA, File.ReadAllBytes(outA));

        // Non-recursive run sees only top-level assets.
        var topOnly = UAssetDiffService.ReplaceReferencesInFolder(
            source,
            "OldName",
            "NewName",
            Path.Combine(workspace.Root, "out-top"),
            new UAssetBatchReplaceOptions { EngineVersion = EngineVersion.VER_UE4_26, Recursive = false });
        Assert.Equal(2, topOnly.FileCount);
        Assert.Equal(1, topOnly.SavedCount);
        Assert.Equal(1, topOnly.FailedCount);
        Assert.DoesNotContain(topOnly.Items, item => item.RelativePath.Contains("nested"));
    }

    [Fact]
    public void BatchReplace_ValidatesFoldersNamesAndOutputLocation()
    {
        using var workspace = new TempWorkspace();
        var source = Path.Combine(workspace.Root, "source");
        var table = Path.Combine(source, "TableA.uasset");
        CreateTable(table, "TableA", "OldName", splitExports: false);
        var output = Path.Combine(workspace.Root, "out");

        var missing = Assert.Throws<DirectoryNotFoundException>(() =>
            UAssetDiffService.ReplaceReferencesInFolder(Path.Combine(workspace.Root, "missing"), "OldName", "NewName", output));
        Assert.Contains("Source folder not found", missing.Message);

        var sameSource = Assert.Throws<InvalidOperationException>(() =>
            UAssetDiffService.ReplaceReferencesInFolder(source, "OldName", "NewName", source));
        Assert.Contains("never overwritten", sameSource.Message);
        Assert.Contains("separate output folder", sameSource.Message);
        var insideSource = Assert.Throws<InvalidOperationException>(() =>
            UAssetDiffService.ReplaceReferencesInFolder(source, "OldName", "NewName", Path.Combine(source, "out")));
        Assert.Contains("never overwritten", insideSource.Message);

        Assert.Throws<InvalidOperationException>(() => UAssetDiffService.ReplaceReferencesInFolder("", "OldName", "NewName", output));
        Assert.Throws<InvalidOperationException>(() => UAssetDiffService.ReplaceReferencesInFolder(source, "OldName", "NewName", ""));
        var emptyOld = Assert.Throws<InvalidOperationException>(() => UAssetDiffService.ReplaceReferencesInFolder(source, "", "NewName", output));
        Assert.Contains("existing name", emptyOld.Message);
        var emptyNew = Assert.Throws<InvalidOperationException>(() => UAssetDiffService.ReplaceReferencesInFolder(source, "OldName", "", output));
        Assert.Contains("new name", emptyNew.Message, StringComparison.OrdinalIgnoreCase);
        var sameName = Assert.Throws<InvalidOperationException>(() => UAssetDiffService.ReplaceReferencesInFolder(source, "OldName", "OldName", output));
        Assert.Contains("identical", sameName.Message);
        var tooLong = Assert.Throws<InvalidOperationException>(() =>
            UAssetDiffService.ReplaceReferencesInFolder(source, "OldName", new string('N', 1025), output));
        Assert.Contains("1024", tooLong.Message);

        var emptyFolder = Path.Combine(workspace.Root, "empty");
        Directory.CreateDirectory(emptyFolder);
        var empty = UAssetDiffService.ReplaceReferencesInFolder(emptyFolder, "OldName", "NewName", output);
        Assert.Equal(0, empty.FileCount);
        Assert.Empty(empty.Items);
        Assert.Contains("No .uasset files", empty.Summary);
        Assert.False(Directory.Exists(output));
    }
}
