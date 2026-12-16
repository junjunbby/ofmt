using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class UndoDeltaTests
{
    private static string NewTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "onyx-undo-delta-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void DeltaSnapshot_RestoresSingleCellEditAndStaysSmall()
    {
        var root = NewTempDir();
        try
        {
            var tablePath = Path.Combine(root, "DeltaTable.uasset");
            UAssetWorkbench.CreateDataTable(tablePath, "DeltaTable", "FortItemRow", "Row_01");
            var workbench = UAssetWorkbench.Open(tablePath, EngineVersion.VER_UE4_26);
            workbench.AddTableColumn(0, "Power", "Float", "1.5");
            for (var i = 2; i <= 30; i++)
            {
                workbench.AddTableRow(0, $"Row_{i:00}", "Rows[0]");
            }

            var full = workbench.CaptureUndoSnapshot("full");
            var delta = workbench.CaptureEditUndoSnapshot(0, "Rows[3]/Fields[0]", "edit");
            Assert.True(delta.IsDelta);
            Assert.False(full.IsDelta);
            Assert.True(delta.Json.Length * 10 < full.Json.Length, $"Delta {delta.Json.Length} vs full {full.Json.Length}");

            var newValue = workbench.SetValue(0, "Rows[3]/Fields[0]", "42.25");
            Assert.Contains("42.25", newValue);
            var message = workbench.RestoreUndoSnapshot(delta);
            Assert.Contains("delta undo", message);
            var table = Assert.IsType<DataTableExport>(workbench.Asset.Exports![0]);
            var restored = Assert.IsType<FloatPropertyData>(table.Table.Data[3].Value[0]);
            Assert.Equal("1.5", restored.Value.ToString("G", System.Globalization.CultureInfo.InvariantCulture));

            // The restored value must also survive a binary save and reopen.
            var savedPath = Path.Combine(root, "DeltaTable-saved.uasset");
            workbench.SaveBinary(savedPath, splitExports: false, overwrite: false);
            var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26);
            var tree = reopened.BuildExportTree(0);
            var rowField = tree.Single(node => node.Path == "Rows[3]")
                .Children.Single(node => node.Name == "Power");
            Assert.Equal("1.5", rowField.RawValue);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void CaptureEditUndoSnapshot_FallsBackToFullSnapshotForNonLeafOrUnknownPaths()
    {
        var root = NewTempDir();
        try
        {
            var tablePath = Path.Combine(root, "Fallback.uasset");
            UAssetWorkbench.CreateDataTable(tablePath, "Fallback", "FortItemRow", "Row_01");
            var workbench = UAssetWorkbench.Open(tablePath, EngineVersion.VER_UE4_26);
            workbench.AddTableColumn(0, "Power", "Float", "1.5");

            var full = workbench.CaptureEditUndoSnapshot(0, "Rows[0]", "row");
            Assert.False(full.IsDelta);
            var nonexistent = workbench.CaptureEditUndoSnapshot(0, "Rows[9]/Fields[9]", "bad");
            Assert.False(nonexistent.IsDelta);
            Assert.Contains("Row_01", nonexistent.Json);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
