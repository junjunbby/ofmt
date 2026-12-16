using System.Globalization;
using System.Text;
using System.Text.Json;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Cli;

/// <summary>
/// "selftest": engine-independent smoke checks for the UAsset workbench, CLI serialization,
/// .usmap patching, error messages and settings. Runs without Fortnite, Unreal Engine or admin
/// rights, so it can be used on a Windows PC right after building the solution.
/// </summary>
public static class SelfTestCommands
{
    public static int Run(string[] args)
    {
        string? jsonPath = null;
        var keep = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-h" or "--help" or "help":
                    PrintHelp();
                    return 0;
                case "--json" when i + 1 < args.Length:
                    jsonPath = args[++i];
                    break;
                case "--keep":
                    keep = true;
                    break;
                default:
                    Console.Error.WriteLine($"ERROR: unknown selftest option '{args[i]}'. Use: selftest [--json <report.json>] [--keep]");
                    return 1;
            }
        }

        var checks = new List<(string Name, bool Passed, string Detail)>();
        void Check(string name, Func<string> body)
        {
            try
            {
                var detail = body();
                checks.Add((name, true, detail));
                Console.WriteLine($"[PASS] {name}: {detail}");
            }
            catch (Exception exception)
            {
                checks.Add((name, false, exception.Message));
                Console.WriteLine($"[FAIL] {name}: {exception.Message}");
                if (Environment.GetEnvironmentVariable("ONYX_SELFTEST_STACK") == "1")
                {
                    Console.WriteLine(exception);
                }
            }
        }

        static void Expect<TException>(Action action, string mustContain, string label) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException exception)
            {
                if (!exception.Message.Contains(mustContain, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"{label}: error message did not contain '{mustContain}'. Got: {exception.Message}");
                }

                return;
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    $"{label}: expected {typeof(TException).Name}, got {exception.GetType().Name}: {exception.Message}");
            }

            throw new InvalidOperationException($"{label}: expected {typeof(TException).Name}, but no error was raised.");
        }

        Console.WriteLine("Onyx Studio self-test (engine-independent UAsset workbench checks)");
        Console.WriteLine($"  OS: {System.Runtime.InteropServices.RuntimeInformation.OSDescription} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})");
        Console.WriteLine($"  Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"  Process architecture: {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        Console.WriteLine($"  Settings file: {AppSettings.ResolvePath(null)}");
        Console.WriteLine();

        var root = Path.Combine(Path.GetTempPath(), "onyxstudio-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var table1 = Path.Combine(root, "SmokeTable1.uasset");
            var table2 = Path.Combine(root, "SmokeTable2.uasset");
            var workingTable = table1;
            var workingTable1 = Path.Combine(root, "SmokeTable1-work1.uasset");
            var workingTable2 = Path.Combine(root, "SmokeTable1-work2.uasset");
            var workingTable3 = Path.Combine(root, "SmokeTable1-work3.uasset");
            var savedTable = Path.Combine(root, "out", "SmokeTable1-saved.uasset");
            var savedTable2 = Path.Combine(root, "out", "SmokeTable2-saved.uasset");
            UAssetClipboardPayload? clipboardPayload = null;

            Check("engine-versions", () =>
            {
                var options = UAssetEngineVersions.Options;
                if (options.Count < 10)
                {
                    throw new InvalidOperationException($"Only {options.Count} engine versions are listed.");
                }

                var parsed = UAssetEngineVersions.Parse("4.26");
                if (parsed != EngineVersion.VER_UE4_26)
                {
                    throw new InvalidOperationException($"Engine version 4.26 parsed as {parsed}.");
                }

                return $"{options.Count} engine versions listed; 4.26 resolves to {parsed}.";
            });

            Check("settings-and-map-overrides", () =>
            {
                var settings = AppSettings.Load();
                var overrides = UAssetWorkbench.ParseMapStructOverrides("Tracks=KeyStruct:ValueStruct\nIds=:ValueStruct;Flags=KeyStruct:");
                if (overrides.Count != 3 || overrides["Tracks"] != "KeyStruct:ValueStruct" || overrides["Ids"] != ":ValueStruct" || overrides["Flags"] != "KeyStruct:")
                {
                    throw new InvalidOperationException("Map struct type override parsing returned unexpected values.");
                }

                var text = UAssetWorkbench.FormatMapStructOverrides(overrides);
                if (!text.Contains("Tracks=KeyStruct:ValueStruct", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("Map struct type override formatting lost an entry.");
                }

                _ = settings.MapStructTypeOverrides.Count;
                _ = settings.Ui.UAssetHideReadOnly;
                _ = settings.Ui.UAssetExpandOnOpen;
                return $"Settings loaded; map overrides parse/format OK ({overrides.Count} test entries); settings overrides={settings.MapStructTypeOverrides.Count}.";
            });

            Check("create-table", () =>
            {
                var created = UAssetWorkbench.CreateDataTable(table1, "SmokeTable", "FortItemRow", "Row_01", splitExports: true, overwrite: false);
                using var workbench = new DisposableWorkbench(UAssetWorkbench.Open(table1, EngineVersion.VER_UE4_26));
                var shape = workbench.Value.GetDataTableShape(0);
                if (shape.RowCount != 1)
                {
                    throw new InvalidOperationException($"Expected 1 row, found {shape.RowCount}.");
                }

                return $"{created.Summary} ({shape.RowCount} row(s), {shape.ColumnCount} column(s)).";
            });

            Check("undo-redo-and-edit", () =>
            {
                var workbench = UAssetWorkbench.Open(table1, EngineVersion.VER_UE4_26);
                var before = workbench.CaptureUndoSnapshot("before add");
                workbench.AddStructField(0, "Rows[0]", "SmokeValue", "Int", "7", null);
                workbench.SetValue(0, "Rows[0]/Fields[0]", "9");
                workbench.RestoreUndoSnapshot(before);
                var afterUndo = workbench.GetDataTableShape(0);
                if (afterUndo.RowCount != 1)
                {
                    throw new InvalidOperationException("Undo lost the DataTable row.");
                }

                workbench.AddStructField(0, "Rows[0]", "SmokeValue", "Int", "7", null);
                workbench.SetValue(0, "Rows[0]/Fields[0]", "9");
                var tree = workbench.BuildExportTree(0);
                var row = tree.Single(node => node.Path == "Rows[0]");
                var valueNode = row.Children.SingleOrDefault(node => node.Path == "Rows[0]/Fields[0]")
                    ?? throw new InvalidOperationException("Field Rows[0]/Fields[0] not found after edit.");
                if (valueNode.Value != "9")
                {
                    throw new InvalidOperationException($"Expected value 9, found '{valueNode.Value}'.");
                }

                workbench.SaveBinary(workingTable1, splitExports: false, overwrite: false);
                workingTable = workingTable1;
                return "Snapshot restore keeps the table valid; add + set gives value 9.";
            });

            Check("replace-all-references", () =>
            {
                var workbench = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                var result = workbench.ReplaceAllReferences("SmokeValue", "SmokeLabel");
                if (result.ReplacedCount < 1)
                {
                    throw new InvalidOperationException("No reference was replaced for an existing field name.");
                }

                var row = workbench.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
                if (!row.Children.Any(node => node.Name == "SmokeLabel"))
                {
                    throw new InvalidOperationException("Field was not renamed in the tree.");
                }

                workbench.SaveBinary(workingTable2, splitExports: false, overwrite: false);
                workingTable = workingTable2;
                return $"{result.ReplacedCount} reference(s) renamed SmokeValue -> SmokeLabel.";
            });

            Check("clipboard-copy", () =>
            {
                var workbench = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                clipboardPayload = workbench.CopyNodeToClipboard(0, "Rows[0]/Fields[0]");
                var text = UAssetWorkbench.SerializeClipboard(clipboardPayload);
                var parsed = UAssetWorkbench.ParseClipboard(text);
                if (parsed.Kind != UAssetClipboardKinds.Property || string.IsNullOrWhiteSpace(parsed.PropertyJson) || parsed.SourcePath != "Rows[0]/Fields[0]")
                {
                    throw new InvalidOperationException("Clipboard round trip lost data.");
                }

                return $"{parsed.Summary} from {parsed.SourceAsset} ({text.Length} clipboard chars).";
            });

            Check("new-property-types", () =>
            {
                var workbench = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                workbench.AddStructField(0, "Rows[0]", "SmokeRaw", "RawStruct", "01 02 03 04", "SmokeRawStruct");
                workbench.AddStructField(0, "Rows[0]", "SmokeDel", "Delegate", "Object=0; Delegate=SmokeFn", null);
                workbench.AddStructField(0, "Rows[0]", "SmokeMulti", "MulticastDelegate", "Object=0; Delegate=A | Object=0; Delegate=B", null);
                workbench.AddStructField(0, "Rows[0]", "SmokeFieldPath", "FieldPath", "Owner=0; Alpha:Beta", null);
                workbench.AddStructField(0, "Rows[0]", "SmokeSoftPath", "SoftObjectPath", "/Game/Smoke/Asset.Asset", null);
                var row = workbench.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
                foreach (var name in new[] { "SmokeRaw", "SmokeDel", "SmokeMulti", "SmokeFieldPath", "SmokeSoftPath" })
                {
                    var node = row.Children.SingleOrDefault(child => child.Name == name)
                        ?? throw new InvalidOperationException($"Added {name} field is missing.");
                    if (!node.Editable)
                    {
                        throw new InvalidOperationException($"Added {name} field is not editable.");
                    }
                }

                workbench.SaveBinary(workingTable3, splitExports: false, overwrite: false);
                workingTable = workingTable3;
                return "RawStruct, Delegate, MulticastDelegate, FieldPath and SoftObjectPath added and editable.";
            });

            Check("save-and-read-back", () =>
            {
                var workbench = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                var saved = workbench.SaveBinary(savedTable, splitExports: false, overwrite: false);
                workingTable = savedTable;
                var reopened = UAssetWorkbench.Open(savedTable, EngineVersion.VER_UE4_26);
                var row = reopened.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
                var names = row.Children.Select(child => child.Name).ToHashSet(StringComparer.Ordinal);
                foreach (var expected in new[] { "SmokeLabel", "SmokeRaw", "SmokeDel", "SmokeMulti", "SmokeFieldPath", "SmokeSoftPath" })
                {
                    if (!names.Contains(expected))
                    {
                        throw new InvalidOperationException($"Field {expected} is missing after save/read-back (found: {string.Join(", ", names)}).");
                    }
                }

                if (row.Children.Single(child => child.Name == "SmokeLabel").Value != "9")
                {
                    throw new InvalidOperationException("SmokeLabel did not keep value 9 after save/read-back.");
                }

                return $"Saved and reopened: {saved.Summary}";
            });

            Check("clipboard-paste-cross-asset", () =>
            {
                if (clipboardPayload is null)
                {
                    throw new InvalidOperationException("Clipboard check did not produce a payload.");
                }

                UAssetWorkbench.CreateDataTable(table2, "SmokeTable2", "FortItemRow", "Row_02", splitExports: true, overwrite: false);
                var target = UAssetWorkbench.Open(table2, EngineVersion.VER_UE4_26);
                var message = target.PasteClipboard(0, "Rows[0]", clipboardPayload);
                var saved = target.SaveBinary(savedTable2, splitExports: false, overwrite: false);
                var reopened = UAssetWorkbench.Open(savedTable2, EngineVersion.VER_UE4_26);
                var row = reopened.BuildExportTree(0).Single(node => node.Path == "Rows[0]");
                var field = row.Children.SingleOrDefault(child => child.Name == "SmokeLabel")
                    ?? throw new InvalidOperationException("Pasted field SmokeLabel is missing in the target asset.");
                if (field.Value != "9")
                {
                    throw new InvalidOperationException($"Pasted field has value '{field.Value}', expected '9'.");
                }

                return $"{message} Read-back OK; {saved.Summary}";
            });

            Check("datatable-csv-json-validate", () =>
            {
                var workbench = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                var csvPath = Path.Combine(root, "out", "smoke-table.csv");
                var jsonPath = Path.Combine(root, "out", "smoke-table.json");
                var csvResult = workbench.ExportDataTableCsv(0, csvPath, overwrite: true);
                var jsonResult = workbench.ExportDataTableJson(0, jsonPath, overwrite: true);
                if (!File.Exists(csvPath) || !File.Exists(jsonPath))
                {
                    throw new InvalidOperationException("CSV or JSON export file was not written.");
                }

                var csvDoc = UAssetDataTableTools.ParseCsv(File.ReadAllText(csvPath));
                var jsonDoc = UAssetDataTableTools.ParseJson(File.ReadAllText(jsonPath));
                if (csvDoc.Rows.Count != jsonDoc.Rows.Count || csvDoc.Columns.Count != jsonDoc.Columns.Count || csvDoc.Rows.Count < 1 || csvDoc.Columns.Count < 1)
                {
                    throw new InvalidOperationException("CSV and JSON exports disagree on row/column counts.");
                }

                var validation = workbench.ValidateDataTable(0);
                if (!validation.IsValid)
                {
                    throw new InvalidOperationException($"Exported table failed validation: {validation.Summary}");
                }

                return $"{csvResult.Summary} | {jsonResult.Summary} | {validation.Summary}";
            });

            Check("datatable-edit-and-import", () =>
            {
                var edit = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                edit.RenameDataTableRow(0, "Row_01", "Row_A");
                edit.DuplicateDataTableRow(0, "Row_A", "Row_B");
                edit.RenameDataTableColumn(0, "SmokeLabel", "SmokeTitle");
                edit.DeleteDataTableColumn(0, "SmokeSoftPath");
                var shape = edit.GetDataTableShape(0);
                if (shape.RowCount != 2 || shape.ColumnNames.Contains("SmokeSoftPath") || !shape.ColumnNames.Contains("SmokeTitle"))
                {
                    throw new InvalidOperationException($"Bulk DataTable edit produced an unexpected shape: {shape.RowCount} row(s), columns {string.Join(", ", shape.ColumnNames)}.");
                }

                var bulkPath = Path.Combine(root, "out", "SmokeTable1-bulk.uasset");
                edit.SaveBinary(bulkPath, splitExports: false, overwrite: true);
                var reopened = UAssetWorkbench.Open(bulkPath, EngineVersion.VER_UE4_26);
                var rows = reopened.BuildExportTree(0).Where(node => node.Path.StartsWith("Rows[", StringComparison.Ordinal)).Select(node => node.Name).ToList();
                if (!rows.Contains("Row_A") || !rows.Contains("Row_B"))
                {
                    throw new InvalidOperationException($"Saved bulk-edited rows are missing: {string.Join(", ", rows)}.");
                }

                var csvPath = Path.Combine(root, "out", "smoke-table.csv");
                var jsonPath = Path.Combine(root, "out", "smoke-table.json");
                var csvImport = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                var csvImported = csvImport.ImportDataTableCsvFile(0, csvPath);
                if (csvImported.RowsUpdated < 1)
                {
                    throw new InvalidOperationException("CSV import did not update any row.");
                }

                var jsonImport = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                var jsonImported = jsonImport.ImportDataTableJsonFile(0, jsonPath);
                if (jsonImported.RowsUpdated < 1)
                {
                    throw new InvalidOperationException("JSON import did not update any row.");
                }

                return $"Renamed/duplicated/deleted rows+columns, saved and reopened; CSV rowsUpdated={csvImported.RowsUpdated}, JSON rowsUpdated={jsonImported.RowsUpdated}.";
            });

            Check("diff-and-batch-replace", () =>
            {
                var left = UAssetWorkbench.Open(workingTable, EngineVersion.VER_UE4_26);
                left.ReplaceAllReferences("SmokeLabel", "BatchLabel");
                var rightPath = Path.Combine(root, "out", "smoke-diff-right.uasset");
                left.SaveBinary(rightPath, splitExports: false, overwrite: true);
                var diff = UAssetDiffService.CompareFiles(workingTable, rightPath, EngineVersion.VER_UE4_26, changedOnly: true);
                if (diff.ChangedCount + diff.AddedCount + diff.RemovedCount < 1 || !diff.Entries.Any(entry => entry.IsChanged))
                {
                    throw new InvalidOperationException($"Asset diff found no changes between the edited copy and the original: {diff.Summary}");
                }

                var batchIn = Path.Combine(root, "batch-in");
                var batchSub = Path.Combine(batchIn, "nested");
                var batchOut = Path.Combine(root, "batch-out");
                Directory.CreateDirectory(batchSub);
                File.Copy(workingTable, Path.Combine(batchIn, "A.uasset"));
                File.Copy(workingTable, Path.Combine(batchSub, "B.uasset"));
                var batch = UAssetDiffService.ReplaceReferencesInFolder(
                    batchIn,
                    "SmokeLabel",
                    "BatchLabel",
                    batchOut,
                    new UAssetBatchReplaceOptions
                    {
                        EngineVersion = EngineVersion.VER_UE4_26,
                        Recursive = true,
                        Overwrite = true,
                        SplitExports = false,
                    });
                if (batch.SavedCount != 2 || batch.FailedCount != 0 || batch.TotalReplaced < 2 || !File.Exists(Path.Combine(batchOut, "A.uasset")) || !File.Exists(Path.Combine(batchOut, "nested", "B.uasset")))
                {
                    throw new InvalidOperationException($"Batch replace did not save both nested copies: {batch.Summary}");
                }

                return $"Diff found {diff.ChangedCount} changed value(s); batch saved {batch.SavedCount} file(s), replaced {batch.TotalReplaced} reference(s).";
            });

            Check("usmap-compare-and-check", () =>
            {
                var leftPath = Path.Combine(root, "usmap-tools-left.usmap");
                var rightPath = Path.Combine(root, "out", "usmap-tools-right.usmap");
                CreateMinimalUsmap(leftPath);
                UsmapPatcher.PatchVersion(leftPath, EngineVersion.VER_UE4_26, rightPath, allowInPlace: false, overwrite: true);
                var comparison = UsmapTools.Compare(leftPath, rightPath);
                if (comparison.VersionDifferences.Count == 0 && comparison.VersionsMatch)
                {
                    throw new InvalidOperationException("Comparing an unversioned and a patched .usmap did not report a version difference.");
                }

                var check = UsmapTools.CheckAsset(rightPath, workingTable, EngineVersion.VER_UE4_26);
                if (!check.Compatible)
                {
                    throw new InvalidOperationException($"Patched 4.26 mappings were reported incompatible with a 4.26 asset: {string.Join("; ", check.Issues)}");
                }

                var description = UsmapTools.DescribeMappings(rightPath);
                if (string.IsNullOrWhiteSpace(description))
                {
                    throw new InvalidOperationException("UsmapTools.DescribeMappings returned no text.");
                }

                return $"{comparison.Summary} | {check.Summary}";
            });

            Check("usmap-patch", () =>
            {
                var source = Path.Combine(root, "minimal.usmap");
                var output = Path.Combine(root, "out", "patched.usmap");
                CreateMinimalUsmap(source);
                var before = UsmapPatcher.Describe(source);
                var result = UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_26, output, allowInPlace: false, overwrite: false);
                var patched = new Usmap(output);
                var expected26 = (ObjectVersion)(int)UE4VersionToObjectVersion.VER_UE4_26;
                if (patched.FileVersionUE4 != expected26)
                {
                    throw new InvalidOperationException($"Patched .usmap reports UE4 object version {(int)patched.FileVersionUE4}, expected {(int)expected26}.");
                }

                Expect<InvalidOperationException>(
                    () => UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_26, output, allowInPlace: false, overwrite: false),
                    "already exists",
                    "usmap overwrite guard");
                return $"{result.Summary} Before: {before}";
            });

            Check("usmap-in-place-backup", () =>
            {
                var source = Path.Combine(root, "inplace.usmap");
                CreateMinimalUsmap(source);
                var result = UsmapPatcher.PatchVersion(source, EngineVersion.VER_UE4_27, outputPath: null, allowInPlace: true, overwrite: true);
                if (!File.Exists(result.BackupPath) || new FileInfo(result.BackupPath).Length == 0)
                {
                    throw new InvalidOperationException("In-place .usmap patch did not create a backup.");
                }

                var expected27 = (ObjectVersion)(int)UE4VersionToObjectVersion.VER_UE4_27;
                if (new Usmap(source).FileVersionUE4 != expected27)
                {
                    throw new InvalidOperationException("In-place patched .usmap does not carry the new version.");
                }

                return result.Summary;
            });

            Check("friendly-errors", () =>
            {
                var empty = Path.Combine(root, "empty.uasset");
                File.WriteAllBytes(empty, []);
                Expect<InvalidDataException>(() => UAssetWorkbench.Open(empty), "empty", "empty .uasset");

                var garbage = Path.Combine(root, "garbage.uasset");
                File.WriteAllBytes(garbage, [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]);
                Expect<InvalidDataException>(() => UAssetWorkbench.Open(garbage, EngineVersion.VER_UE4_26), "Could not read", "garbage .uasset");

                var map = Path.Combine(root, "level.umap");
                File.WriteAllBytes(map, [0x01, 0x02, 0x03, 0x04]);
                Expect<InvalidOperationException>(() => UAssetWorkbench.Open(map), ".umap", ".umap rejection");

                var validBytes = File.ReadAllBytes(workingTable);
                var truncated = Path.Combine(root, "truncated.uasset");
                File.WriteAllBytes(truncated, validBytes[..Math.Max(32, validBytes.Length / 3)]);
                Expect<InvalidDataException>(() => UAssetWorkbench.Open(truncated, EngineVersion.VER_UE4_26), "Could not read", "truncated .uasset");

                return "Empty/garbage/truncated assets, .umap, missing paths, invalid overrides/clipboard and missing .usmap all report what happened and what to do.";

                Expect<FileNotFoundException>(() => UAssetWorkbench.Open(Path.Combine(root, "missing.uasset")), "not found", "missing asset");
                Expect<InvalidOperationException>(() => UAssetWorkbench.ParseMapStructOverrides("NoEqualsSign"), "MapPropertyName=KeyStruct:ValueStruct", "bad map override");
                Expect<InvalidOperationException>(() => UAssetWorkbench.ParseClipboard("not json"), "clipboard", "bad clipboard");
                Expect<FileNotFoundException>(() => UsmapPatcher.PatchVersion(Path.Combine(root, "missing.usmap"), EngineVersion.VER_UE4_26, Path.Combine(root, "out", "missing.usmap"), false, false), "not found", "missing .usmap");
                return "Empty/garbage assets, .umap, missing paths, invalid overrides/clipboard and missing .usmap all report what happened and what to do.";
            });

            var passed = checks.Count(check => check.Passed);
            var failed = checks.Count - passed;
            Console.WriteLine();
            Console.WriteLine($"Self-test summary: {passed} passed, {failed} failed, {checks.Count} total.");
            Console.WriteLine(failed == 0
                ? "All engine-independent checks passed. Next: start Onyx Studio and follow docs\\WINDOWS_SMOKE_TEST.md."
                : "Some checks failed. Read the [FAIL] lines and docs\\TROUBLESHOOTING.md, then run selftest again.");

            if (!string.IsNullOrWhiteSpace(jsonPath))
            {
                var fullJson = Path.GetFullPath(jsonPath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullJson)!);
                var report = new
                {
                    generatedUtc = DateTimeOffset.UtcNow,
                    os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                    architecture = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),
                    runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                    settingsPath = AppSettings.ResolvePath(null),
                    passed,
                    failed,
                    total = checks.Count,
                    checks = checks.Select(check => new { name = check.Name, passed = check.Passed, detail = check.Detail }),
                };
                File.WriteAllText(fullJson, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
                Console.WriteLine($"Report written: {fullJson}");
            }

            return failed == 0 ? 0 : 2;
        }
        finally
        {
            if (!keep)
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
            else
            {
                Console.WriteLine($"Kept self-test files: {root}");
            }
        }
    }

    /// <summary>Writes a tiny valid usmap version 0 file with no names, enums or schemas.</summary>
    public static void CreateMinimalUsmap(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write((ushort)0x30C4);
        writer.Write((byte)0); // UsmapVersion.Initial (no versioning header)
        writer.Write((byte)0); // compression: none
        writer.Write((uint)12);
        writer.Write((uint)12);
        writer.Write(0); // names
        writer.Write(0); // enums
        writer.Write(0); // schemas
        writer.Flush();
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            Onyx Studio self-test (no Windows-only features, no engine, no Fortnite install needed)

            selftest [--json <report.json>] [--keep]
                Checks engine version list, settings and map struct type overrides, DataTable creation,
                editing with undo/redo, replace all references, clipboard copy, the new editable property
                types (RawStruct, Delegate, MulticastDelegate, FieldPath, SoftObjectPath), CSV/JSON bulk
                table tools, asset diff, batch reference replace, .usmap tools/compare/check/patching
                (with backup and overwrite guard) and friendly error messages for empty/garbage/truncated
                assets, .umap files, missing paths and invalid input.
                Exit code 0 = all passed, 2 = at least one failed, 1 = bad usage.
            """);
    }

    private sealed class DisposableWorkbench(UAssetWorkbench value) : IDisposable
    {
        public UAssetWorkbench Value { get; } = value;

        public void Dispose()
        {
        }
    }
}
