using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public static class WeaponQuery
{
    public static IReadOnlyList<WeaponRecord> Filter(
        IEnumerable<WeaponRecord> weapons,
        string? search,
        string? rarity = null,
        string? ammo = null,
        bool onlyWithStats = false)
    {
        var tokens = (search ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var rarityFilter = NormalizeFilter(rarity);
        var ammoFilter = NormalizeFilter(ammo);

        return weapons.Where(weapon =>
        {
            if (onlyWithStats && !weapon.HasLinkedStats)
            {
                return false;
            }

            if (rarityFilter is not null && !string.Equals(NormalizeFilter(weapon.RarityText), rarityFilter, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (ammoFilter is not null && !string.Equals(NormalizeFilter(weapon.AmmoText), ammoFilter, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (tokens.Length == 0)
            {
                return true;
            }

            var haystack = weapon.SearchText;
            return tokens.All(token => haystack.Contains(token, StringComparison.OrdinalIgnoreCase));
        }).ToList();
    }

    public static IReadOnlyList<string> DistinctRarities(IEnumerable<WeaponRecord> weapons) =>
        weapons.Select(weapon => weapon.RarityText)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static IReadOnlyList<string> DistinctAmmoTypes(IEnumerable<WeaponRecord> weapons) =>
        weapons.Select(weapon => weapon.AmmoText)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string? NormalizeFilter(string? value)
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
