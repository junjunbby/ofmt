using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

public sealed record ItemInventorySummary(
    int Total,
    int Visible,
    int Supported,
    int Unsupported,
    int WithModel,
    int WithIcon,
    IReadOnlyList<string> Rarities,
    IReadOnlyList<ItemKind> Kinds,
    int Gameplay,
    int Cosmetics);

public static class ItemInventory
{
    public static IReadOnlyList<WeaponRecord> Filter(
        IEnumerable<WeaponRecord> items,
        ItemInventoryFilter? filter = null)
    {
        filter ??= new ItemInventoryFilter();
        var tokens = (filter.Search ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var rarity = NormalizeRarity(filter.Rarity);

        return items.Where(item =>
        {
            if (filter.Kind.HasValue && item.ItemKind != filter.Kind.Value)
            {
                return false;
            }

            if (filter.Focus.HasValue && item.Focus != filter.Focus.Value)
            {
                return false;
            }

            if (filter.OnlySupported && !item.Supported)
            {
                return false;
            }

            if (filter.OnlyWithModel && string.IsNullOrWhiteSpace(item.ModelPath))
            {
                return false;
            }

            if (filter.OnlyWithLinkedData && !item.HasLinkedStats)
            {
                return false;
            }

            if (rarity is not null &&
                !string.Equals(NormalizeRarity(item.RarityText), rarity, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (tokens.Length == 0)
            {
                return true;
            }

            var haystack = item.SearchText;
            return tokens.All(token => haystack.Contains(token, StringComparison.OrdinalIgnoreCase));
        }).ToList();
    }

    public static ItemInventorySummary Summarize(IEnumerable<WeaponRecord> items, int visible)
    {
        var list = items as IReadOnlyList<WeaponRecord> ?? items.ToList();
        return new ItemInventorySummary(
            list.Count,
            visible,
            list.Count(item => item.Supported),
            list.Count(item => !item.Supported),
            list.Count(item => !string.IsNullOrWhiteSpace(item.ModelPath)),
            list.Count(item => !string.IsNullOrWhiteSpace(item.IconPath)),
            list.Select(item => item.RarityText)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            list.Select(item => item.ItemKind)
                .Distinct()
                .OrderBy(value => value)
                .ToList(),
            list.Count(item => item.IsGameplayItem),
            list.Count(item => item.IsCosmeticItem));
    }

    private static string? NormalizeRarity(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var separator = trimmed.LastIndexOf("::", StringComparison.Ordinal);
        return separator >= 0 ? trimmed[(separator + 2)..] : trimmed;
    }
}

public static class ItemViewportPayloadBuilder
{
    public static ItemViewportPayload Build(WeaponRecord item)
    {
        var stats = new List<ItemCardStat>();
        if (item.ItemKind == ItemKind.Weapon)
        {
            stats.Add(new ItemCardStat("Rarity", item.RarityText));
            stats.Add(new ItemCardStat("Damage", item.DamageText));
            stats.Add(new ItemCardStat("Fire rate", item.FireRateText));
            stats.Add(new ItemCardStat("Magazine", item.MagazineText));
            stats.Add(new ItemCardStat("Reload", item.ReloadText == "—" ? "—" : $"{item.ReloadText} s"));
            stats.Add(new ItemCardStat("DPS (calc.)", item.Stats.CalculatedDps?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "—"));
            stats.Add(new ItemCardStat("Ammo", item.AmmoText));
            stats.Add(new ItemCardStat("Row", item.StatRowText));
        }
        else
        {
            stats.Add(new ItemCardStat("Type", item.KindLine));
            stats.Add(new ItemCardStat("Rarity", item.RarityText));
            stats.Add(new ItemCardStat("Class", item.ClassName));
            AddGameplayStats(item, stats);
            stats.Add(new ItemCardStat("Data row", item.HasLinkedStats ? $"{item.StatTableName} · {item.StatRowName}" : "not linked"));
        }

        var hasModel = !string.IsNullOrWhiteSpace(item.ModelPath) && File.Exists(item.ModelPath);
        var hasIcon = !string.IsNullOrWhiteSpace(item.IconPath) && File.Exists(item.IconPath);
        var stem = item.Id;
        var hint = hasModel
            ? $"Model: {Path.GetFileName(item.ModelPath)}"
            : !string.IsNullOrWhiteSpace(item.PreviewNote)
                ? item.PreviewNote!
                : $"No 3D model resolved for {stem}. Export the mesh with FModel/Blender or place {stem}.obj, {stem}.fbx, {stem}.glb or {stem}.gltf next to the asset, or add {stem}.preview.json.";

        if (!item.Supported && !string.IsNullOrWhiteSpace(item.SupportNote))
        {
            hint = $"{item.SupportNote} {hint}";
        }

        var ammoType = item.IsWeapon
            ? (item.AmmoText == "—" ? string.Empty : item.AmmoText)
            : FirstPropertyValue(item, "AmmoType", "AmmoData", "Ammo", "AmmoName", "AmmoClass");
        ammoType = ShortenReference(ammoType);
        var description = CleanCardText(FirstPropertyValue(item, "Description", "ItemDescription", "LongDescription", "ShortDescription"));

        return new ItemViewportPayload(
            item.Id,
            item.DisplayName,
            item.ItemKind.ToString(),
            item.ItemKindLabel,
            item.Rarity ?? string.Empty,
            item.RarityText,
            item.ClassName,
            item.Supported,
            item.SupportNote,
            hasModel ? Path.GetFullPath(item.ModelPath!) : null,
            hasModel ? (item.ModelFormat ?? Path.GetExtension(item.ModelPath!).TrimStart('.').ToLowerInvariant()) : null,
            hasIcon ? Path.GetFullPath(item.IconPath!) : null,
            hasModel,
            hasIcon,
            1.0,
            $"{item.Id} · {item.FileName}",
            stats,
            item.Tags,
            hint)
        {
            Description = description,
            AmmoType = ammoType,
            RarityColor = item.RarityColor,
            Focus = item.Focus.ToString(),
            FocusLabel = item.FocusLabel,
        };
    }

    private static void AddGameplayStats(WeaponRecord item, List<ItemCardStat> stats)
    {
        var stack = FirstPropertyValue(item, "MaxStackSize");
        if (!string.IsNullOrWhiteSpace(stack))
        {
            stats.Add(new ItemCardStat("Max stack", stack));
        }

        var duration = FirstPropertyValue(item, "UseDuration");
        if (!string.IsNullOrWhiteSpace(duration))
        {
            stats.Add(new ItemCardStat("Use time", duration == "0" ? "instant" : $"{duration} s"));
        }

        var category = FirstPropertyValue(item, "Category");
        if (!string.IsNullOrWhiteSpace(category))
        {
            stats.Add(new ItemCardStat("Category", category));
        }

        var consumable = FirstPropertyValue(item, "bIsConsumable");
        if (!string.IsNullOrWhiteSpace(consumable))
        {
            stats.Add(new ItemCardStat("Consumable", consumable));
        }
    }

    private static string FirstPropertyValue(WeaponRecord item, params string[] names)
    {
        foreach (var name in names)
        {
            var matches = item.Properties
                .Where(property =>
                    property.RawName.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(property.RawValue))
                .ToList();
            // Effective gameplay stats come from the linked DataTable row; prefer its value over the asset copy.
            var match = matches.FirstOrDefault(property => property.AssetRole == WeaponRoles.Stats) ?? matches.FirstOrDefault();
            if (match is null)
            {
                continue;
            }

            var value = string.IsNullOrWhiteSpace(match.DisplayValue) ? match.RawValue : match.DisplayValue;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return string.Empty;
    }

    private static string CleanCardText(string value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.StartsWith("[localized", StringComparison.OrdinalIgnoreCase) ||
            (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.IndexOf(']') == trimmed.Length - 1))
        {
            return string.Empty;
        }

        return trimmed.Length <= 220 ? trimmed : trimmed[..217] + "…";
    }

    private static string ShortenReference(string value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed == "—")
        {
            return string.Empty;
        }

        var dot = trimmed.LastIndexOf('.');
        if (dot >= 0 && dot + 1 < trimmed.Length)
        {
            trimmed = trimmed[(dot + 1)..];
        }

        var slash = trimmed.LastIndexOf('/');
        return slash >= 0 && slash + 1 < trimmed.Length ? trimmed[(slash + 1)..] : trimmed;
    }
}
