using System.Diagnostics;
using OnyxStudio.AppLogic;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using Xunit.Abstractions;

namespace OnyxStudio.Tests;

/// <summary>
/// Benchmarks and regression guards for large DataTables (1,000 and 5,000 rows x 13 columns).
/// Wall-clock limits are intentionally generous so slow CI machines do not fail; the printed
/// timings are the real measurement used to spot bottlenecks.
/// </summary>
public sealed class PerformanceTests
{
    private readonly ITestOutputHelper _output;

    public PerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static readonly DataTableColumnTemplate[] Schema =
    [
        new("FloatValue", "Float", "1.5"),
        new("DoubleValue", "Double", "2.5"),
        new("IntValue", "Int", "4"),
        new("BoolValue", "Bool", "true"),
        new("NameValue", "Name", "Alpha"),
        new("StringValue", "String", "Text"),
        new("TextValue", "Text", "Hello"),
        new("FloatB", "Float", "3.5"),
        new("FloatC", "Float", "4.5"),
        new("IntB", "Int", "10"),
        new("IntC", "Int", "11"),
        new("BoolB", "Bool", "false"),
        new("NameB", "Name", "Beta"),
    ];

    private static TimeSpan Time(Action action)
    {
        var stopwatch = Stopwatch.StartNew();
        action();
        stopwatch.Stop();
        return stopwatch.Elapsed;
    }

    private static UAssetWorkbench BuildTable(string root, int rowCount, out TimeSpan buildTime)
    {
        var path = Path.Combine(root, $"Perf_{rowCount}.uasset");
        var stopwatch = Stopwatch.StartNew();
        UAssetWorkbench.CreateDataTable(
            path,
            $"PerfTable{rowCount}",
            "FortItemRow",
            "Row00000",
            splitExports: false,
            overwrite: false,
            columns: Schema);
        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
        for (var row = 1; row < rowCount; row++)
        {
            workbench.AddTableRow(0, $"Row{row:00000}", "Rows[0]");
        }

        // Vary a few fields directly after cloning so the rows are realistic (not all identical).
        if (workbench.Asset.Exports[0] is DataTableExport table && table.Table?.Data is not null)
        {
            for (var row = 0; row < table.Table.Data.Count; row++)
            {
                var fields = table.Table.Data[row].Value;
                if (fields is null)
                {
                    continue;
                }

                if (fields[0] is FloatPropertyData floatData)
                {
                    floatData.Value = row * 0.5f;
                }

                if (fields[1] is DoublePropertyData doubleData)
                {
                    doubleData.Value = row * 1.25;
                }

                if (fields[2] is IntPropertyData intData)
                {
                    intData.Value = row;
                }
            }
        }

        stopwatch.Stop();
        buildTime = stopwatch.Elapsed;
        return workbench;
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(5000)]
    public void LargeDataTable_Benchmarks(int rowCount)
    {
        var root = TestPaths.NewOutput($"perf-{rowCount}");
        Directory.CreateDirectory(root);
        try
        {
            var scale = rowCount >= 5000 ? 2 : 1;
            var workbench = BuildTable(root, rowCount, out var buildTime);
            _output.WriteLine($"[perf] rows={rowCount} setup/build={buildTime.TotalMilliseconds:F0} ms");

            // 1. Shape without building the tree.
            UAssetDataTableShape? shape = null;
            var shapeTime = Time(() => shape = workbench.GetDataTableShape(0));
            Assert.NotNull(shape);
            Assert.Equal(rowCount, shape!.RowCount);
            Assert.Equal(13, shape.ColumnCount);
            _output.WriteLine($"[perf] rows={rowCount} GetDataTableShape={shapeTime.TotalMilliseconds:F0} ms");
            Assert.True(shapeTime < TimeSpan.FromSeconds(5 * scale), $"GetDataTableShape took {shapeTime}.");

            // 2. Full tree build, filtered tree build and pure in-memory filter.
            IReadOnlyList<UAssetTreeNode> tree = [];
            var treeTime = Time(() => tree = workbench.BuildExportTree(0));
            Assert.NotEmpty(tree);
            var flattenTime = Time(() => Assert.True(UAssetTreeFilter.Flatten(tree).Count() >= rowCount));
            var filteredTree = Array.Empty<UAssetTreeNode>();
            var filteredTreeTime = Time(() => filteredTree = workbench.BuildExportTree(0, filter: "FloatValue").ToArray());
            Assert.NotEmpty(filteredTree);
            IReadOnlyList<UAssetTreeNode> clientFiltered = [];
            var targetRowName = $"Row{rowCount - 1:00000}";
            var clientFilterTime = Time(() => clientFiltered = UAssetTreeFilter.Filter(tree, targetRowName));
            Assert.NotEmpty(clientFiltered);
            _output.WriteLine($"[perf] rows={rowCount} BuildExportTree={treeTime.TotalMilliseconds:F0} ms, Flatten(all nodes)={flattenTime.TotalMilliseconds:F0} ms, BuildExportTree(filter=FloatValue)={filteredTreeTime.TotalMilliseconds:F0} ms, UAssetTreeFilter.Filter(single row)={clientFilterTime.TotalMilliseconds:F0} ms");
            Assert.True(treeTime < TimeSpan.FromSeconds(15 * scale), $"BuildExportTree took {treeTime}.");
            Assert.True(filteredTreeTime < TimeSpan.FromSeconds(15 * scale), $"Filtered BuildExportTree took {filteredTreeTime}.");
            Assert.True(clientFilterTime < TimeSpan.FromSeconds(15 * scale), $"UAssetTreeFilter.Filter took {clientFilterTime}.");
            Assert.Contains(clientFiltered, node => node.Name == targetRowName);

            // 3. Undo snapshot capture and restore (current JSON-based snapshots).
            UAssetUndoSnapshot? snapshot = null;
            var captureTime = Time(() => snapshot = workbench.CaptureUndoSnapshot("performance snapshot"));
            Assert.NotNull(snapshot);
            Assert.True(snapshot!.Json.Length > 0);
            var restoreTime = Time(() => workbench.RestoreUndoSnapshot(snapshot));
            var restoredShape = workbench.GetDataTableShape(0);
            Assert.Equal(rowCount, restoredShape.RowCount);
            Assert.Equal(13, restoredShape.ColumnCount);
            _output.WriteLine($"[perf] rows={rowCount} CaptureUndoSnapshot={captureTime.TotalMilliseconds:F0} ms (JSON {snapshot.Json.Length:N0} chars), RestoreUndoSnapshot={restoreTime.TotalMilliseconds:F0} ms");
            Assert.True(captureTime < TimeSpan.FromSeconds(20 * scale), $"CaptureUndoSnapshot took {captureTime}.");
            Assert.True(restoreTime < TimeSpan.FromSeconds(20 * scale), $"RestoreUndoSnapshot took {restoreTime}.");

            // 4. CSV/JSON export, parse and validation.
            var csv = string.Empty;
            var exportCsvTime = Time(() => csv = UAssetDataTableTools.ExportCsv(workbench, 0));
            var parseCsvTime = Time(() =>
            {
                var parsed = UAssetDataTableTools.ParseCsv(csv);
                Assert.Equal(rowCount, parsed.Rows.Count);
                Assert.Equal(13, parsed.Columns.Count);
            });
            var validateTime = Time(() =>
            {
                var validation = UAssetDataTableTools.Validate(workbench, 0);
                Assert.True(validation.IsValid, validation.Summary);
                Assert.Equal(0, validation.ErrorCount);
            });
            var json = string.Empty;
            var exportJsonTime = Time(() => json = UAssetDataTableTools.ExportJson(workbench, 0));
            var parseJsonTime = Time(() =>
            {
                var parsed = UAssetDataTableTools.ParseJson(json);
                Assert.Equal(rowCount, parsed.Rows.Count);
                Assert.Equal(13, parsed.Columns.Count);
            });
            _output.WriteLine($"[perf] rows={rowCount} ExportCsv={exportCsvTime.TotalMilliseconds:F0} ms ({csv.Length:N0} chars), ParseCsv={parseCsvTime.TotalMilliseconds:F0} ms, Validate={validateTime.TotalMilliseconds:F0} ms, ExportJson={exportJsonTime.TotalMilliseconds:F0} ms ({json.Length:N0} chars), ParseJson={parseJsonTime.TotalMilliseconds:F0} ms");
            Assert.True(exportCsvTime + parseCsvTime + validateTime < TimeSpan.FromSeconds(20 * scale), "CSV export/parse/validate was too slow.");
            Assert.True(exportJsonTime + parseJsonTime < TimeSpan.FromSeconds(20 * scale), "JSON export/parse was too slow.");

            // 5. Save as a verified copy and reopen it.
            var savedPath = Path.Combine(root, "out", $"Perf_{rowCount}-saved.uasset");
            var saveTime = Time(() => workbench.SaveBinary(savedPath, splitExports: false, overwrite: false));
            UAssetWorkbench? reopened = null;
            var reopenTime = Time(() => reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26));
            Assert.NotNull(reopened);
            var reopenedShape = reopened!.GetDataTableShape(0);
            Assert.Equal(rowCount, reopenedShape.RowCount);
            Assert.Equal(13, reopenedShape.ColumnCount);

            _output.WriteLine($"[perf] rows={rowCount} SaveBinary={saveTime.TotalMilliseconds:F0} ms ({new FileInfo(savedPath).Length:N0} bytes), Reopen={reopenTime.TotalMilliseconds:F0} ms");
            Assert.True(saveTime < TimeSpan.FromSeconds(30 * scale), $"SaveBinary took {saveTime}.");
            Assert.True(reopenTime < TimeSpan.FromSeconds(20 * scale), $"Reopen took {reopenTime}.");
        }
        finally
        {
            try
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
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
}
