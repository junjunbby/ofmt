namespace OnyxStudio.Weapons.Models;

/// <summary>One column of a DataTable export document.</summary>
public sealed class UAssetDataTableColumn
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Addable property kind such as Float, Int, String, Struct, Array or Map.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>UAssetAPI property type text such as FloatProperty.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Struct/enum type hint for Struct, RawStruct, Enum and delegate columns.</summary>
    public string StructType { get; set; } = string.Empty;

    public override string ToString() => $"{Name} ({Kind}{(string.IsNullOrEmpty(StructType) ? string.Empty : " · " + StructType)})";
}

/// <summary>One row of a DataTable export document. Values are keyed by column name.</summary>
public sealed class UAssetDataTableRow
{
    public string Name { get; set; } = string.Empty;

    public Dictionary<string, string> Values { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Portable CSV/JSON representation of one DataTable export (lossless cell text).</summary>
public sealed class UAssetDataTableDocument
{
    public string RowStruct { get; set; } = string.Empty;

    public List<UAssetDataTableColumn> Columns { get; set; } = [];

    public List<UAssetDataTableRow> Rows { get; set; } = [];
}

public sealed record UAssetDataTableIssue(string Severity, string Code, string Message, string? Row = null, string? Column = null);

public sealed record UAssetDataTableValidationResult(
    bool IsValid,
    IReadOnlyList<UAssetDataTableIssue> Issues,
    string Summary)
{
    public int ErrorCount => Issues.Count(issue => string.Equals(issue.Severity, "Error", StringComparison.OrdinalIgnoreCase));

    public int WarningCount => Issues.Count(issue => string.Equals(issue.Severity, "Warning", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Options for importing a CSV/JSON DataTable document into an existing table export.</summary>
public sealed record UAssetDataTableImportOptions(
    bool AddMissingColumns = false,
    bool CreateMissingRows = false)
{
    public static UAssetDataTableImportOptions Default { get; } = new();
}

public sealed record UAssetDataTableImportResult(
    int RowsUpdated,
    int RowsAdded,
    int ColumnsAdded,
    IReadOnlyList<string> Warnings,
    string Summary);

public sealed record UAssetDataTableExportResult(
    string Format,
    string? OutputPath,
    int RowCount,
    int ColumnCount,
    string Summary);
