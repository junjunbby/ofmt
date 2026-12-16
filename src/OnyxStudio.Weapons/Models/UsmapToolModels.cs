namespace OnyxStudio.Weapons.Models;

/// <summary>One difference between two .usmap files (added, removed or changed entry).</summary>
public sealed record UsmapEntryChange(
    string Kind,
    string Name,
    string Change,
    string LeftValue,
    string RightValue);

/// <summary>Result of comparing two .usmap mapping files.</summary>
public sealed record UsmapComparisonResult(
    string LeftPath,
    string RightPath,
    string LeftVersionLabel,
    string RightVersionLabel,
    bool VersionsMatch,
    IReadOnlyList<string> VersionDifferences,
    IReadOnlyList<UsmapEntryChange> NameChanges,
    IReadOnlyList<UsmapEntryChange> EnumChanges,
    IReadOnlyList<UsmapEntryChange> SchemaChanges,
    int AddedCount,
    int RemovedCount,
    int ChangedCount,
    string Summary)
{
    public IReadOnlyList<UsmapEntryChange> AllChanges =>
        NameChanges.Concat(EnumChanges).Concat(SchemaChanges).ToList();
}

/// <summary>Result of checking whether a .usmap mapping file fits an asset's header versions.</summary>
public sealed record UsmapAssetCheckResult(
    string MappingsPath,
    string AssetPath,
    bool Compatible,
    bool AssetIsUnversioned,
    int MappingObjectVersionUE4,
    int MappingObjectVersionUE5,
    int AssetObjectVersionUE4,
    int AssetObjectVersionUE5,
    string MappingVersionLabel,
    string AssetVersionLabel,
    IReadOnlyList<string> Issues,
    string Summary);
