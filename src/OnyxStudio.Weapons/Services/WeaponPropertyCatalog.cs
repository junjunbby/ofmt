using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public sealed record WeaponPropertyRule(
    string Label,
    string? Unit = null,
    double? Min = null,
    double? Max = null,
    bool Editable = true);

public static class WeaponPropertyCatalog
{
    private static readonly Dictionary<string, WeaponPropertyRule> Rules = new(StringComparer.Ordinal)
    {
        ["DisplayName"] = new("Display name", Editable: false),
        ["Description"] = new("Description", Editable: false),
        ["ShortDescription"] = new("Short description", Editable: false),
        ["Rarity"] = new("Rarity", Editable: true),
        ["Tier"] = new("Item tier", Editable: true),
        ["ItemType"] = new("Item type", Editable: false),
        ["MinLevel"] = new("Minimum level", Min: -1, Max: 100000),
        ["MaxLevel"] = new("Maximum level", Min: -1, Max: 100000),
        ["HitNotifyDuration"] = new("Hit marker duration", "s", 0, 60),
        ["FrontendPreviewScale"] = new("Frontend preview scale", Min: 0.001, Max: 100),
        ["LowAmmoPercentage"] = new("Low ammo warning", "fraction", 0, 1),
        ["WeaponStatHandle"] = new("Stat table row", Editable: false),
        ["WeaponActorClass"] = new("Weapon actor class", Editable: false),
        ["WeaponMeshOverride"] = new("Weapon mesh override", Editable: false),
        ["AmmoData"] = new("Ammo type", Editable: false),
        ["PickupSkeletalMesh"] = new("Pickup mesh", Editable: false),
        ["PrimaryFireAbility"] = new("Primary fire ability", Editable: false),
        ["ReloadAbility"] = new("Reload ability", Editable: false),
        ["GameplayTags"] = new("Gameplay tags", Editable: false),

        ["DmgPB"] = new("Damage (close range)", "damage", 0, 100000),
        ["DmgMid"] = new("Damage (mid range)", "damage", 0, 100000),
        ["DmgLong"] = new("Damage (long range)", "damage", 0, 100000),
        ["DmgMaxRange"] = new("Damage (max range)", "damage", 0, 100000),
        ["EnvDmgPB"] = new("Structure damage (close)", "damage", 0, 100000),
        ["EnvDmgMid"] = new("Structure damage (mid)", "damage", 0, 100000),
        ["EnvDmgLong"] = new("Structure damage (long)", "damage", 0, 100000),
        ["EnvDmgMaxRange"] = new("Structure damage (max range)", "damage", 0, 100000),
        ["ImpactDmgPB"] = new("Impact damage (close)", "damage", 0, 100000),
        ["ImpactDmgMid"] = new("Impact damage (mid)", "damage", 0, 100000),
        ["ImpactDmgLong"] = new("Impact damage (long)", "damage", 0, 100000),
        ["ImpactDmgMaxRange"] = new("Impact damage (max range)", "damage", 0, 100000),
        ["FiringRate"] = new("Fire rate", "shots/s", 0, 1000),
        ["BurstFiringRate"] = new("Burst fire rate", "shots/s", 0, 1000),
        ["ROFScale"] = new("Fire rate scale", "multiplier", 0, 1000),
        ["FiringRateDownsightsMultiplier"] = new("ADS fire rate multiplier", "multiplier", 0, 1000),
        ["ClipSize"] = new("Magazine size", "rounds", 0, 100000),
        ["ClipScale"] = new("Magazine scale", "multiplier", 0, 1000),
        ["InitialClips"] = new("Initial magazines", "clips", 0, 100000),
        ["ReloadTime"] = new("Reload time", "s", 0, 600),
        ["ReloadScale"] = new("Reload scale", "multiplier", 0, 1000),
        ["NumIndividualBulletsToReload"] = new("Individual rounds to reload", "rounds", 0, 100000),
        ["CartridgePerFire"] = new("Cartridges per shot", "cartridges", 0, 1000),
        ["AmmoCostPerFire"] = new("Ammo cost per shot", "rounds", 0, 1000),
        ["MaxAmmoCostPerFire"] = new("Max ammo cost per shot", "rounds", 0, 1000),
        ["MaxSpareAmmo"] = new("Maximum reserve ammo", "rounds", 0, 1000000),
        ["BulletsPerCartridge"] = new("Pellets per shot", "pellets", 0, 1000),
        ["BulletsPerTracer"] = new("Bullets per tracer", "bullets", 0, 1000),
        ["Spread"] = new("Hip-fire spread", "degrees", 0, 180),
        ["SpreadDownsights"] = new("ADS spread", "degrees", 0, 180),
        ["MinChargeTime"] = new("Minimum charge time", "s", 0, 600),
        ["MaxChargeTime"] = new("Maximum charge time", "s", 0, 600),
        ["BaseLevel"] = new("Base level", Min: 0, Max: 100000),
        ["RangeVSEnemies"] = new("Melee range vs enemies", "cm", 0, 1000000),
        ["SwingTime"] = new("Swing time", "s", 0, 600),
        ["DiceCritChance"] = new("Critical hit chance", "fraction", 0, 1),
        ["DiceCritDamageMultiplier"] = new("Critical hit multiplier", "multiplier", 0, 1000),
    };

    private static readonly Dictionary<string, IReadOnlyList<string>> EnumOptions = new(StringComparer.Ordinal)
    {
        ["EFortRarity"] =
        [
            "EFortRarity::Common",
            "EFortRarity::Uncommon",
            "EFortRarity::Rare",
            "EFortRarity::Epic",
            "EFortRarity::Legendary",
            "EFortRarity::Mythic",
            "EFortRarity::Transcendent",
            "EFortRarity::Unattainable",
        ],
        ["EFortItemTier"] =
        [
            "EFortItemTier::I",
            "EFortItemTier::II",
            "EFortItemTier::III",
            "EFortItemTier::IV",
            "EFortItemTier::V",
            "EFortItemTier::VI",
        ],
    };

    public static IReadOnlyCollection<string> KnownRawNames => Rules.Keys;

    public static string LabelFor(string rawName) =>
        Rules.TryGetValue(rawName, out var rule) ? rule.Label : rawName;

    public static string DescriptionFor(string rawName) => StudioDescriptions.PropertyDescription(rawName);

    public static WeaponPropertyRule? RuleFor(string rawName) =>
        Rules.TryGetValue(rawName, out var rule) ? rule : null;

    public static WeaponPropertyKind KindForRawName(string rawName, WeaponPropertyKind parsedKind)
    {
        if (rawName is "Rarity" or "Tier")
        {
            return WeaponPropertyKind.Enum;
        }

        return parsedKind;
    }

    public static IReadOnlyList<string>? OptionsFor(string rawName, string? enumTypeText)
    {
        if (rawName.Equals("Rarity", StringComparison.Ordinal))
        {
            return EnumOptions["EFortRarity"];
        }

        if (rawName.Equals("Tier", StringComparison.Ordinal))
        {
            return EnumOptions["EFortItemTier"];
        }

        if (!string.IsNullOrWhiteSpace(enumTypeText) && EnumOptions.TryGetValue(enumTypeText, out var options))
        {
            return options;
        }

        return null;
    }

    public static string NormalizeEnumValue(string value, IReadOnlyList<string>? options)
    {
        var trimmed = value.Trim();
        if (options is null || options.Count == 0)
        {
            return trimmed;
        }

        var exact = options.FirstOrDefault(option => option.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        var prefix = options[0].Split("::", 2)[0];
        if (!trimmed.Contains("::", StringComparison.Ordinal))
        {
            var withPrefix = options.FirstOrDefault(option =>
                option[(option.IndexOf("::", StringComparison.Ordinal) + 2)..]
                    .Equals(trimmed, StringComparison.OrdinalIgnoreCase));
            if (withPrefix is not null)
            {
                return withPrefix;
            }
        }

        throw new InvalidOperationException(
            $"'{value}' is not a valid {prefix} value. Allowed: {string.Join(", ", options.Select(option => option.Split("::")[1]))}.");
    }

    public static (double Min, double Max) ValidateNumeric(string rawName, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new InvalidOperationException("Value must be a finite number.");
        }

        var rule = RuleFor(rawName);
        if (rule is null)
        {
            return (double.MinValue, double.MaxValue);
        }

        var min = rule.Min ?? -1_000_000;
        var max = rule.Max ?? 1_000_000;
        if (value < min || value > max)
        {
            throw new InvalidOperationException(
                $"{rule.Label}: value {value} is outside the allowed range [{min}, {max}].");
        }

        return (min, max);
    }
}
