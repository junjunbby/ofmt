using System.Reflection;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.WeaponFixtureGenerator;

/// <summary>
/// Builds synthetic, versioned UE 4.26 weapon assets (WID + DataTable) for tests and CLI demos.
/// These are fixtures, not Epic/Fortnite content.
/// </summary>
public static class WeaponFixtureSet
{
    public const string RifleStem = "WID_Assault_Auto_Athena_R_Ore_T03";
    public const string ShotgunStem = "WID_Shotgun_Standard_Athena_VR_Ore_T03";
    public const string CustomStem = "WID_Custom_Assault_Athena_L_Ore_T05";
    public const string TableStem = "AthenaRangedWeapons";
    public const string RifleRow = "Assault_Auto_R_Ore_T03";
    public const string ShotgunRow = "Shotgun_Standard_Athena_VR_Ore_T03";
    public const string RifleAmmo = "/Game/Athena/Items/Weapons/Ammo/AthenaAmmoDataRifles.AthenaAmmoDataRifles";
    public const string ShotgunAmmo = "/Game/Athena/Items/Weapons/Ammo/AthenaAmmoDataShells.AthenaAmmoDataShells";

    public sealed record GeneratedFixtureSet(
        string Root,
        string DataTablePath,
        string RiflePath,
        string ShotgunPath,
        string CustomPath,
        bool SplitExports);

    public sealed record GeneratedUAssetGuiEditSet(
        string Root,
        string EditedWidPath,
        string EditedTablePath,
        string EditedTableRenamedExportPath,
        string EditedTableMissingRifleRowPath,
        bool SplitExports);

    public static GeneratedFixtureSet Generate(string directory, bool splitExports)
    {
        var root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        var contentDir = Path.Combine(root, "FortniteGame", "Content", "Athena", "Items", "Weapons");
        Directory.CreateDirectory(contentDir);
        var customRelative = Path.Combine("custom", "FortniteGame", "Content", "Athena", "Items", "Weapons");
        var customDir = Path.Combine(root, customRelative);
        Directory.CreateDirectory(customDir);

        var tablePath = Path.Combine(contentDir, TableStem + ".uasset");
        var riflePath = Path.Combine(contentDir, RifleStem + ".uasset");
        var shotgunPath = Path.Combine(contentDir, ShotgunStem + ".uasset");
        var customPath = Path.Combine(customDir, CustomStem + ".uasset");

        WriteAsset(tablePath, BuildDataTable(splitExports));
        WriteAsset(riflePath, BuildWeapon(
            splitExports,
            RifleStem,
            displayName: "Assault Rifle",
            localizedDisplayName: false,
            rarity: "EFortRarity::Rare",
            rarityEnum: "EFortRarity",
            tier: "EFortItemTier::III",
            tierEnum: "EFortItemTier",
            rowName: RifleRow,
            ammoPath: RifleAmmo));
        WriteAsset(shotgunPath, BuildWeapon(
            splitExports,
            ShotgunStem,
            displayName: "Pump Shotgun",
            localizedDisplayName: false,
            rarity: "EFortRarity::Epic",
            rarityEnum: "EFortRarity",
            tier: "EFortItemTier::IV",
            tierEnum: "EFortItemTier",
            rowName: ShotgunRow,
            ammoPath: ShotgunAmmo));
        WriteAsset(customPath, BuildWeapon(
            splitExports,
            CustomStem,
            displayName: string.Empty,
            localizedDisplayName: true,
            rarity: "EFortRarity::Legendary",
            rarityEnum: "EFortRarity",
            tier: "EFortItemTier::V",
            tierEnum: "EFortItemTier",
            rowName: RifleRow,
            ammoPath: ShotgunAmmo));

        return new GeneratedFixtureSet(root, tablePath, riflePath, shotgunPath, customPath, splitExports);
    }

    /// <summary>
    /// Writes separate files that simulate assets edited in UAssetGUI and saved to their own folder:
    /// an edited rifle WID (Legendary/Tier V, MinLevel 10, renamed display text) and an edited
    /// AthenaRangedWeapons DataTable (stronger rifle row and a changed non-target shotgun row),
    /// plus a table with a renamed export and a table without the rifle row for error tests.
    /// These are synthetic fixtures written with UAssetAPI, not files saved by the UAssetGUI app and not game content.
    /// </summary>
    public static GeneratedUAssetGuiEditSet GenerateUAssetGuiEdits(string directory, bool splitExports)
    {
        var root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        var missingRowDir = Path.Combine(root, "missing-row");
        Directory.CreateDirectory(missingRowDir);
        var renamedExportDir = Path.Combine(root, "renamed-export");
        Directory.CreateDirectory(renamedExportDir);

        var editedWid = Path.Combine(root, RifleStem + ".uasset");
        var editedTable = Path.Combine(root, TableStem + ".uasset");
        var renamedExportTable = Path.Combine(renamedExportDir, "EditedTableCopy.uasset");
        var missingRowTable = Path.Combine(missingRowDir, TableStem + ".uasset");

        WriteAsset(editedTable, BuildDataTable(splitExports, edited: true));
        WriteAsset(renamedExportTable, BuildDataTable(splitExports, edited: true, exportStem: "EditedAthenaRangedWeapons"));
        WriteAsset(missingRowTable, BuildDataTable(splitExports, edited: true, includeRifleRow: false));
        WriteAsset(editedWid, BuildWeapon(
            splitExports,
            RifleStem,
            displayName: "Assault Rifle (UAssetGUI edit)",
            localizedDisplayName: false,
            rarity: "EFortRarity::Legendary",
            rarityEnum: "EFortRarity",
            tier: "EFortItemTier::V",
            tierEnum: "EFortItemTier",
            rowName: RifleRow,
            ammoPath: RifleAmmo,
            minLevel: 10,
            maxLevel: 1,
            hitNotifyDuration: 2.0f));

        return new GeneratedUAssetGuiEditSet(root, editedWid, editedTable, renamedExportTable, missingRowTable, splitExports);
    }

    private static void WriteAsset(string path, UAsset asset)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        var uexp = Path.ChangeExtension(path, ".uexp");
        if (File.Exists(uexp))
        {
            File.Delete(uexp);
        }

        asset.Write(path);
    }

    private static UAsset NewAsset(bool splitExports)
    {
        var asset = new UAsset(EngineVersion.VER_UE4_26)
        {
            LegacyFileVersion = -7,
            PackageFlags = EPackageFlags.PKG_Cooked | EPackageFlags.PKG_FilterEditorOnly,
        };
        asset.ClearNameIndexList();
        InitializePrivateFields(asset);
        asset.Generations = [new FGenerationInfo(0, 0)];
        asset.ChunkIDs = Array.Empty<int>();
        asset.Imports = [];
        asset.UseSeparateBulkDataFiles = splitExports;
        return asset;
    }

    private static void InitializePrivateFields(UAsset asset)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(UAsset).GetField("AdditionalPackagesToCook", flags)?.SetValue(asset, new List<FString>());
        typeof(UAsset).GetField("doWeHaveAssetRegistryData", flags)?.SetValue(asset, false);
        typeof(UAsset).GetField("doWeHaveWorldTileInfo", flags)?.SetValue(asset, false);
        asset.AdditionalFiles = Array.Empty<byte>();
    }

    private static void Preload(UAsset asset, params string[] names)
    {
        foreach (var name in names)
        {
            asset.AddNameReference(new FString(name));
        }
    }

    private static Import AddImport(UAsset asset, string classPackage, string className, FPackageIndex? outer, string name)
    {
        var import = new Import(classPackage, className, outer ?? FPackageIndex.FromRawIndex(0), name, false, asset);
        asset.Imports.Add(import);
        return import;
    }

    private static UAsset BuildDataTable(
        bool splitExports,
        bool edited = false,
        bool includeRifleRow = true,
        string? exportStem = null)
    {
        var asset = NewAsset(splitExports);
        var pkgEngine = AddImport(asset, "/Script/CoreUObject", "Package", default, "/Script/Engine");
        var clsDataTable = AddImport(asset, "/Script/CoreUObject", "Class", FPackageIndex.FromImport(0), "DataTable");
        var pkgGame = AddImport(asset, "/Script/CoreUObject", "Package", default, "/Script/FortniteGame");
        var rowStruct = AddImport(asset, "/Script/CoreUObject", "ScriptStruct", FPackageIndex.FromImport(2), "FortRangedWeaponStats");

        var export = new DataTableExport
        {
            Asset = asset,
            Extras = Array.Empty<byte>(),
            ObjectName = new FName(asset, exportStem ?? TableStem),
            ClassIndex = FPackageIndex.FromImport(1),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            Table = new UDataTable(),
        };
        export.Data =
        [
            new ObjectPropertyData(new FName(asset, "RowStruct")) { Value = FPackageIndex.FromImport(3) },
        ];

        var rifle = new StructPropertyData(new FName(asset, RifleRow))
        {
            StructType = new FName(asset, "FortRangedWeaponStats"),
            Value = edited
                ?
                [
                    F("DmgPB", 33f),
                    F("DmgMid", 42.5f),
                    F("DmgLong", 28f),
                    F("DmgMaxRange", 15f),
                    F("FiringRate", 6.5f),
                    I("ClipSize", 35),
                    F("ReloadTime", 2.0f),
                    I("MaxSpareAmmo", 420),
                    F("Spread", 1.0f),
                    F("SpreadDownsights", 0.6f),
                    I("CartridgePerFire", 1),
                    I("BulletsPerCartridge", 1),
                    F("Durability", 200f),
                ]
                :
                [
                    F("DmgPB", 31f),
                    F("DmgMid", 25.07f),
                    F("DmgLong", 20.06f),
                    F("DmgMaxRange", 15f),
                    F("FiringRate", 5.5f),
                    I("ClipSize", 30),
                    F("ReloadTime", 2.3f),
                    I("MaxSpareAmmo", 999),
                    F("Spread", 1.2f),
                    F("SpreadDownsights", 0.6f),
                    I("CartridgePerFire", 1),
                    I("BulletsPerCartridge", 1),
                    F("Durability", 150f),
                ],
        };
        var shotgun = new StructPropertyData(new FName(asset, ShotgunRow))
        {
            StructType = new FName(asset, "FortRangedWeaponStats"),
            Value =
            [
                F("DmgPB", 80f),
                F("DmgMid", edited ? 75f : 60f),
                F("DmgLong", 40f),
                F("DmgMaxRange", 20f),
                F("FiringRate", 1.5f),
                I("ClipSize", 8),
                F("ReloadTime", 4.2f),
                I("MaxSpareAmmo", 48),
                F("Spread", 4.5f),
                F("SpreadDownsights", 3f),
                I("CartridgePerFire", 1),
                I("BulletsPerCartridge", 10),
                F("Durability", 300f),
            ],
        };
        export.Table.Data = includeRifleRow ? [rifle, shotgun] : [shotgun];
        asset.Exports = [export];

        Preload(asset,
            "None", "ObjectProperty", "StructProperty", "FloatProperty", "IntProperty",
            "FortRangedWeaponStats");
        return asset;

        FloatPropertyData F(string name, float value) =>
            new(new FName(asset, name)) { Value = value };
        IntPropertyData I(string name, int value) =>
            new(new FName(asset, name)) { Value = value };
    }

    private static UAsset BuildWeapon(
        bool splitExports,
        string stem,
        string displayName = "",
        bool localizedDisplayName = false,
        string rarity = "EFortRarity::Rare",
        string rarityEnum = "EFortRarity",
        string tier = "EFortItemTier::III",
        string tierEnum = "EFortItemTier",
        string rowName = RifleRow,
        string ammoPath = RifleAmmo,
        int minLevel = 1,
        int maxLevel = 1,
        float hitNotifyDuration = 1.0f)
    {
        var asset = NewAsset(splitExports);
        var pkgGame = AddImport(asset, "/Script/CoreUObject", "Package", default, "/Script/FortniteGame");
        var clsWeapon = AddImport(asset, "/Script/CoreUObject", "Class", FPackageIndex.FromImport(0), "FortWeaponRangedItemDefinition");
        var pkgTable = AddImport(asset, "/Script/CoreUObject", "Package", default, "/Game/Athena/Items/Weapons/AthenaRangedWeapons");
        var tableImport = AddImport(asset, "/Script/Engine", "DataTable", FPackageIndex.FromImport(2), "AthenaRangedWeapons");

        var export = new NormalExport
        {
            Asset = asset,
            Extras = Array.Empty<byte>(),
            ObjectName = new FName(asset, stem),
            ClassIndex = FPackageIndex.FromImport(1),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            Data = [],
        };

        var statHandle = new StructPropertyData(new FName(asset, "WeaponStatHandle"))
        {
            StructType = new FName(asset, "DataTableRowHandle"),
            Value =
            [
                new ObjectPropertyData(new FName(asset, "DataTable")) { Value = FPackageIndex.FromImport(3) },
                new NamePropertyData(new FName(asset, "RowName")) { Value = new FName(asset, rowName) },
            ],
        };
        export.Data.Add(statHandle);

        export.Data.Add(new EnumPropertyData(new FName(asset, "Rarity"))
        {
            EnumType = new FName(asset, rarityEnum),
            Value = new FName(asset, rarity),
        });
        export.Data.Add(new EnumPropertyData(new FName(asset, "Tier"))
        {
            EnumType = new FName(asset, tierEnum),
            Value = new FName(asset, tier),
        });

        var display = new TextPropertyData(new FName(asset, "DisplayName"))
        {
            HistoryType = localizedDisplayName ? TextHistoryType.Base : TextHistoryType.None,
            Flags = 0,
        };
        if (localizedDisplayName)
        {
            display.Namespace = new FString("WeaponNames");
            display.Value = new FString("475FE13F463FF88844EDE0BED1EBCD93");
            display.CultureInvariantString = new FString("");
        }
        else
        {
            display.Value = new FString(displayName);
            display.CultureInvariantString = new FString(displayName);
        }

        export.Data.Add(display);

        export.Data.Add(new SoftObjectPropertyData(new FName(asset, "AmmoData"))
        {
            Value = new FSoftObjectPath(null, new FName(asset, ammoPath), new FString("")),
        });
        export.Data.Add(new IntPropertyData(new FName(asset, "MinLevel")) { Value = minLevel });
        export.Data.Add(new IntPropertyData(new FName(asset, "MaxLevel")) { Value = maxLevel });
        export.Data.Add(new FloatPropertyData(new FName(asset, "HitNotifyDuration")) { Value = hitNotifyDuration });
        export.Data.Add(new BoolPropertyData(new FName(asset, "bIsDroppable")) { Value = true });

        asset.Exports = [export];

        Preload(asset,
            "None", "NameProperty", "StructProperty", "ObjectProperty", "EnumProperty", "IntProperty",
            "FloatProperty", "BoolProperty", "TextProperty", "SoftObjectProperty",
            "DataTableRowHandle", rarityEnum, rarity, tierEnum, tier, rowName, ammoPath);
        return asset;
    }
}
