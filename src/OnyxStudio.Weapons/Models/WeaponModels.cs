using System.Globalization;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Weapons.Models;

public enum WeaponPropertyKind
{
    Float,
    Integer,
    Boolean,
    Enum,
    Text,
    Name,
    Reference,
    Other,
}

public enum WeaponReplaceMode
{
    EditProperties = 0,
    ReplaceWithExisting = 1,
    CustomAsset = 2,
    UAssetGuiEdited = 3,
}

public enum WeaponContainerOutput
{
    ClassicPak = 0,
    IoStore = 1,
}

public sealed record WeaponProperty(
    string AssetRole,
    string AssetPath,
    string RawName,
    string Label,
    string RawValue,
    string DisplayValue,
    WeaponPropertyKind Kind,
    bool Editable,
    double? NumericValue = null,
    IReadOnlyList<string>? Options = null)
{
    public string AssetRoleLabel => AssetRole == WeaponRoles.Stats
        ? "Stat table"
        : AssetRole.Equals("RawAsset", StringComparison.OrdinalIgnoreCase) ? "Raw asset" : "Weapon";

    public string Description => StudioDescriptions.PropertyDescription(RawName);

    public string ValueLine => $"{DisplayValue}  [raw: {RawValue}]";
}

public static class WeaponRoles
{
    public const string Weapon = "Weapon";
    public const string Stats = "Stats";
}

public sealed record WeaponStatSummary(
    double? DamageClose,
    double? DamageMid,
    double? DamageLong,
    double? FireRate,
    int? MagazineSize,
    double? ReloadTime,
    int? MaxSpareAmmo,
    int? PelletsPerShot,
    double? CalculatedDps);

public sealed class WeaponRecord
{
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    /// <summary>Description text read from the real asset (Description field), when present.</summary>
    public string? Description { get; init; }

    /// <summary>Short description text read from the real asset (ShortDescription field), when present.</summary>
    public string? ShortDescription { get; init; }

    public required string FileName { get; init; }

    public required string FilePath { get; init; }

    public required string RelativePath { get; init; }

    public required string ContentRelativePath { get; init; }

    public required string ClassName { get; init; }

    public required string Sha256 { get; init; }

    public required long SizeBytes { get; init; }

    public string? Rarity { get; init; }

    public string? AmmoName { get; init; }

    public string? StatTableName { get; init; }

    public string? StatRowName { get; init; }

    public string? StatTableImportPath { get; init; }

    public string? StatTablePath { get; init; }

    public string? StatTableContentRelativePath { get; init; }

    public string? StatTableClassName { get; init; }

    public bool HasLinkedStats { get; init; }

    public WeaponStatSummary Stats { get; init; } = new(null, null, null, null, null, null, null, null, null);

    public IReadOnlyList<WeaponProperty> Properties { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<string> Tags { get; init; } = [];

    public int RawPropertyCount { get; init; }

    /// <summary>Generalised item classification. Weapon records keep working as item records.</summary>
    public ItemKind ItemKind { get; init; } = ItemKind.Unknown;

    public bool Supported { get; init; } = true;

    public string? SupportNote { get; init; }

    public string? IconPath { get; init; }

    public string? ModelPath { get; init; }

    public string? ModelFormat { get; init; }

    public string? PreviewNote { get; init; }

    public bool IsWeapon => ItemKind == ItemKind.Weapon;

    public ItemFocus Focus => ItemFocusLabels.FocusFor(ItemKind == ItemKind.Unknown && IsWeaponLike ? ItemKind.Weapon : ItemKind);

    public string FocusLabel => Focus.Label();

    public bool IsGameplayItem => Focus == ItemFocus.Gameplay;

    public bool IsCosmeticItem => Focus == ItemFocus.Cosmetic;

    public string RarityColor => ItemRarityPalette.ColorFor(RarityText);

    public string ItemKindLabel => ItemKind == ItemKind.Unknown && IsWeaponLike ? "Weapon" : ItemKind.Label();

    public string KindLine => Supported
        ? ItemKindLabel
        : $"{ItemKindLabel} · NOT SUPPORTED";

    private bool IsWeaponLike => ClassName.Contains("Weapon", StringComparison.OrdinalIgnoreCase) || Id.StartsWith("WID_", StringComparison.OrdinalIgnoreCase);

    public string DamageText => Stats.DamageClose is { } close
        ? close.ToString("0.##", CultureInfo.InvariantCulture)
        : Stats.DamageMid is { } mid
            ? mid.ToString("0.##", CultureInfo.InvariantCulture)
            : "—";

    public string FireRateText => Stats.FireRate is { } fireRate
        ? fireRate.ToString("0.##", CultureInfo.InvariantCulture)
        : "—";

    public string MagazineText => Stats.MagazineSize?.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string ReloadText => Stats.ReloadTime is { } reload
        ? reload.ToString("0.##", CultureInfo.InvariantCulture)
        : "—";

    public string RarityText => string.IsNullOrWhiteSpace(Rarity) ? "Unknown" : StripEnumPrefix(Rarity);

    public string AmmoText => string.IsNullOrWhiteSpace(AmmoName) ? "—" : AmmoName;

    public string StatRowText => string.IsNullOrWhiteSpace(StatRowName) ? "No linked stat row" : StatRowName;

    public string StatsStatusText => HasLinkedStats
        ? $"{StatTableName}  ·  {StatRowName}"
        : string.IsNullOrWhiteSpace(StatTableName) && string.IsNullOrWhiteSpace(StatRowName)
            ? "No WeaponStatHandle"
            : $"{StatTableName ?? "Table?"}  ·  {StatRowName ?? "row?"}  ·  table not loaded";

    public string SearchText
    {
        get
        {
            var tags = string.Join(' ', Tags);
            var properties = string.Join(' ', Properties.Select(property =>
                $"{property.RawName} {property.Label} {property.RawValue} {property.DisplayValue}"));
            return $"{Id} {DisplayName} {FileName} {ClassName} {ItemKindLabel} {Rarity} {AmmoName} {StatTableName} {StatRowName} {SupportNote} {ModelPath} {IconPath} {tags} {properties}";
        }
    }

    public string DetailLine => IsWeapon
        ? $"{KindLine}  ·  {RarityText}  ·  {ClassName}  ·  DMG {DamageText}  ·  ROF {FireRateText}  ·  MAG {MagazineText}"
        : $"{KindLine}  ·  {RarityText}  ·  {ClassName}  ·  {(HasLinkedStats ? StatTableName : "no linked row")}";

    public override string ToString() => DisplayName;

    private static string StripEnumPrefix(string value)
    {
        var separator = value.LastIndexOf("::", StringComparison.Ordinal);
        return separator >= 0 ? value[(separator + 2)..] : value;
    }
}

public sealed record WeaponFolderScanResult(
    string SourcePath,
    WeaponContainerInfo Container,
    IReadOnlyList<WeaponRecord> Weapons,
    IReadOnlyList<string> DataTablesFound,
    IReadOnlyList<WeaponScanIssue> Issues,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> ImportedPakFiles,
    int CandidateAssetCount,
    int NonWeaponAssetCount)
{
    public bool HasWeapons => Weapons.Count > 0;

    public bool HasItems => Weapons.Count > 0;

    /// <summary>All scanned item records. Weapons are items too; there is only one list.</summary>
    public IReadOnlyList<WeaponRecord> Items => Weapons;

    public bool FromCache { get; init; }

    public long DurationMs { get; init; }

    public string Summary => Weapons.Count == 0
        ? "No item assets loaded."
        : $"{Weapons.Count} item(s) loaded  ·  {Weapons.Count(item => item.HasLinkedStats)} with linked DataTable row  ·  {Weapons.Count(item => !item.Supported)} unsupported";
}

public sealed record WeaponScanIssue(string Path, string Message);

public sealed record WeaponDataTableRow(string RowName, IReadOnlyList<WeaponProperty> Properties);

public sealed record WeaponContainerInfo(
    string RootPath,
    int UassetCount,
    int PakCount,
    int UtocCount,
    int UcasCount,
    int SigCount,
    int LooseWeaponCandidateCount,
    bool UsesIoStore,
    bool HasClassicPak,
    IReadOnlyList<string> Evidence,
    IReadOnlyList<string> Notes)
{
    public string ContainerKind => UsesIoStore && HasClassicPak
        ? "IoStore + classic .pak"
        : UsesIoStore
            ? "IoStore (.utoc/.ucas)"
            : HasClassicPak
                ? "Classic .pak"
                : "Loose .uasset files";

    public string Summary =>
        $"{ContainerKind}  ·  {UassetCount} .uasset  ·  {PakCount} .pak  ·  {UtocCount} .utoc  ·  {UcasCount} .ucas";

    public string EvidenceText => Evidence.Count == 0 ? "No engine/build version file found." : string.Join(" | ", Evidence);
}

public sealed record WeaponChange(
    string AssetRole,
    string PropertyName,
    string Label,
    string OldRaw,
    string NewRaw,
    string OldDisplay,
    string NewDisplay,
    string? Note = null)
{
    public string AssetRoleLabel => AssetRole == WeaponRoles.Stats
        ? "Stat table"
        : AssetRole.Equals("RawAsset", StringComparison.OrdinalIgnoreCase) ? "Raw asset" : "Weapon";

    public string DisplayLine => $"{Label} ({PropertyName}): {OldDisplay} → {NewDisplay}";

    public string DetailLine => string.IsNullOrWhiteSpace(Note)
        ? $"raw {ShortRaw(OldRaw)} → {ShortRaw(NewRaw)}"
        : $"raw {ShortRaw(OldRaw)} → {ShortRaw(NewRaw)}  ·  {Note}";

    // Full SHA-256 values are kept in OldRaw/NewRaw, but the UI shows a short prefix so diffs stay readable.
    private static string ShortRaw(string value) =>
        value.Length > 40 && value.All(Uri.IsHexDigit) ? $"{value[..12]}…" : value;
}

public sealed record WeaponModRequest
{
    public required WeaponRecord Target { get; init; }

    public WeaponReplaceMode Mode { get; init; } = WeaponReplaceMode.EditProperties;

    public IReadOnlyList<WeaponChange> Changes { get; init; } = [];

    public WeaponRecord? ReplacementSource { get; init; }

    public string? CustomAssetPath { get; init; }

    public string? EditedWeaponPath { get; init; }

    public string? EditedDataTablePath { get; init; }

    public string ModName { get; init; } = string.Empty;

    /// <summary>Optional pakchunk load order (0-9999). When set, Onyx builds pakchunk&lt;n&gt;_&lt;name&gt;_P.pak.</summary>
    public int? PakLoadOrder { get; init; }

    public required string WorkspaceRoot { get; init; }

    public WeaponContainerOutput ContainerOutput { get; init; } = WeaponContainerOutput.ClassicPak;

    public string? BuildFolderPath { get; init; }

    public string? RepakPath { get; init; }

    /// <summary>Optional usmap mappings for unversioned assets (staging, verification and preflight).</summary>
    public string? MappingsPath { get; init; }

    /// <summary>Optional UnrealPak.exe (UE 4.26). When set, it creates classic paks instead of the built-in packer.</summary>
    public string? UnrealPakPath { get; init; }

    public string? RetocPath { get; init; }

    public bool UseSeparateExportFiles { get; init; } = true;

    /// <summary>Cooked raw assets from the Raw Assets / Cooking tab to merge into this item mod.</summary>
    public IReadOnlyList<RawAssetInsertion> RawAssets { get; init; } = [];
}

/// <summary>A cooked raw asset package set (from the raw library) inserted into an item mod staging folder.</summary>
public sealed record RawAssetInsertion
{
    public required string Id { get; init; }
    public required string AssetName { get; init; }
    public string Kind { get; init; } = "Other";
    public required string ContentPath { get; init; }
    public required string LibraryRoot { get; init; }
    public IReadOnlyList<string> Files { get; init; } = [];
}

public sealed record WeaponModResult(
    string ModName,
    string PakBaseName,
    string WorkspaceDirectory,
    string StagingDirectory,
    string BackupDirectory,
    string OutputDirectory,
    string? PakPath,
    string? UtocPath,
    string? UcasPath,
    IReadOnlyList<string> OutputFiles,
    string ManifestPath,
    IReadOnlyList<WeaponChange> Changes,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Verification,
    WeaponContainerOutput ContainerOutput)
{
    public string PrimaryOutputPath => PakPath ?? UtocPath ?? OutputDirectory;

    public string Summary => ContainerOutput == WeaponContainerOutput.IoStore
        ? $"{PakBaseName}  ·  {UtocPath}  ·  {Changes.Count} change(s)"
        : $"{PakBaseName}  ·  {PakPath}  ·  {Changes.Count} change(s)";
}

public sealed record WeaponDeploymentResult(
    string PaksFolder,
    IReadOnlyList<string> DeployedFiles,
    IReadOnlyList<string> Verification);
