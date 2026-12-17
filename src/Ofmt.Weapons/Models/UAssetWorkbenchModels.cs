using Ofmt.Weapons.Services;

namespace Ofmt.Weapons.Models;

public static class UAssetValueKinds
{
    public const string Number = "Number";
    public const string Boolean = "Boolean";
    public const string Enum = "Enum";
    public const string Name = "Name";
    public const string String = "String";
    public const string Text = "Text";
    public const string Object = "Object";
    public const string SoftObject = "SoftObject";
    public const string SoftObjectPath = "SoftObjectPath";
    public const string AssetObject = "AssetObject";
    public const string Struct = "Struct";
    public const string RawStruct = "RawStruct";
    public const string Array = "Array";
    public const string Set = "Set";
    public const string Map = "Map";
    public const string MapEntry = "MapEntry";
    public const string GameplayTagContainer = "GameplayTagContainer";
    public const string Delegate = "Delegate";
    public const string FieldPath = "FieldPath";
    public const string Row = "Row";
    public const string Raw = "Raw";
}

public static class UAssetAddKinds
{
    public const string None = "";
    public const string StructField = "StructField";
    public const string ArrayElement = "ArrayElement";
    public const string SetElement = "SetElement";
    public const string MapEntry = "MapEntry";
    public const string TableRow = "TableRow";
}

public sealed record UAssetEngineOption(string Label, string EnumName, bool IsAuto);

public sealed record UAssetHeaderField(string Group, string Label, string Value, bool IsNumeric = false)
{
    public string Description { get; init; } = string.Empty;
}

public sealed record UAssetNameEntry(int Index, string Value)
{
    public string IndexLabel => $"#{Index}";
}

public sealed record UAssetImportEntry(
    int Index,
    string ClassName,
    string ObjectName,
    string Outer,
    string PackageName,
    string Summary)
{
    public string IndexLabel => $"-#{Index + 1}";
}

public sealed record UAssetExportEntry(
    int Index,
    string ObjectName,
    string ClassName,
    string Outer,
    long SerialSize,
    long SerialOffset,
    int PropertyCount,
    string Kind,
    string Summary)
{
    public string IndexLabel => $"+{Index + 1}";
    /// <summary>Opaque bytes after the export's properties (for example inline material shader maps) preserved on save.</summary>
    public long TrailingDataBytes { get; init; }
}

/// <summary>
/// One row of the recursive asset tree. Paths are stable operation handles such as
/// "Data[3]/Fields[1]" or "Rows[0]/Fields[2]" and are resolved again by the workbench for every edit.
/// </summary>
public sealed record UAssetTreeNode(
    int ExportIndex,
    string Path,
    string Name,
    string Type,
    string Value,
    string RawValue,
    string ValueKind,
    bool Editable,
    bool IsNumeric,
    string AddKind,
    bool CanDelete,
    bool CanDuplicate,
    string Hint,
    IReadOnlyList<UAssetTreeNode> Children)
{
    /// <summary>Human-readable label when the property name is known (for example Damage (close range)).</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Unit of a known property (for example damage, shots/s, rounds).</summary>
    public string Unit { get; init; } = string.Empty;

    public string DisplayName => string.IsNullOrWhiteSpace(Label)
        ? Name
        : string.IsNullOrWhiteSpace(Unit) ? $"{Name} · {Label}" : $"{Name} · {Label} ({Unit})";
}

public sealed record UAssetBinarySaveResult(
    string OutputAssetPath,
    bool SplitExports,
    IReadOnlyList<string> OutputFiles,
    long AssetBytes,
    long TotalBytes,
    string Sha256,
    string Summary);

public sealed record UAssetJsonExportResult(
    string JsonPath,
    long Bytes,
    string Sha256,
    string Summary);

public sealed record UAssetJsonImportResult(
    string JsonPath,
    string OutputAssetPath,
    bool SplitExports,
    IReadOnlyList<string> OutputFiles,
    long AssetBytes,
    string Summary);

/// <summary>Result of renaming every FName reference that points at one name-map entry.</summary>
public sealed record UAssetReplaceReferencesResult(string OldName, string NewName, int ReplacedCount, string Summary);

/// <summary>One entry of the asset's Soft Object Path List.</summary>
public sealed record UAssetSoftObjectPathEntry(int Index, string Path);

/// <summary>One flattened row of the read-only asset/container overview tree.</summary>
public sealed record UAssetContainerRow(int Depth, string Kind, string Label, string Value)
{
    public string DisplayLabel => new string(' ', Math.Clamp(Depth, 0, 4) * 2) + Label;
}

/// <summary>Shape of a DataTable export without building the full recursive tree.</summary>
public sealed record UAssetDataTableShape(int RowCount, int ColumnCount, IReadOnlyList<string> ColumnNames);

/// <summary>Clipboard payload used to copy properties/rows/map entries between assets.</summary>
public sealed class UAssetClipboardPayload
{
    public int Version { get; set; } = 1;
    public string Kind { get; set; } = UAssetClipboardKinds.Property;
    public string SourceAsset { get; set; } = string.Empty;
    public string SourceExport { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? PropertyJson { get; set; }
    public string? KeyJson { get; set; }
    public string? ValueJson { get; set; }
}

public static class UAssetClipboardKinds
{
    public const string Property = "Property";
    public const string MapEntry = "MapEntry";
}

/// <summary>Snapshot used by the workbench undo/redo history.</summary>
public sealed record UAssetUndoSnapshot(string Json, bool IsDirty, string Description, int? DeltaExportIndex = null, string? DeltaPath = null)
{
    /// <summary>True when Json holds only one property value instead of the whole asset.</summary>
    public bool IsDelta => DeltaExportIndex is not null && !string.IsNullOrEmpty(DeltaPath);
}

/// <summary>Result of patching a .usmap file with UE version information.</summary>
public sealed record UsmapPatchResult(string SourcePath, string OutputPath, string BackupPath, string VersionLabel, string Summary);
