namespace OnyxStudio.Weapons.Models;

/// <summary>Change kinds used by the asset diff.</summary>
public static class UAssetDiffChangeKinds
{
    public const string Added = "Added";
    public const string Removed = "Removed";
    public const string Changed = "Changed";
    public const string Unchanged = "Unchanged";
}

/// <summary>One difference (or unchanged value) between two assets.</summary>
public sealed record UAssetDiffEntry(
    string Scope,
    int? ExportIndex,
    string Path,
    string Group,
    string Name,
    string Type,
    string LeftValue,
    string RightValue,
    string ChangeKind,
    string Summary)
{
    public bool IsChanged => !string.Equals(ChangeKind, UAssetDiffChangeKinds.Unchanged, StringComparison.Ordinal);

    public string ChangeLabel => ChangeKind switch
    {
        UAssetDiffChangeKinds.Added => "ADDED",
        UAssetDiffChangeKinds.Removed => "REMOVED",
        UAssetDiffChangeKinds.Changed => "CHANGED",
        _ => "UNCHANGED",
    };

    public string DisplayPath => ExportIndex is null ? Path : $"Export[{ExportIndex}]/{Path}";
}

/// <summary>Result of comparing two assets.</summary>
public sealed record UAssetDiffResult(
    string LeftPath,
    string RightPath,
    IReadOnlyList<UAssetDiffEntry> Entries,
    int TotalEntries,
    int ChangedCount,
    int AddedCount,
    int RemovedCount,
    int UnchangedCount,
    string Summary)
{
    public bool HasChanges => ChangedCount + AddedCount + RemovedCount > 0;

    public IReadOnlyList<UAssetDiffEntry> ChangedEntries =>
        Entries.Where(entry => entry.IsChanged).ToArray();
}

/// <summary>Options for a batch replace-all-references run over a folder.</summary>
public sealed record UAssetBatchReplaceOptions
{
    public UAssetAPI.UnrealTypes.EngineVersion EngineVersion { get; init; } = UAssetAPI.UnrealTypes.EngineVersion.UNKNOWN;
    public string? MappingsPath { get; init; }
    public IReadOnlyDictionary<string, string>? MapStructTypeOverrides { get; init; }
    public bool Recursive { get; init; } = true;
    public bool Overwrite { get; init; }
    /// <summary>Null keeps the layout of each source asset (split when it has a .uexp companion).</summary>
    public bool? SplitExports { get; init; }
}

/// <summary>Per-file outcome of a batch replace-all-references run.</summary>
public static class UAssetBatchItemStatuses
{
    public const string Saved = "Saved";
    public const string NoMatch = "NoMatch";
    public const string Failed = "Failed";
}

public sealed record UAssetBatchReplaceItem(
    string SourcePath,
    string RelativePath,
    string? OutputPath,
    int ReplacedCount,
    string Status,
    string Message)
{
    public bool IsSaved => string.Equals(Status, UAssetBatchItemStatuses.Saved, StringComparison.Ordinal);
    public bool IsNoMatch => string.Equals(Status, UAssetBatchItemStatuses.NoMatch, StringComparison.Ordinal);
    public bool IsFailed => string.Equals(Status, UAssetBatchItemStatuses.Failed, StringComparison.Ordinal);
}

/// <summary>Result of a batch replace-all-references run over a folder.</summary>
public sealed record UAssetBatchReplaceResult(
    string SourceFolder,
    string OutputFolder,
    string OldName,
    string NewName,
    IReadOnlyList<UAssetBatchReplaceItem> Items,
    int FileCount,
    int SavedCount,
    int NoMatchCount,
    int FailedCount,
    int TotalReplaced,
    string Summary)
{
    public IReadOnlyList<UAssetBatchReplaceItem> SavedItems => Items.Where(item => item.IsSaved).ToArray();
    public IReadOnlyList<UAssetBatchReplaceItem> FailedItems => Items.Where(item => item.IsFailed).ToArray();
}
