using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public sealed record ItemClassification(ItemKind Kind, bool Supported, string? SupportNote);

/// <summary>
/// Single classifier for all scanned items. Weapons stay weapons, other item definitions
/// are mapped to their kind, and assets that cannot be handled are marked unsupported
/// instead of being silently hidden or guessed.
/// </summary>
public static class ItemClassifier
{
    private static readonly string[] ItemPrefixes =
    [
        "WID_", "CID_", "EID_", "BID_", "Pickaxe_", "Glider_", "Backpack_", "Dance_", "Emote_",
        "Character_", "Cosmetic_", "Item_", "AthenaPickaxe", "AthenaGlider", "AthenaBackpack",
        "AthenaDance", "AthenaEmote", "AthenaCharacter", "AthenaItem_", "AthenaCosmetic_",
        "Ammo_", "Consumable_", "Trap_", "Utility_", "Gadget_",
        "AthenaAmmo", "AthenaConsumable", "AthenaTrap", "AthenaUtility", "AthenaGadget",
    ];

    public static bool IsItemCandidateName(string pathOrStem)
    {
        var fileName = Path.GetFileName(pathOrStem);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.Length == 0)
        {
            return false;
        }

        if (ItemPrefixes.Any(prefix => stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return fileName.Contains("ItemDefinition", StringComparison.OrdinalIgnoreCase) ||
               fileName.Contains("WeaponDefinition", StringComparison.OrdinalIgnoreCase) ||
               fileName.Contains("WeaponItemDefinition", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsKnownGenericItemClass(string cls) =>
        cls.Equals("FortItemDefinition", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("AthenaItemDefinition", StringComparison.OrdinalIgnoreCase);

    private static bool LooksLikeItemClass(string cls) =>
        cls.Contains("ItemDefinition", StringComparison.OrdinalIgnoreCase) ||
        cls.EndsWith("Item", StringComparison.OrdinalIgnoreCase) ||
        cls.EndsWith("Definition", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whitelist of item class families Onyx Studio can edit. A class containing generic words like
    /// "ItemDefinition" is not enough: unknown subclasses stay read-only instead of being guessed.
    /// </summary>
    private static bool LooksLikeKnownItemClass(string cls)
    {
        if (string.IsNullOrWhiteSpace(cls))
        {
            return false;
        }

        return cls.Contains("Weapon", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Pickaxe", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Glider", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Backpack", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("BackBling", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Dance", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Emote", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Character", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Hero", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Cosmetic", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("VictoryPose", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("LoadingScreen", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("MusicPack", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Contrail", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Spray", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Toy", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Banner", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Ammo", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Consumable", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Healing", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Trap", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Utility", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("Gadget", StringComparison.OrdinalIgnoreCase) ||
               cls.Contains("BuildingItem", StringComparison.OrdinalIgnoreCase) ||
               IsKnownGenericItemClass(cls);
    }

    public static ItemClassification Classify(
        string stem,
        string className,
        IEnumerable<string>? propertyNames = null,
        bool hasDataTableRowHandle = false)
    {
        var cls = className ?? string.Empty;
        var name = stem ?? string.Empty;
        var properties = propertyNames?.ToList() ?? [];

        if (cls.Contains("Unsupported", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(
                ItemKind.Unsupported,
                false,
                $"Class '{cls}' is marked unsupported by this build or by Onyx Studio.");
        }

        // An item-looking name or item-like class must not turn an unknown class (for example a
        // renamed FortMysteryDefinition or FortMysteryItemDefinition) into a supported item type.
        if (!string.IsNullOrWhiteSpace(cls) &&
            (IsItemCandidateName(name) || LooksLikeItemClass(cls)) &&
            !LooksLikeKnownItemClass(cls))
        {
            return new ItemClassification(
                ItemKind.Unsupported,
                false,
                $"Class '{cls}' is not a recognised item definition in Onyx Studio. " +
                "The asset is listed for inspection, but editing, replacing and building are disabled.");
        }

        if ((cls.Contains("Weapon", StringComparison.OrdinalIgnoreCase) &&
             (cls.Contains("ItemDefinition", StringComparison.OrdinalIgnoreCase) ||
              cls.Contains("WeaponDefinition", StringComparison.OrdinalIgnoreCase))) ||
            name.StartsWith("WID_", StringComparison.OrdinalIgnoreCase) ||
            properties.Any(property => property.Equals("WeaponStatHandle", StringComparison.Ordinal)))
        {
            return new ItemClassification(ItemKind.Weapon, true, null);
        }

        // Gameplay items: ammo, consumables, traps and utility share the full workflow with weapons.
        if (cls.Contains("Ammo", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Ammo_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaAmmo", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Ammo, true, null);
        }

        if (cls.Contains("Consumable", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Healing", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Consumable_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaConsumable", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Consumable, true, null);
        }

        if (cls.Contains("Trap", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Trap_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaTrap", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Trap, true, null);
        }

        if (cls.Contains("Utility", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Gadget", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("BuildingItem", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Utility_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Gadget_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaUtility", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaGadget", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Utility, true, null);
        }

        if (cls.Contains("Pickaxe", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaPickaxe", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Pickaxe_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Pickaxe, true, null);
        }

        if (cls.Contains("Glider", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaGlider", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Glider_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Glider, true, null);
        }

        if (cls.Contains("Backpack", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("BackBling", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaBackpack", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Backpack_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("BID_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.BackBling, true, null);
        }

        if (cls.Contains("Dance", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaDance", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Dance_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Dance, true, null);
        }

        if (cls.Contains("Emote", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaEmote", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Emote_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("EID_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Emote, true, null);
        }

        if (cls.Contains("Character", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Hero", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaCharacter", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Character_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("CID_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Character, true, null);
        }

        if (cls.Contains("Cosmetic", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("VictoryPose", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("LoadingScreen", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("MusicPack", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Contrail", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Spray", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Toy", StringComparison.OrdinalIgnoreCase) ||
            cls.Contains("Banner", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AthenaCosmetic", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Cosmetic_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Cosmetic, true, null);
        }

        if (IsKnownGenericItemClass(cls) ||
            cls.EndsWith("Item", StringComparison.OrdinalIgnoreCase) ||
            hasDataTableRowHandle ||
            name.StartsWith("AthenaItem_", StringComparison.OrdinalIgnoreCase))
        {
            return new ItemClassification(ItemKind.Item, true, null);
        }

        if (IsItemCandidateName(name))
        {
            return new ItemClassification(
                ItemKind.Unsupported,
                false,
                $"Class '{cls}' is not a recognised item definition in Onyx Studio. " +
                "The asset is listed for inspection, but editing, replacing and building are disabled.");
        }

        return new ItemClassification(
            ItemKind.Unknown,
            false,
            $"Class '{cls}' is not an item definition known to Onyx Studio.");
    }
}
