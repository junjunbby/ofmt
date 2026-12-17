using System.Globalization;
using System.Security.Cryptography;
using Ofmt.WeaponFixtureGenerator;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.Tests;

/// <summary>
/// Point 11: AthenaRangedWeapons, AthenaMeleeWeapons and seasonal *RangedWeapons DataTables with
/// all schema columns. Verifies schema resolution, creation of every column with its real kind,
/// and that WeaponStatEditor and DataTableGridEditor read, edit and read back every column.
/// </summary>
public sealed class WeaponStatsCoverageTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("weapon-stats-coverage");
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

    [Fact]
    public void DataTableSchemas_RecognizeAthenaAndSeasonalWeaponTables_WithFullColumnLists()
    {
        Assert.Equal(164, DataTableSchemas.RangedWeapon.Columns.Count);
        Assert.Equal(78, DataTableSchemas.MeleeWeapon.Columns.Count);
        Assert.Equal(DataTableSchemas.RangedWeapon.Columns.Count,
            DataTableSchemas.RangedWeapon.Columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(DataTableSchemas.MeleeWeapon.Columns.Count,
            DataTableSchemas.MeleeWeapon.Columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count());

        Assert.Equal("FortRangedWeaponStats", DataTableSchemas.RangedWeapon.RowStruct);
        Assert.Equal("FortMeleeWeaponStats", DataTableSchemas.MeleeWeapon.RowStruct);
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.SeasonalRangedWeapon);

        // Ranged: base fields + ranged-only fields, including non-scalar columns with real types.
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "DmgPB" && c.Kind == "Float" && c.Value == "25");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "MaxSpareAmmo" && c.Kind == "Int" && c.Value == "150");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "BulletsPerCartridge" && c.Kind == "Int");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "FiringRate" && c.Kind == "Float" && c.Value == "5.5");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "RecoilVert" && c.Kind == "Float");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "AthenaRecoilMagnitudeMax" && c.Kind == "Float");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "bForceControl" && c.Kind == "Bool");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "NamedWeightRow" && c.Kind == "Name");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "ReloadType" && c.Kind == "Enum" && c.StructType == "EFortWeaponReloadType");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "DmgScaleTable" && c.Kind == "Object");
        Assert.Contains(DataTableSchemas.RangedWeapon.Columns, c => c.Name == "Durability" && c.Kind == "Object");

        // Melee: base fields + melee-only fields.
        Assert.Contains(DataTableSchemas.MeleeWeapon.Columns, c => c.Name == "DmgPB" && c.Kind == "Float" && c.Value == "25");
        Assert.Contains(DataTableSchemas.MeleeWeapon.Columns, c => c.Name == "RangeVSEnemies" && c.Kind == "Float");
        Assert.Contains(DataTableSchemas.MeleeWeapon.Columns, c => c.Name == "SwingTime" && c.Kind == "Float");
        Assert.Contains(DataTableSchemas.MeleeWeapon.Columns, c => c.Name == "RangeVSWeakSpots" && c.Kind == "Float");
        Assert.Contains(DataTableSchemas.MeleeWeapon.Columns, c => c.Name == "ReloadType" && c.Kind == "Enum" && c.StructType == "EFortWeaponReloadType");
        Assert.DoesNotContain(DataTableSchemas.MeleeWeapon.Columns, c => c.Name == "FiringRate");

        // Table-name resolution incl. seasonal variants and paths/extensions.
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForTableName("AthenaRangedWeapons"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForTableName("AthenaRangedWeapons_SX"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForTableName("SeasonalRangedWeapons"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForTableName(@"C:\Game\Athena\Items\Weapons\AthenaRangedWeapons.uasset"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForTableName("AthenaRangedWeapons_S16"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.ForTableName("AthenaMeleeWeapons"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.ForTableName("AthenaMeleeWeapons.uasset"));
        Assert.True(DataTableSchemas.IsRangedWeaponsTable("AthenaRangedWeapons_SX"));
        Assert.True(DataTableSchemas.IsMeleeWeaponsTable("AthenaMeleeWeapons"));
        Assert.False(DataTableSchemas.IsRangedWeaponsTable("AthenaMeleeWeapons"));
        Assert.Null(DataTableSchemas.ForTableName("WID_Test_Stats"));
        // "StrangeWeaponTable" contains "rangeweapon" across two words and must not match.
        Assert.Null(DataTableSchemas.ForTableName("StrangeWeaponTable"));
        Assert.Null(DataTableSchemas.ForTableName("CustomRangedWeapon"));

        // Explicit row struct resolution: full for melee and matching Athena/seasonal tables,
        // compact starter preserved for generic FortRangedWeaponStats calls. A weapon table
        // name always wins over a conflicting explicit row struct, so columns and RowStruct
        // cannot disagree.
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForRowStruct("FortRangedWeaponStats", "AthenaRangedWeapons"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForRowStruct("FortRangedWeaponStats", "AthenaRangedWeapons_SX"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.ForRowStruct("FortMeleeWeaponStats"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.ForRowStruct("FortMeleeWeaponStats", "AthenaMeleeWeapons"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.ForRowStruct("FortMeleeWeaponStats", "AthenaMeleeWeapons_Test"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.ForRowStruct("FortRangedWeaponStats", "AthenaMeleeWeapons"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.ForRowStruct("FortItemRow", "AthenaRangedWeapons_S16"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.Resolve("AthenaRangedWeapons", "FortRangedWeaponStats"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.Resolve("AthenaMeleeWeapons", "FortMeleeWeaponStats"));
        Assert.Same(DataTableSchemas.MeleeWeapon, DataTableSchemas.Resolve("AthenaMeleeWeapons", "FortRangedWeaponStats"));
        Assert.Same(DataTableSchemas.RangedWeapon, DataTableSchemas.Resolve("AthenaRangedWeapons_SX", "FortRangedWeaponStats"));
        Assert.Same(DataTableSchemas.Weapon, DataTableSchemas.ForRowStruct("FortRangedWeaponStats"));
        Assert.Equal(13, DataTableSchemas.Weapon.Columns.Count);
        Assert.Contains(DataTableSchemas.Weapon.Columns, c => c.Name == "Durability" && c.Kind == "Object");
        Assert.Null(DataTableSchemas.Resolve("CustomTable", "CustomRow"));
    }

    [Theory]
    [InlineData("AthenaRangedWeapons", "FortRangedWeaponStats", "Ranged")]
    [InlineData("AthenaMeleeWeapons", "FortMeleeWeaponStats", "Melee")]
    [InlineData("AthenaRangedWeapons_SX", "FortRangedWeaponStats", "Ranged")]
    public void FullWeaponTables_LoadEditAndSaveEveryColumn(
        string tableName,
        string rowStruct,
        string schemaKind)
    {
        using var workspace = new TempWorkspace();
        var schema = schemaKind == "Melee" ? DataTableSchemas.MeleeWeapon : DataTableSchemas.RangedWeapon;
        Assert.Equal(schema.RowStruct, rowStruct);

        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: false);
        var scan = new WeaponAssetReader().Scan(fixture.ScanContent);
        var item = scan.Items.Single(candidate =>
            string.Equals(Path.GetFullPath(candidate.FilePath), Path.GetFullPath(fixture.RiflePath), StringComparison.OrdinalIgnoreCase));

        const string rowName = "Weapon_Row_Test";
        var tablePath = Path.Combine(workspace.Root, "tables", tableName + ".uasset");
        var linkedPath = Path.Combine(workspace.Root, "linked", "WID_" + tableName + ".uasset");
        var created = ItemDataTableService.CreateForItem(
            item,
            tablePath,
            tableName,
            rowStruct,
            rowName,
            prefillSchema: true,
            linkItem: true,
            linkedItemOutputPath: linkedPath,
            splitExports: false,
            overwrite: false);

        Assert.Equal(tableName, created.TableName);
        Assert.Equal(rowStruct, created.RowStruct);
        Assert.Equal(schema.Columns.Count, created.ColumnCount);
        Assert.Contains($"Standard schema {schema.RowStruct}: {schema.Columns.Count} column(s).", created.Message);
        Assert.NotNull(created.Link);
        Assert.True(File.Exists(tablePath));
        Assert.True(File.Exists(linkedPath));
        Assert.Equal(schema.Columns.Count, UAssetTableColumnCount(tablePath, rowStruct, rowName));

        var originalTableHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(tablePath)));

        // --- Stat editor: Load must expose every column, SaveOverride must edit and verify every column.
        var statEditor = new WeaponStatEditor();
        var document = statEditor.Load(linkedPath, explicitTablePath: tablePath);
        Assert.Equal(tableName, document.TableName);
        Assert.Equal(rowName, document.RowName);
        Assert.Equal(schema.Columns.Count, document.Values.Count);
        Assert.Equal(schema.Columns.Select(column => column.Name), document.Values.Select(value => value.Name));
        Assert.All(document.Values, value => Assert.True(value.Editable, $"Stat column '{value.Name}' ({value.Type}) must be editable."));

        var statChanges = new List<WeaponStatChange>();
        var statExpected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var value in document.Values)
        {
            var next = NextStatValue(value);
            statChanges.Add(new WeaponStatChange(value.Name, next));
            statExpected[value.Name] = next;
        }

        var statOutput = Path.Combine(workspace.Root, "stat-out", tableName + ".uasset");
        var write = statEditor.SaveOverride(document, statOutput, statChanges, splitExports: false, overwrite: true);
        Assert.Equal(schema.Columns.Count, write.Changes.Count);
        Assert.Contains(write.Verification, line => line.Contains("read back", StringComparison.OrdinalIgnoreCase) && line.Contains(tableName, StringComparison.Ordinal));
        var reopenedStat = statEditor.Load(linkedPath, explicitTablePath: statOutput);
        Assert.Equal(schema.Columns.Count, reopenedStat.Values.Count);
        foreach (var value in reopenedStat.Values)
        {
            Assert.True(ValueMatches(value, statExpected[value.Name]),
                $"Stat value mismatch for '{value.Name}' ({value.Type}): expected '{statExpected[value.Name]}', got raw '{value.RawValue}' value '{value.Value}'.");
        }

        // --- DataTable grid editor: every column visible, every cell editable, save + read-back verified.
        var gridEditor = DataTableGridEditor.Open(tablePath);
        Assert.Equal(rowStruct, gridEditor.Grid.RowStruct);
        Assert.Equal(schema.Columns.Select(column => column.Name), gridEditor.Grid.Columns);
        var gridRow = gridEditor.Grid.Rows.Single(row => row.Name == rowName);
        Assert.Equal(schema.Columns.Count, gridRow.Cells.Count);

        var gridExpected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in schema.Columns)
        {
            Assert.True(gridRow.Cells.TryGetValue(column.Name, out var current), $"Grid cell '{column.Name}' missing.");
            var next = NextGridValue(column.Name, current ?? string.Empty, column.Kind);
            gridEditor.SetCell(rowName, column.Name, next);
            gridExpected[column.Name] = gridEditor.Grid.Rows.Single(row => row.Name == rowName).Cells[column.Name];
        }

        var gridOutput = Path.Combine(workspace.Root, "grid-out", tableName + ".uasset");
        var gridSave = gridEditor.Save(gridOutput, splitExports: false, overwrite: true);
        Assert.Contains(gridSave.Verification, line => line.Contains("Read-back verified", StringComparison.OrdinalIgnoreCase));
        var reopenedGrid = DataTableGridEditor.Open(gridOutput);
        Assert.Equal(schema.Columns.Select(column => column.Name), reopenedGrid.Grid.Columns);
        var reopenedGridRow = reopenedGrid.Grid.Rows.Single(row => row.Name == rowName);
        foreach (var column in schema.Columns)
        {
            Assert.True(reopenedGridRow.Cells.TryGetValue(column.Name, out var actual), $"Reopened grid cell '{column.Name}' missing.");
            Assert.Equal(gridExpected[column.Name], actual);
        }

        Assert.Equal(originalTableHash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(tablePath))));
    }

    [Fact]
    public void Editors_ShowAndEditAdditionalDynamicColumnsOutsideTheSchema()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: false);
        var scan = new WeaponAssetReader().Scan(fixture.ScanContent);
        var item = scan.Items.Single(candidate =>
            string.Equals(Path.GetFullPath(candidate.FilePath), Path.GetFullPath(fixture.RiflePath), StringComparison.OrdinalIgnoreCase));

        const string tableName = "AthenaRangedWeapons_Dynamic";
        const string rowName = "Dynamic_Row";
        var tablePath = Path.Combine(workspace.Root, "tables", tableName + ".uasset");
        var linkedPath = Path.Combine(workspace.Root, "linked", "WID_Dynamic.uasset");
        var created = ItemDataTableService.CreateForItem(
            item, tablePath, tableName, "FortRangedWeaponStats", rowName,
            prefillSchema: true, linkItem: true, linkedItemOutputPath: linkedPath,
            splitExports: false, overwrite: false);
        Assert.Equal(DataTableSchemas.RangedWeapon.Columns.Count, created.ColumnCount);

        // Add a column that is not part of the schema to prove both editors work dynamically
        // from the actual DataTable row (as they must for renamed/additional 14.60 columns).
        var workbench = UAssetWorkbench.Open(tablePath);
        workbench.AddTableColumn(0, "OfmtCustomDynamicFloat", "Float", "7.5");
        workbench.AddTableColumn(0, "OfmtCustomDynamicEnum", "Enum", "EFortWeaponReloadType::Edited", "EFortWeaponReloadType");
        var extendedTable = Path.Combine(workspace.Root, "extended", tableName + ".uasset");
        workbench.SaveBinary(extendedTable, splitExports: false, overwrite: true);

        var statEditor = new WeaponStatEditor();
        var document = statEditor.Load(linkedPath, explicitTablePath: extendedTable);
        Assert.Equal(DataTableSchemas.RangedWeapon.Columns.Count + 2, document.Values.Count);
        Assert.Contains(document.Values, value => value.Name == "OfmtCustomDynamicFloat" && value.Editable);
        Assert.Contains(document.Values, value => value.Name == "OfmtCustomDynamicEnum" && value.Editable);

        var write = statEditor.SaveOverride(document, Path.Combine(workspace.Root, "stat-out", tableName + ".uasset"),
            [
                new WeaponStatChange("OfmtCustomDynamicFloat", "12.25"),
                new WeaponStatChange("OfmtCustomDynamicEnum", "EFortWeaponReloadType::Magazine"),
            ], splitExports: false, overwrite: true);
        var reopened = statEditor.Load(linkedPath, explicitTablePath: write.OutputTablePath);
        Assert.Contains(reopened.Values, value => value.Name == "OfmtCustomDynamicFloat" && value.RawValue == "12.25");
        Assert.Contains(reopened.Values, value => value.Name == "OfmtCustomDynamicEnum" && value.RawValue == "EFortWeaponReloadType::Magazine");

        var gridEditor = DataTableGridEditor.Open(extendedTable);
        Assert.Contains("OfmtCustomDynamicFloat", gridEditor.Grid.Columns);
        Assert.Contains("OfmtCustomDynamicEnum", gridEditor.Grid.Columns);
        gridEditor.SetCell(rowName, "OfmtCustomDynamicFloat", "9.5");
        gridEditor.SetCell(rowName, "OfmtCustomDynamicEnum", "EFortWeaponReloadType::Magazine");
        var gridSave = gridEditor.Save(Path.Combine(workspace.Root, "grid-out", tableName + ".uasset"), splitExports: false, overwrite: true);
        var reopenedGrid = DataTableGridEditor.Open(gridSave.OutputPath);
        var gridRow = reopenedGrid.Grid.Rows.Single(row => row.Name == rowName);
        Assert.Equal("9.5", gridRow.Cells["OfmtCustomDynamicFloat"]);
        Assert.Equal("EFortWeaponReloadType::Magazine", gridRow.Cells["OfmtCustomDynamicEnum"]);
    }

    [Fact]
    public void CreateForItem_WithWeaponTableName_OverridesConflictingRowStructAndUsesFullSchema()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: false);
        var scan = new WeaponAssetReader().Scan(fixture.ScanContent);
        var item = scan.Items.Single(candidate =>
            string.Equals(Path.GetFullPath(candidate.FilePath), Path.GetFullPath(fixture.RiflePath), StringComparison.OrdinalIgnoreCase));

        const string rowName = "Weapon_Row_Test";
        var tablePath = Path.Combine(workspace.Root, "tables", "AthenaMeleeWeapons.uasset");
        var created = ItemDataTableService.CreateForItem(
            item,
            tablePath,
            "AthenaMeleeWeapons",
            "FortItemRow", // conflicting default from a generic dialog must not win
            rowName,
            prefillSchema: true,
            linkItem: false,
            linkedItemOutputPath: null,
            splitExports: false,
            overwrite: false);

        Assert.Equal("AthenaMeleeWeapons", created.TableName);
        Assert.Equal("FortMeleeWeaponStats", created.RowStruct);
        Assert.Equal(DataTableSchemas.MeleeWeapon.Columns.Count, created.ColumnCount);
        Assert.Null(created.Link);
        Assert.Equal(DataTableSchemas.MeleeWeapon.Columns.Count, UAssetTableColumnCount(tablePath, "FortMeleeWeaponStats", rowName));

        var row = UAssetWorkbench.Open(tablePath).BuildExportTree(0).Single(node =>
            node.ValueKind == UAssetValueKinds.Row && node.Name == rowName);
        Assert.Contains(row.Children, field => field.Name == "SwingTime");
        Assert.DoesNotContain(row.Children, field => field.Name == "FiringRate");
    }

    private static int UAssetTableColumnCount(string tablePath, string rowStruct, string rowName)
    {
        var workbench = UAssetWorkbench.Open(tablePath);
        var row = workbench.BuildExportTree(0).Single(node =>
            node.ValueKind == UAssetValueKinds.Row &&
            node.Name == rowName &&
            node.Type == $"Row · {rowStruct}");
        return row.Children.Count;
    }

    private static string NextStatValue(WeaponStatValue value)
    {
        var type = value.Type;
        if (type.StartsWith("Float", StringComparison.Ordinal) || type.StartsWith("Double", StringComparison.Ordinal))
        {
            var number = double.Parse(value.RawValue, NumberStyles.Float, CultureInfo.InvariantCulture) + 1.25;
            return number.ToString("0.#########", CultureInfo.InvariantCulture);
        }

        if (type.StartsWith("Int", StringComparison.Ordinal))
        {
            return (int.Parse(value.RawValue, NumberStyles.Integer, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
        }

        if (type == "Bool")
        {
            return string.Equals(value.RawValue, "true", StringComparison.OrdinalIgnoreCase) ? "false" : "true";
        }

        if (type == "Name")
        {
            return "Ofmt_" + value.Name;
        }

        if (type.StartsWith("Enum", StringComparison.Ordinal))
        {
            return "EFortWeaponReloadType::Edited";
        }

        if (type.StartsWith("Object", StringComparison.Ordinal))
        {
            return "-1";
        }

        throw new InvalidOperationException($"Unhandled weapon stat type '{type}' for '{value.Name}'.");
    }

    private static string NextGridValue(string name, string current, string kind)
    {
        return kind switch
        {
            "Float" => (double.Parse(current, NumberStyles.Float, CultureInfo.InvariantCulture) + 2.5).ToString("0.#########", CultureInfo.InvariantCulture),
            "Int" => (int.Parse(current, NumberStyles.Integer, CultureInfo.InvariantCulture) + 2).ToString(CultureInfo.InvariantCulture),
            "Bool" => string.Equals(current, "true", StringComparison.OrdinalIgnoreCase) ? "false" : "true",
            "Name" => "Grid_" + name,
            "Enum" => "EFortWeaponReloadType::Edited",
            "Object" => "-1",
            _ => throw new InvalidOperationException($"Unhandled template kind '{kind}' for '{name}'."),
        };
    }

    private static bool ValueMatches(WeaponStatValue value, string expected)
    {
        var type = value.Type;
        if (type.StartsWith("Float", StringComparison.Ordinal) || type.StartsWith("Double", StringComparison.Ordinal))
        {
            return double.TryParse(value.RawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var actual) &&
                   double.TryParse(expected, NumberStyles.Float, CultureInfo.InvariantCulture, out var wanted) &&
                   Math.Abs(actual - wanted) < 1e-4;
        }

        return string.Equals(value.RawValue, expected, StringComparison.Ordinal);
    }
}
