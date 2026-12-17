using System.Text.Json;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Central explanations for the Item Studio, the UAsset Workbench and their dialogs.
/// Real-asset data (item description texts and field names extracted from 14.60 assets) takes
/// precedence when available; the curated English catalogs below are the fallback. Unknown names
/// return an empty string so the UI never shows filler text.
/// </summary>
public static class StudioDescriptions
{
    private static readonly object OverrideSync = new();
    private static readonly Dictionary<string, string> OverrideProperties = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> OverrideTypes = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> OverrideConcepts = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> OverrideHeaders = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> ItemDescriptions = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> RealAssetFields = new(StringComparer.OrdinalIgnoreCase);
    private static bool _overridesLoaded;
    private static string? _overridesSource;

    /// <summary>Optional catalog written by <see cref="StudioDescriptionExtractor"/>; loaded once and used before the curated fallback.</summary>
    public static string DefaultOverridesPath
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("ONYXSTUDIO_DESCRIPTIONS");
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return Path.GetFullPath(configured.Trim().Trim('"'));
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OnyxStudio",
                "descriptions.json");
        }
    }

    public static string? OverridesSource
    {
        get
        {
            EnsureOverridesLoaded();
            return _overridesSource;
        }
    }

    private static readonly Dictionary<string, string> Properties = new(StringComparer.OrdinalIgnoreCase)
    {
        // Item asset fields
        ["DisplayName"] = "Name shown in the inventory and on the item card. This is display text, not a numeric value.",
        ["Description"] = "Flavour text shown on the item card. It does not change stats.",
        ["ShortDescription"] = "Compact description used in lists and tooltips. It does not change stats.",
        ["Rarity"] = "Item rarity (Common up to Mythic). Rarity controls the colour accent, shop value and some loot rules.",
        ["Tier"] = "Item tier I–VI. Tier gates progression, upgrade paths and some crafting rules.",
        ["ItemType"] = "Internal item class name (for example AthenaAssaultRifleItemDefinition). Changing it can break the item in game.",
        ["MinLevel"] = "Lowest account or battle-pass level that can use the item. -1 means no minimum.",
        ["MaxLevel"] = "Highest level that can use the item. -1 means no maximum.",
        ["HitNotifyDuration"] = "How long the hit marker stays on screen after a hit, in seconds.",
        ["FrontendPreviewScale"] = "Scale of the item in the lobby preview. 1.0 is the default size.",
        ["LowAmmoPercentage"] = "Fraction of the magazine (0–1) that triggers the low-ammo warning.",
        ["WeaponStatHandle"] = "Link to the weapon stat table: a DataTable reference plus a RowName. The row in AthenaRangedWeapons holds damage, fire rate and magazine values.",
        ["WeaponActorClass"] = "Class spawned when the weapon is equipped. Leave it unchanged unless you replace the weapon actor on purpose.",
        ["WeaponMeshOverride"] = "Optional mesh override for the weapon. Points to a static or skeletal mesh asset.",
        ["AmmoData"] = "Ammo type used by the weapon (for example AthenaAmmoDataRifles). It decides which ammo pool the weapon consumes.",
        ["PickupSkeletalMesh"] = "Mesh shown when the weapon lies on the ground as a pickup.",
        ["PrimaryFireAbility"] = "Gameplay ability used for the primary fire button.",
        ["ReloadAbility"] = "Gameplay ability used when reloading.",
        ["GameplayTags"] = "Gameplay tags that classify the item for damage, rarity and interaction rules (for example Weapon.Rarity.Legendary).",
        ["RowName"] = "Name of the row that this handle looks up inside the linked DataTable. It must match a row name in that table exactly.",
        ["RowStruct"] = "Struct type that describes the columns of this DataTable. Every row uses this layout.",
        ["ItemData"] = "Link to the item data table row (DataTable reference plus RowName). Used by generic item definitions.",
        ["MaxStackSize"] = "How many copies of the item fit in one inventory slot. 1 means it does not stack.",
        ["UseDuration"] = "How long one use takes, in seconds (for example eating a consumable). 0 means instant.",
        ["bIsConsumable"] = "True when using the item consumes one charge from the stack.",
        ["Category"] = "Item category name used by inventory sorting and some gameplay checks (for example Consumable, Ammo, Trap).",
        ["bIsDroppable"] = "True when the player can drop the item from the inventory.",
        ["PreviewRotationSpeed"] = "Rotation speed of the item preview, in turns per second at 1.0.",

        // Weapon stats (AthenaRangedWeapons)
        ["DmgPB"] = "Damage per pellet at close range. This is the base hit damage a player feels in a fight; higher values kill faster.",
        ["DmgMid"] = "Damage per pellet at medium range. Used when the target is between close and long range.",
        ["DmgLong"] = "Damage per pellet at long range. Keeps damage useful beyond medium distance.",
        ["DmgMaxRange"] = "Minimum damage per pellet at the maximum range before the shot no longer hits.",
        ["EnvDmgPB"] = "Damage per pellet against structures (walls, ramps, builds) at close range.",
        ["EnvDmgMid"] = "Structure damage per pellet at medium range.",
        ["EnvDmgLong"] = "Structure damage per pellet at long range.",
        ["EnvDmgMaxRange"] = "Minimum structure damage per pellet at maximum range.",
        ["ImpactDmgPB"] = "Impact damage per pellet against physics objects at close range (for example cars or props).",
        ["ImpactDmgMid"] = "Impact damage per pellet at medium range.",
        ["ImpactDmgLong"] = "Impact damage per pellet at long range.",
        ["ImpactDmgMaxRange"] = "Minimum impact damage per pellet at maximum range.",
        ["FiringRate"] = "Shots per second while the trigger is held. Higher values make the weapon fire faster.",
        ["BurstFiringRate"] = "Shots per second inside one burst. Only used by burst-fire weapons.",
        ["ROFScale"] = "Multiplier applied to the fire rate. 1.0 keeps the base value; 2.0 doubles it.",
        ["FiringRateDownsightsMultiplier"] = "Fire-rate multiplier while aiming down sights. 1.0 means aiming does not slow or speed up the weapon.",
        ["ClipSize"] = "Rounds in one magazine before a reload is needed.",
        ["ClipScale"] = "Multiplier applied to the magazine size. 1.0 keeps the base value.",
        ["InitialClips"] = "Magazines the player starts with when picking up the weapon.",
        ["ReloadTime"] = "Time to reload one magazine, in seconds. Higher values make the reload slower.",
        ["ReloadScale"] = "Multiplier applied to the reload time. 1.0 keeps the base value.",
        ["NumIndividualBulletsToReload"] = "Number of rounds loaded one by one during a reload (shotgun-style reloads). 0 loads the whole magazine at once.",
        ["CartridgePerFire"] = "Cartridges consumed per shot.",
        ["AmmoCostPerFire"] = "Ammo rounds removed from the reserve per shot.",
        ["MaxAmmoCostPerFire"] = "Upper limit of ammo rounds consumed in one shot (mostly for multi-pellet weapons).",
        ["MaxSpareAmmo"] = "Maximum reserve ammo the player can carry for this weapon.",
        ["BulletsPerCartridge"] = "Pellets fired per cartridge. Shotguns use several pellets per shot.",
        ["BulletsPerTracer"] = "How many bullets share one tracer visual.",
        ["Spread"] = "Hip-fire spread cone in degrees. 0 is perfectly accurate; larger values make shots scatter more.",
        ["SpreadDownsights"] = "Aim-down-sights spread cone in degrees. Smaller values make aiming more accurate.",
        ["MinChargeTime"] = "Shortest time a charge shot must be held, in seconds.",
        ["MaxChargeTime"] = "Longest time a charge shot can be held, in seconds.",
        ["BaseLevel"] = "Base level of the weapon for scaling and upgrade rules.",
        ["RangeVSEnemies"] = "Maximum melee reach against enemies, in centimetres.",
        ["SwingTime"] = "Time for one melee swing, in seconds.",
        ["DiceCritChance"] = "Chance for a critical hit as a fraction (0–1). 0.1 means 10 %.",
        ["DiceCritDamageMultiplier"] = "Damage multiplier on a critical hit. 2.0 doubles the damage.",
    };

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bool"] = "True or false value, for example bIsConsumable or bIsDroppable.",
        ["Boolean"] = "True or false value written as True or False.",
        ["Byte"] = "Unsigned 8-bit integer (0–255) or an enum stored in one byte.",
        ["Int"] = "Whole number in the range of a 32-bit signed integer (about ±2.1 billion).",
        ["Int8"] = "Whole number from -128 to 127.",
        ["Int16"] = "Whole number from -32,768 to 32,767.",
        ["Int32"] = "Whole number in the range of a 32-bit signed integer.",
        ["Int64"] = "Whole number with a 64-bit signed range.",
        ["UInt16"] = "Whole number from 0 to 65,535.",
        ["UInt32"] = "Whole number from 0 to about 4.29 billion.",
        ["UInt64"] = "Whole number with a 64-bit unsigned range.",
        ["Float"] = "Decimal number with about 7 digits of precision (for example 35.0 damage).",
        ["Double"] = "Decimal number with about 15 digits of precision.",
        ["Number"] = "Numeric value. Editable numbers are highlighted in the number accent colour.",
        ["Enum"] = "Named value from an enum, for example EFortRarity::Legendary. Needs the enum type name.",
        ["Name"] = "Interned text name stored in the asset name map. It is case-sensitive and not localised.",
        ["String"] = "Plain text string. It is stored as written and is not localised.",
        ["Text"] = "Localisable text value (FText). Base and None histories can be edited here.",
        ["Object"] = "Package index reference: positive = export (1-based), negative = import (-1 = first import), 0 = null.",
        ["SoftObject"] = "Soft reference to another asset by path; the asset is loaded only when needed.",
        ["SoftObjectPath"] = "Soft object or soft class path reference. Edit as /Game/Path/Asset.Asset[:SubObject] (legacy format is supported).",
        ["Struct"] = "Group of named fields. Open the row to edit fields or add a new field.",
        ["RawStruct"] = "Raw struct bytes, edited as hex text. Keep the byte layout and length expected for the struct type.",
        ["AssetObject"] = "Asset object path string (legacy AssetObjectProperty). Edit as a plain path.",
        ["Array"] = "Ordered list of values of one element type. Add, duplicate and delete elements in the tree.",
        ["Set"] = "Unordered list of unique values. Add, duplicate and delete elements in the tree.",
        ["Map"] = "Key → value pairs. Edit, add, duplicate and delete entries in the tree.",
        ["MapEntry"] = "One key/value pair of a map.",
        ["GameplayTagContainer"] = "List of gameplay tags, entered as a comma-separated list.",
        ["Delegate"] = "Reference to a bound function. Edit as object path/name text.",
        ["FieldPath"] = "Reference to a field by path. Edit as path text.",
        ["Row"] = "One DataTable row (struct). Its fields are the columns of the table.",
        ["Raw"] = "Raw export or unsupported property value. Kept unchanged on save and shown read-only.",
        ["MulticastDelegate"] = "List of bound functions. Edit as text (object paths/names).",
        ["StringTableEntry"] = "Text entry stored in a string table. Edit as TableId::Key text.",
    };

    private static readonly Dictionary<string, string> Concepts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["datatable"] = "A DataTable is a spreadsheet-style asset. Each row is one item, weapon or setting; each column is a field such as damage. Items link to a row through a DataTable reference and a RowName.",
        ["row"] = "A row is one record in a DataTable. For items it is usually one item ID, for example WID_Assault_Auto_Athena_R_Ore_T03.",
        ["column"] = "A column is one field shared by every row, for example DmgPB (damage). A new column is added to all rows at once.",
        ["rowname"] = "The RowName is the key an item uses to find its row. It must match the row name in the linked DataTable exactly.",
        ["itemlink"] = "An item links to a DataTable through a DataTableRowHandle struct with two fields: DataTable (the table asset) and RowName (the row inside that table).",
        ["package"] = "A package is one Unreal asset file. The package path (for example /Game/Athena/Items/AthenaItems) identifies it inside the game.",
        ["import"] = "Imports are objects that live in other packages and are referenced by this asset (classes, packages, other tables).",
        ["export"] = "Exports are the objects stored inside this asset file. A DataTable asset usually has one DataTableExport.",
        ["namemap"] = "The name map is the string table of the asset. Properties, types and row names refer to entries in it by index.",
        ["property"] = "A property is one named value on an export. Its type decides which editor is used (number, text, enum, struct, array, map).",
        ["struct"] = "A struct groups several named fields into one value, for example DataTableRowHandle with DataTable and RowName.",
        ["enum"] = "An enum is a fixed list of named values, for example EFortRarity::Legendary.",
        ["objectref"] = "An object reference is a package index pointing to another object in this asset or in an import.",
        ["softobject"] = "A soft object reference stores an asset path as text instead of loading the asset immediately.",
        ["json"] = "The JSON view shows the complete asset in UAssetAPI format. It is read-only in the view; export it, edit it and import it as a new copy.",
        ["header"] = "The package header stores file/engine versions, flags, counts and custom versions needed to read the asset.",
        ["customversions"] = "Custom versions record engine/game-specific layout changes (for example Fortnite main branch versions) used while reading the asset.",
        ["number"] = "Editable numbers are highlighted in the number accent colour and right-aligned in number fields. Read-only numbers stay grey.",
        ["staging"] = "Saves are written to a temporary folder, read back for verification and only then moved to the target. A failed write leaves existing output untouched.",
        ["raw"] = "Raw or unsupported values are shown read-only and kept byte-for-byte on save. Use UAssetGUI or JSON to change them.",
    };

    private static readonly Dictionary<string, string> HeaderLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Source asset"] = "The .uasset file that was loaded. It is never overwritten.",
        ["Source .uexp"] = "Companion payload file of a split asset. Both files must stay together.",
        ["Source .ubulk"] = "External bulk data sidecar of the asset. It is preserved unchanged when the asset is saved.",
        ["Source .uptnl"] = "Optional external bulk data sidecar of the asset. It is preserved unchanged when the asset is saved.",
        ["Asset bytes"] = "Size of the loaded .uasset header file in bytes.",
        [".uexp bytes"] = "Size of the companion .uexp payload in bytes; 0 for single-file assets.",
        ["SHA-256"] = "Fingerprint of the loaded source file. Use it to confirm the source stayed unchanged.",
        ["Requested engine"] = "Engine version chosen in the UI before opening the file. Auto lets UAssetAPI detect it.",
        ["Detected engine"] = "Engine version UAssetAPI detected for this package.",
        ["Mappings"] = "Optional .usmap file used for unversioned assets. Reading only; Onyx Studio never patches mappings.",
        ["Legacy file version"] = "Unreal package file version (for example -7 for UE 4.26).",
        ["Licensee UE version"] = "Licensee engine version stored in the package header.",
        ["Is unversioned"] = "True when the package relies on .usmap mappings instead of embedded property tags.",
        ["Object version UE4"] = "UE4 object version number that controls the binary layout.",
        ["Object version UE5"] = "UE5 object version number (0 for UE4 packages).",
        ["Has unversioned properties"] = "True when properties are serialized without type tags and need mappings to read.",
        ["Package flags"] = "Bit flags describing the package (for example cooked or filter-editor-only).",
        ["Package GUID"] = "Unique package identifier stored in the header.",
        ["Package source"] = "Source marker stored in the package header.",
        ["Folder / package name"] = "Folder/package path recorded in the package header.",
        ["Appended null bytes"] = "Trailing null bytes in the file, kept unchanged on save.",
        ["Name map entries"] = "Number of names in the name map.",
        ["Imports"] = "Number of imported objects referenced by this asset.",
        ["Exports"] = "Number of objects stored in this asset.",
        ["Soft object paths"] = "Number of soft object paths stored in the package.",
        ["Custom version count"] = "Number of custom engine/game version entries in the header.",
        ["File"] = "File facts: path, size, hash and chosen engine version.",
        ["Package"] = "Package header fields read from the .uasset file.",
        ["Counts"] = "Counts of names, imports, exports and optional package tables.",
        ["Custom versions"] = "Engine and game version entries used to read version-specific data.",
        ["Info"] = "Free-form note stored in the package summary. It does not affect gameplay.",
        ["Searchable names"] = "Number of extra searchable name entries stored in the package summary.",
        ["Thumbnails"] = "Number of thumbnail references stored in the package summary.",
        ["Gatherable text"] = "Number of localisation text entries stored in the package summary.",
    };

    public static IReadOnlyCollection<string> KnownPropertyNames
    {
        get
        {
            EnsureOverridesLoaded();
            return Properties.Keys.Concat(OverrideProperties.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public static IReadOnlyCollection<string> KnownTypeNames => Types.Keys;

    public static IReadOnlyCollection<string> KnownConceptNames => Concepts.Keys;

    public static string PropertyDescription(string? rawName)
    {
        EnsureOverridesLoaded();
        return Lookup(OverrideProperties, rawName) is { Length: > 0 } real ? real : Lookup(Properties, rawName);
    }

    public static string TypeDescription(string? typeOrKind)
    {
        EnsureOverridesLoaded();
        var cleaned = (typeOrKind ?? string.Empty).Trim();
        if (cleaned.EndsWith("Property", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^"Property".Length];
        }

        if (cleaned.StartsWith("Struct · ", StringComparison.OrdinalIgnoreCase))
        {
            return OverrideTypes.TryGetValue("Struct", out var structNote) ? structNote : Types["Struct"];
        }

        if (cleaned.StartsWith("Row · ", StringComparison.OrdinalIgnoreCase))
        {
            return OverrideTypes.TryGetValue("Row", out var rowNote) ? rowNote : Types["Row"];
        }

        if (cleaned.StartsWith("Map · ", StringComparison.OrdinalIgnoreCase))
        {
            return OverrideTypes.TryGetValue("Map", out var mapNote) ? mapNote : Types["Map"];
        }

        if (cleaned.StartsWith("Array · ", StringComparison.OrdinalIgnoreCase))
        {
            return OverrideTypes.TryGetValue("Array", out var arrayNote) ? arrayNote : Types["Array"];
        }

        if (cleaned.StartsWith("Set · ", StringComparison.OrdinalIgnoreCase))
        {
            return OverrideTypes.TryGetValue("Set", out var setNote) ? setNote : Types["Set"];
        }

        return Lookup(OverrideTypes, cleaned) is { Length: > 0 } real ? real : Lookup(Types, cleaned);
    }

    public static string ConceptDescription(string? key)
    {
        EnsureOverridesLoaded();
        return Lookup(OverrideConcepts, key) is { Length: > 0 } real ? real : Lookup(Concepts, key);
    }

    public static string HeaderDescription(string? label)
    {
        EnsureOverridesLoaded();
        return Lookup(OverrideHeaders, label) is { Length: > 0 } real ? real : Lookup(HeaderLabels, label);
    }

    public static string DatatableFieldDescription(string? fieldName) => PropertyDescription(fieldName);

    /// <summary>Description text read from a real item asset (Description, ShortDescription or DisplayName).</summary>
    public static string ItemDescription(string? itemId)
    {
        EnsureOverridesLoaded();
        return !string.IsNullOrWhiteSpace(itemId) && ItemDescriptions.TryGetValue(itemId.Trim(), out var value) ? value : string.Empty;
    }

    /// <summary>Registers a description text read from a scanned real asset for this session.</summary>
    public static void RegisterItemDescription(string? itemId, string? description)
    {
        if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(description))
        {
            return;
        }

        EnsureOverridesLoaded();
        lock (OverrideSync)
        {
            ItemDescriptions[itemId.Trim()] = description.Trim();
        }
    }

    /// <summary>True when the field name was seen in a real asset or is part of the curated catalog.</summary>
    public static bool IsKnownField(string? fieldName)
    {
        EnsureOverridesLoaded();
        return !string.IsNullOrWhiteSpace(fieldName) &&
               (RealAssetFields.Contains(fieldName.Trim()) || Properties.ContainsKey(fieldName.Trim()) || OverrideProperties.ContainsKey(fieldName.Trim()));
    }

    /// <summary>Reloads the optional real-asset catalog. A missing file clears overrides and keeps the curated fallback.</summary>
    public static void ReloadOverrides(string? path = null)
    {
        lock (OverrideSync)
        {
            ClearOverrideDictionaries();
            _overridesLoaded = true;
            _overridesSource = null;
            var full = string.IsNullOrWhiteSpace(path) ? DefaultOverridesPath : Path.GetFullPath(path.Trim().Trim('"'));
            if (!File.Exists(full))
            {
                return;
            }

            try
            {
                ApplyOverridesJsonLocked(File.ReadAllText(full));
                _overridesSource = full;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
            {
                ClearOverrideDictionaries();
                _overridesSource = null;
            }
        }
    }

    /// <summary>Applies a catalog JSON string (same shape as descriptions.json) and replaces the current overrides.</summary>
    public static void ApplyOverridesJson(string json)
    {
        lock (OverrideSync)
        {
            ClearOverrideDictionaries();
            _overridesLoaded = true;
            _overridesSource = null;
            ApplyOverridesJsonLocked(json);
        }
    }

    public static void ClearOverrides()
    {
        lock (OverrideSync)
        {
            ClearOverrideDictionaries();
            _overridesLoaded = true;
            _overridesSource = null;
        }
    }

    private static void ApplyOverridesJsonLocked(string json)
    {
        var catalog = JsonSerializer.Deserialize<DescriptionCatalog>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        });
        if (catalog is null)
        {
            return;
        }

        CopyInto(catalog.Properties, OverrideProperties);
        CopyInto(catalog.Types, OverrideTypes);
        CopyInto(catalog.Concepts, OverrideConcepts);
        CopyInto(catalog.Headers, OverrideHeaders);
        CopyInto(catalog.Items, ItemDescriptions);
        if (catalog.Fields is not null)
        {
            foreach (var field in catalog.Fields.Where(field => !string.IsNullOrWhiteSpace(field)))
            {
                RealAssetFields.Add(field.Trim());
            }
        }
    }

    private static void CopyInto(Dictionary<string, string>? source, Dictionary<string, string> target)
    {
        if (source is null)
        {
            return;
        }

        foreach (var pair in source)
        {
            if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
            {
                target[pair.Key.Trim()] = pair.Value.Trim();
            }
        }
    }

    private static void ClearOverrideDictionaries()
    {
        OverrideProperties.Clear();
        OverrideTypes.Clear();
        OverrideConcepts.Clear();
        OverrideHeaders.Clear();
        ItemDescriptions.Clear();
        RealAssetFields.Clear();
    }

    private static void EnsureOverridesLoaded()
    {
        if (_overridesLoaded)
        {
            return;
        }

        ReloadOverrides();
    }

    private static string Lookup(Dictionary<string, string> map, string? key) =>
        !string.IsNullOrWhiteSpace(key) && map.TryGetValue(key.Trim(), out var value) ? value : string.Empty;

    private sealed class DescriptionCatalog
    {
        public Dictionary<string, string>? Properties { get; set; }
        public Dictionary<string, string>? Types { get; set; }
        public Dictionary<string, string>? Concepts { get; set; }
        public Dictionary<string, string>? Headers { get; set; }
        public Dictionary<string, string>? Items { get; set; }
        public List<string>? Fields { get; set; }
    }
}
