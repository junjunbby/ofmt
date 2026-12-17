using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

public sealed record DataTableColumnTemplate(string Name, string Kind, string? Value = null, string? StructType = null);

public sealed record DataTableSchemaTemplate(string RowStruct, IReadOnlyList<DataTableColumnTemplate> Columns);

/// <summary>
/// Schemas and table-name rules for new DataTables. <see cref="Weapon"/> stays the compact
/// 13-column starter kept for existing callers; <see cref="RangedWeapon"/> and
/// <see cref="MeleeWeapon"/> contain the complete UE 4.26 / 14.x weapon stat fields and are
/// selected automatically for AthenaRangedWeapons, AthenaMeleeWeapons and seasonal
/// *RangedWeapons tables. Existing DataTables are always read and written dynamically from
/// their actual row fields, so additional or renamed columns need no schema entry.
/// </summary>
public static class DataTableSchemas
{
    public const string ItemRowStruct = "FortItemRow";
    public const string WeaponRowStruct = "FortRangedWeaponStats";
    public const string MeleeWeaponRowStruct = "FortMeleeWeaponStats";

    /// <summary>Generic item row (5 columns).</summary>
    public static DataTableSchemaTemplate Item { get; } = new(
        ItemRowStruct,
        [
            new("MaxStackSize", "Int", "1"),
            new("UseDuration", "Float", "0"),
            new("bIsConsumable", "Bool", "false"),
            new("Category", "Name", "Item"),
            new("Description", "String", ""),
        ]);

    /// <summary>
    /// Compact 13-column starter table kept for existing Item Studio/CLI callers and tests.
    /// For the full ranged/melee stat field set use <see cref="RangedWeapon"/>,
    /// <see cref="MeleeWeapon"/>, <see cref="ForTableName"/> or <see cref="Resolve"/>.
    /// </summary>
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

    /// <summary>
    /// Complete ranged weapon stat fields: FFortBaseWeaponStats (68 fields) plus
    /// FFortRangedWeaponStats (96 fields) = 164 columns, matching the 14.30 UE 4.26 SDK dump
    /// (same season as 14.60; verify against a real 14.60 table when available). Includes
    /// non-scalar fields (Name, Enum EFortWeaponReloadType, Object references) with their real types.
    /// </summary>
    public static DataTableSchemaTemplate RangedWeapon { get; } = new(
        WeaponRowStruct,
        [
            new("BaseLevel", "Int", "0"),
            new("NamedWeightRow", "Name", "None"),
            new("DmgPB", "Float", "25"),
            new("DmgMid", "Float", "24"),
            new("DmgLong", "Float", "22"),
            new("DmgMaxRange", "Float", "20"),
            new("EnvDmgPB", "Float", "0"),
            new("EnvDmgMid", "Float", "0"),
            new("EnvDmgLong", "Float", "0"),
            new("EnvDmgMaxRange", "Float", "0"),
            new("ImpactDmgPB", "Float", "0"),
            new("ImpactDmgMid", "Float", "0"),
            new("ImpactDmgLong", "Float", "0"),
            new("ImpactDmgMaxRange", "Float", "0"),
            new("bForceControl", "Bool", "false"),
            new("RngPB", "Float", "0"),
            new("RngMid", "Float", "0"),
            new("RngLong", "Float", "0"),
            new("RngMax", "Float", "0"),
            new("DmgScaleTable", "Object", "0", "CurveTable"),
            new("DmgScaleTableRow", "Name", "None"),
            new("DmgScale", "Float", "0"),
            new("EnvDmgScaleTable", "Object", "0", "CurveTable"),
            new("EnvDmgScaleTableRow", "Name", "None"),
            new("EnvDmgScale", "Float", "0"),
            new("ImpactDmgScaleTable", "Object", "0", "CurveTable"),
            new("ImpactDmgScaleTableRow", "Name", "None"),
            new("ImpactDmgScale", "Float", "0"),
            new("SurfaceRatioRowName", "Name", "None"),
            new("DamageZone_Light", "Float", "0"),
            new("DamageZone_Normal", "Float", "0"),
            new("DamageZone_Critical", "Float", "0"),
            new("DamageZone_Vulnerability", "Float", "0"),
            new("KnockbackMagnitude", "Float", "0"),
            new("MidRangeKnockbackMagnitude", "Float", "0"),
            new("LongRangeKnockbackMagnitude", "Float", "0"),
            new("KnockbackZAngle", "Float", "0"),
            new("StunTime", "Float", "0"),
            new("StunScale", "Float", "0"),
            new("Durability", "Object", "0", "DataTable"),
            new("DurabilityRowName", "Name", "None"),
            new("DurabilityScale", "Float", "0"),
            new("DurabilityPerUse", "Float", "0"),
            new("FullChargeDurabilityPerUse", "Float", "0"),
            new("DiceCritChance", "Float", "0"),
            new("DiceCritDamageMultiplier", "Float", "0"),
            new("ReloadTime", "Float", "2.2"),
            new("ReloadScale", "Float", "0"),
            new("ReloadType", "Enum", "EFortWeaponReloadType::Infinite", "EFortWeaponReloadType"),
            new("bAllowReloadInterrupt", "Bool", "false"),
            new("bReloadInterruptIsImmediate", "Bool", "false"),
            new("NumIndividualBulletsToReload", "Int", "0"),
            new("ClipSize", "Int", "30"),
            new("ClipScale", "Float", "0"),
            new("InitialClips", "Int", "0"),
            new("CartridgePerFire", "Int", "1"),
            new("AmmoCostPerFire", "Int", "0"),
            new("MaxAmmoCostPerFire", "Int", "0"),
            new("MinChargeTime", "Float", "0"),
            new("MaxChargeTime", "Float", "0"),
            new("ChargeDownTime", "Float", "0"),
            new("bAutoDischarge", "Bool", "false"),
            new("MaxChargeTimeUntilDischarge", "Float", "0"),
            new("MinChargeDamageMultiplier", "Float", "0"),
            new("MaxChargeDamageMultiplier", "Float", "0"),
            new("ChargeDamageMultiplierCurve", "Object", "0", "CurveFloat"),
            new("EquipAnimRate", "Float", "0"),
            new("QuickBarSlotCooldownDuration", "Float", "0"),
            new("Spread", "Float", "2"),
            new("SpreadDownsights", "Float", "1"),
            new("StandingStillSpreadMultiplier", "Float", "0"),
            new("AthenaCrouchingSpreadMultiplier", "Float", "0"),
            new("AthenaJumpingFallingSpreadMultiplier", "Float", "0"),
            new("AthenaSprintingSpreadMultiplier", "Float", "0"),
            new("MinSpeedForSpreadMultiplier", "Float", "0"),
            new("MaxSpeedForSpreadMultiplier", "Float", "0"),
            new("SpreadDownsightsAdditionalCooldownTime", "Float", "0"),
            new("HeatX1", "Float", "0"),
            new("HeatY1", "Float", "0"),
            new("HeatX2", "Float", "0"),
            new("HeatY2", "Float", "0"),
            new("HeatX3", "Float", "0"),
            new("HeatY3", "Float", "0"),
            new("HeatXScale", "Float", "0"),
            new("HeatYScale", "Float", "0"),
            new("CoolX1", "Float", "0"),
            new("CoolY1", "Float", "0"),
            new("CoolX2", "Float", "0"),
            new("CoolY2", "Float", "0"),
            new("CoolX3", "Float", "0"),
            new("CoolY3", "Float", "0"),
            new("CoolXScale", "Float", "0"),
            new("CoolYScale", "Float", "0"),
            new("PerfectAimCooldown", "Float", "0"),
            new("BulletsPerCartridge", "Int", "1"),
            new("FiringRate", "Float", "5.5"),
            new("ROFScale", "Float", "0"),
            new("BurstFiringRate", "Float", "0"),
            new("FiringRateDownsightsMultiplier", "Float", "0"),
            new("AutofireRange", "Float", "0"),
            new("AutofireAcquisitionDelay", "Float", "0"),
            new("AutofireDBNOAcquisitionDelay", "Float", "0"),
            new("AutofireAcquisitionRechargeTime", "Float", "0"),
            new("AutofireReleaseTime", "Float", "0"),
            new("AutofireCooldown", "Float", "0"),
            new("RecoilVert", "Float", "0"),
            new("RecoilVertScale", "Float", "0"),
            new("RecoilVertScaleGamepad", "Float", "0"),
            new("VertRecoilDownChance", "Float", "0"),
            new("RecoilHoriz", "Float", "0"),
            new("RecoilHorizScale", "Float", "0"),
            new("RecoilHorizScaleGamepad", "Float", "0"),
            new("RecoilInterpSpeed", "Float", "0"),
            new("RecoilRecoveryInterpSpeed", "Float", "0"),
            new("RecoilRecoveryDelay", "Float", "0"),
            new("RecoilRecoveryFraction", "Float", "0"),
            new("RecoilDownsightsMultiplier", "Float", "0"),
            new("AthenaRecoilMagnitudeMin", "Float", "0"),
            new("AthenaRecoilMagnitudeMax", "Float", "0"),
            new("AthenaRecoilMagnitudeScale", "Float", "0"),
            new("AthenaRecoilAngleMin", "Float", "0"),
            new("AthenaRecoilAngleMax", "Float", "0"),
            new("AthenaRecoilRollMagnitudeMin", "Float", "0"),
            new("AthenaRecoilRollMagnitudeMax", "Float", "0"),
            new("AthenaRecoilInterpSpeed", "Float", "0"),
            new("AthenaRecoilRecoveryInterpSpeed", "Float", "0"),
            new("AthenaRecoilDownsightsMultiplier", "Float", "0"),
            new("AthenaRecoilHipFireMultiplier", "Float", "0"),
            new("AthenaAimAssistRange", "Float", "0"),
            new("ADSTransitionInTime", "Float", "0"),
            new("ADSTransitionOutTime", "Float", "0"),
            new("MaxSpareAmmo", "Int", "150"),
            new("BulletsPerTracer", "Int", "0"),
            new("AIDelayBeforeFiringMin", "Float", "0"),
            new("AIDelayBeforeFiringMax", "Float", "0"),
            new("AIFireDurationMin", "Float", "0"),
            new("AIFireDurationMax", "Float", "0"),
            new("AIMinSpreadDuration", "Float", "0"),
            new("AIMaxSpreadDuration", "Float", "0"),
            new("AIDurationSpreadMultiplier", "Float", "0"),
            new("AIAdditionalSpreadForTargetMovingLaterally", "Float", "0"),
            new("AIAthenaHearFiringNoiseRange", "Float", "0"),
            new("EQSDensity", "Float", "0"),
            new("MinApproachRange", "Float", "0"),
            new("MinActualRange", "Float", "0"),
            new("MinPreferredRange", "Float", "0"),
            new("MinPreferredRangeEQS", "Float", "0"),
            new("MaxPreferredRangeEQS", "Float", "0"),
            new("MaxPreferredRange", "Float", "0"),
            new("MaxActualRange", "Float", "0"),
            new("MaxApproachRange", "Float", "0"),
            new("RangeToAutomaticallyAddEnemyPawnGoals", "Float", "0"),
            new("SweepRadius", "Float", "0"),
            new("AutoReloadDelayOverride", "Float", "0"),
            new("OverheatingMaxValue", "Float", "0"),
            new("OverheatHeatingValue", "Float", "0"),
            new("FullChargeOverheatHeatingValue", "Float", "0"),
            new("OverheatingCoolingValue", "Float", "0"),
            new("HeatingCooldownDelay", "Float", "0"),
            new("OverheatedCooldownDelay", "Float", "0"),
            new("bCoolOverheatWhileCharging", "Bool", "false"),
            new("FortHomingTurnSpeedMin", "Float", "0"),
            new("FortHomingTurnSpeedMax", "Float", "0"),
            new("FortHomingTimeUntilMaxTurnSpeed", "Float", "0"),
        ]);

    /// <summary>
    /// Complete melee weapon stat fields: FFortBaseWeaponStats (68 fields) plus
    /// FFortMeleeWeaponStats (10 fields) = 78 columns (14.30 UE 4.26 SDK dump; same base caveat as ranged).
    /// </summary>
    public static DataTableSchemaTemplate MeleeWeapon { get; } = new(
        MeleeWeaponRowStruct,
        [
            new("BaseLevel", "Int", "0"),
            new("NamedWeightRow", "Name", "None"),
            new("DmgPB", "Float", "25"),
            new("DmgMid", "Float", "24"),
            new("DmgLong", "Float", "22"),
            new("DmgMaxRange", "Float", "20"),
            new("EnvDmgPB", "Float", "0"),
            new("EnvDmgMid", "Float", "0"),
            new("EnvDmgLong", "Float", "0"),
            new("EnvDmgMaxRange", "Float", "0"),
            new("ImpactDmgPB", "Float", "0"),
            new("ImpactDmgMid", "Float", "0"),
            new("ImpactDmgLong", "Float", "0"),
            new("ImpactDmgMaxRange", "Float", "0"),
            new("bForceControl", "Bool", "false"),
            new("RngPB", "Float", "0"),
            new("RngMid", "Float", "0"),
            new("RngLong", "Float", "0"),
            new("RngMax", "Float", "0"),
            new("DmgScaleTable", "Object", "0", "CurveTable"),
            new("DmgScaleTableRow", "Name", "None"),
            new("DmgScale", "Float", "0"),
            new("EnvDmgScaleTable", "Object", "0", "CurveTable"),
            new("EnvDmgScaleTableRow", "Name", "None"),
            new("EnvDmgScale", "Float", "0"),
            new("ImpactDmgScaleTable", "Object", "0", "CurveTable"),
            new("ImpactDmgScaleTableRow", "Name", "None"),
            new("ImpactDmgScale", "Float", "0"),
            new("SurfaceRatioRowName", "Name", "None"),
            new("DamageZone_Light", "Float", "0"),
            new("DamageZone_Normal", "Float", "0"),
            new("DamageZone_Critical", "Float", "0"),
            new("DamageZone_Vulnerability", "Float", "0"),
            new("KnockbackMagnitude", "Float", "0"),
            new("MidRangeKnockbackMagnitude", "Float", "0"),
            new("LongRangeKnockbackMagnitude", "Float", "0"),
            new("KnockbackZAngle", "Float", "0"),
            new("StunTime", "Float", "0"),
            new("StunScale", "Float", "0"),
            new("Durability", "Object", "0", "DataTable"),
            new("DurabilityRowName", "Name", "None"),
            new("DurabilityScale", "Float", "0"),
            new("DurabilityPerUse", "Float", "0"),
            new("FullChargeDurabilityPerUse", "Float", "0"),
            new("DiceCritChance", "Float", "0"),
            new("DiceCritDamageMultiplier", "Float", "0"),
            new("ReloadTime", "Float", "2.2"),
            new("ReloadScale", "Float", "0"),
            new("ReloadType", "Enum", "EFortWeaponReloadType::Infinite", "EFortWeaponReloadType"),
            new("bAllowReloadInterrupt", "Bool", "false"),
            new("bReloadInterruptIsImmediate", "Bool", "false"),
            new("NumIndividualBulletsToReload", "Int", "0"),
            new("ClipSize", "Int", "30"),
            new("ClipScale", "Float", "0"),
            new("InitialClips", "Int", "0"),
            new("CartridgePerFire", "Int", "1"),
            new("AmmoCostPerFire", "Int", "0"),
            new("MaxAmmoCostPerFire", "Int", "0"),
            new("MinChargeTime", "Float", "0"),
            new("MaxChargeTime", "Float", "0"),
            new("ChargeDownTime", "Float", "0"),
            new("bAutoDischarge", "Bool", "false"),
            new("MaxChargeTimeUntilDischarge", "Float", "0"),
            new("MinChargeDamageMultiplier", "Float", "0"),
            new("MaxChargeDamageMultiplier", "Float", "0"),
            new("ChargeDamageMultiplierCurve", "Object", "0", "CurveFloat"),
            new("EquipAnimRate", "Float", "0"),
            new("QuickBarSlotCooldownDuration", "Float", "0"),
            new("RangeVSEnemies", "Float", "0"),
            new("ConeYawAngle", "Float", "0"),
            new("ConePitchAngle", "Float", "0"),
            new("SwingPlaySpeed", "Float", "0"),
            new("SwingTime", "Float", "0"),
            new("BuildingConeAngle", "Float", "0"),
            new("BuildingConeAnglePitch", "Float", "0"),
            new("RangeVSBuildings2D", "Float", "0"),
            new("RangeVSBuildingsZ", "Float", "0"),
            new("RangeVSWeakSpots", "Float", "0"),
        ]);

    /// <summary>Seasonal *RangedWeapons tables use the same row struct and columns as AthenaRangedWeapons.</summary>
    public static DataTableSchemaTemplate SeasonalRangedWeapon => RangedWeapon;

    public static bool IsRangedWeaponsTable(string? tableName) =>
        ReferenceEquals(ForTableName(tableName), RangedWeapon);

    public static bool IsMeleeWeaponsTable(string? tableName) =>
        ReferenceEquals(ForTableName(tableName), MeleeWeapon);

    /// <summary>
    /// Resolves a schema from a table asset name. Recognizes AthenaRangedWeapons, all seasonal
    /// variants containing "RangedWeapons" (for example AthenaRangedWeapons_SX) and
    /// AthenaMeleeWeapons / *MeleeWeapons. Generic table names return null.
    /// </summary>
    public static DataTableSchemaTemplate? ForTableName(string? tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
        {
            return null;
        }

        var normalized = tableName.Trim().Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        if (slash >= 0)
        {
            normalized = normalized[(slash + 1)..];
        }

        var stem = Path.GetFileNameWithoutExtension(normalized);
        if (string.IsNullOrWhiteSpace(stem))
        {
            return null;
        }

        var lower = stem.ToLowerInvariant();
        if (lower.Contains("meleeweapons", StringComparison.Ordinal) ||
            lower.Contains("meleeweapon", StringComparison.Ordinal))
        {
            return MeleeWeapon;
        }

        if (lower.Contains("rangedweapons", StringComparison.Ordinal) ||
            lower.Contains("rangedweapon", StringComparison.Ordinal) ||
            lower.Contains("rangeweapons", StringComparison.Ordinal) ||
            lower.Contains("rangeweapon", StringComparison.Ordinal))
        {
            return RangedWeapon;
        }

        return null;
    }

    /// <summary>
    /// Resolves a schema for an explicit row struct plus optional table name. A matching
    /// AthenaRangedWeapons/AthenaMeleeWeapons/seasonal table name selects the full schema;
    /// generic names keep the compact behavior (FortRangedWeaponStats -> 13-column starter).
    /// </summary>
    public static DataTableSchemaTemplate? ForRowStruct(string? rowStruct, string? tableName = null)
    {
        var clean = (rowStruct ?? string.Empty).Trim().ToLowerInvariant();
        var tableSchema = ForTableName(tableName);
        if (tableSchema is not null)
        {
            if (clean.Length == 0)
            {
                return tableSchema;
            }

            if (ReferenceEquals(tableSchema, MeleeWeapon) &&
                (clean is "fortmeleeweaponstats" or "fortweaponmeleestats" or "melee" or "fortmeleestats"))
            {
                return MeleeWeapon;
            }

            if (ReferenceEquals(tableSchema, RangedWeapon) &&
                (clean is "fortrangedweaponstats" or "fortweaponrangedstats" or "weapon" or "fortrangedstats"))
            {
                return RangedWeapon;
            }
        }

        return clean switch
        {
            "fortrangedweaponstats" or "fortweaponrangedstats" or "weapon" => Weapon,
            "fortmeleeweaponstats" or "fortweaponmeleestats" or "melee" or "fortmeleestats" => MeleeWeapon,
            "fortitemrow" or "item" => Item,
            _ => null,
        };
    }

    /// <summary>Table-name-first schema resolution used by Item Studio and DataTable creation.</summary>
    public static DataTableSchemaTemplate? Resolve(string? tableName, string? rowStruct) =>
        ForTableName(tableName) ?? ForRowStruct(rowStruct);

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
