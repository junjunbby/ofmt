using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public sealed record DataTableColumnTemplate(string Name, string Kind, string? Value = null, string? StructType = null);

public sealed record DataTableSchemaTemplate(string RowStruct, IReadOnlyList<DataTableColumnTemplate> Columns);

/// <summary>
/// Sensible standard schemas for new DataTables. Weapons get the ranged weapon stat columns used
/// by the Item Studio (FortRangedWeaponStats); other items get the generic FortItemRow columns.
/// Values are safe starting defaults and can be edited afterwards in the workbench or UAssetGUI.
/// </summary>
public static class DataTableSchemas
{
    public const string ItemRowStruct = "FortItemRow";
    public const string WeaponRowStruct = "FortRangedWeaponStats";

    public static DataTableSchemaTemplate Item { get; } = new(
        ItemRowStruct,
        [
            new("MaxStackSize", "Int", "1"),
            new("UseDuration", "Float", "0"),
            new("bIsConsumable", "Bool", "false"),
            new("Category", "Name", "Item"),
            new("Description", "String", ""),
        ]);

    public static DataTableSchemaTemplate Weapon { get; } = new(
        WeaponRowStruct,
        [
            new("DmgPB", "Float", "25"),
            new("DmgMid", "Float", "24"),
            new("DmgLong", "Float", "22"),
            new("DmgMaxRange", "Float", "20"),
            new("FiringRate", "Float", "5.5"),
            new("ClipSize", "Int", "30"),
            new("ReloadTime", "Float", "2.2"),
            new("MaxSpareAmmo", "Int", "150"),
            new("Spread", "Float", "2"),
            new("SpreadDownsights", "Float", "1"),
            new("CartridgePerFire", "Int", "1"),
            new("BulletsPerCartridge", "Int", "1"),
            new("Durability", "Float", "150"),
        ]);

    public static DataTableSchemaTemplate? ForRowStruct(string? rowStruct) =>
        (rowStruct ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "fortrangedweaponstats" or "fortweaponrangedstats" or "weapon" => Weapon,
            "fortitemrow" or "item" => Item,
            _ => null,
        };

    public static DataTableSchemaTemplate ForItem(ItemKind kind) =>
        kind == ItemKind.Weapon ? Weapon : Item;

    public static string DefaultRowStruct(ItemKind kind) =>
        kind == ItemKind.Weapon ? WeaponRowStruct : ItemRowStruct;

    public static string DefaultTableName(string itemId, ItemKind kind)
    {
        var stem = string.IsNullOrWhiteSpace(itemId) ? "NewItem" : itemId.Trim();
        return kind == ItemKind.Weapon ? $"{stem}_Stats" : $"{stem}_Data";
    }

    public static string DefaultRowName(string itemId) =>
        string.IsNullOrWhiteSpace(itemId) ? "New_Row" : itemId.Trim();

    public static string DefaultHandleName(ItemKind kind) =>
        kind == ItemKind.Weapon ? "WeaponStatHandle" : "ItemData";
}
