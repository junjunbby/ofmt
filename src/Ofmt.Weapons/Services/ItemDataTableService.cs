using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

public sealed record ItemDataTableLinkResult(
    string OutputPath,
    string HandleName,
    string TableName,
    string RowName,
    string PackagePath,
    bool CreatedHandle,
    string Message,
    IReadOnlyList<string> Verification);

public sealed record ItemDataTableCreateResult(
    UAssetBinarySaveResult Table,
    ItemDataTableLinkResult? Link,
    string TableName,
    string RowStruct,
    string RowName,
    int ColumnCount,
    string Message);

/// <summary>
/// Item Studio helpers for creating a DataTable for a selected item and linking the item to a
/// table row. New tables are plain .uasset/.uexp files under /Game/Athena/Items/&lt;Table&gt;;
/// they do not need cooking or a pak. The original item file is never overwritten.
/// </summary>
public static class ItemDataTableService
{
    public const string DefaultPackageFolder = "/Game/Athena/Items";

    public static ItemDataTableCreateResult CreateForItem(
        WeaponRecord item,
        string outputTablePath,
        string? tableName = null,
        string? rowStructName = null,
        string? rowName = null,
        bool prefillSchema = true,
        bool linkItem = true,
        string? linkedItemOutputPath = null,
        bool splitExports = true,
        bool overwrite = false)
    {
        if (item is null)
        {
            throw new ArgumentNullException(nameof(item));
        }

        var effectiveTable = string.IsNullOrWhiteSpace(tableName)
            ? DataTableSchemas.DefaultTableName(item.Id, item.ItemKind)
            : tableName.Trim();
        var tableSchema = DataTableSchemas.ForTableName(effectiveTable);
        var schema = string.IsNullOrWhiteSpace(rowStructName)
            ? (tableSchema ?? DataTableSchemas.ForItem(item.ItemKind))
            : DataTableSchemas.Resolve(effectiveTable, rowStructName);
        // A known weapon table name always supplies its canonical row struct; an explicit
        // conflicting row struct must not produce columns that do not match RowStruct.
        var effectiveStruct = schema?.RowStruct
            ?? (string.IsNullOrWhiteSpace(rowStructName) ? DataTableSchemas.DefaultRowStruct(item.ItemKind) : rowStructName.Trim());
        var effectiveRow = string.IsNullOrWhiteSpace(rowName)
            ? DataTableSchemas.DefaultRowName(item.Id)
            : rowName.Trim();
        var columns = prefillSchema ? schema?.Columns : null;
        var table = UAssetWorkbench.CreateDataTable(
            outputTablePath,
            effectiveTable,
            effectiveStruct,
            effectiveRow,
            splitExports,
            overwrite,
            columns);

        ItemDataTableLinkResult? link = null;
        if (linkItem)
        {
            var linkOutput = string.IsNullOrWhiteSpace(linkedItemOutputPath)
                ? DefaultLinkedItemPath(item, table.OutputAssetPath)
                : linkedItemOutputPath;
            link = LinkItemToTable(
                item.FilePath,
                table.OutputAssetPath,
                effectiveRow,
                linkOutput,
                handleName: null,
                packagePath: DefaultPackageFolder,
                forceNewHandle: false,
                splitExports: splitExports,
                overwrite: overwrite);
        }

        var schemaNote = prefillSchema && schema is not null
            ? $" Standard schema {schema.RowStruct}: {schema.Columns.Count} column(s)."
            : string.Empty;
        var message = link is null
            ? $"{table.Summary}{schemaNote} New tables are plain .uasset/.uexp files; no cooking or pak is needed."
            : $"{table.Summary}{schemaNote} Linked {item.Id} to row '{effectiveRow}' and saved a linked item copy: {link.OutputPath}. New tables are plain .uasset/.uexp files; no cooking or pak is needed.";
        return new ItemDataTableCreateResult(table, link, effectiveTable, effectiveStruct, effectiveRow, columns?.Count ?? 0, message);
    }

    public static ItemDataTableLinkResult LinkItemToTable(
        string itemPath,
        string tablePath,
        string rowName,
        string outputPath,
        string? handleName = null,
        string? packagePath = null,
        bool forceNewHandle = false,
        bool splitExports = true,
        bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(itemPath))
        {
            throw new ArgumentException("Choose the item .uasset file to link.", nameof(itemPath));
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Choose an output .uasset path for the linked item copy.", nameof(outputPath));
        }

        var itemFull = Path.GetFullPath(itemPath.Trim().Trim('"'));
        var tableFull = Path.GetFullPath(tablePath.Trim().Trim('"'));
        var outputFull = Path.GetFullPath(outputPath.Trim().Trim('"'));
        if (outputFull.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            outputFull = Path.ChangeExtension(outputFull, ".uasset");
        }

        if (!outputFull.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            outputFull += ".uasset";
        }

        if (string.Equals(itemFull, outputFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The linked item copy must use a new output path; the original item file is never overwritten.");
        }

        if (!File.Exists(itemFull))
        {
            throw new FileNotFoundException($"Item file not found: {itemFull}", itemFull);
        }

        if (!File.Exists(tableFull))
        {
            throw new FileNotFoundException($"DataTable file not found: {tableFull}", tableFull);
        }

        var workbench = UAssetWorkbench.Open(itemFull);
        var existingHandles = workbench.BuildExportTree(0)
            .Where(node => node.Type == "Struct · DataTableRowHandle")
            .Select(node => node.Name)
            .ToList();
        var defaultHandle = DefaultHandleName(itemFull);
        string effectiveHandle;
        bool createNew;
        if (forceNewHandle)
        {
            effectiveHandle = string.IsNullOrWhiteSpace(handleName) ? defaultHandle : handleName.Trim();
            createNew = true;
        }
        else if (!string.IsNullOrWhiteSpace(handleName))
        {
            effectiveHandle = handleName.Trim();
            createNew = !existingHandles.Contains(effectiveHandle, StringComparer.Ordinal);
        }
        else if (existingHandles.Count > 0)
        {
            effectiveHandle = existingHandles[0];
            createNew = false;
        }
        else
        {
            effectiveHandle = defaultHandle;
            createNew = true;
        }

        var cleanPackage = string.IsNullOrWhiteSpace(packagePath) ? null : packagePath.Trim();
        var message = workbench.LinkDataTableRow(0, tableFull, rowName, effectiveHandle, cleanPackage, createNew);
        var saved = workbench.SaveBinary(outputFull, splitExports, overwrite);

        var tableStem = Path.GetFileNameWithoutExtension(tableFull);
        var expectedPackage = string.IsNullOrWhiteSpace(cleanPackage)
            ? $"{DefaultPackageFolder}/{tableStem}"
            : NormalizePackage(cleanPackage, tableStem);
        var reopened = UAssetWorkbench.Open(saved.OutputAssetPath);
        var handleNode = reopened.BuildExportTree(0).FirstOrDefault(node => node.Name == effectiveHandle)
            ?? throw new InvalidDataException($"Verification failed: handle '{effectiveHandle}' is missing after saving the linked item.");
        var rowField = handleNode.Children.FirstOrDefault(field => field.Name == "RowName");
        if (rowField is null || !string.Equals(rowField.Value, rowName.Trim(), StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Verification failed: handle '{effectiveHandle}' does not point to row '{rowName}' after saving.");
        }

        var tableImport = reopened.ReadImports().FirstOrDefault(import =>
            string.Equals(import.ClassName, "DataTable", StringComparison.Ordinal) &&
            string.Equals(import.ObjectName, tableStem, StringComparison.Ordinal));
        if (tableImport is null)
        {
            throw new InvalidDataException($"Verification failed: the saved item has no DataTable import for '{tableStem}'.");
        }

        var verification = new List<string>
        {
            $"Linked item copy saved: {saved.OutputAssetPath}",
            $"Handle '{effectiveHandle}' -> {tableStem} / {rowName.Trim()} ({expectedPackage})",
            $"Read-back check passed; original item stays untouched ({Path.GetFileName(itemFull)}).",
        };
        return new ItemDataTableLinkResult(
            saved.OutputAssetPath,
            effectiveHandle,
            tableStem,
            rowName.Trim(),
            expectedPackage,
            createNew,
            message,
            verification);
    }

    public static string DefaultLinkedItemPath(WeaponRecord item, string tablePath)
    {
        var tableDirectory = Path.GetDirectoryName(Path.GetFullPath(tablePath))!;
        return Path.Combine(tableDirectory, "Linked", item.Id + ".uasset");
    }

    public static string DefaultHandleName(string itemPath)
    {
        var stem = Path.GetFileNameWithoutExtension(itemPath);
        return stem.StartsWith("WID_", StringComparison.OrdinalIgnoreCase) ? "WeaponStatHandle" : "ItemData";
    }

    private static string NormalizePackage(string packagePath, string tableStem)
    {
        var clean = packagePath.Trim().Replace('\\', '/');
        if (!clean.StartsWith('/'))
        {
            clean = "/" + clean;
        }

        return clean.EndsWith("/" + tableStem, StringComparison.Ordinal)
            ? clean
            : clean.TrimEnd('/') + "/" + tableStem;
    }
}
