using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class DataTableToolsTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("datatable-tools");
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

    private static UAssetTreeNode Row(UAssetWorkbench workbench, string name) =>
        workbench.BuildExportTree(0).Single(node => node.ValueKind == UAssetValueKinds.Row && node.Name == name);

    private static string? Cell(UAssetWorkbench workbench, string rowName, string column)
    {
        var row = Row(workbench, rowName);
        return row.Children.FirstOrDefault(child => child.Name == column)?.Value;
    }

    private static UAssetWorkbench NewTable(TempWorkspace workspace, string fileName, string firstRow = "Row_A")
    {
        var path = Path.Combine(workspace.Root, fileName + ".uasset");
        UAssetWorkbench.CreateDataTable(path, fileName, "FortItemRow", firstRow, splitExports: false, overwrite: false);
        return UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
    }

    private static UAssetWorkbench SchemaTable(TempWorkspace workspace, string fileName, string firstRow = "Row_A")
    {
        var workbench = NewTable(workspace, fileName, firstRow);
        workbench.AddTableColumn(0, "Dmg", "Float", "12.5");
        workbench.AddTableColumn(0, "Notes", "String", "plain");
        workbench.AddTableColumn(0, "Label", "Name", "Alpha");
        workbench.AddTableColumn(0, "Enabled", "Bool", "true");
        workbench.AddTableColumn(0, "Count", "Int", "3");
        return workbench;
    }

    [Fact]
    public void CsvExportImport_RoundTripsQuotingAndTypes()
    {
        using var workspace = new TempWorkspace();
        var source = SchemaTable(workspace, "CsvSource");
        source.AddTableRow(0, "Row_B", "Rows[0]");
        var rowA = Row(source, "Row_A");
        var notesPath = rowA.Children.Single(child => child.Name == "Notes").Path;
        source.SetValue(0, notesPath, "Hello, \"quoted\"\nsecond line");
        source.SetValue(0, Row(source, "Row_B").Children.Single(child => child.Name == "Dmg").Path, "99.25");
        source.SetValue(0, Row(source, "Row_B").Children.Single(child => child.Name == "Enabled").Path, "false");

        var csv = UAssetDataTableTools.ExportCsv(source, 0);
        Assert.StartsWith("RowName,Dmg,Notes,Label,Enabled,Count\r\n", csv);
        Assert.Contains("\"Hello, \"\"quoted\"\"\nsecond line\"", csv);
        Assert.Contains("Row_B,99.25,plain,Alpha,false,3", csv);

        var csvPath = Path.Combine(workspace.Root, "out", "table.csv");
        var export = UAssetDataTableTools.ExportCsvFile(source, 0, csvPath);
        Assert.Equal("CSV", export.Format);
        Assert.Equal(2, export.RowCount);
        Assert.Equal(5, export.ColumnCount);
        Assert.True(File.Exists(csvPath));
        Assert.Contains("Exported 2 row(s) and 5 column(s)", export.Summary);
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ExportCsvFile(source, 0, csvPath));
        var overwrite = UAssetDataTableTools.ExportCsvFile(source, 0, csvPath, overwrite: true);
        Assert.Equal(csvPath, overwrite.OutputPath);
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ExportCsvFile(source, 0, Path.Combine(workspace.Root, "table.txt")));

        var target = SchemaTable(workspace, "CsvTarget");
        target.AddTableRow(0, "Row_B", "Rows[0]");
        var imported = UAssetDataTableTools.ImportCsvFile(target, 0, csvPath);
        Assert.Equal(2, imported.RowsUpdated);
        Assert.Equal(0, imported.RowsAdded);
        Assert.Equal(0, imported.ColumnsAdded);
        Assert.Equal("Hello, \"quoted\"\nsecond line", Cell(target, "Row_A", "Notes"));
        Assert.Equal("99.25", Cell(target, "Row_B", "Dmg"));
        Assert.Equal("false", Cell(target, "Row_B", "Enabled"));
        Assert.Equal("3", Cell(target, "Row_B", "Count"));
        Assert.Equal("Alpha", Cell(target, "Row_B", "Label"));

        var savedPath = Path.Combine(workspace.Root, "out", "CsvTarget-saved.uasset");
        target.SaveBinary(savedPath, splitExports: false);
        var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26);
        Assert.Equal("Hello, \"quoted\"\nsecond line", Cell(reopened, "Row_A", "Notes"));
        Assert.Equal("99.25", Cell(reopened, "Row_B", "Dmg"));
    }

    [Fact]
    public void JsonExportImport_RoundTripsDocumentAndComplexCells()
    {
        using var workspace = new TempWorkspace();
        var source = SchemaTable(workspace, "JsonSource");
        source.AddTableColumn(0, "Tags", "Array", null, "NameProperty");
        source.AddTableColumn(0, "Meta", "Struct", null, "CustomMeta");
        source.AddTableRow(0, "Row_B", "Rows[0]");
        var rowA = Row(source, "Row_A");
        var tagsPath = rowA.Children.Single(child => child.Name == "Tags").Path;
        source.AddArrayElement(0, tagsPath, "TagOne");
        var metaPath = rowA.Children.Single(child => child.Name == "Meta").Path;
        source.AddStructField(0, metaPath, "Key", "String", "Meta value", null);
        source.SetValue(0, Row(source, "Row_A").Children.Single(child => child.Name == "Notes").Path, "line 1\nline 2, with comma");

        var document = UAssetDataTableTools.ReadDocument(source, 0);
        Assert.Equal("FortItemRow", document.RowStruct);
        Assert.Equal(["Dmg", "Notes", "Label", "Enabled", "Count", "Tags", "Meta"], document.Columns.Select(column => column.Name));
        Assert.Equal("Float", document.Columns.Single(column => column.Name == "Dmg").Kind);
        Assert.Equal("Array", document.Columns.Single(column => column.Name == "Tags").Kind);
        Assert.Equal("Struct", document.Columns.Single(column => column.Name == "Meta").Kind);
        Assert.StartsWith("{", document.Rows.Single(row => row.Name == "Row_A").Values["Tags"]);
        Assert.Contains("Meta value", document.Rows.Single(row => row.Name == "Row_A").Values["Meta"]);

        var jsonPath = Path.Combine(workspace.Root, "out", "table.json");
        var export = UAssetDataTableTools.ExportJsonFile(source, 0, jsonPath);
        Assert.Equal("JSON", export.Format);
        Assert.Equal(7, export.ColumnCount);
        var text = File.ReadAllText(jsonPath);
        Assert.Contains("\"rowStruct\": \"FortItemRow\"", text);
        Assert.Contains("\"name\": \"Row_A\"", text);
        Assert.Contains("\"Tags\"", text);

        var target = SchemaTable(workspace, "JsonTarget");
        target.AddTableColumn(0, "Tags", "Array", null, "NameProperty");
        target.AddTableColumn(0, "Meta", "Struct", null, "CustomMeta");
        target.AddTableRow(0, "Row_B", "Rows[0]");
        var imported = UAssetDataTableTools.ImportJsonFile(target, 0, jsonPath);
        Assert.Equal(2, imported.RowsUpdated);
        Assert.Equal("line 1\nline 2, with comma", Cell(target, "Row_A", "Notes"));
        var importedRowA = Row(target, "Row_A");
        Assert.Contains(Flatten(importedRowA.Children), node => node.Name == "Element" && node.Value == "TagOne");
        Assert.Contains(Flatten(importedRowA.Children), node => node.Name == "Key" && node.Value == "Meta value");
        Assert.DoesNotContain(Flatten(Row(target, "Row_B").Children), node => node.Name == "Key");

        var savedPath = Path.Combine(workspace.Root, "out", "JsonTarget-saved.uasset");
        target.SaveBinary(savedPath, splitExports: false);
        var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26);
        Assert.Contains(Flatten(Row(reopened, "Row_A").Children), node => node.Value == "TagOne");
        Assert.Contains(Flatten(Row(reopened, "Row_A").Children), node => node.Name == "Key" && node.Value == "Meta value");
        Assert.Equal("line 1\nline 2, with comma", Cell(reopened, "Row_A", "Notes"));
    }

    [Fact]
    public void Import_ValidatesAllCellsBeforeChangingAnything()
    {
        using var workspace = new TempWorkspace();
        var table = SchemaTable(workspace, "AtomicTable");
        table.AddTableRow(0, "Row_B", "Rows[0]");
        var before = UAssetDataTableTools.ExportCsv(table, 0);

        var badCells = "RowName,Dmg,Notes,Label,Enabled,Count\r\nRow_A,1.5,ok,Alpha,true,7\r\nRow_B,not-a-number,changed,Alpha,true,8\r\n";
        var error = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ImportCsv(table, 0, badCells));
        Assert.Contains("Row_B", error.Message);
        Assert.Contains("Dmg", error.Message);
        Assert.Contains("Nothing was changed", error.Message);
        Assert.Equal(before, UAssetDataTableTools.ExportCsv(table, 0));

        var missingValue = "RowName,Dmg,Notes,Label,Enabled,Count\r\nRow_A,1.5,ok,Alpha,true\r\n";
        var missingError = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ImportCsv(table, 0, missingValue));
        Assert.Contains("Count", missingError.Message);
        Assert.Equal(before, UAssetDataTableTools.ExportCsv(table, 0));

        var missingColumn = "RowName,Dmg,Notes,Label,Enabled\r\nRow_A,1.5,ok,Alpha,true\r\nRow_B,2.5,ok,Alpha,true\r\n";
        var missingColumnError = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ImportCsv(table, 0, missingColumn));
        Assert.Contains("missing column", missingColumnError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Count", missingColumnError.Message);
        Assert.Equal(before, UAssetDataTableTools.ExportCsv(table, 0));

        var extraColumn = "RowName,Dmg,Notes,Label,Enabled,Count,NewCol\r\nRow_A,1.5,ok,Alpha,true,7,x\r\nRow_B,2.5,ok,Alpha,true,8,y\r\n";
        var extraError = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ImportCsv(table, 0, extraColumn));
        Assert.Contains("not in the DataTable", extraError.Message);
        Assert.Contains("NewCol", extraError.Message);
        Assert.Equal(before, UAssetDataTableTools.ExportCsv(table, 0));

        var missingRow = "RowName,Dmg,Notes,Label,Enabled,Count\r\nRow_A,1.5,ok,Alpha,true,7\r\nRow_New,2.5,ok,Alpha,true,8\r\n";
        var missingRowError = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ImportCsv(table, 0, missingRow));
        Assert.Contains("Row_New", missingRowError.Message);
        Assert.Equal(before, UAssetDataTableTools.ExportCsv(table, 0));

        var duplicateRow = "RowName,Dmg,Notes,Label,Enabled,Count\r\nRow_A,1.5,ok,Alpha,true,7\r\nRow_A,2.5,ok,Alpha,true,8\r\n";
        var duplicateRowError = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ImportCsv(table, 0, duplicateRow));
        Assert.Contains("Row_A", duplicateRowError.Message);
        Assert.Contains("more than once", duplicateRowError.Message);
        Assert.Equal(before, UAssetDataTableTools.ExportCsv(table, 0));
    }

    [Fact]
    public void Import_CanAddMissingColumnsAndCreateRows_AndValidationCatchesProblems()
    {
        using var workspace = new TempWorkspace();
        var table = SchemaTable(workspace, "GrowTable");

        var csv = "RowName,Dmg,Notes,Label,Enabled,Count,Score\r\nRow_A,15.5,one,Alpha,true,3,100\r\nRow_New,20.0,two,Beta,false,4,200\r\n";
        var error = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ImportCsv(table, 0, csv));
        Assert.Contains("Score", error.Message);
        Assert.Contains("add-columns", error.Message);

        var imported = UAssetDataTableTools.ImportCsv(table, 0, csv, new UAssetDataTableImportOptions(AddMissingColumns: true, CreateMissingRows: true));
        Assert.Equal(1, imported.RowsUpdated);
        Assert.Equal(1, imported.RowsAdded);
        Assert.Equal(1, imported.ColumnsAdded);
        Assert.Contains("Imported 2 row(s)", imported.Summary);
        Assert.Contains(imported.Warnings, warning => warning.Contains("Score") && warning.Contains("Int"));
        Assert.Equal("15.5", Cell(table, "Row_A", "Dmg"));
        Assert.Equal("100", Cell(table, "Row_A", "Score"));
        Assert.Equal("200", Cell(table, "Row_New", "Score"));
        Assert.Equal("two", Cell(table, "Row_New", "Notes"));

        var shape = table.GetDataTableShape(0);
        Assert.Equal(2, shape.RowCount);
        Assert.Contains("Score", shape.ColumnNames);
        var validation = UAssetDataTableTools.Validate(table, 0);
        Assert.True(validation.IsValid, validation.Summary);
        Assert.Empty(validation.Issues);
        Assert.Contains("valid", validation.Summary);

        // Validation catches duplicate rows, missing columns, duplicate columns, wrong types and empty tables.
        var emptyPath = Path.Combine(workspace.Root, "EmptyTable.uasset");
        UAssetWorkbench.CreateDataTable(emptyPath, "EmptyTable", "FortItemRow", null, splitExports: false, overwrite: false);
        var empty = UAssetWorkbench.Open(emptyPath, EngineVersion.VER_UE4_26);
        var emptyValidation = UAssetDataTableTools.Validate(empty, 0);
        Assert.False(emptyValidation.IsValid);
        Assert.Contains(emptyValidation.Issues, issue => issue.Code == "EmptyTable");

        var broken = SchemaTable(workspace, "BrokenTable");
        broken.AddTableRow(0, "Row_B", "Rows[0]");
        var export = (DataTableExport)broken.Asset.Exports[0];

        // Missing column in Row_B (remove Count from Row_B).
        export.Table.Data[1].Value!.RemoveAll(field => field.Name?.ToString() == "Count");
        var missingValidation = UAssetDataTableTools.Validate(broken, 0);
        Assert.False(missingValidation.IsValid);
        Assert.Contains(missingValidation.Issues, issue => issue.Code == "MissingColumn" && issue.Row == "Row_B" && issue.Message.Contains("Count"));

        // Wrong type: replace Dmg in Row_B with a Float? Use a String property named Dmg instead.
        export.Table.Data[1].Value!.RemoveAll(field => field.Name?.ToString() == "Dmg");
        export.Table.Data[1].Value!.Add(new StrPropertyData(new FName(broken.Asset, "Dmg")) { Value = new FString("oops") });
        var typeValidation = UAssetDataTableTools.Validate(broken, 0);
        Assert.Contains(typeValidation.Issues, issue => issue.Code == "ColumnTypeMismatch" && issue.Column == "Dmg");

        // Duplicate column inside Row_B (Count was removed above, so add it twice).
        export.Table.Data[1].Value!.Add(new IntPropertyData(new FName(broken.Asset, "Count")) { Value = 1 });
        export.Table.Data[1].Value!.Add(new IntPropertyData(new FName(broken.Asset, "Count")) { Value = 2 });
        var duplicateColumnValidation = UAssetDataTableTools.Validate(broken, 0);
        Assert.Contains(duplicateColumnValidation.Issues, issue => issue.Code == "DuplicateColumn" && issue.Row == "Row_B" && issue.Column == "Count");

        // Duplicate row name.
        export.Table.Data[1].Name = new FName(broken.Asset, "Row_A");
        var duplicateRowValidation = UAssetDataTableTools.Validate(broken, 0);
        Assert.Contains(duplicateRowValidation.Issues, issue => issue.Code == "DuplicateRow");
    }

    [Fact]
    public void RenameDeleteDuplicateRowsAndColumns_RoundTripThroughSave()
    {
        using var workspace = new TempWorkspace();
        var table = SchemaTable(workspace, "EditTable");
        table.AddTableRow(0, "Row_B", "Rows[0]");
        table.SetValue(0, Row(table, "Row_B").Children.Single(child => child.Name == "Dmg").Path, "44.5");

        var renamedColumn = UAssetDataTableTools.RenameColumn(table, 0, "Dmg", "Damage");
        Assert.Contains("'Dmg' to 'Damage'", renamedColumn);
        Assert.Contains("2 row(s)", renamedColumn);
        Assert.DoesNotContain(Row(table, "Row_A").Children, child => child.Name == "Dmg");
        Assert.Equal("12.5", Cell(table, "Row_A", "Damage"));
        Assert.Equal("44.5", Cell(table, "Row_B", "Damage"));
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.RenameColumn(table, 0, "Damage", "Notes"));
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.RenameColumn(table, 0, "Missing", "NewName"));
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.RenameColumn(table, 0, "Damage", "Damage"));

        var deleted = UAssetDataTableTools.DeleteColumn(table, 0, "Notes");
        Assert.Contains("'Notes'", deleted);
        Assert.Contains("2 row(s)", deleted);
        Assert.DoesNotContain(Row(table, "Row_A").Children, child => child.Name == "Notes");
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.DeleteColumn(table, 0, "Notes"));

        var renamedRow = UAssetDataTableTools.RenameRow(table, 0, "Row_A", "Row_First");
        Assert.Contains("'Row_A' to 'Row_First'", renamedRow);
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.RenameRow(table, 0, "Row_First", "Row_B"));
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.RenameRow(table, 0, "Missing", "Row_X"));

        var duplicated = UAssetDataTableTools.DuplicateRow(table, 0, "Row_B", "Row_C");
        Assert.Contains("'Row_B'", duplicated);
        Assert.Contains("'Row_C'", duplicated);
        Assert.Equal("44.5", Cell(table, "Row_C", "Damage"));
        Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.DuplicateRow(table, 0, "Row_B", "Row_C"));
        var autoNamed = UAssetDataTableTools.DuplicateRow(table, 0, "Row_B");
        Assert.Contains("Row_B_Copy", autoNamed);

        var shape = table.GetDataTableShape(0);
        Assert.Equal(4, shape.RowCount);
        Assert.DoesNotContain("Dmg", shape.ColumnNames);
        Assert.DoesNotContain("Notes", shape.ColumnNames);
        Assert.Contains("Damage", shape.ColumnNames);

        var savedPath = Path.Combine(workspace.Root, "out", "EditTable-saved.uasset");
        table.SaveBinary(savedPath, splitExports: false);
        var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26);
        Assert.Equal("12.5", Cell(reopened, "Row_First", "Damage"));
        Assert.Equal("44.5", Cell(reopened, "Row_C", "Damage"));
        Assert.NotNull(Cell(reopened, "Row_B_Copy", "Damage"));
        Assert.DoesNotContain(Row(reopened, "Row_First").Children, child => child.Name == "Notes");
    }

    [Fact]
    public void ParseErrors_AreClearAndActionable()
    {
        var noHeader = Assert.Throws<InvalidDataException>(() => UAssetDataTableTools.ParseCsv("Dmg,Notes\r\n1,ok\r\n"));
        Assert.Contains("RowName", noHeader.Message);
        var unclosed = Assert.Throws<InvalidDataException>(() => UAssetDataTableTools.ParseCsv("RowName,Dmg\r\nRow_A,\"1.5\r\n"));
        Assert.Contains("unclosed", unclosed.Message);
        var tooMany = Assert.Throws<InvalidDataException>(() => UAssetDataTableTools.ParseCsv("RowName,Dmg\r\nRow_A,1,extra\r\n"));
        Assert.Contains("Quote values", tooMany.Message);
        var duplicateHeader = Assert.Throws<InvalidDataException>(() => UAssetDataTableTools.ParseCsv("RowName,Dmg,Dmg\r\nRow_A,1,2\r\n"));
        Assert.Contains("more than once", duplicateHeader.Message);
        var empty = Assert.Throws<InvalidDataException>(() => UAssetDataTableTools.ParseCsv("  "));
        Assert.Contains("empty", empty.Message);

        var badJson = Assert.Throws<InvalidDataException>(() => UAssetDataTableTools.ParseJson("{ not json"));
        Assert.Contains("could not be read", badJson.Message);
        var emptyJson = Assert.Throws<InvalidDataException>(() => UAssetDataTableTools.ParseJson(""));
        Assert.Contains("empty", emptyJson.Message);

        using var workspace = new TempWorkspace();
        var table = SchemaTable(workspace, "ErrorTable");
        var unknownKind = UAssetDataTableTools.ReadDocument(table, 0);
        unknownKind.Columns.Add(new UAssetDataTableColumn { Name = "X", Kind = "NotAKind" });
        foreach (var row in unknownKind.Rows)
        {
            row.Values["X"] = "1";
        }

        var kindError = Assert.Throws<InvalidOperationException>(() =>
            UAssetDataTableTools.ImportDocument(table, 0, unknownKind, new UAssetDataTableImportOptions(AddMissingColumns: true, CreateMissingRows: true)));
        Assert.Contains("NotAKind", kindError.Message);
        Assert.Equal("FortItemRow", UAssetDataTableTools.ReadDocument(table, 0).RowStruct);
        // Invalid export index is rejected clearly by the tools.
        var range = Assert.Throws<ArgumentOutOfRangeException>(() => UAssetDataTableTools.ReadDocument(table, 99));
        Assert.Contains("does not exist", range.Message);
        var fixture = OnyxStudio.WeaponFixtureGenerator.ItemFixtureSet.Generate(Path.Combine(workspace.Root, "fixture"), splitExports: true);
        var rifle = UAssetWorkbench.Open(fixture.RiflePath, EngineVersion.VER_UE4_26);
        var nonTable = Assert.Throws<InvalidOperationException>(() => UAssetDataTableTools.ReadDocument(rifle, 0));
        Assert.Contains("not a DataTable export", nonTable.Message);
    }

    [Fact]
    public void ImportJson_CanAddMissingColumnsAndCreateRows()
    {
        using var workspace = new TempWorkspace();
        var source = SchemaTable(workspace, "JsonGrowSource");
        source.AddTableColumn(0, "Score", "Int", "10");
        source.AddTableRow(0, "Row_B", "Rows[0]");
        source.SetValue(0, Row(source, "Row_B").Children.Single(child => child.Name == "Score").Path, "20");
        var json = UAssetDataTableTools.ExportJson(source, 0);

        var target = SchemaTable(workspace, "JsonGrowTarget");
        var result = UAssetDataTableTools.ImportJson(target, 0, json, new UAssetDataTableImportOptions(AddMissingColumns: true, CreateMissingRows: true));
        Assert.Equal(1, result.RowsUpdated);
        Assert.Equal(1, result.RowsAdded);
        Assert.Equal(1, result.ColumnsAdded);
        Assert.Equal("10", Cell(target, "Row_A", "Score"));
        Assert.Equal("20", Cell(target, "Row_B", "Score"));
        Assert.Equal("12.5", Cell(target, "Row_A", "Dmg"));
    }
}
