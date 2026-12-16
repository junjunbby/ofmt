namespace OnyxStudio.Weapons.Models;

public enum ItemKind
{
    Unknown = 0,
    Weapon = 1,
    Pickaxe = 2,
    Glider = 3,
    BackBling = 4,
    Dance = 5,
    Emote = 6,
    Character = 7,
    Cosmetic = 8,
    Item = 9,
    Unsupported = 10,
    Ammo = 11,
    Consumable = 12,
    Trap = 13,
    Utility = 14,
}

/// <summary>Scope split agreed for Phase 5: weapons/gameplay items are the full-focus workflow, cosmetics stay readable.</summary>
public enum ItemFocus
{
    Gameplay = 0,
    Cosmetic = 1,
    Other = 2,
}

public static class ItemFocusLabels
{
    public const string AllOption = "All items";

    public static IReadOnlyList<string> FilterOptions { get; } =
        [AllOption, ItemFocus.Gameplay.Label(), ItemFocus.Cosmetic.Label()];

    public static ItemFocus FocusFor(ItemKind kind) => kind switch
    {
        ItemKind.Weapon or ItemKind.Ammo or ItemKind.Consumable or ItemKind.Trap or ItemKind.Utility or ItemKind.Item => ItemFocus.Gameplay,
        ItemKind.Pickaxe or ItemKind.Glider or ItemKind.BackBling or ItemKind.Dance or ItemKind.Emote or ItemKind.Character or ItemKind.Cosmetic => ItemFocus.Cosmetic,
        _ => ItemFocus.Other,
    };

    public static string Label(this ItemFocus focus) => focus switch
    {
        ItemFocus.Gameplay => "Weapons & gameplay",
        ItemFocus.Cosmetic => "Cosmetics (readable)",
        _ => "Other",
    };

    public static string LabelFor(ItemFocus? focus) => focus is null ? AllOption : focus.Value.Label();

    public static ItemFocus? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant() switch
        {
            "gameplay" or "weapons&gameplay" or "weaponsgameplay" or "weaponsandgameplay" or "gaming" => ItemFocus.Gameplay,
            "cosmetic" or "cosmetics" or "cosmetics(readable)" or "kosmetik" => ItemFocus.Cosmetic,
            "other" or "unsupported" => ItemFocus.Other,
            "all" or "allitems" or "any" => null,
            _ => null,
        };
    }

    /// <summary>Maps a UI filter label (including "All items") to a focus value; null means no focus limit.</summary>
    public static ItemFocus? ParseFilter(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Trim().Equals(AllOption, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Parse(value);
    }
}

/// <summary>In-game style rarity accent colours used by the item card and UI badges.</summary>
public static class ItemRarityPalette
{
    public static string ColorFor(string? rarity)
    {
        var value = (rarity ?? string.Empty).Trim();
        var separator = value.LastIndexOf("::", StringComparison.Ordinal);
        if (separator >= 0)
        {
            value = value[(separator + 2)..];
        }

        return value.ToLowerInvariant() switch
        {
            "common" => "#9aa4b2",
            "uncommon" => "#4fc15d",
            "rare" => "#3d8bff",
            "epic" => "#b05cff",
            "legendary" => "#ff9f1c",
            "mythic" => "#f5d04c",
            "exotic" => "#22d3c5",
            "transcendent" => "#ff6b6b",
            _ => "#8a98aa",
        };
    }
}

public static class ItemKindLabels
{
    /// <summary>Kind filter order shown by the Item Studio; labels come from <see cref="Label"/>.</summary>
    public static IReadOnlyList<ItemKind> FilterKinds { get; } =
    [
        ItemKind.Weapon, ItemKind.Pickaxe, ItemKind.Glider, ItemKind.BackBling, ItemKind.Dance, ItemKind.Emote,
        ItemKind.Character, ItemKind.Cosmetic, ItemKind.Item, ItemKind.Ammo, ItemKind.Consumable, ItemKind.Trap,
        ItemKind.Utility, ItemKind.Unsupported,
    ];

    public static string Label(this ItemKind kind) => kind switch
    {
        ItemKind.Weapon => "Weapon",
        ItemKind.Pickaxe => "Pickaxe",
        ItemKind.Glider => "Glider",
        ItemKind.BackBling => "Back Bling",
        ItemKind.Dance => "Dance",
        ItemKind.Emote => "Emote",
        ItemKind.Character => "Character / Skin",
        ItemKind.Cosmetic => "Cosmetic",
        ItemKind.Item => "Item",
        ItemKind.Ammo => "Ammo",
        ItemKind.Consumable => "Consumable",
        ItemKind.Trap => "Trap",
        ItemKind.Utility => "Utility",
        ItemKind.Unsupported => "Unsupported",
        _ => "Unknown",
    };

    public static ItemKind Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ItemKind.Unknown;
        }

        return value.Trim().Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant() switch
        {
            "weapon" or "weapons" or "wid" => ItemKind.Weapon,
            "pickaxe" or "pickaxes" or "harvestingtool" => ItemKind.Pickaxe,
            "glider" or "gliders" => ItemKind.Glider,
            "backbling" or "backblings" or "backpack" or "backaccessory" => ItemKind.BackBling,
            "dance" or "dances" or "emotedance" => ItemKind.Dance,
            "emote" or "emotes" => ItemKind.Emote,
            "character" or "characters" or "character/skin" or "skin" or "skins" or "hero" => ItemKind.Character,
            "cosmetic" or "cosmetics" => ItemKind.Cosmetic,
            "item" or "items" or "generic" => ItemKind.Item,
            "ammo" or "ammunition" or "ammoitem" => ItemKind.Ammo,
            "consumable" or "consumables" or "verbrauchsgut" or "verbrauchsgüter" or "healing" => ItemKind.Consumable,
            "trap" or "traps" or "falle" or "fallen" => ItemKind.Trap,
            "utility" or "utilities" or "gadget" or "gadgets" or "toolitem" => ItemKind.Utility,
            "unsupported" => ItemKind.Unsupported,
            _ => ItemKind.Unknown,
        };
    }
}

/// <summary>
/// Options for <see cref="Services.WeaponAssetReader.Scan(string, ItemScanOptions?, IProgress{ItemScanProgress}?, CancellationToken)"/>.
/// The index cache is keyed by asset path, timestamps and sizes; it never stores game data from another machine.
/// </summary>
public sealed record ItemScanOptions
{
    public bool UseCache { get; init; } = true;

    public string? CacheDirectory { get; init; }

    public int MaxDegreeOfParallelism { get; init; } = Math.Max(2, Environment.ProcessorCount);

    public bool ForceRefresh { get; init; }

    /// <summary>
    /// Single-file scans can look for the linked DataTable in the asset folder, nearby DataTables folders
    /// or a parent folder. Legacy weapons scans keep this off; the Item Studio and items CLI enable it.
    /// </summary>
    public bool ResolveNearbyDataTables { get; init; }
}

public sealed record ItemScanProgress(int Completed, int Total, string CurrentFile)
{
    public double Fraction => Total <= 0 ? 0 : Math.Clamp((double)Completed / Total, 0, 1);
}

public sealed record ItemInventoryFilter
{
    public string? Search { get; init; }

    public ItemKind? Kind { get; init; }

    public ItemFocus? Focus { get; init; }

    public string? Rarity { get; init; }

    public bool OnlyWithLinkedData { get; init; }

    public bool OnlySupported { get; init; }

    public bool OnlyWithModel { get; init; }
}

public sealed record ItemCardStat(string Label, string Value);

/// <summary>
/// Data contract between the item studio and the 3D viewport. It contains no fake geometry:
/// if no model exists, HasModel is false and Hint explains what the user has to provide.
/// </summary>
public sealed record ItemViewportPayload(
    string Id,
    string DisplayName,
    string Kind,
    string KindLabel,
    string Rarity,
    string RarityText,
    string ClassName,
    bool Supported,
    string? SupportNote,
    string? ModelPath,
    string? ModelFormat,
    string? IconPath,
    bool HasModel,
    bool HasIcon,
    double Scale,
    string Subtitle,
    IReadOnlyList<ItemCardStat> CardStats,
    IReadOnlyList<string> Tags,
    string Hint)
{
    public string ViewportName => $"{DisplayName}  ·  {KindLabel}  ·  {RarityText}";

    /// <summary>Item description shown on the in-game style card (from the asset or DataTable row).</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Ammo type shown on the card, for example AthenaAmmoDataRifles.</summary>
    public string AmmoType { get; init; } = string.Empty;

    /// <summary>Rarity accent colour used by the card frame and rarity label.</summary>
    public string RarityColor { get; init; } = "#8a98aa";

    /// <summary>Gameplay or Cosmetic focus of this item.</summary>
    public string Focus { get; init; } = string.Empty;

    public string FocusLabel { get; init; } = string.Empty;
}
