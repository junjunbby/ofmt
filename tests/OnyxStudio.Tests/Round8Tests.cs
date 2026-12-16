namespace OnyxStudio.Tests;

public sealed class Round8Tests
{
    [Fact]
    public void Round8_Features_AreWiredInAppCliBackendDocsAndPreviews()
    {
        var root = TestPaths.Root;
        var appPath = Path.Combine(root, "src", "OnyxStudio.App");
        var window = File.ReadAllText(Path.Combine(appPath, "MainWindow.xaml"));
        var codeBehind = File.ReadAllText(Path.Combine(appPath, "MainWindow.xaml.cs"));
        var viewModel = File.ReadAllText(Path.Combine(appPath, "ViewModels", "UAssetWorkbenchViewModel.cs"));
        var appProject = File.ReadAllText(Path.Combine(appPath, "OnyxStudio.App.csproj"));
        var workbench = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.Weapons", "Services", "UAssetWorkbench.cs"));
        var assetCli = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.Cli", "AssetCommands.cs"));
        var selfTest = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.Cli", "SelfTestCommands.cs"));

        Assert.Contains("OnyxStudio.AppLogic\\OnyxStudio.AppLogic.csproj", appProject);

        foreach (var key in new[]
                 {
                     "AssetTabDiff", "AssetTabDiff_Click", "AssetCompareWith_Click", "AssetClearDiff_Click",
                     "AssetBatchReplace_Click", "AssetCompareUsmap_Click", "AssetCheckUsmap_Click",
                     "AssetTableExportCsv_Click", "AssetTableImportCsv_Click", "AssetTableExportJson_Click",
                     "AssetTableImportJson_Click", "AssetValidateTable_Click", "AssetRenameColumn_Click",
                     "AssetDeleteColumn_Click", "AssetRenameRow_Click", "AssetDuplicateRow_Click",
                     "DataTableToolsVisibility", "DiffEntries", "DiffChangedOnly", "DiffFilter",
                 })
        {
            Assert.Contains(key, window);
        }

        foreach (var token in new[]
                 {
                     "ShowAssetBatchReplaceDialogAsync", "UAssetViewModel.CompareWithAsync(",
                     "ExportTableCsvAsync(", "ExportTableJsonAsync(", "ImportTableCsvFile(",
                     "ImportTableJsonFile(", "ValidateTable()", "RenameTableColumn(",
                     "DeleteTableColumn(", "RenameTableRow(", "DuplicateTableRow(",
                     "ReplaceReferencesInFolderAsync(", "CompareUsmapAsync(",
                     "CheckUsmapAgainstAssetAsync(",
                 })
        {
            Assert.Contains(token, codeBehind);
        }

        foreach (var token in new[]
                 {
                     "UAssetExpansionMemory", "UAssetUndoHistory<", "UAssetSelectionLogic",
                     "UAssetTreeFilter", "UAssetRefreshCoordinator.ForMutation()",
                     "UAssetRefreshCoordinator.ForUndoRedo()", "RefreshFromPlan",
                     "ResolveClipboardTarget(", "CaptureEditUndoSnapshot(",
                 })
        {
            Assert.Contains(token, viewModel);
        }

        foreach (var token in new[]
                 {
                     "UAssetPropertyTypeCatalog.IsNumericKind", "UAssetClipboardCodec.ParseMapStructOverrides",
                     "UAssetOpenGuard.ValidatePreflight", "ValidateDepthFromPath", "CaptureEditUndoSnapshot",
                 })
        {
            Assert.Contains(token, workbench);
        }

        foreach (var token in new[]
                 {
                     "\"export-csv\" => ExportDataTableCsv",
                     "\"import-csv\" => ImportDataTableCsv",
                     "\"export-table-json\" => ExportDataTableJson",
                     "\"import-table-json\" => ImportDataTableJson",
                     "\"validate-table\" => ValidateDataTable",
                     "\"rename-column\" => RenameColumn",
                     "\"delete-column\" => DeleteColumn",
                     "\"rename-row\" => RenameRow",
                     "\"duplicate-row\" => DuplicateRow",
                     "\"diff\" => Diff(",
                     "\"replace-references-folder\" => ReplaceReferencesFolder",
                     "\"usmap-compare\" => UsmapCompare",
                     "\"usmap-check\" => UsmapCheck",
                 })
        {
            Assert.Contains(token, assetCli);
        }

        foreach (var token in new[]
                 {
                     "datatable-csv-json-validate", "datatable-edit-and-import",
                     "diff-and-batch-replace", "usmap-compare-and-check",
                 })
        {
            Assert.Contains(token, selfTest);
        }

        var features = File.ReadAllText(Path.Combine(root, "docs", "UASSET_WORKBENCH_FEATURES.md"));
        foreach (var token in new[]
                 {
                     "CSV", "DIFF", "replace-references-folder", "usmap-compare", "usmap-check",
                     "Delta-Snapshot", "5.000 Zeilen", "Realistische Fixtures", "UAssetOpenGuard",
                     "UAssetPropertyTypeCatalog", "UAssetRefreshCoordinator",
                 })
        {
            Assert.Contains(token, features);
        }

        var guide = File.ReadAllText(Path.Combine(root, "docs", "COMPLETE_GUIDE.md"));
        foreach (var token in new[]
                 {
                     "DATA TABLE TOOLS", "DIFF", "replace-references-folder", "import-table-json",
                     "usmap-check", "16/16",
                 })
        {
            Assert.Contains(token, guide);
        }

        var tutorial = File.ReadAllText(Path.Combine(root, "docs", "TUTORIAL_UASSETGUI_WORKFLOW.md"));
        foreach (var token in new[]
                 {
                     "Runde 8", "BATCH REPLACE", "usmap-compare", "DATA TABLE TOOLS", "COMPARE WITH",
                 })
        {
            Assert.Contains(token, tutorial);
        }

        var troubleshooting = File.ReadAllText(Path.Combine(root, "docs", "TROUBLESHOOTING.md"));
        foreach (var token in new[]
                 {
                     "unrealistic name count", "invalid cell(s)", "usmap-check",
                     "escapes the target folder", "Batch-Replace", "Delta-Snapshot",
                 })
        {
            Assert.Contains(token, troubleshooting);
        }

        var screenshots = Path.Combine(root, "docs", "screenshots");
        foreach (var file in new[]
                 {
                     "06-uasset-workbench.png", "06b-uasset-workbench-json.png",
                     "06c-uasset-workbench-container.png", "06d-uasset-workbench-diff.png",
                     "08-datatable-workflow.png",
                 })
        {
            var path = Path.Combine(screenshots, file);
            Assert.True(File.Exists(path), $"Preview missing: {file}");
            Assert.True(new FileInfo(path).Length > 50_000, $"Preview looks empty: {file}");
        }
    }
}
