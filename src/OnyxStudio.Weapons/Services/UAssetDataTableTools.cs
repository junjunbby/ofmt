using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using OnyxStudio.Weapons.Models;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// DataTable tools that work on a loaded <see cref="UAssetWorkbench"/>: CSV/JSON export and import,
/// column rename/delete, row rename/duplicate and validation. Callers that expose mutation methods
/// in <see cref="UAssetWorkbench"/> must mark the workbench dirty; import calls the public
/// workbench methods for added rows/columns and scalar cells, so those changes already mark it dirty.
/// </summary>
public static class UAssetDataTableTools
{
    private static readonly JsonSerializerOptions DocumentJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly HashSet<string> ComplexKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "Struct", "Array", "Set", "Map",
    };

    // ----------------------------------------------------------------- read / export

    /// <summary>Reads a DataTable export into a portable document. Complex cells contain UAssetAPI property JSON.</summary>
    public static UAssetDataTableDocument ReadDocument(UAssetWorkbench workbench, int exportIndex)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        var table = GetTable(workbench, exportIndex);
        var columns = CollectColumns(table);
        var columnMetadata = new List<UAssetDataTableColumn>(columns.Count);
        foreach (var column in columns)
        {
            var sample = FindField(table, column) ?? throw new InvalidOperationException(
                $"Column '{column}' has no property in this DataTable. Run validation and repair the table first.");
            columnMetadata.Add(new UAssetDataTableColumn
            {
                Name = column,
                Kind = KindOf(sample),
                Type = sample.PropertyType?.ToString() ?? sample.GetType().Name,
                StructType = StructTypeOf(sample),
            });
        }

        var rows = new List<UAssetDataTableRow>(table.Table!.Data.Count);
        foreach (var row in table.Table.Data)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var column in columns)
            {
                var field = row.Value?.FirstOrDefault(item => string.Equals(item.Name?.ToString(), column, StringComparison.Ordinal));
                values[column] = field is null ? string.Empty : FormatCell(workbench.Asset, field);
            }

            rows.Add(new UAssetDataTableRow
            {
                Name = row.Name?.ToString() ?? string.Empty,
                Values = values,
            });
        }

        return new UAssetDataTableDocument
        {
            RowStruct = GetRowStruct(table),
            Columns = columnMetadata,
            Rows = rows,
        };
    }

    /// <summary>Serializes the DataTable as CSV text (header RowName, columns; RFC 4180 quoting).</summary>
    public static string ExportCsv(UAssetWorkbench workbench, int exportIndex)
    {
        var document = ReadDocument(workbench, exportIndex);
        var builder = new StringBuilder();
        var header = new List<string> { "RowName" };
        header.AddRange(document.Columns.Select(column => column.Name));
        builder.Append(string.Join(",", header.Select(EscapeCsvCell))).Append("\r\n");
        foreach (var row in document.Rows)
        {
            var cells = new List<string> { row.Name };
            cells.AddRange(document.Columns.Select(column => row.Values.TryGetValue(column.Name, out var value) ? value : string.Empty));
            builder.Append(string.Join(",", cells.Select(EscapeCsvCell))).Append("\r\n");
        }

        return builder.ToString();
    }

    /// <summary>Serializes the DataTable as a JSON document (row struct, column metadata, rows with cell text).</summary>
    public static string ExportJson(UAssetWorkbench workbench, int exportIndex)
    {
        var document = ReadDocument(workbench, exportIndex);
        return JsonSerializer.Serialize(document, DocumentJsonOptions);
    }

    public static UAssetDataTableExportResult ExportCsvFile(UAssetWorkbench workbench, int exportIndex, string outputPath, bool overwrite = false)
    {
        var document = ReadDocument(workbench, exportIndex);
        var text = ExportCsvFromDocument(document);
        var fullPath = WriteTextFile(workbench, outputPath, ".csv", text, overwrite, "CSV");
        return new UAssetDataTableExportResult(
            "CSV",
            fullPath,
            document.Rows.Count,
            document.Columns.Count,
            $"Exported {document.Rows.Count} row(s) and {document.Columns.Count} column(s) to CSV: {fullPath}");
    }

    public static UAssetDataTableExportResult ExportJsonFile(UAssetWorkbench workbench, int exportIndex, string outputPath, bool overwrite = false)
    {
        var document = ReadDocument(workbench, exportIndex);
        var text = JsonSerializer.Serialize(document, DocumentJsonOptions);
        var fullPath = WriteTextFile(workbench, outputPath, ".json", text, overwrite, "JSON");
        return new UAssetDataTableExportResult(
            "JSON",
            fullPath,
            document.Rows.Count,
            document.Columns.Count,
            $"Exported {document.Rows.Count} row(s) and {document.Columns.Count} column(s) to JSON: {fullPath}");
    }

    private static string ExportCsvFromDocument(UAssetDataTableDocument document)
    {
        var builder = new StringBuilder();
        var header = new List<string> { "RowName" };
        header.AddRange(document.Columns.Select(column => column.Name));
        builder.Append(string.Join(",", header.Select(EscapeCsvCell))).Append("\r\n");
        foreach (var row in document.Rows)
        {
            var cells = new List<string> { row.Name };
            cells.AddRange(document.Columns.Select(column => row.Values.TryGetValue(column.Name, out var value) ? value : string.Empty));
            builder.Append(string.Join(",", cells.Select(EscapeCsvCell))).Append("\r\n");
        }

        return builder.ToString();
    }

    // ----------------------------------------------------------------- parse

    public static UAssetDataTableDocument ParseCsv(string csvText)
    {
        if (string.IsNullOrWhiteSpace(csvText))
        {
            throw new InvalidDataException("The CSV is empty. Use a header row starting with RowName followed by the column names, then one row per DataTable row.");
        }

        var records = ParseCsvRecords(csvText);
        if (records.Count == 0)
        {
            throw new InvalidDataException("The CSV has no header row. Use a header row starting with RowName followed by the column names.");
        }

        var header = records[0];
        if (header.Count == 0 || header[0].Trim().TrimStart('\uFEFF').Length == 0)
        {
            throw new InvalidDataException("The CSV header is empty. The first column must be named RowName.");
        }

        header[0] = header[0].Trim().TrimStart('\uFEFF');
        if (!string.Equals(header[0], "RowName", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"The CSV header starts with '{header[0]}'. The first column must be named RowName so each row has a row name.");
        }

        var seenColumns = new HashSet<string>(StringComparer.Ordinal);
        var columns = new List<UAssetDataTableColumn>();
        for (var i = 1; i < header.Count; i++)
        {
            var name = header[i].Trim();
            if (name.Length == 0)
            {
                throw new InvalidDataException($"The CSV header has an empty column name at position {i + 1}. Remove the empty column or give it a name.");
            }

            if (string.Equals(name, "RowName", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The CSV header contains RowName more than once. RowName is only allowed as the first column.");
            }

            if (!seenColumns.Add(name))
            {
                throw new InvalidDataException($"The CSV header contains the column '{name}' more than once. Rename or remove the duplicate column.");
            }

            columns.Add(new UAssetDataTableColumn { Name = name });
        }

        if (columns.Count == 0)
        {
            throw new InvalidDataException("The CSV header has no data columns. Add at least one column after RowName.");
        }

        var rows = new List<UAssetDataTableRow>();
        for (var recordIndex = 1; recordIndex < records.Count; recordIndex++)
        {
            var fields = records[recordIndex];
            if (fields.Count == 1 && fields[0].Length == 0)
            {
                continue; // blank line
            }

            if (fields.Count > header.Count)
            {
                throw new InvalidDataException(
                    $"CSV row {recordIndex + 1} has {fields.Count} values but the header has {header.Count} columns. Quote values that contain commas or line breaks.");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
            {
                var fieldIndex = columnIndex + 1;
                values[columns[columnIndex].Name] = fieldIndex < fields.Count ? fields[fieldIndex] : string.Empty;
            }

            rows.Add(new UAssetDataTableRow
            {
                Name = fields.Count > 0 ? fields[0] : string.Empty,
                Values = values,
            });
        }

        return new UAssetDataTableDocument { Columns = columns, Rows = rows };
    }

    public static UAssetDataTableDocument ParseJson(string jsonText)
    {
        if (string.IsNullOrWhiteSpace(jsonText))
        {
            throw new InvalidDataException("The DataTable JSON is empty. Export the table as JSON and edit the copy.");
        }

        UAssetDataTableDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<UAssetDataTableDocument>(jsonText, DocumentJsonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"The DataTable JSON could not be read: {exception.Message} Use the structure produced by EXPORT JSON (rowStruct, columns, rows).",
                exception);
        }

        if (document is null)
        {
            throw new InvalidDataException("The DataTable JSON is empty. Export the table as JSON and edit the copy.");
        }

        document.Columns ??= [];
        document.Rows ??= [];
        foreach (var column in document.Columns)
        {
            column.Name = (column.Name ?? string.Empty).Trim();
            column.Kind = (column.Kind ?? string.Empty).Trim();
            column.Type = (column.Type ?? string.Empty).Trim();
            column.StructType = (column.StructType ?? string.Empty).Trim();
        }

        foreach (var row in document.Rows)
        {
            row.Name ??= string.Empty;
            row.Values ??= new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return document;
    }

    // ----------------------------------------------------------------- validation

    /// <summary>Validates row names, column consistency, duplicate columns and duplicate rows without changing the asset.</summary>
    public static UAssetDataTableValidationResult Validate(UAssetWorkbench workbench, int exportIndex)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        var table = GetTable(workbench, exportIndex);
        var issues = new List<UAssetDataTableIssue>();
        var rows = table.Table!.Data;
        var exportName = table.ObjectName?.ToString() ?? $"Export +{exportIndex + 1}";

        if (rows.Count == 0)
        {
            issues.Add(new UAssetDataTableIssue(
                "Error", "EmptyTable", "The DataTable has no rows. Add a row with + ROW or asset add-row before validating or exporting."));
        }

        var unionColumns = new List<string>();
        var unionSeen = new HashSet<string>(StringComparer.Ordinal);
        var seenRowNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var columnTypes = new Dictionary<string, (string Type, string Kind, string Row)>(StringComparer.Ordinal);
        var hasAnyField = false;

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var rowName = row.Name?.ToString() ?? string.Empty;
            var rowPath = $"Rows[{rowIndex}]";
            if (string.IsNullOrWhiteSpace(rowName))
            {
                issues.Add(new UAssetDataTableIssue("Error", "EmptyRowName", $"{rowPath} has an empty row name. Give every row a unique name.", rowPath));
            }
            else if (seenRowNames.TryGetValue(rowName, out var firstIndex))
            {
                issues.Add(new UAssetDataTableIssue(
                    "Error", "DuplicateRow", $"Row '{rowName}' appears more than once (Rows[{firstIndex}] and {rowPath}). Rename or delete the duplicate row.", rowName));
            }
            else
            {
                seenRowNames[rowName] = rowIndex;
            }

            var rowFields = row.Value ?? [];
            var seenFields = new HashSet<string>(StringComparer.Ordinal);
            var thisRowColumns = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in rowFields)
            {
                hasAnyField = true;
                var columnName = field.Name?.ToString() ?? string.Empty;
                if (columnName.Length == 0)
                {
                    issues.Add(new UAssetDataTableIssue("Error", "EmptyColumnName", $"{rowPath} has a field with an empty name. Rename or delete the field.", rowName));
                    continue;
                }

                if (!seenFields.Add(columnName))
                {
                    issues.Add(new UAssetDataTableIssue(
                        "Error", "DuplicateColumn", $"Row '{rowName}' has the column '{columnName}' more than once. Delete or rename the duplicate field.", rowName, columnName));
                }

                thisRowColumns.Add(columnName);
                if (unionSeen.Add(columnName))
                {
                    unionColumns.Add(columnName);
                }

                var type = field.PropertyType?.ToString() ?? field.GetType().Name;
                var kind = KindOf(field);
                if (columnTypes.TryGetValue(columnName, out var known))
                {
                    if (!string.Equals(known.Type, type, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(known.Kind, kind, StringComparison.OrdinalIgnoreCase))
                    {
                        issues.Add(new UAssetDataTableIssue(
                            "Error", "ColumnTypeMismatch",
                            $"Row '{rowName}', column '{columnName}' uses {type} ({kind}), but row '{known.Row}' uses {known.Type} ({known.Kind}). Every row must use the same property type for a column.",
                            rowName, columnName));
                    }
                }
                else
                {
                    columnTypes[columnName] = (type, kind, rowName);
                }
            }

            var missing = unionColumns.Where(column => !thisRowColumns.Contains(column)).ToList();
            if (missing.Count > 0)
            {
                issues.Add(new UAssetDataTableIssue(
                    "Error", "MissingColumn",
                    $"Row '{rowName}' is missing column(s): {string.Join(", ", missing)}. Add the field(s) or add the column to every row with + COLUMN.",
                    rowName));
            }
        }

        if (rows.Count > 0 && !hasAnyField)
        {
            issues.Add(new UAssetDataTableIssue(
                "Error", "NoColumns", "The DataTable has rows but no columns. Add a column with + COLUMN before validating."));
        }

        // A missing column in earlier rows only becomes visible after a later row introduced it.
        if (unionColumns.Count > 0)
        {
            for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                var row = rows[rowIndex];
                var rowName = row.Name?.ToString() ?? string.Empty;
                var present = (row.Value ?? []).Select(field => field.Name?.ToString() ?? string.Empty).ToHashSet(StringComparer.Ordinal);
                var missing = unionColumns.Where(column => !present.Contains(column)).ToList();
                if (missing.Count == 0)
                {
                    continue;
                }

                var alreadyReported = issues.Any(issue =>
                    issue.Code == "MissingColumn" && string.Equals(issue.Row, rowName, StringComparison.Ordinal) && missing.All(column => issue.Message.Contains(column, StringComparison.Ordinal)));
                if (!alreadyReported)
                {
                    issues.Add(new UAssetDataTableIssue(
                        "Error", "MissingColumn",
                        $"Row '{rowName}' is missing column(s): {string.Join(", ", missing)}. Add the field(s) or add the column to every row with + COLUMN.",
                        rowName));
                }
            }
        }

        var errors = issues.Count(issue => issue.Severity == "Error");
        var warnings = issues.Count(issue => issue.Severity == "Warning");
        var summary = errors == 0 && warnings == 0
            ? $"DataTable '{exportName}' is valid: {rows.Count} row(s), {unionColumns.Count} column(s)."
            : $"DataTable '{exportName}' has {errors} error(s) and {warnings} warning(s) ({rows.Count} row(s), {unionColumns.Count} column(s)). {issues[0].Message}";
        return new UAssetDataTableValidationResult(errors == 0, issues, summary);
    }

    // ----------------------------------------------------------------- column / row edits

    /// <summary>Renames a column in every row. The caller must mark the workbench dirty.</summary>
    public static string RenameColumn(UAssetWorkbench workbench, int exportIndex, string oldName, string newName)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        var table = GetTable(workbench, exportIndex);
        var oldClean = ValidateName(oldName, "old column name");
        var newClean = ValidateName(newName, "new column name");
        if (string.Equals(oldClean, newClean, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The column is already named '{oldClean}'. Enter a different new name. Nothing was changed.");
        }

        if (FindField(table, newClean) is not null)
        {
            throw new InvalidOperationException($"A column named '{newClean}' already exists. Choose a different name. Nothing was changed.");
        }

        var affectedRows = 0;
        var renamedFields = 0;
        foreach (var row in table.Table!.Data)
        {
            var touched = false;
            foreach (var field in row.Value ?? [])
            {
                if (!string.Equals(field.Name?.ToString(), oldClean, StringComparison.Ordinal))
                {
                    continue;
                }

                field.Name = NewName(workbench.Asset, newClean);
                renamedFields++;
                touched = true;
            }

            if (touched)
            {
                affectedRows++;
            }
        }

        if (renamedFields == 0)
        {
            throw new InvalidOperationException(
                $"No column named '{oldClean}' exists in this DataTable. Existing columns: {string.Join(", ", CollectColumns(table))}. Nothing was changed.");
        }

        return $"Renamed column '{oldClean}' to '{newClean}' in {affectedRows} row(s).";
    }

    /// <summary>Deletes a column from every row. The caller must mark the workbench dirty.</summary>
    public static string DeleteColumn(UAssetWorkbench workbench, int exportIndex, string name)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        var table = GetTable(workbench, exportIndex);
        var clean = ValidateName(name, "column name");
        var affectedRows = 0;
        var removedFields = 0;
        foreach (var row in table.Table!.Data)
        {
            if (row.Value is null)
            {
                continue;
            }

            var removed = row.Value.RemoveAll(field => string.Equals(field.Name?.ToString(), clean, StringComparison.Ordinal));
            if (removed > 0)
            {
                affectedRows++;
                removedFields += removed;
            }
        }

        if (removedFields == 0)
        {
            throw new InvalidOperationException(
                $"No column named '{clean}' exists in this DataTable. Existing columns: {string.Join(", ", CollectColumns(table))}. Nothing was changed.");
        }

        return $"Deleted column '{clean}' from {affectedRows} row(s) ({removedFields} field(s)).";
    }

    /// <summary>Renames one row. The caller must mark the workbench dirty.</summary>
    public static string RenameRow(UAssetWorkbench workbench, int exportIndex, string oldRowName, string newRowName)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        var table = GetTable(workbench, exportIndex);
        var oldClean = ValidateName(oldRowName, "old row name");
        var newClean = ValidateName(newRowName, "new row name");
        if (string.Equals(oldClean, newClean, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The row is already named '{oldClean}'. Enter a different new name. Nothing was changed.");
        }

        var rows = table.Table!.Data;
        var row = rows.FirstOrDefault(candidate => string.Equals(candidate.Name?.ToString(), oldClean, StringComparison.Ordinal))
            ?? throw new InvalidOperationException(
                $"No row named '{oldClean}' exists in this DataTable. Existing rows: {string.Join(", ", rows.Select(candidate => candidate.Name?.ToString()))}. Nothing was changed.");
        if (rows.Any(candidate => string.Equals(candidate.Name?.ToString(), newClean, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"A row named '{newClean}' already exists. Choose a different name. Nothing was changed.");
        }

        row.Name = NewName(workbench.Asset, newClean);
        return $"Renamed row '{oldClean}' to '{newClean}'.";
    }

    /// <summary>Duplicates a row (deep clone) with an optional new name. Uses the workbench DuplicateNode API.</summary>
    public static string DuplicateRow(UAssetWorkbench workbench, int exportIndex, string rowName, string? newRowName = null)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        var table = GetTable(workbench, exportIndex);
        var clean = ValidateName(rowName, "row name");
        var rows = table.Table!.Data;
        var index = rows.FindIndex(candidate => string.Equals(candidate.Name?.ToString(), clean, StringComparison.Ordinal));
        if (index < 0)
        {
            throw new InvalidOperationException(
                $"No row named '{clean}' exists in this DataTable. Existing rows: {string.Join(", ", rows.Select(candidate => candidate.Name?.ToString()))}. Nothing was changed.");
        }

        string? requested = null;
        if (!string.IsNullOrWhiteSpace(newRowName))
        {
            requested = ValidateName(newRowName, "new row name");
            if (rows.Any(candidate => string.Equals(candidate.Name?.ToString(), requested, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException($"A row named '{requested}' already exists. Choose a different name. Nothing was changed.");
            }
        }

        var message = workbench.DuplicateNode(exportIndex, $"Rows[{index}]");
        var duplicated = rows[Math.Min(index + 1, rows.Count - 1)];
        if (requested is not null)
        {
            var actualName = duplicated.Name?.ToString() ?? string.Empty;
            duplicated.Name = NewName(workbench.Asset, requested);
            return $"Duplicated row '{clean}' as '{requested}' at Rows[{index + 1}].";
        }

        return message;
    }

    // ----------------------------------------------------------------- import

    public static UAssetDataTableImportResult ImportCsv(
        UAssetWorkbench workbench,
        int exportIndex,
        string csvText,
        UAssetDataTableImportOptions? options = null)
    {
        var document = ParseCsv(csvText);
        return ImportDocument(workbench, exportIndex, document, options);
    }

    public static UAssetDataTableImportResult ImportCsvFile(
        UAssetWorkbench workbench,
        int exportIndex,
        string inputPath,
        UAssetDataTableImportOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new InvalidOperationException("Choose a CSV file to import.");
        }

        var full = Path.GetFullPath(inputPath);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"CSV file not found: {full}. Export the table first or choose the right file.", full);
        }

        return ImportCsv(workbench, exportIndex, File.ReadAllText(full, Encoding.UTF8), options);
    }

    public static UAssetDataTableImportResult ImportJson(
        UAssetWorkbench workbench,
        int exportIndex,
        string jsonText,
        UAssetDataTableImportOptions? options = null)
    {
        var document = ParseJson(jsonText);
        return ImportDocument(workbench, exportIndex, document, options);
    }

    public static UAssetDataTableImportResult ImportJsonFile(
        UAssetWorkbench workbench,
        int exportIndex,
        string inputPath,
        UAssetDataTableImportOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new InvalidOperationException("Choose a JSON file to import.");
        }

        var full = Path.GetFullPath(inputPath);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"DataTable JSON file not found: {full}. Export the table first or choose the right file.", full);
        }

        return ImportJson(workbench, exportIndex, File.ReadAllText(full, Encoding.UTF8), options);
    }

    /// <summary>
    /// Validates the whole document first and then applies it. On any validation error the table stays
    /// untouched. Existing columns must all be present in the document (full table import); new columns
    /// require <see cref="UAssetDataTableImportOptions.AddMissingColumns"/> and new rows require
    /// <see cref="UAssetDataTableImportOptions.CreateMissingRows"/>.
    /// </summary>
    public static UAssetDataTableImportResult ImportDocument(
        UAssetWorkbench workbench,
        int exportIndex,
        UAssetDataTableDocument document,
        UAssetDataTableImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(workbench);
        ArgumentNullException.ThrowIfNull(document);
        options ??= UAssetDataTableImportOptions.Default;
        var table = GetTable(workbench, exportIndex);
        var asset = workbench.Asset;
        var rows = table.Table!.Data;

        if (document.Rows.Count == 0)
        {
            throw new InvalidOperationException("The document contains no rows. Add at least one row to the CSV/JSON before importing. Nothing was changed.");
        }

        var documentColumns = ValidateDocumentShape(document);
        var existingColumns = CollectColumns(table);
        var existingSet = existingColumns.ToHashSet(StringComparer.Ordinal);

        var missingInDocument = existingColumns.Where(column => !documentColumns.Contains(column, StringComparer.Ordinal)).ToList();
        if (missingInDocument.Count > 0)
        {
            throw new InvalidOperationException(
                $"The document is missing column(s) present in the DataTable: {string.Join(", ", missingInDocument)}. Export the table as CSV/JSON, edit the copy and import the complete table. Nothing was changed.");
        }

        var newColumns = documentColumns.Where(column => !existingSet.Contains(column)).ToList();
        if (newColumns.Count > 0 && !options.AddMissingColumns)
        {
            throw new InvalidOperationException(
                $"The document contains column(s) that are not in the DataTable: {string.Join(", ", newColumns)}. Add them with AddMissingColumns (CLI: --add-columns) or remove the column(s). Nothing was changed.");
        }

        var existingRowNames = rows.Select(row => row.Name?.ToString() ?? string.Empty).ToList();
        var existingRowSet = existingRowNames.ToHashSet(StringComparer.Ordinal);
        var missingRows = document.Rows.Where(row => !existingRowSet.Contains(row.Name)).ToList();
        if (missingRows.Count > 0 && !options.CreateMissingRows)
        {
            throw new InvalidOperationException(
                $"The document contains row(s) that are not in the DataTable: {string.Join(", ", missingRows.Select(row => row.Name))}. Add them with CreateMissingRows (CLI: --create-rows) or remove the row(s). Nothing was changed.");
        }

        // Resolve every column's target property template and kind before validating cells.
        var templates = new Dictionary<string, PropertyData>(StringComparer.Ordinal);
        foreach (var column in documentColumns)
        {
            if (existingSet.Contains(column))
            {
                var fields = rows.Select(row => row.Value?.FirstOrDefault(field => string.Equals(field.Name?.ToString(), column, StringComparison.Ordinal)))
                    .Where(field => field is not null)
                    .Cast<PropertyData>()
                    .ToList();
                if (fields.Count == 0)
                {
                    throw new InvalidOperationException($"Column '{column}' has no property in any row. Repair the table first. Nothing was changed.");
                }

                var firstType = fields[0].PropertyType?.ToString() ?? fields[0].GetType().Name;
                var mismatch = fields.FirstOrDefault(field => !string.Equals(field.PropertyType?.ToString(), firstType, StringComparison.OrdinalIgnoreCase));
                if (mismatch is not null)
                {
                    throw new InvalidOperationException(
                        $"Column '{column}' uses different property types across rows ({firstType} and {mismatch.PropertyType}). Run validation and make every row use the same type before importing. Nothing was changed.");
                }

                templates[column] = fields[0];
            }
        }

        var plan = new List<(UAssetDataTableRow Row, bool IsNew, Dictionary<string, string> Cells)>();
        var newColumnKinds = new Dictionary<string, (string Kind, string StructType)>(StringComparer.Ordinal);
        var warnings = new List<string>();
        foreach (var column in newColumns)
        {
            var metadata = document.Columns.FirstOrDefault(item => string.Equals(item.Name, column, StringComparison.Ordinal));
            var cells = document.Rows.Select(row => row.Values.TryGetValue(column, out var value) ? value : string.Empty);
            var inferred = InferKind(cells);
            var kind = string.IsNullOrWhiteSpace(metadata?.Kind) ? inferred.Kind : NormalizeDocumentKind(metadata!.Kind);
            if (string.IsNullOrWhiteSpace(kind))
            {
                kind = inferred.Kind;
            }

            var structType = metadata?.StructType ?? string.Empty;
            if (string.IsNullOrWhiteSpace(metadata?.Kind) || !string.Equals(kind, inferred.Kind, StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"Column '{column}' does not exist yet; it will be added as {kind} (inferred from the cell values).");
            }
            else
            {
                warnings.Add($"Column '{column}' does not exist yet; it will be added as {kind}.");
            }

            newColumnKinds[column] = (kind, structType);
        }

        // Validate every cell before any mutation.
        var rowErrors = new List<string>();
        foreach (var docRow in document.Rows)
        {
            var isNew = !existingRowSet.Contains(docRow.Name);
            var targetRow = isNew ? null : rows.First(row => string.Equals(row.Name?.ToString(), docRow.Name, StringComparison.Ordinal));
            foreach (var column in documentColumns)
            {
                if (!docRow.Values.TryGetValue(column, out var cell))
                {
                    rowErrors.Add($"Row '{docRow.Name}', column '{column}': the value is missing in the document. Add the key with an empty string if the cell should stay empty.");
                    continue;
                }

                string kind;
                string structType;
                PropertyData? template;
                if (newColumnKinds.TryGetValue(column, out var newMeta))
                {
                    kind = newMeta.Kind;
                    structType = newMeta.StructType;
                    template = null;
                }
                else
                {
                    template = templates[column];
                    kind = KindOf(template);
                    structType = StructTypeOf(template);
                }

                var error = ValidateCell(asset, kind, structType, template, cell, targetRow is not null && !isNew ? targetRow : null, docRow.Name, column);
                if (error is not null)
                {
                    rowErrors.Add(error);
                }
            }
        }

        if (newColumnKinds.Values.Any(meta => string.Equals(meta.Kind, "Enum", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(meta.StructType)) ||
            newColumnKinds.Values.Any(meta => string.Equals(meta.Kind, "Struct", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(meta.StructType)) ||
            newColumnKinds.Values.Any(meta => string.Equals(meta.Kind, "RawStruct", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(meta.StructType)))
        {
            rowErrors.Add("A new Enum/Struct/RawStruct column needs a structType value in the JSON columns. Add it or remove that column.");
        }

        if (rowErrors.Count > 0)
        {
            var preview = string.Join(" ", rowErrors.Take(5));
            var more = rowErrors.Count > 5 ? $" (+{rowErrors.Count - 5} more)" : string.Empty;
            throw new InvalidOperationException(
                $"The document has {rowErrors.Count} invalid cell(s): {preview}{more} Fix the document and import again. Nothing was changed.");
        }

        var originalRowsJson = rows.Select(row => asset.SerializeJsonObject(row, false)).ToList();
        var rowsUpdated = 0;
        var rowsAdded = 0;
        var columnsAdded = 0;
        var appliedCells = 0;
        var firstExistingRowPath = rows.Count > 0 ? "Rows[0]" : null;
        var rowStruct = GetRowStruct(table);
        try
        {
            foreach (var column in newColumns)
            {
                var meta = newColumnKinds[column];
                workbench.AddTableColumn(exportIndex, column, meta.Kind, null, string.IsNullOrWhiteSpace(meta.StructType) ? null : meta.StructType);
                columnsAdded++;
            }

            foreach (var docRow in document.Rows)
            {
                if (existingRowSet.Contains(docRow.Name))
                {
                    continue;
                }

                workbench.AddTableRow(exportIndex, docRow.Name, rows.Count > 0 ? "Rows[0]" : null, rowStruct);
                rowsAdded++;
            }

            // Ensure every target row has every document column. New rows created from Rows[0] may miss columns that
            // only some existing rows had; copy the field template before writing values.
            foreach (var docRow in document.Rows)
            {
                var row = rows.First(candidate => string.Equals(candidate.Name?.ToString(), docRow.Name, StringComparison.Ordinal));
                row.Value ??= [];
                foreach (var column in documentColumns)
                {
                    if (row.Value.Any(field => string.Equals(field.Name?.ToString(), column, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    PropertyData template;
                    if (templates.TryGetValue(column, out var existingTemplate))
                    {
                        template = existingTemplate;
                    }
                    else
                    {
                        // A freshly added column exists in every row once AddTableColumn ran.
                        template = rows.SelectMany(candidate => candidate.Value ?? [])
                            .First(field => string.Equals(field.Name?.ToString(), column, StringComparison.Ordinal));
                    }

                    var clone = CloneProperty(asset, template);
                    clone.Name = NewName(asset, column);
                    row.Value.Add(clone);
                }
            }

            foreach (var docRow in document.Rows)
            {
                var row = rows.First(candidate => string.Equals(candidate.Name?.ToString(), docRow.Name, StringComparison.Ordinal));
                var rowIndex = rows.IndexOf(row);
                foreach (var column in documentColumns)
                {
                    var cell = docRow.Values[column];
                    var fieldIndex = row.Value!.FindIndex(field => string.Equals(field.Name?.ToString(), column, StringComparison.Ordinal));
                    if (fieldIndex < 0)
                    {
                        throw new InvalidOperationException($"Column '{column}' could not be attached to row '{docRow.Name}'.");
                    }

                    var field = row.Value[fieldIndex];
                    var kind = KindOf(field);
                    if (UsesJsonPropertyCell(asset, field, kind))
                    {
                        var replacement = asset.DeserializeJsonObject<PropertyData>(cell);
                        if (replacement is null)
                        {
                            throw new InvalidOperationException($"The JSON value for '{docRow.Name}'/'{column}' is empty.");
                        }

                        AdoptNames(asset, replacement);
                        replacement.Name = NewName(asset, column);
                        row.Value[fieldIndex] = replacement;
                        appliedCells++;
                    }
                    else
                    {
                        workbench.SetValue(exportIndex, $"Rows[{rowIndex}]/Fields[{fieldIndex}]", cell);
                        appliedCells++;
                    }
                }

                if (existingRowSet.Contains(docRow.Name))
                {
                    rowsUpdated++;
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            try
            {
                rows.Clear();
                foreach (var json in originalRowsJson)
                {
                    var restored = asset.DeserializeJsonObject<StructPropertyData>(json);
                    if (restored is not null)
                    {
                        rows.Add(restored);
                    }
                }
            }
            catch (Exception restoreException) when (restoreException is not OutOfMemoryException)
            {
                throw new InvalidOperationException(
                    $"Importing the document failed ({exception.Message}) and the in-memory table could not be fully restored ({restoreException.Message}). Reopen the asset without saving; the source file on disk is unchanged.",
                    exception);
            }

            throw new InvalidOperationException(
                $"Importing the document failed: {exception.Message} The in-memory table was restored; nothing was changed.",
                exception);
        }

        var summary = $"Imported {document.Rows.Count} row(s) ({rowsUpdated} updated, {rowsAdded} added), {appliedCells} cell(s), {columnsAdded} new column(s).";
        if (warnings.Count > 0)
        {
            summary += " " + warnings[0];
        }

        return new UAssetDataTableImportResult(rowsUpdated, rowsAdded, columnsAdded, warnings, summary);
    }

    // ----------------------------------------------------------------- internals

    private static DataTableExport GetTable(UAssetWorkbench workbench, int exportIndex)
    {
        var exports = workbench.Asset.Exports;
        if (exports is null || exportIndex < 0 || exportIndex >= exports.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(exportIndex), $"Export {exportIndex} does not exist (exports: {exports?.Count ?? 0}).");
        }

        if (exports[exportIndex] is not DataTableExport table || table.Table?.Data is null)
        {
            throw new InvalidOperationException(
                $"Export +{exportIndex + 1} '{exports[exportIndex].ObjectName}' is not a DataTable export with rows. Select a DataTable export first.");
        }

        return table;
    }

    private static string GetRowStruct(DataTableExport table)
    {
        foreach (var property in table.Data ?? [])
        {
            if (string.Equals(property.Name?.ToString(), "RowStruct", StringComparison.Ordinal) && property is ObjectPropertyData objectData && objectData.Value is not null && objectData.Value.IsImport())
            {
                try
                {
                    return objectData.ToImport(table.Asset).ObjectName?.ToString() ?? "Generic";
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                }
            }
        }

        return table.Table?.Data?.FirstOrDefault()?.StructType?.ToString() ?? "Generic";
    }

    private static List<string> CollectColumns(DataTableExport table)
    {
        var columns = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in table.Table?.Data ?? [])
        {
            foreach (var field in row.Value ?? [])
            {
                var name = field.Name?.ToString() ?? string.Empty;
                if (name.Length > 0 && seen.Add(name))
                {
                    columns.Add(name);
                }
            }
        }

        return columns;
    }

    private static PropertyData? FindField(DataTableExport table, string column)
    {
        foreach (var row in table.Table?.Data ?? [])
        {
            foreach (var field in row.Value ?? [])
            {
                if (string.Equals(field.Name?.ToString(), column, StringComparison.Ordinal))
                {
                    return field;
                }
            }
        }

        return null;
    }

    private static string KindOf(PropertyData property) => property switch
    {
        BoolPropertyData => "Bool",
        BytePropertyData byteData => byteData.ByteType == BytePropertyType.FName ? "Enum" : "Byte",
        Int8PropertyData => "Int8",
        Int16PropertyData => "Int16",
        IntPropertyData => "Int",
        Int64PropertyData => "Int64",
        UInt16PropertyData => "UInt16",
        UInt32PropertyData => "UInt32",
        UInt64PropertyData => "UInt64",
        FloatPropertyData => "Float",
        DoublePropertyData => "Double",
        EnumPropertyData => "Enum",
        NamePropertyData => "Name",
        StrPropertyData => "String",
        TextPropertyData => "Text",
        ObjectPropertyData => "Object",
        SoftObjectPropertyData => "SoftObject",
        SoftObjectPathPropertyData => "SoftObjectPath",
        AssetObjectPropertyData => "AssetObject",
        StructPropertyData => "Struct",
        RawStructPropertyData => "RawStruct",
        SetPropertyData => "Set",
        ArrayPropertyData => "Array",
        MapPropertyData => "Map",
        GameplayTagContainerPropertyData => "GameplayTagContainer",
        DelegatePropertyData => "Delegate",
        MulticastDelegatePropertyData => "MulticastDelegate",
        FieldPathPropertyData => "FieldPath",
        _ => property.PropertyType?.ToString() ?? property.GetType().Name,
    };

    private static string StructTypeOf(PropertyData property) => property switch
    {
        StructPropertyData structure => structure.StructType?.ToString() ?? string.Empty,
        RawStructPropertyData raw => raw.StructType?.ToString() ?? string.Empty,
        EnumPropertyData enumData => enumData.EnumType?.ToString() ?? string.Empty,
        BytePropertyData byteData when byteData.ByteType == BytePropertyType.FName => byteData.EnumType?.ToString() ?? string.Empty,
        _ => string.Empty,
    };

    private static bool UsesJsonPropertyCell(UAsset asset, PropertyData property, string kind)
    {
        if (ComplexKinds.Contains(kind))
        {
            return true;
        }

        if (property is TextPropertyData text && text.HistoryType is not (TextHistoryType.None or TextHistoryType.Base or TextHistoryType.StringTableEntry))
        {
            return true;
        }

        return property is not (BoolPropertyData or BytePropertyData or Int8PropertyData or Int16PropertyData or IntPropertyData or
            Int64PropertyData or UInt16PropertyData or UInt32PropertyData or UInt64PropertyData or FloatPropertyData or DoublePropertyData or
            EnumPropertyData or NamePropertyData or StrPropertyData or TextPropertyData or ObjectPropertyData or SoftObjectPropertyData or
            SoftObjectPathPropertyData or AssetObjectPropertyData or RawStructPropertyData or GameplayTagContainerPropertyData or
            DelegatePropertyData or MulticastDelegatePropertyData or FieldPathPropertyData);
    }

    private static string FormatCell(UAsset asset, PropertyData property)
    {
        var kind = KindOf(property);
        if (UsesJsonPropertyCell(asset, property, kind))
        {
            return asset.SerializeJsonObject(property, false);
        }

        return property switch
        {
            BoolPropertyData data => data.Value ? "true" : "false",
            BytePropertyData data when data.ByteType == BytePropertyType.FName => data.EnumValue?.ToString() ?? data.Value.ToString(CultureInfo.InvariantCulture),
            BytePropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            Int8PropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            Int16PropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            IntPropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            Int64PropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            UInt16PropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            UInt32PropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            UInt64PropertyData data => data.Value.ToString(CultureInfo.InvariantCulture),
            FloatPropertyData data => data.Value.ToString("G9", CultureInfo.InvariantCulture),
            DoublePropertyData data => data.Value.ToString("G17", CultureInfo.InvariantCulture),
            EnumPropertyData data => data.Value?.ToString() ?? "None",
            NamePropertyData data => data.Value?.ToString() ?? "None",
            StrPropertyData data => data.Value?.ToString() ?? string.Empty,
            TextPropertyData data => FormatText(data),
            ObjectPropertyData data => (data.Value?.Index ?? 0).ToString(CultureInfo.InvariantCulture),
            SoftObjectPropertyData data => FormatSoftPath(data.Value),
            SoftObjectPathPropertyData data => FormatSoftObjectPathProperty(data),
            AssetObjectPropertyData data => data.Value?.ToString() ?? string.Empty,
            RawStructPropertyData data => FormatHex(data.Value),
            GameplayTagContainerPropertyData data => data.Value is null ? string.Empty : string.Join(", ", data.Value.Select(tag => tag.ToString())),
            DelegatePropertyData data => FormatDelegate(data.Value),
            MulticastDelegatePropertyData data => data.Value is null ? string.Empty : string.Join(" | ", data.Value.Select(FormatDelegate)),
            FieldPathPropertyData data => FormatFieldPath(data.Value),
            _ => asset.SerializeJsonObject(property, false),
        };
    }

    private static string FormatText(TextPropertyData data)
    {
        if (data.HistoryType == TextHistoryType.StringTableEntry)
        {
            return $"{data.TableId?.ToString() ?? string.Empty}::{data.Value?.ToString() ?? string.Empty}";
        }

        return data.CultureInvariantString?.ToString() ?? data.Value?.ToString() ?? string.Empty;
    }

    private static string FormatSoftPath(FSoftObjectPath value)
    {
        try
        {
            var package = value.AssetPath.PackageName?.ToString();
            var asset = value.AssetPath.AssetName?.ToString();
            if (string.IsNullOrWhiteSpace(asset) || asset == "null")
            {
                asset = package;
            }
            else if (!string.IsNullOrWhiteSpace(package) && package != "null")
            {
                asset = package + "." + asset;
            }

            if (string.IsNullOrWhiteSpace(asset) || asset == "null")
            {
                return "None";
            }

            var sub = value.SubPathString?.ToString();
            if (!string.IsNullOrWhiteSpace(sub) && sub != "null")
            {
                asset += ":" + sub;
            }

            return asset;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return "None";
        }
    }

    private static string FormatSoftObjectPathProperty(SoftObjectPathPropertyData data)
    {
        if (data.Path is not null)
        {
            var text = data.Path.ToString();
            return string.IsNullOrEmpty(text) ? "None" : text;
        }

        return FormatSoftPath(data.Value);
    }

    private static string FormatDelegate(FDelegate? value) =>
        value is null ? "Object=0; Delegate=None" : $"Object={value.Object?.Index ?? 0}; Delegate={value.Delegate?.ToString() ?? "None"}";

    private static string FormatFieldPath(FFieldPath? path)
    {
        var owner = path?.ResolvedOwner?.Index ?? 0;
        var names = path?.Path is { Length: > 0 }
            ? string.Join(":", path.Path.Select(name => name?.ToString() ?? string.Empty))
            : string.Empty;
        return $"Owner={owner}; {names}";
    }

    private static string FormatHex(byte[]? bytes) =>
        bytes is null || bytes.Length == 0
            ? string.Empty
            : Convert.ToHexString(bytes).Chunk(2).Select(chunk => new string(chunk)).Aggregate((left, right) => left + " " + right);

    private static string? ValidateCell(
        UAsset asset,
        string kind,
        string structType,
        PropertyData? template,
        string cell,
        StructPropertyData? existingRow,
        string rowName,
        string columnName)
    {
        string? error = null;
        try
        {
            if (ComplexKinds.Contains(kind) || (template is not null && UsesJsonPropertyCell(asset, template, kind)))
            {
                var parsed = asset.DeserializeJsonObject<PropertyData>(cell);
                if (parsed is null)
                {
                    error = $"Row '{rowName}', column '{columnName}': the JSON value is empty. Enter a valid property JSON value.";
                }
                else if (template is not null && !string.Equals(parsed.PropertyType?.ToString(), template.PropertyType?.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    error = $"Row '{rowName}', column '{columnName}': the JSON value is {parsed.PropertyType}, but the column expects {template.PropertyType}. Use the property JSON exported for this column.";
                }
                else if (template is null && !ComplexKinds.Contains(kind) && parsed.PropertyType?.ToString() is not null)
                {
                    // JSON-only new column: accept any parsed property type; invalid JSON is caught above.
                }

                return error;
            }

            switch (kind)
            {
                case "Bool":
                    if (!bool.TryParse(cell.Trim(), out _) && cell.Trim().ToLowerInvariant() is not ("1" or "0" or "yes" or "no" or "on" or "off"))
                    {
                        error = $"Row '{rowName}', column '{columnName}': '{cell}' is not a Bool. Use true or false.";
                    }
                    break;
                case "Byte":
                    if (template is BytePropertyData { ByteType: BytePropertyType.FName })
                    {
                        if (string.IsNullOrWhiteSpace(cell)) error = $"Row '{rowName}', column '{columnName}': the enum value is empty. Enter a name.";
                    }
                    else if (!byte.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        error = $"Row '{rowName}', column '{columnName}': '{cell}' is not a Byte (0-255). Use a whole number from 0 to 255.";
                    }
                    break;
                case "Int8":
                    if (!sbyte.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) error = NumberError(rowName, columnName, cell, kind, "-128 to 127");
                    break;
                case "Int16":
                    if (!short.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) error = NumberError(rowName, columnName, cell, kind, "-32768 to 32767");
                    break;
                case "Int":
                    if (!int.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) error = NumberError(rowName, columnName, cell, kind, "about ±2.1 billion");
                    break;
                case "Int64":
                    if (!long.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) error = NumberError(rowName, columnName, cell, kind, "a 64-bit whole number");
                    break;
                case "UInt16":
                    if (!ushort.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) error = NumberError(rowName, columnName, cell, kind, "0 to 65535");
                    break;
                case "UInt32":
                    if (!uint.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) error = NumberError(rowName, columnName, cell, kind, "0 to about 4.29 billion");
                    break;
                case "UInt64":
                    if (!ulong.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) error = NumberError(rowName, columnName, cell, kind, "a 64-bit unsigned whole number");
                    break;
                case "Float":
                    if (!float.TryParse(cell.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var f) || float.IsNaN(f) || float.IsInfinity(f)) error = NumberError(rowName, columnName, cell, kind, "a decimal number such as 35.0");
                    break;
                case "Double":
                    if (!double.TryParse(cell.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var d) || double.IsNaN(d) || double.IsInfinity(d)) error = NumberError(rowName, columnName, cell, kind, "a decimal number such as 35.0");
                    break;
                case "Enum":
                    if (string.IsNullOrWhiteSpace(cell)) error = $"Row '{rowName}', column '{columnName}': the enum value is empty. Enter a name such as Legendary.";
                    break;
                case "Name":
                    if (string.IsNullOrWhiteSpace(cell)) error = $"Row '{rowName}', column '{columnName}': the Name value is empty. Enter a name (use None for an empty name).";
                    break;
                case "String":
                    break;
                case "Text":
                    if (template is TextPropertyData text)
                    {
                        if (text.HistoryType == TextHistoryType.StringTableEntry)
                        {
                            var raw = cell.Trim();
                            var separator = raw.IndexOf("::", StringComparison.Ordinal);
                            if (separator <= 0 || separator + 2 >= raw.Length)
                            {
                                error = $"Row '{rowName}', column '{columnName}': '{cell}' is not a string-table text. Use TableId::Key, for example ItemNames::Rifle_01.";
                            }
                        }
                    }
                    break;
                case "Object":
                    if (!int.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                    {
                        error = $"Row '{rowName}', column '{columnName}': '{cell}' is not a package index. Use 0 (null), a positive export index or a negative import index (for example -1).";
                    }
                    else if (index > (asset.Exports?.Count ?? 0) || -index > (asset.Imports?.Count ?? 0))
                    {
                        error = $"Row '{rowName}', column '{columnName}': package index {index} is outside this asset (exports: {asset.Exports?.Count ?? 0}, imports: {asset.Imports?.Count ?? 0}).";
                    }
                    break;
                case "SoftObject":
                case "SoftObjectPath":
                    error = ValidateSoftPath(cell, rowName, columnName);
                    break;
                case "AssetObject":
                    break;
                case "RawStruct":
                    ValidateHex(cell, rowName, columnName);
                    break;
                case "GameplayTagContainer":
                    break;
                case "Delegate":
                    ValidateDelegate(cell, asset, rowName, columnName, allowEmpty: false);
                    break;
                case "MulticastDelegate":
                    ValidateMulticast(cell, asset, rowName, columnName);
                    break;
                case "FieldPath":
                    ValidateFieldPath(cell, asset, rowName, columnName);
                    break;
                default:
                    error = $"Row '{rowName}', column '{columnName}': kind '{kind}' is not supported by the DataTable importer. Edit the cell in the workbench instead.";
                    break;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            error = $"Row '{rowName}', column '{columnName}': {exception.Message}";
        }

        return error;
    }

    private static string NumberError(string rowName, string columnName, string cell, string kind, string expected) =>
        $"Row '{rowName}', column '{columnName}': '{cell}' is not a valid {kind}. Enter {expected}.";

    private static string? ValidateSoftPath(string cell, string rowName, string columnName)
    {
        var text = cell.Trim().Trim('"');
        if (text.Length == 0 || text.Equals("None", StringComparison.OrdinalIgnoreCase) || text.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var colon = text.IndexOf(':');
        if (colon >= 0)
        {
            text = text[..colon];
        }

        var lastSlash = text.LastIndexOf('/');
        var lastDot = text.LastIndexOf('.');
        string packageName;
        string assetName;
        if (lastDot > lastSlash && lastDot < text.Length - 1)
        {
            packageName = text[..lastDot];
            assetName = text[(lastDot + 1)..];
        }
        else
        {
            packageName = text;
            assetName = lastSlash >= 0 ? text[(lastSlash + 1)..] : text;
        }

        if (packageName.Length == 0 || assetName.Length == 0)
        {
            return $"Row '{rowName}', column '{columnName}': '{cell}' is not a soft object path. Use /Game/Path/Asset.Asset or /Game/Path/Asset.Asset:SubObject.";
        }

        return null;
    }

    private static void ValidateHex(string cell, string rowName, string columnName)
    {
        var clean = new string(cell.Where(character => !char.IsWhiteSpace(character) && character != ',' && character != '-' && character != '_').ToArray());
        if (clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[2..];
        }

        if (clean.Length == 0)
        {
            return;
        }

        if (clean.Length % 2 != 0)
        {
            throw new InvalidOperationException(
                $"hex bytes need an even number of digits (got {clean.Length}). Enter pairs such as 01 02 FF; spaces are optional.");
        }

        if (clean.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new InvalidOperationException("RawStruct accepts hex bytes only (0-9, A-F), for example 01 02 FF.");
        }
    }

    private static void ValidateDelegate(string cell, UAsset asset, string rowName, string columnName, bool allowEmpty)
    {
        var text = cell.Trim();
        if (allowEmpty && text.Length == 0)
        {
            return;
        }

        if (text.Length == 0)
        {
            throw new InvalidOperationException("enter a delegate as Object=<packageIndex>; Delegate=<FunctionName>, for example Object=-1; Delegate=OnLegacy.");
        }

        var match = Regex.Match(
            text,
            @"^(?:Object\s*=\s*)?(-?\d+)\s*(?:(?:;|,)\s*Delegate\s*=\s*|:\s*|\s+)(.+)$",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
        {
            throw new InvalidOperationException($"'{cell}' is not a delegate. Use Object=<packageIndex>; Delegate=<FunctionName>, for example Object=-1; Delegate=OnLegacy.");
        }

        var index = int.Parse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture);
        if (index > (asset.Exports?.Count ?? 0) || -index > (asset.Imports?.Count ?? 0))
        {
            throw new InvalidOperationException($"package index {index} is outside this asset (exports: {asset.Exports?.Count ?? 0}, imports: {asset.Imports?.Count ?? 0}).");
        }
    }

    private static void ValidateMulticast(string cell, UAsset asset, string rowName, string columnName)
    {
        var text = cell.Trim();
        if (text.Length == 0)
        {
            return;
        }

        var entries = text.Split('|', StringSplitOptions.TrimEntries);
        if (entries.Any(entry => entry.Length == 0))
        {
            throw new InvalidOperationException("multicast delegates are separated by '|'. Remove empty entries, for example Object=-1; Delegate=A | Object=0; Delegate=B.");
        }

        foreach (var entry in entries)
        {
            ValidateDelegate(entry, asset, rowName, columnName, allowEmpty: false);
        }
    }

    private static void ValidateFieldPath(string cell, UAsset asset, string rowName, string columnName)
    {
        var text = cell.Trim();
        if (text.Length == 0)
        {
            return;
        }

        var match = Regex.Match(text, @"^Owner\s*=\s*(-?\d+)\s*;?\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
        {
            throw new InvalidOperationException($"'{cell}' is not a field path. Use Owner=<packageIndex>; InnerField:OuterField, for example Owner=-1; Health:Current.");
        }

        var owner = int.Parse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture);
        if (owner > (asset.Exports?.Count ?? 0) || -owner > (asset.Imports?.Count ?? 0))
        {
            throw new InvalidOperationException($"package index {owner} is outside this asset (exports: {asset.Exports?.Count ?? 0}, imports: {asset.Imports?.Count ?? 0}).");
        }
    }

    private static List<string> ValidateDocumentShape(UAssetDataTableDocument document)
    {
        var columns = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in document.Columns)
        {
            var name = (column.Name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                throw new InvalidOperationException("The document has a column with an empty name. Give every column a name. Nothing was changed.");
            }

            if (!seen.Add(name))
            {
                throw new InvalidOperationException($"The document lists the column '{name}' more than once. Remove the duplicate column. Nothing was changed.");
            }

            columns.Add(name);
        }

        if (columns.Count == 0)
        {
            throw new InvalidOperationException("The document has no columns. Export the table as CSV/JSON and edit the copy. Nothing was changed.");
        }

        var rowNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in document.Rows)
        {
            var name = (row.Name ?? string.Empty).Trim();
            row.Name = name;
            ValidateName(name, "row name");
            if (!rowNames.Add(name))
            {
                throw new InvalidOperationException($"The document contains the row '{name}' more than once. Rename or remove the duplicate row. Nothing was changed.");
            }

            foreach (var column in columns)
            {
                if (!row.Values.ContainsKey(column))
                {
                    throw new InvalidOperationException($"Row '{name}' has no value for column '{column}'. Add the key with an empty string if the cell should stay empty. Nothing was changed.");
                }
            }

            var extra = row.Values.Keys.FirstOrDefault(key => !seen.Contains(key));
            if (extra is not null)
            {
                throw new InvalidOperationException($"Row '{name}' has a value for unknown column '{extra}'. Add the column to the document header or remove the value. Nothing was changed.");
            }
        }

        return columns;
    }

    private static (string Kind, string StructType) InferKind(IEnumerable<string> cells)
    {
        var values = cells.Select(cell => (cell ?? string.Empty).Trim()).Where(cell => cell.Length > 0).ToList();
        if (values.Count == 0)
        {
            return ("String", string.Empty);
        }

        if (values.All(value => bool.TryParse(value, out _) || value.ToLowerInvariant() is "1" or "0" or "yes" or "no" or "on" or "off"))
        {
            return ("Bool", string.Empty);
        }

        if (values.All(value => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
        {
            return ("Int", string.Empty);
        }

        if (values.All(value => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
        {
            return ("Int64", string.Empty);
        }

        if (values.All(value => double.TryParse(value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var parsed) && !double.IsNaN(parsed) && !double.IsInfinity(parsed)))
        {
            return (values.All(value => float.TryParse(value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var parsed) && !float.IsNaN(parsed) && !float.IsInfinity(parsed)) ? "Float" : "Double", string.Empty);
        }

        return ("String", string.Empty);
    }

    private static string? NormalizeDocumentKind(string? kind)
    {
        var cleaned = (kind ?? string.Empty).Trim();
        if (cleaned.EndsWith("Property", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^"Property".Length];
        }

        if (cleaned.Length == 0)
        {
            return null;
        }

        var normalized = cleaned.ToLowerInvariant() switch
        {
            "bool" or "boolean" => "Bool",
            "byte" => "Byte",
            "int" or "int32" => "Int",
            "int8" or "sbyte" => "Int8",
            "int16" or "short" => "Int16",
            "int64" or "long" => "Int64",
            "uint16" or "ushort" => "UInt16",
            "uint32" or "uint" => "UInt32",
            "uint64" or "ulong" => "UInt64",
            "float" or "single" => "Float",
            "double" => "Double",
            "enum" => "Enum",
            "name" => "Name",
            "str" or "string" => "String",
            "text" => "Text",
            "object" => "Object",
            "softobject" => "SoftObject",
            "softobjectpath" or "softclasspath" => "SoftObjectPath",
            "assetobject" => "AssetObject",
            "struct" => "Struct",
            "rawstruct" => "RawStruct",
            "array" => "Array",
            "set" => "Set",
            "map" => "Map",
            "gameplaytagcontainer" => "GameplayTagContainer",
            "delegate" => "Delegate",
            "multicastdelegate" or "multicastinlinedelegate" => "MulticastDelegate",
            "fieldpath" => "FieldPath",
            _ => null,
        };
        if (normalized is null)
        {
            throw new InvalidOperationException($"The document column kind '{kind}' is not supported. Use one of the Onyx Studio property kinds (Float, Int, String, Bool, ...). Nothing was changed.");
        }

        return normalized;
    }

    private static PropertyData CloneProperty(UAsset asset, PropertyData property)
    {
        var json = asset.SerializeJsonObject(property, false);
        var clone = asset.DeserializeJsonObject<PropertyData>(json)
            ?? throw new InvalidOperationException($"Could not clone property '{property.Name}'.");
        AdoptNames(asset, clone);
        return clone;
    }

    /// <summary>Registers every FName reachable from a deserialized property in the asset name map.</summary>
    private static void AdoptNames(UAsset asset, object? root)
    {
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);

        void Visit(object? value)
        {
            if (value is null)
            {
                return;
            }

            if (value is FName fname)
            {
                string? text;
                try
                {
                    text = fname.Value?.Value;
                }
                catch (Exception exception) when (exception is InvalidOperationException or NullReferenceException)
                {
                    return;
                }

                if (string.IsNullOrEmpty(text))
                {
                    return;
                }

                try
                {
                    asset.AddNameReference(new FString(text));
                    if (fname.IsDummy || fname.Asset != asset)
                    {
                        fname.Asset = asset;
                        fname.Value = new FString(text);
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
                {
                }

                return;
            }

            var type = value.GetType();
            if (type.IsPrimitive || type.IsEnum || value is string or decimal or FString or Type)
            {
                return;
            }

            if (value is IEnumerable enumerable)
            {
                if (!visited.Add(value))
                {
                    return;
                }

                try
                {
                    foreach (var item in enumerable)
                    {
                        Visit(item);
                    }
                }
                catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException)
                {
                }

                return;
            }

            if (!type.IsValueType && !visited.Add(value))
            {
                return;
            }

            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                if (value is PropertyData && property.Name is "PropertyType" or "HasCustomStructSerialization")
                {
                    continue;
                }

                try
                {
                    Visit(property.GetValue(value));
                }
                catch (Exception exception) when (exception is TargetInvocationException or NotSupportedException or InvalidOperationException or ArgumentException)
                {
                }
            }

            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                try
                {
                    Visit(field.GetValue(value));
                }
                catch (Exception exception) when (exception is TargetInvocationException or NotSupportedException or InvalidOperationException or ArgumentException)
                {
                }
            }
        }

        Visit(root);
    }

    private static string ValidateName(string? name, string label)
    {
        var clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0)
        {
            throw new InvalidOperationException($"Enter a {label} first. Nothing was changed.");
        }

        if (clean.Length > 1024)
        {
            throw new InvalidOperationException($"The {label} is {clean.Length} characters long. UAssetAPI supports names with up to 1024 characters; use a shorter name. Nothing was changed.");
        }

        if (clean.Contains('/') || clean.Contains('[') || clean.Contains(']'))
        {
            throw new InvalidOperationException($"The {label} cannot contain '/', '[' or ']' because those characters separate tree paths. Nothing was changed.");
        }

        return clean;
    }

    private static FName NewName(UAsset asset, string value)
    {
        asset.AddNameReference(new FString(value));
        return new FName(asset, value);
    }

    private static string EscapeCsvCell(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length == 0)
        {
            return string.Empty;
        }

        if (text.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return text;
        }

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private static List<List<string>> ParseCsvRecords(string text)
    {
        var records = new List<List<string>>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var fieldStarted = false;
        var i = 0;
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            i = 1;
        }

        for (; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }

                continue;
            }

            if (c == '"' && field.Length == 0 && !fieldStarted)
            {
                inQuotes = true;
                fieldStarted = true;
                continue;
            }

            if (c == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
                fieldStarted = false;
                continue;
            }

            if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                fields.Add(field.ToString());
                field.Clear();
                fieldStarted = false;
                records.Add(fields);
                fields = [];
                continue;
            }

            field.Append(c);
            fieldStarted = true;
        }

        if (inQuotes)
        {
            throw new InvalidDataException("The CSV has an unclosed quoted value. Close the quote (\") and try again.");
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add(fields);
        }

        return records;
    }

    private static string WriteTextFile(UAssetWorkbench workbench, string outputPath, string extension, string text, bool overwrite, string label)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new InvalidOperationException($"Choose an output path for the {label} export.");
        }

        var fullPath = Path.GetFullPath(outputPath);
        if (!string.Equals(Path.GetExtension(fullPath), extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The {label} export path must end with {extension}: {fullPath}");
        }

        if (string.Equals(fullPath, Path.GetFullPath(workbench.SourceAssetPath), StringComparison.OrdinalIgnoreCase) ||
            (workbench.SourceUexpPath is not null && string.Equals(fullPath, Path.GetFullPath(workbench.SourceUexpPath), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Refusing to overwrite the loaded asset with a {label} export. Choose another output path; the source stays untouched.");
        }

        if (File.Exists(fullPath) && !overwrite)
        {
            throw new InvalidOperationException($"Output already exists: {fullPath}. Choose a new path or pass overwrite/--overwrite. Nothing was written.");
        }

        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        var temporary = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, text, new UTF8Encoding(false));
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        return fullPath;
    }
}
