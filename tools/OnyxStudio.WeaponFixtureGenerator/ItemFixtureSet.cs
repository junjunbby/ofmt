using System.IO.Compression;
using System.Reflection;
using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.WeaponFixtureGenerator;

/// <summary>
/// Synthetic Phase 5 item fixtures (UE 4.26 assets written with UAssetAPI): weapons plus pickaxe,
/// glider, back bling, dance, emote, character, generic item and an unsupported item, a shared
/// AthenaItems DataTable and small OBJ/PNG preview assets. These are fixtures, not game content.
/// </summary>
public static class ItemFixtureSet
{
    public const string PickaxeStem = "AthenaPickaxe_Default";
    public const string GliderStem = "AthenaGlider_Default";
    public const string BackBlingStem = "AthenaBackpack_Default";
    public const string DanceStem = "EID_Dance_Default";
    public const string EmoteStem = "EID_Emote_Default";
    public const string CharacterStem = "CID_Character_Default";
    public const string GenericItemStem = "AthenaItem_Default";
    public const string UnsupportedStem = "Item_Mystery_Future";
    public const string AmmoStem = "Ammo_Rifle_Default";
    public const string ConsumableStem = "Consumable_Medkit_Default";
    public const string TrapStem = "Trap_Floor_Default";
    public const string UtilityStem = "Utility_LaunchPad_Default";
    public const string ItemsTableStem = "AthenaItems";

    public const string PickaxeRow = "Pickaxe_Default";
    public const string GliderRow = "Glider_Default";
    public const string BackBlingRow = "Backpack_Default";
    public const string DanceRow = "Dance_Default";
    public const string EmoteRow = "Emote_Default";
    public const string CharacterRow = "Character_Default";
    public const string GenericItemRow = "Item_Default";
    public const string AmmoRow = "Ammo_Rifle_Default";
    public const string ConsumableRow = "Consumable_Medkit_Default";
    public const string TrapRow = "Trap_Floor_Default";
    public const string UtilityRow = "Utility_LaunchPad_Default";

    public sealed record GeneratedItemFixtureSet(
        string Root,
        string ScanContent,
        string WeaponsDirectory,
        string ItemsTablePath,
        string RiflePath,
        string PickaxePath,
        string PickaxeModelPath,
        string PickaxeIconPath,
        string GliderPath,
        string GliderModelPath,
        string GliderIconPath,
        string BackBlingPath,
        string BackBlingModelPath,
        string DancePath,
        string EmotePath,
        string EmoteIconPath,
        string CharacterPath,
        string CharacterModelPath,
        string GenericItemPath,
        string UnsupportedPath,
        bool SplitExports,
        bool IncludeGameplayExtras)
    {
        public int ExpectedItemCount => 10 + (IncludeGameplayExtras ? 4 : 0);

        public string GameplayDirectory => Path.Combine(ScanContent, "Athena", "Items", "Gameplay");
    }

    public static GeneratedItemFixtureSet Generate(string directory, bool splitExports, bool includeGameplayExtras = false)
    {
        var root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        var weapons = WeaponFixtureSet.Generate(root, splitExports);
        AddWeaponDescription(weapons.RiflePath, "Automatic assault rifle with steady recoil and medium range.");
        var content = Path.Combine(root, "FortniteGame", "Content");

        string Dir(params string[] parts)
        {
            var path = Path.Combine([content, .. parts]);
            Directory.CreateDirectory(path);
            return path;
        }

        var itemsDir = Dir("Athena", "Items");
        var pickaxeDir = Dir("Athena", "Items", "Pickaxes");
        var gliderDir = Dir("Athena", "Items", "Gliders");
        var backBlingDir = Dir("Athena", "Items", "BackBlings");
        var danceDir = Dir("Athena", "Items", "Dances");
        var emoteDir = Dir("Athena", "Items", "Emotes");
        var characterDir = Dir("Athena", "Items", "Characters");
        var genericDir = Dir("Athena", "Items", "Generic");
        var unsupportedDir = Dir("Athena", "Items", "Unsupported");
        var gameplayDir = Dir("Athena", "Items", "Gameplay");
        var ammoDir = Dir("Athena", "Items", "Gameplay", "Ammo");
        var consumableDir = Dir("Athena", "Items", "Gameplay", "Consumables");
        var trapDir = Dir("Athena", "Items", "Gameplay", "Traps");
        var utilityDir = Dir("Athena", "Items", "Gameplay", "Utility");

        var tablePath = Path.Combine(itemsDir, ItemsTableStem + ".uasset");
        var pickaxePath = Path.Combine(pickaxeDir, PickaxeStem + ".uasset");
        var gliderPath = Path.Combine(gliderDir, GliderStem + ".uasset");
        var backBlingPath = Path.Combine(backBlingDir, BackBlingStem + ".uasset");
        var dancePath = Path.Combine(danceDir, DanceStem + ".uasset");
        var emotePath = Path.Combine(emoteDir, EmoteStem + ".uasset");
        var characterPath = Path.Combine(characterDir, CharacterStem + ".uasset");
        var genericPath = Path.Combine(genericDir, GenericItemStem + ".uasset");
        var unsupportedPath = Path.Combine(unsupportedDir, UnsupportedStem + ".uasset");
        var ammoPath = Path.Combine(ammoDir, AmmoStem + ".uasset");
        var consumablePath = Path.Combine(consumableDir, ConsumableStem + ".uasset");
        var trapPath = Path.Combine(trapDir, TrapStem + ".uasset");
        var utilityPath = Path.Combine(utilityDir, UtilityStem + ".uasset");

        WriteAsset(tablePath, BuildItemsDataTable(splitExports, includeGameplayExtras));

        WriteAsset(pickaxePath, BuildItem(
            splitExports, PickaxeStem, "AthenaPickaxeItemDefinition", "Default Pickaxe",
            "EFortRarity::Rare", "EFortItemTier::III", "ItemData", PickaxeRow, maxStackSize: 1));
        WriteAsset(gliderPath, BuildItem(
            splitExports, GliderStem, "AthenaGliderItemDefinition", "Standard Glider",
            "EFortRarity::Epic", "EFortItemTier::IV", "GliderData", GliderRow, maxStackSize: 1));
        WriteAsset(backBlingPath, BuildItem(
            splitExports, BackBlingStem, "AthenaBackpackItemDefinition", "Backup Plan",
            "EFortRarity::Uncommon", "EFortItemTier::II", "BackpackData", BackBlingRow, maxStackSize: 1));
        WriteAsset(dancePath, BuildItem(
            splitExports, DanceStem, "AthenaDanceItemDefinition", "Fresh Dance",
            "EFortRarity::Rare", "EFortItemTier::III", "DanceData", DanceRow, maxStackSize: 1));
        WriteAsset(emotePath, BuildItem(
            splitExports, EmoteStem, "AthenaEmoteItemDefinition", "Friendly Wave",
            "EFortRarity::Uncommon", "EFortItemTier::II", "EmoteData", EmoteRow, maxStackSize: 1));
        WriteAsset(characterPath, BuildItem(
            splitExports, CharacterStem, "AthenaCharacterItemDefinition", "Default Hero",
            "EFortRarity::Legendary", "EFortItemTier::V", "CharacterData", CharacterRow, maxStackSize: 1));
        WriteAsset(genericPath, BuildItem(
            splitExports, GenericItemStem, "FortItemDefinition", "Supply Cache",
            "EFortRarity::Common", "EFortItemTier::I", "ItemData", GenericItemRow, maxStackSize: 5));
        WriteAsset(unsupportedPath, BuildItem(
            splitExports, UnsupportedStem, "FortMysteryDefinition", "Future Mystery Item",
            "EFortRarity::Mythic", "EFortItemTier::VI", handlePropertyName: null, handleRowName: null, maxStackSize: 0));

        if (includeGameplayExtras)
        {
            WriteAsset(ammoPath, BuildItem(
                splitExports, AmmoStem, "FortAmmoItemDefinition", "Rifle Ammo",
                "EFortRarity::Uncommon", "EFortItemTier::II", "ItemData", AmmoRow, maxStackSize: 999));
            WriteAsset(consumablePath, BuildItem(
                splitExports, ConsumableStem, "FortConsumableItemDefinition", "Medkit",
                "EFortRarity::Rare", "EFortItemTier::III", "ItemData", ConsumableRow, maxStackSize: 3));
            WriteAsset(trapPath, BuildItem(
                splitExports, TrapStem, "FortTrapItemDefinition", "Floor Spike Trap",
                "EFortRarity::Uncommon", "EFortItemTier::II", "ItemData", TrapRow, maxStackSize: 3));
            WriteAsset(utilityPath, BuildItem(
                splitExports, UtilityStem, "FortUtilityItemDefinition", "Launch Pad",
                "EFortRarity::Epic", "EFortItemTier::IV", "ItemData", UtilityRow, maxStackSize: 2));
            WriteIconPng(Path.Combine(ammoDir, AmmoStem + ".png"), 214, 186, 96);
            WriteIconPng(Path.Combine(consumableDir, ConsumableStem + ".png"), 86, 205, 125);
            WriteIconPng(Path.Combine(trapDir, TrapStem + ".png"), 196, 120, 88);
            WriteIconPng(Path.Combine(utilityDir, UtilityStem + ".png"), 176, 112, 255);
        }

        // Pickaxe: sidecar preview maps to a differently named model/icon in a Previews folder.
        var pickaxePreviewDir = Directory.CreateDirectory(Path.Combine(pickaxeDir, "Previews")).FullName;
        var pickaxeModel = Path.Combine(pickaxePreviewDir, "Pickaxe_Model.obj");
        var pickaxeIcon = Path.Combine(pickaxePreviewDir, PickaxeStem + ".png");
        File.WriteAllText(pickaxeModel, BuildBoxObj("Pickaxe_Model", 0.22f, 1.25f, 0.18f));
        WriteIconPng(pickaxeIcon, 55, 214, 196);
        File.WriteAllText(
            Path.ChangeExtension(pickaxePath, ".preview.json"),
            """{"model":"Previews/Pickaxe_Model.obj","icon":"Previews/AthenaPickaxe_Default.png"}""");

        // Glider / Back Bling / Character: model + icon next to the asset (or icon only).
        var gliderModel = Path.Combine(gliderDir, GliderStem + ".obj");
        var gliderIcon = Path.Combine(gliderDir, GliderStem + ".png");
        File.WriteAllText(gliderModel, BuildBoxObj("Glider_Model", 1.4f, 0.18f, 0.9f));
        WriteIconPng(gliderIcon, 108, 145, 255);

        var backBlingModel = Path.Combine(backBlingDir, BackBlingStem + ".obj");
        File.WriteAllText(backBlingModel, BuildBoxObj("BackBling_Model", 0.65f, 0.8f, 0.35f));

        var danceNoModelMarker = Path.Combine(danceDir, "no-preview.txt");
        File.WriteAllText(danceNoModelMarker, "Dance fixture intentionally has no model/icon; tests the clear no-preview state.");

        var emoteIcon = Path.Combine(emoteDir, EmoteStem + ".png");
        WriteIconPng(emoteIcon, 255, 176, 102);

        var characterModel = Path.Combine(characterDir, CharacterStem + ".obj");
        File.WriteAllText(characterModel, BuildBoxObj("Character_Model", 0.55f, 1.8f, 0.35f));

        // Weapon model/icon (only in the Phase 5 fixture set; the Phase 4 base fixture stays unchanged).
        var rifleDirectory = Path.GetDirectoryName(weapons.RiflePath)!;
        var rifleModel = Path.Combine(rifleDirectory, WeaponFixtureSet.RifleStem + ".obj");
        var rifleIcon = Path.Combine(rifleDirectory, WeaponFixtureSet.RifleStem + ".png");
        File.WriteAllText(rifleModel, BuildRifleObj("Rifle_Model"));
        WriteIconPng(rifleIcon, 255, 92, 122);

        var weaponsDirectory = Path.GetDirectoryName(weapons.RiflePath)!;
        return new GeneratedItemFixtureSet(
            root,
            content,
            weaponsDirectory,
            tablePath,
            weapons.RiflePath,
            pickaxePath,
            pickaxeModel,
            pickaxeIcon,
            gliderPath,
            gliderModel,
            gliderIcon,
            backBlingPath,
            backBlingModel,
            dancePath,
            emotePath,
            emoteIcon,
            characterPath,
            characterModel,
            genericPath,
            unsupportedPath,
            splitExports,
            includeGameplayExtras);
    }

    private static void AddWeaponDescription(string assetPath, string description)
    {
        var asset = new UAsset(assetPath, EngineVersion.UNKNOWN);
        var export = asset.Exports.OfType<NormalExport>().FirstOrDefault();
        if (export is null)
        {
            return;
        }

        asset.AddNameReference(new FString("StrProperty"));
        asset.AddNameReference(new FString("Description"));
        var existing = export.Data.FirstOrDefault(property =>
            property.Name.ToString().Equals("Description", StringComparison.OrdinalIgnoreCase));
        if (existing is StrPropertyData str)
        {
            str.Value = new FString(description);
        }
        else
        {
            export.Data.Add(new StrPropertyData(new FName(asset, "Description")) { Value = new FString(description) });
        }

        asset.Write(assetPath);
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
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(UAsset).GetField("AdditionalPackagesToCook", flags)?.SetValue(asset, new List<FString>());
        typeof(UAsset).GetField("doWeHaveAssetRegistryData", flags)?.SetValue(asset, false);
        typeof(UAsset).GetField("doWeHaveWorldTileInfo", flags)?.SetValue(asset, false);
        asset.AdditionalFiles = Array.Empty<byte>();
        asset.Generations = [new FGenerationInfo(0, 0)];
        asset.ChunkIDs = Array.Empty<int>();
        asset.Imports = [];
        asset.UseSeparateBulkDataFiles = splitExports;
        return asset;
    }

    private static void Preload(UAsset asset, params string[] names)
    {
        foreach (var name in names.Distinct(StringComparer.Ordinal))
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

    private static UAsset BuildItem(
        bool splitExports,
        string stem,
        string className,
        string displayName,
        string rarity,
        string tier,
        string? handlePropertyName,
        string? handleRowName,
        int maxStackSize)
    {
        var asset = NewAsset(splitExports);
        var pkgGame = AddImport(asset, "/Script/CoreUObject", "Package", default, "/Script/FortniteGame");
        var clsItem = AddImport(asset, "/Script/CoreUObject", "Class", FPackageIndex.FromImport(0), className);
        var pkgTable = AddImport(asset, "/Script/CoreUObject", "Package", default, $"/Game/Athena/Items/{ItemsTableStem}");
        var tableImport = AddImport(asset, "/Script/Engine", "DataTable", FPackageIndex.FromImport(2), ItemsTableStem);

        var export = new NormalExport
        {
            Asset = asset,
            Extras = Array.Empty<byte>(),
            ObjectName = new FName(asset, stem),
            ClassIndex = FPackageIndex.FromImport(1),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            Data = [],
        };

        if (!string.IsNullOrWhiteSpace(handlePropertyName) && !string.IsNullOrWhiteSpace(handleRowName))
        {
            export.Data.Add(new StructPropertyData(new FName(asset, handlePropertyName))
            {
                StructType = new FName(asset, "DataTableRowHandle"),
                Value =
                [
                    new ObjectPropertyData(new FName(asset, "DataTable")) { Value = FPackageIndex.FromImport(3) },
                    new NamePropertyData(new FName(asset, "RowName")) { Value = new FName(asset, handleRowName) },
                ],
            });
        }

        export.Data.Add(new EnumPropertyData(new FName(asset, "Rarity"))
        {
            EnumType = new FName(asset, "EFortRarity"),
            Value = new FName(asset, rarity),
        });
        export.Data.Add(new EnumPropertyData(new FName(asset, "Tier"))
        {
            EnumType = new FName(asset, "EFortItemTier"),
            Value = new FName(asset, tier),
        });
        export.Data.Add(new TextPropertyData(new FName(asset, "DisplayName"))
        {
            HistoryType = TextHistoryType.None,
            Flags = 0,
            Value = new FString(displayName),
            CultureInvariantString = new FString(displayName),
        });
        export.Data.Add(new NamePropertyData(new FName(asset, "ItemType")) { Value = new FName(asset, className) });
        export.Data.Add(new IntPropertyData(new FName(asset, "MaxStackSize")) { Value = maxStackSize });
        export.Data.Add(new BoolPropertyData(new FName(asset, "bIsDroppable")) { Value = true });
        export.Data.Add(new FloatPropertyData(new FName(asset, "PreviewRotationSpeed")) { Value = 1.0f });

        asset.Exports = [export];
        Preload(asset,
            "None", "ObjectProperty", "StructProperty", "NameProperty", "EnumProperty", "TextProperty",
            "IntProperty", "BoolProperty", "FloatProperty", "DataTableRowHandle",
            className, "EFortRarity", rarity, "EFortItemTier", tier, handlePropertyName ?? "ItemData",
            handleRowName ?? "None", ItemsTableStem, "DisplayName", "ItemType", "MaxStackSize",
            "bIsDroppable", "PreviewRotationSpeed");
        return asset;
    }

    private static UAsset BuildItemsDataTable(bool splitExports, bool includeGameplayExtras = false)
    {
        var asset = NewAsset(splitExports);
        var pkgEngine = AddImport(asset, "/Script/CoreUObject", "Package", default, "/Script/Engine");
        var clsDataTable = AddImport(asset, "/Script/CoreUObject", "Class", FPackageIndex.FromImport(0), "DataTable");
        var pkgGame = AddImport(asset, "/Script/CoreUObject", "Package", default, "/Script/FortniteGame");
        var rowStruct = AddImport(asset, "/Script/CoreUObject", "ScriptStruct", FPackageIndex.FromImport(2), "FortItemRow");

        var export = new DataTableExport
        {
            Asset = asset,
            Extras = Array.Empty<byte>(),
            ObjectName = new FName(asset, ItemsTableStem),
            ClassIndex = FPackageIndex.FromImport(1),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            Table = new UDataTable(),
        };
        export.Data =
        [
            new ObjectPropertyData(new FName(asset, "RowStruct")) { Value = FPackageIndex.FromImport(3) },
        ];

        StructPropertyData Row(string rowName, int maxStack, float duration, bool consumable, string category, string description) =>
            new(new FName(asset, rowName))
            {
                StructType = new FName(asset, "FortItemRow"),
                Value =
                [
                    new IntPropertyData(new FName(asset, "MaxStackSize")) { Value = maxStack },
                    new FloatPropertyData(new FName(asset, "UseDuration")) { Value = duration },
                    new BoolPropertyData(new FName(asset, "bIsConsumable")) { Value = consumable },
                    new NamePropertyData(new FName(asset, "Category")) { Value = new FName(asset, category) },
                    new StrPropertyData(new FName(asset, "Description")) { Value = new FString(description) },
                ],
            };

        export.Table.Data =
        [
            Row(PickaxeRow, 1, 0.5f, false, "HarvestingTool", "Harvests resources faster."),
            Row(GliderRow, 1, 0f, false, "Glider", "Deployable glider."),
            Row(BackBlingRow, 1, 0f, false, "Backpack", "Cosmetic back accessory."),
            Row(DanceRow, 1, 0.25f, false, "Dance", "Dance emote."),
            Row(EmoteRow, 1, 0.25f, false, "Emote", "Friendly emote."),
            Row(CharacterRow, 1, 0f, false, "Character", "Playable outfit."),
            Row(GenericItemRow, 7, 2.5f, true, "Consumable", "Generic item with stack count and use duration."),
        ];

        if (includeGameplayExtras)
        {
            export.Table.Data.Add(Row(AmmoRow, 999, 0f, false, "Ammo", "Rifle ammunition. Feeds automatic rifles and reserves."));
            export.Table.Data.Add(Row(ConsumableRow, 3, 6f, true, "Consumable", "Restores health over time. Consumable gameplay item."));
            export.Table.Data.Add(Row(TrapRow, 3, 1.5f, true, "Trap", "Floor spike trap that damages enemies who step on it."));
            export.Table.Data.Add(Row(UtilityRow, 2, 1f, true, "Utility", "Launch pad that throws players into the air."));
        }

        asset.Exports = [export];
        Preload(asset,
            "None", "ObjectProperty", "StructProperty", "IntProperty", "FloatProperty", "BoolProperty",
            "NameProperty", "StrProperty", "FortItemRow", "MaxStackSize", "UseDuration", "bIsConsumable",
            "Category", "Description", ItemsTableStem, PickaxeRow, GliderRow, BackBlingRow, DanceRow,
            EmoteRow, CharacterRow, GenericItemRow, "HarvestingTool", "Glider", "Backpack", "Dance",
            "Emote", "Character", "Consumable", AmmoRow, ConsumableRow, TrapRow, UtilityRow, "Ammo", "Trap", "Utility");
        return asset;
    }

    /// <summary>Synthetic rifle-shaped preview mesh (stock, receiver, barrel, magazine, grip, sight) for the fixture viewport.</summary>
    private static string BuildRifleObj(string name)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"# Onyx Studio synthetic preview mesh (fixture, not game content): {name}");
        builder.AppendLine("o " + name);
        var vertexOffset = 1;
        void Box(float cx, float cy, float cz, float sx, float sy, float sz)
        {
            var x = sx / 2f;
            var y = sy / 2f;
            var z = sz / 2f;
            var vertices = new (float X, float Y, float Z)[]
            {
                (cx - x, cy - y, cz - z), (cx + x, cy - y, cz - z), (cx + x, cy - y, cz + z), (cx - x, cy - y, cz + z),
                (cx - x, cy + y, cz - z), (cx + x, cy + y, cz - z), (cx + x, cy + y, cz + z), (cx - x, cy + y, cz + z),
            };
            foreach (var vertex in vertices)
            {
                builder.AppendLine($"v {vertex.X:0.####} {vertex.Y:0.####} {vertex.Z:0.####}");
            }

            var b = vertexOffset;
            int[,] faces =
            {
                { 0, 3, 2, 1 }, { 4, 5, 6, 7 }, { 0, 1, 5, 4 },
                { 1, 2, 6, 5 }, { 2, 3, 7, 6 }, { 3, 0, 4, 7 },
            };
            for (var i = 0; i < faces.GetLength(0); i++)
            {
                builder.AppendLine($"f {b + faces[i, 0]} {b + faces[i, 1]} {b + faces[i, 2]} {b + faces[i, 3]}");
            }

            vertexOffset += 8;
        }

        // Long axis = X, up = Y, thickness = Z. Stock at -X, muzzle at +X.
        Box(-0.42f, 0.02f, 0f, 0.42f, 0.20f, 0.075f);   // stock
        Box(-0.12f, 0.07f, 0f, 0.56f, 0.22f, 0.11f);   // receiver
        Box(0.26f, 0.07f, 0f, 0.24f, 0.16f, 0.095f);   // handguard
        Box(0.78f, 0.07f, 0f, 0.52f, 0.055f, 0.055f);  // barrel
        Box(1.06f, 0.07f, 0f, 0.07f, 0.09f, 0.09f);    // muzzle brake
        Box(-0.03f, -0.15f, 0f, 0.15f, 0.27f, 0.075f); // magazine
        Box(-0.30f, -0.11f, 0f, 0.12f, 0.20f, 0.07f);  // grip
        Box(-0.10f, 0.22f, 0f, 0.22f, 0.06f, 0.06f);   // sight
        return builder.ToString();
    }

    private static string BuildBoxObj(string name, float width, float height, float depth)
    {
        var x = width / 2f;
        var z = depth / 2f;
        var builder = new StringBuilder();
        builder.AppendLine($"# Onyx Studio synthetic preview mesh: {name}");
        builder.AppendLine("o " + name);
        var vertices = new (float X, float Y, float Z)[]
        {
            (-x, 0, -z), (x, 0, -z), (x, 0, z), (-x, 0, z),
            (-x, height, -z), (x, height, -z), (x, height, z), (-x, height, z),
        };
        foreach (var vertex in vertices)
        {
            builder.AppendLine($"v {vertex.X:0.####} {vertex.Y:0.####} {vertex.Z:0.####}");
        }

        builder.AppendLine("vt 0 0");
        builder.AppendLine("vt 1 0");
        builder.AppendLine("vt 1 1");
        builder.AppendLine("vt 0 1");
        builder.AppendLine("vn 0 0 -1");
        builder.AppendLine("vn 0 0 1");
        builder.AppendLine("vn -1 0 0");
        builder.AppendLine("vn 1 0 0");
        builder.AppendLine("vn 0 1 0");
        builder.AppendLine("vn 0 -1 0");
        builder.AppendLine("f 1/1/1 4/2/1 3/3/1 2/4/1");
        builder.AppendLine("f 5/1/2 6/2/2 7/3/2 8/4/2");
        builder.AppendLine("f 1/1/3 5/2/3 8/3/3 4/4/3");
        builder.AppendLine("f 2/1/4 3/2/4 7/3/4 6/4/4");
        builder.AppendLine("f 4/1/5 8/2/5 7/3/5 3/4/5");
        builder.AppendLine("f 1/1/6 2/2/6 6/3/6 5/4/6");
        return builder.ToString();
    }

    private static void WriteIconPng(string path, byte red, byte green, byte blue)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const int size = 32;
        var raw = new byte[size * (1 + size * 4)];
        var offset = 0;
        for (var y = 0; y < size; y++)
        {
            raw[offset++] = 0; // filter: none
            for (var x = 0; x < size; x++)
            {
                var checker = ((x / 4) + (y / 4)) % 2 == 0;
                raw[offset++] = (byte)(checker ? red : Math.Min(255, red + 35));
                raw[offset++] = (byte)(checker ? green : Math.Min(255, green + 35));
                raw[offset++] = (byte)(checker ? blue : Math.Min(255, blue + 35));
                raw[offset++] = 255;
            }
        }

        byte[] compressed;
        using (var output = new MemoryStream())
        {
            using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(raw, 0, raw.Length);
            }

            compressed = output.ToArray();
        }

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        WriteBigEndian(header, 0, size);
        WriteBigEndian(header, 4, size);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        WriteChunk(stream, "IHDR", header);
        WriteChunk(stream, "IDAT", compressed);
        WriteChunk(stream, "IEND", []);
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeBytes = Encoding.ASCII.GetBytes(type);
        var length = new byte[4];
        WriteBigEndian(length, 0, data.Length);
        stream.Write(length);
        stream.Write(typeBytes);
        stream.Write(data);
        var crc = Crc32(typeBytes, data);
        var crcBytes = new byte[4];
        WriteBigEndian(crcBytes, 0, unchecked((int)crc));
        stream.Write(crcBytes);
    }

    private static void WriteBigEndian(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static uint Crc32(byte[] first, byte[] second)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in first.Concat(second))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }
}
