using System.Security.Cryptography;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;
using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Tests;

/// <summary>
/// Real Fortnite 14.60 Zen DataTable fixtures (AthenaRangedWeapons and LootLevelData):
/// typed rows, edits, byte-identical unchanged round-trips, Item Studio resolution and
/// pak builds with edited stat values.
/// </summary>
public sealed class RealDataTableTests
{
    private const string AthenaFileName = "AthenaRangedWeapons.uasset";
    private const string AthenaSha256 = "df71e5e27afd5302e23e2bfb11d5da263af5203e30c8c9fa101ce8b250b21ca9";
    private const string LootFileName = "LootLevelData.uasset";
    private const string LootSha256 = "c78fda82b49d417759ccbe2149bf77f9aa3826be9e04c651916e0116f48896c5";
    private const string WeaponFileName = "WID_Assault_AutoHigh_Athena_VR_Ore_T03.uasset";
    private const string WeaponSha256 = "37b9368cdd3dd6cc60bc980bd7decb87b1ba1fed003621ccf00df05d27e58e98";
    private const string AthenaRowName = "Assault_Auto_Athena_VR_Ore_T03";
    private const string AthenaDmgMidPath = "Rows[3]/Fields[99]";

    private static string RealDir => Path.Combine(TestPaths.Root, "tests", "Fixtures", "real");
    private static string AthenaPath => Path.Combine(RealDir, AthenaFileName);
    private static string LootPath => Path.Combine(RealDir, LootFileName);
    private static string WeaponPath => Path.Combine(RealDir, WeaponFileName);
    private static string TrimmedMappingsPath => Path.Combine(RealDir, "fortnite-14.60-trimmed.usmap");

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace() => Root = TestPaths.NewOutput("real-datatables");

        public string Root { get; }

        public string PathOf(string relative) => Path.Combine(Root, relative);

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

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static UAssetTreeNode Row(UAssetWorkbench workbench, string rowName) =>
        Assert.Single(workbench.BuildExportTree(0),
            node => node.ValueKind == UAssetValueKinds.Row && node.Name == rowName);

    private static UAssetTreeNode Field(UAssetTreeNode row, string name) =>
        Assert.Single(row.Children, child => child.Name == name);

    [Theory]
    [InlineData(AthenaFileName, AthenaSha256)]
    [InlineData(LootFileName, LootSha256)]
    public void RealFortnite1460DataTable_UnmodifiedAndSameValueSave_IsByteIdentical(string fileName, string expectedSha256)
    {
        var sourcePath = Path.Combine(RealDir, fileName);
        var sourceBytes = File.ReadAllBytes(sourcePath);
        Assert.Equal(expectedSha256, Sha256(sourcePath));

        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(sourcePath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        Assert.True(workbench.IsZenIoStore);
        Assert.False(workbench.IsZenRawMode);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("DataTable", export.ClassName);

        var unchangedPath = workspace.PathOf("unchanged.uasset");
        var unchanged = workbench.SaveBinary(unchangedPath, splitExports: false);
        Assert.Equal(expectedSha256, unchanged.Sha256);
        Assert.Equal(sourceBytes, File.ReadAllBytes(unchangedPath));
        Assert.False(File.Exists(Path.ChangeExtension(unchangedPath, ".uexp")));

        // Re-setting an unchanged cell must not expand the Zen name map or rewrite the payload.
        var tree = workbench.BuildExportTree(0);
        var editPath = fileName == AthenaFileName ? AthenaDmgMidPath : "Rows[0]/Fields[1]";
        var sameValue = fileName == AthenaFileName ? "28" : "0";
        Assert.Equal(sameValue, Flatten(tree).Single(node => node.Path == editPath).Value);
        workbench.SetValue(0, editPath, sameValue);
        var samePath = workspace.PathOf("same-value.uasset");
        var same = workbench.SaveBinary(samePath, splitExports: false);
        Assert.Equal(expectedSha256, same.Sha256);
        Assert.Equal(sourceBytes, File.ReadAllBytes(samePath));
        Assert.Equal(sourceBytes, File.ReadAllBytes(sourcePath));
    }

    [Fact]
    public void RealAthenaRangedWeapons_AllRowsAndFieldsAreTypedAndReadable()
    {
        var workbench = UAssetWorkbench.Open(AthenaPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("AthenaRangedWeapons", export.ObjectName);
        Assert.Equal("DataTable", export.ClassName);

        var tree = workbench.BuildExportTree(0);
        var rows = tree.Where(node => node.ValueKind == UAssetValueKinds.Row).ToList();
        Assert.Equal(298, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Equal("Row · FortRangedWeaponStats", row.Type);
            Assert.Equal(164, row.Children.Count);
            Assert.All(row.Children, field => Assert.NotEqual(UAssetValueKinds.Raw, field.ValueKind));
        });

        var rowStruct = Assert.Single(tree, node => node.Name == "RowStruct");
        Assert.Equal("Object", rowStruct.Type);
        Assert.Contains("FortRangedWeaponStats", rowStruct.Value);
        Assert.Contains("[/Script/FortniteGame]", rowStruct.Value);
        Assert.Contains("(import)", rowStruct.Value);

        var target = Row(workbench, AthenaRowName);
        Assert.Equal(AthenaDmgMidPath, Field(target, "DmgMid").Path);
        Assert.Equal("Float", Field(target, "Spread").Type);
        Assert.Equal("0.150000006", Field(target, "Spread").Value);
        Assert.Equal("Float", Field(target, "DmgPB").Type);
        Assert.Equal("35", Field(target, "DmgPB").Value);
        Assert.Equal("Float", Field(target, "DmgMid").Type);
        Assert.Equal("28", Field(target, "DmgMid").Value);
        Assert.Equal("Float", Field(target, "DmgLong").Type);
        Assert.Equal("23.625", Field(target, "DmgLong").Value);
        Assert.Equal("Float", Field(target, "FiringRate").Type);
        Assert.Equal("5.5", Field(target, "FiringRate").Value);
        Assert.Equal("Int", Field(target, "ClipSize").Type);
        Assert.Equal("30", Field(target, "ClipSize").Value);
        Assert.Equal("Bool", Field(target, "bForceControl").Type);
        Assert.Equal("false", Field(target, "bForceControl").Value);
        Assert.Equal("Name", Field(target, "NamedWeightRow").Type);
        Assert.Equal("None", Field(target, "NamedWeightRow").Value);
        Assert.Equal("Enum · EFortWeaponReloadType", Field(target, "ReloadType").Type);
        Assert.Equal("ReloadWholeClip", Field(target, "ReloadType").Value);
        Assert.Equal("Object", Field(target, "DmgScaleTable").Type);
        Assert.Equal("(null)", Field(target, "DmgScaleTable").Value);
        Assert.Contains("WeaponDurabilityRarity", Field(target, "Durability").Value);
        Assert.Contains("/Game/Items/Datatables/WeaponDurabilityRarity", Field(target, "Durability").Value);
        Assert.True(Field(target, "DmgMid").Editable);
        Assert.True(Field(target, "ClipSize").Editable);

        // Item Studio / CLI property tree exposes the row struct plus every row with typed fields.
        var propertyTree = ItemJsonService.ReadPropertyTree(AthenaPath, TrimmedMappingsPath);
        Assert.Equal(1 + 298, propertyTree.Count);
        Assert.Equal("RowStruct", propertyTree[0].Name);
        var studioRow = Assert.Single(propertyTree, node => node.Name == AthenaRowName);
        Assert.Equal("Row · FortRangedWeaponStats", studioRow.Type);
        Assert.Equal("164 field(s)", studioRow.DisplayValue);
        Assert.Equal(164, studioRow.Children.Count);
        var studioDmgMid = Assert.Single(studioRow.Children, node => node.Name == "DmgMid");
        Assert.Equal("Float", studioDmgMid.Type);
        Assert.Equal("28", studioDmgMid.DisplayValue);
        var studioReloadType = Assert.Single(studioRow.Children, node => node.Name == "ReloadType");
        Assert.Equal("Enum<EFortWeaponReloadType>", studioReloadType.Type);
        Assert.Equal("ReloadWholeClip", studioReloadType.DisplayValue);
    }

    [Fact]
    public void RealLootLevelData_AllRowsAndFieldsAreTypedAndReadable()
    {
        var workbench = UAssetWorkbench.Open(LootPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        var export = Assert.Single(workbench.ReadExports());
        Assert.Equal("LootLevelData", export.ObjectName);
        Assert.Equal("DataTable", export.ClassName);

        var tree = workbench.BuildExportTree(0);
        var rows = tree.Where(node => node.ValueKind == UAssetValueKinds.Row).ToList();
        Assert.Equal(797, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Equal("Row · FortLootLevelData", row.Type);
            Assert.Equal(["Category", "LootLevel", "MinItemLevel", "MaxItemLevel"], row.Children.Select(child => child.Name).ToArray());
            Assert.Equal(["Name", "Int", "Int", "Int"], row.Children.Select(child => child.Type).ToArray());
        });

        var first = Row(workbench, "Default1");
        Assert.Equal("Default", Field(first, "Category").Value);
        Assert.Equal("0", Field(first, "LootLevel").Value);
        Assert.Equal("1", Field(first, "MinItemLevel").Value);
        Assert.Equal("1", Field(first, "MaxItemLevel").Value);
        Assert.True(Field(first, "MaxItemLevel").Editable);

        var second = Row(workbench, "Default2");
        Assert.Equal("1", Field(second, "LootLevel").Value);
        Assert.Equal("2", Field(second, "MaxItemLevel").Value);
        Assert.Equal("Rows[1]/Fields[3]", Field(second, "MaxItemLevel").Path);

        var last = Row(workbench, "Trap_T06_51");
        Assert.Equal("Trap_T06_", Field(last, "Category").Value);
        Assert.Equal("50", Field(last, "LootLevel").Value);
        Assert.Equal("60", Field(last, "MinItemLevel").Value);
        Assert.Equal("60", Field(last, "MaxItemLevel").Value);

        var propertyTree = ItemJsonService.ReadPropertyTree(LootPath, TrimmedMappingsPath);
        Assert.Equal(1 + 797, propertyTree.Count);
        Assert.Equal("RowStruct", propertyTree[0].Name);
        var studioRow = Assert.Single(propertyTree, node => node.Name == "Default2");
        Assert.Equal("Row · FortLootLevelData", studioRow.Type);
        Assert.Equal("4 field(s)", studioRow.DisplayValue);
        Assert.Equal("2", Assert.Single(studioRow.Children, node => node.Name == "MaxItemLevel").RawValue);
        Assert.Equal("Int", Assert.Single(studioRow.Children, node => node.Name == "MinItemLevel").Type);
    }

    [Fact]
    public void RealAthenaRangedWeapons_EditStatSaveReopen_VerifiesReadBackAndKeepsSize()
    {
        var sourceBytes = File.ReadAllBytes(AthenaPath);
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(AthenaPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        var dmgMid = Field(Row(workbench, AthenaRowName), "DmgMid");
        Assert.Equal("28", dmgMid.Value);

        workbench.SetValue(0, dmgMid.Path, "42");
        var outputPath = workspace.PathOf("AthenaEdited.uasset");
        var saved = workbench.SaveBinary(outputPath, splitExports: false);
        Assert.Contains("read-back check passed", saved.Summary);
        Assert.Equal(sourceBytes.Length, new FileInfo(outputPath).Length);
        Assert.NotEqual(sourceBytes, File.ReadAllBytes(outputPath));
        Assert.Equal(sourceBytes, File.ReadAllBytes(AthenaPath));

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        Assert.True(reopened.IsZenIoStore);
        Assert.False(reopened.IsZenRawMode);
        var reopenedTree = reopened.BuildExportTree(0);
        Assert.Equal(298, reopenedTree.Count(node => node.ValueKind == UAssetValueKinds.Row));
        var editedRow = Row(reopened, AthenaRowName);
        Assert.Equal(164, editedRow.Children.Count);
        Assert.Equal("42", Field(editedRow, "DmgMid").Value);
        Assert.Equal("35", Field(editedRow, "DmgPB").Value);
        Assert.Equal("30", Field(editedRow, "ClipSize").Value);
        Assert.Equal("5.5", Field(editedRow, "FiringRate").Value);

        var editedRowProperties = WeaponAssetReader.ReadDataTableRowProperties(outputPath, AthenaRowName, TrimmedMappingsPath);
        Assert.Equal(164, editedRowProperties.Count);
        Assert.Equal("42", Assert.Single(editedRowProperties, property => property.RawName == "DmgMid").RawValue);
        Assert.Equal("35", Assert.Single(editedRowProperties, property => property.RawName == "DmgPB").RawValue);
    }

    [Fact]
    public void RealLootLevelData_EditSaveReopen_VerifiesReadBackAndKeepsSize()
    {
        var sourceBytes = File.ReadAllBytes(LootPath);
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(LootPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        var maxLevel = Field(Row(workbench, "Default2"), "MaxItemLevel");
        Assert.Equal("2", maxLevel.Value);

        workbench.SetValue(0, maxLevel.Path, "5");
        var outputPath = workspace.PathOf("LootEdited.uasset");
        var saved = workbench.SaveBinary(outputPath, splitExports: false);
        Assert.Contains("read-back check passed", saved.Summary);
        Assert.Equal(sourceBytes.Length, new FileInfo(outputPath).Length);
        Assert.NotEqual(sourceBytes, File.ReadAllBytes(outputPath));
        Assert.Equal(sourceBytes, File.ReadAllBytes(LootPath));

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        Assert.True(reopened.IsZenIoStore);
        Assert.False(reopened.IsZenRawMode);
        var reopenedTree = reopened.BuildExportTree(0);
        Assert.Equal(797, reopenedTree.Count(node => node.ValueKind == UAssetValueKinds.Row));
        var edited = Row(reopened, "Default2");
        Assert.Equal("5", Field(edited, "MaxItemLevel").Value);
        Assert.Equal("1", Field(edited, "LootLevel").Value);
        Assert.Equal("1", Field(edited, "MinItemLevel").Value);
        Assert.Equal("7", Field(Row(reopened, "Default4"), "MaxItemLevel").Value);
        var editedRowProperties = WeaponAssetReader.ReadDataTableRowProperties(outputPath, "Default2", TrimmedMappingsPath);
        Assert.Equal(4, editedRowProperties.Count);
        Assert.Equal("5", Assert.Single(editedRowProperties, property => property.RawName == "MaxItemLevel").RawValue);
    }

    [Fact]
    public void RealDataTableGridEditor_EditsAndVerifiesBothTables()
    {
        using var workspace = new TempWorkspace();
        var athena = DataTableGridEditor.Open(AthenaPath, TrimmedMappingsPath);
        Assert.Equal("FortRangedWeaponStats", athena.Grid.RowStruct);
        Assert.Equal(298, athena.Grid.Rows.Count);
        Assert.Equal(164, athena.Grid.Columns.Count);
        var athenaRow = Assert.Single(athena.Grid.Rows, row => row.Name == AthenaRowName);
        Assert.Equal("28", athenaRow.Cells["DmgMid"]);
        Assert.Equal("35", athenaRow.Cells["DmgPB"]);
        athena.SetCell(AthenaRowName, "DmgMid", "42");
        var athenaOut = workspace.PathOf("grid/AthenaRangedWeapons.uasset");
        var athenaSave = athena.Save(athenaOut, splitExports: false);
        Assert.Contains(athenaSave.Verification, line => line.Contains("Read-back verified") && line.Contains("298 row(s) x 164 column(s)"));
        var reopenedAthena = DataTableGridEditor.Open(athenaOut, TrimmedMappingsPath);
        Assert.Equal("42", Assert.Single(reopenedAthena.Grid.Rows, row => row.Name == AthenaRowName).Cells["DmgMid"]);
        Assert.Equal(AthenaSha256, Sha256(AthenaPath));

        var loot = DataTableGridEditor.Open(LootPath, TrimmedMappingsPath);
        Assert.Equal("FortLootLevelData", loot.Grid.RowStruct);
        Assert.Equal(797, loot.Grid.Rows.Count);
        Assert.Equal(["Category", "LootLevel", "MinItemLevel", "MaxItemLevel"], loot.Grid.Columns.ToArray());
        Assert.Equal("2", Assert.Single(loot.Grid.Rows, row => row.Name == "Default2").Cells["MaxItemLevel"]);
        loot.SetCell("Default2", "MaxItemLevel", "5");
        var lootOut = workspace.PathOf("grid/LootLevelData.uasset");
        var lootSave = loot.Save(lootOut, splitExports: false);
        Assert.Contains(lootSave.Verification, line => line.Contains("Read-back verified") && line.Contains("797 row(s) x 4 column(s)"));
        var reopenedLoot = DataTableGridEditor.Open(lootOut, TrimmedMappingsPath);
        Assert.Equal("5", Assert.Single(reopenedLoot.Grid.Rows, row => row.Name == "Default2").Cells["MaxItemLevel"]);
        Assert.Equal(LootSha256, Sha256(LootPath));
    }

    [Fact]
    public void RealFortnite1460ItemStudioScan_ResolvesStatHandle_StatEditorEdits_AndBuildsVerifiedPak()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = Directory.CreateDirectory(workspace.PathOf("source")).FullName;
        var weaponCopy = Path.Combine(sourceDir, WeaponFileName);
        var tableCopy = Path.Combine(sourceDir, AthenaFileName);
        File.Copy(WeaponPath, weaponCopy);
        File.Copy(AthenaPath, tableCopy);

        // Item Studio scan: the DataTable sits next to the weapon, so WeaponStatHandle resolves.
        var reader = new WeaponAssetReader { MappingsPath = TrimmedMappingsPath };
        var scan = reader.Scan(sourceDir, new ItemScanOptions { UseCache = false, ResolveNearbyDataTables = true });
        Assert.Empty(scan.Issues);
        Assert.Contains(AthenaFileName, scan.DataTablesFound);
        Assert.DoesNotContain(scan.Warnings, warning => warning.Contains("not in the scanned folder"));
        var target = Assert.Single(scan.Weapons);
        Assert.Equal("FortWeaponRangedItemDefinition", target.ClassName);
        Assert.True(target.HasLinkedStats);
        Assert.Equal("AthenaRangedWeapons", target.StatTableName);
        Assert.Equal(AthenaRowName, target.StatRowName);
        Assert.Equal("/Game/Athena/Items/Weapons/AthenaRangedWeapons", target.StatTableImportPath);
        Assert.Equal(tableCopy, target.StatTablePath);
        Assert.Equal("DataTable", target.StatTableClassName);
        Assert.Equal(164, target.Properties.Count(property => property.AssetRole == WeaponRoles.Stats));
        Assert.Equal("28", target.Properties.Single(property => property.AssetRole == WeaponRoles.Stats && property.RawName == "DmgMid").RawValue);
        Assert.Equal("35", target.Properties.Single(property => property.AssetRole == WeaponRoles.Stats && property.RawName == "DmgPB").RawValue);
        Assert.Equal("30", target.Properties.Single(property => property.AssetRole == WeaponRoles.Stats && property.RawName == "ClipSize").RawValue);
        Assert.Equal(28, target.Stats.DamageMid!.Value, 3);
        Assert.Equal(5.5, target.Stats.FireRate!.Value, 3);
        Assert.Equal(30, target.Stats.MagazineSize);

        var weaponTree = ItemJsonService.ReadPropertyTree(weaponCopy, TrimmedMappingsPath);
        var handle = Assert.Single(weaponTree, node => node.Name == "WeaponStatHandle");
        Assert.Contains(handle.Children, child => child.Name == "DataTable" && child.DisplayValue == "AthenaRangedWeapons  [/Game/Athena/Items/Weapons/AthenaRangedWeapons]");
        Assert.Contains(handle.Children, child => child.Name == "RowName" && child.DisplayValue == AthenaRowName);

        // Stat editor loads the resolved row, writes a verified override copy and reads it back.
        var statEditor = new WeaponStatEditor();
        var document = statEditor.Load(weaponCopy, TrimmedMappingsPath);
        Assert.Equal("AthenaRangedWeapons", document.TableName);
        Assert.Equal(AthenaRowName, document.RowName);
        Assert.Equal(164, document.Values.Count);
        Assert.All(document.Values, value => Assert.True(value.Editable, $"Stat column '{value.Name}' must be editable."));
        var dmgMidValue = Assert.Single(document.Values, value => value.Name == "DmgMid");
        Assert.Equal("28", dmgMidValue.RawValue);

        var overridePath = workspace.PathOf(Path.Combine("override", AthenaFileName));
        var write = statEditor.SaveOverride(document, overridePath, [new WeaponStatChange("DmgMid", "42")], splitExports: false);
        Assert.Contains(write.Verification, line => line.Contains("DmgMid: 28 → 42"));
        Assert.Contains(write.Verification, line => line.Contains("saved and read back"));
        Assert.Equal(AthenaSha256, Sha256(tableCopy));
        var reopenedDocument = statEditor.Load(weaponCopy, TrimmedMappingsPath, explicitTablePath: overridePath);
        Assert.Equal("42", Assert.Single(reopenedDocument.Values, value => value.Name == "DmgMid").RawValue);

        // items build equivalent: edit the stat value, stage the Zen table and build/verify the pak.
        var changes = new List<WeaponChange>
        {
            WeaponModPlanner.PrepareChange(target, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "42")),
        };
        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = target,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = changes,
            ModName = "RealDTTest",
            WorkspaceRoot = workspace.PathOf("workspace"),
            MappingsPath = TrimmedMappingsPath,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.NotNull(result.PakPath);
        Assert.True(File.Exists(result.PakPath));
        Assert.Contains(result.Verification, line => line.Contains("Roundtrip stat table") && line.Contains("DmgMid=42"));
        Assert.Contains(result.Verification, line => line.Contains("Preflight passed"));
        Assert.Contains(result.Verification, line => line.Contains("PakReader") && line.Contains("byte-for-byte"));
        Assert.Contains(result.Verification, line => line.StartsWith("Originals unchanged", StringComparison.Ordinal));
        var stagedTable = WeaponModBuilder.GetStagePath(result.StagingDirectory, target.StatTableContentRelativePath!);
        Assert.True(File.Exists(stagedTable));
        Assert.False(File.Exists(Path.ChangeExtension(stagedTable, ".uexp")));
        Assert.Equal(new FileInfo(tableCopy).Length, new FileInfo(stagedTable).Length);
        Assert.NotNull(ZenPackage.TryRead(stagedTable, out _));
        var stagedWorkbench = UAssetWorkbench.Open(stagedTable, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        Assert.Equal("42", Field(Row(stagedWorkbench, AthenaRowName), "DmgMid").Value);
        Assert.Equal(298, stagedWorkbench.BuildExportTree(0).Count(node => node.ValueKind == UAssetValueKinds.Row));
        Assert.Equal(WeaponSha256, Sha256(weaponCopy));
        Assert.Equal(AthenaSha256, Sha256(tableCopy));
    }

    [Fact]
    public void RealAthenaRangedWeapons_BoolNameAndEnumEdits_RoundTripAndReadBack()
    {
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(AthenaPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        var row = Row(workbench, AthenaRowName);
        workbench.SetValue(0, Field(row, "bForceControl").Path, "true");
        workbench.SetValue(0, Field(row, "NamedWeightRow").Path, "WeightTest");
        workbench.SetValue(0, Field(row, "ReloadType").Path, "ReloadIndividualBullets");

        var outputPath = workspace.PathOf("AthenaTypes.uasset");
        var saved = workbench.SaveBinary(outputPath, splitExports: false);
        Assert.Contains("read-back check passed", saved.Summary);

        var reopened = UAssetWorkbench.Open(outputPath, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        var edited = Row(reopened, AthenaRowName);
        Assert.Equal("true", Field(edited, "bForceControl").Value);
        Assert.Equal("WeightTest", Field(edited, "NamedWeightRow").Value);
        Assert.Equal("ReloadIndividualBullets", Field(edited, "ReloadType").Value);
        Assert.Equal("28", Field(edited, "DmgMid").Value);
        Assert.Equal(AthenaSha256, Sha256(AthenaPath));
    }

    [Fact]
    public void RealFortnite1460_EditedTableBuild_ForwardsMappingsAndBuildsVerifiedPak()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = Directory.CreateDirectory(workspace.PathOf("source")).FullName;
        var weaponCopy = Path.Combine(sourceDir, WeaponFileName);
        var tableCopy = Path.Combine(sourceDir, AthenaFileName);
        File.Copy(WeaponPath, weaponCopy);
        File.Copy(AthenaPath, tableCopy);
        var reader = new WeaponAssetReader { MappingsPath = TrimmedMappingsPath };
        var scan = reader.Scan(sourceDir, new ItemScanOptions { UseCache = false, ResolveNearbyDataTables = true });
        var target = Assert.Single(scan.Weapons);

        var editWorkbench = UAssetWorkbench.Open(tableCopy, EngineVersion.UNKNOWN, TrimmedMappingsPath);
        editWorkbench.SetValue(0, Field(Row(editWorkbench, AthenaRowName), "DmgMid").Path, "42");
        var editedTablePath = workspace.PathOf("edited/AthenaRangedWeapons.uasset");
        Directory.CreateDirectory(Path.GetDirectoryName(editedTablePath)!);
        editWorkbench.SaveBinary(editedTablePath, splitExports: false);

        var prepared = WeaponEditedAssetInspector.Prepare(target, null, editedTablePath, TrimmedMappingsPath);
        Assert.Null(prepared.Weapon);
        Assert.NotNull(prepared.TableRowProperties);
        Assert.Contains(prepared.Changes, change =>
            change.AssetRole == WeaponRoles.Stats && change.PropertyName == "DmgMid" && change.OldRaw == "28" && change.NewRaw == "42");

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = target,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = editedTablePath,
            ModName = "RealEditedDT",
            WorkspaceRoot = workspace.PathOf("workspace"),
            MappingsPath = TrimmedMappingsPath,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.NotNull(result.PakPath);
        Assert.True(File.Exists(result.PakPath));
        Assert.Contains(result.Verification, line =>
            line.Contains("UAssetGUI stat table staged") && line.Contains("row '" + AthenaRowName + "'") && line.Contains("298 row(s) re-read and verified"));
        Assert.Contains(result.Verification, line => line.Contains("Preflight passed"));
        Assert.Contains(result.Verification, line => line.Contains("PakReader") && line.Contains("byte-for-byte"));
        Assert.Contains(result.Verification, line => line.StartsWith("Originals unchanged", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Verification, line => line.Contains("UAssetGUI weapon staged"));
        var stagedTable = WeaponModBuilder.GetStagePath(result.StagingDirectory, target.StatTableContentRelativePath!);
        Assert.True(File.Exists(stagedTable));
        Assert.Equal("42", Field(Row(UAssetWorkbench.Open(stagedTable, EngineVersion.UNKNOWN, TrimmedMappingsPath), AthenaRowName), "DmgMid").Value);
        Assert.Equal(WeaponSha256, Sha256(weaponCopy));
        Assert.Equal(AthenaSha256, Sha256(tableCopy));
    }
}
