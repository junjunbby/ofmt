using System.Security.Cryptography;
using System.Text;
using Ofmt.Weapons.Models;
using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

public sealed record ItemJsonExportResult(
    string JsonPath,
    string SourceAssetPath,
    string ClassName,
    string? ItemId,
    long Bytes,
    string Sha256);

public sealed record ItemJsonImportResult(
    string JsonPath,
    string OutputAssetPath,
    bool SplitExports,
    string ClassName,
    string? ItemId,
    IReadOnlyList<string> OutputFiles);

/// <summary>
/// Full asset JSON export/import through UAssetAPI. JSON contains the complete export tree
/// (structs, arrays, maps, enums, text, names and references), so properties that the compact
/// property grid cannot edit directly can still be changed in JSON and imported again.
/// </summary>
public static class ItemJsonService
{
    public static ItemJsonExportResult ExportJson(string assetPath, string jsonPath, EngineVersion requestedEngine = EngineVersion.UNKNOWN, string? mappingsPath = null)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            throw new ArgumentException("An output JSON path is required.", nameof(jsonPath));
        }

        var session = UAssetSession.OpenItem(assetPath, mappingsPath, requestedEngine);
        string json;
        try
        {
            json = session.Asset.SerializeJson(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"UAssetAPI could not serialize '{Path.GetFileName(assetPath)}' to JSON: {exception.Message}",
                exception);
        }

        var fullJson = Path.GetFullPath(jsonPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullJson)!);
        var bytes = new UTF8Encoding(false).GetBytes(json);
        File.WriteAllBytes(fullJson, bytes);
        return new ItemJsonExportResult(
            fullJson,
            session.FilePath,
            session.ClassName,
            session.Stem,
            bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    public static ItemJsonImportResult ImportJson(string jsonPath, string outputAssetPath, bool splitExports = true, bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            throw new ArgumentException("A JSON file path is required.", nameof(jsonPath));
        }

        if (string.IsNullOrWhiteSpace(outputAssetPath))
        {
            throw new ArgumentException("An output .uasset path is required.", nameof(outputAssetPath));
        }

        var fullJson = Path.GetFullPath(jsonPath);
        if (!File.Exists(fullJson))
        {
            throw new FileNotFoundException("JSON file not found.", fullJson);
        }

        var fullOutput = Path.GetFullPath(outputAssetPath);
        if (!fullOutput.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The output asset must be a .uasset file.");
        }

        // Reuse the staged, read-back-verified binary import path so an existing output is
        // never deleted before the new .uasset/.uexp pair has been written and verified.
        var imported = UAssetWorkbench.ImportJson(fullJson, fullOutput, splitExports, overwrite);
        var session = UAssetSession.OpenItem(imported.OutputAssetPath);
        return new ItemJsonImportResult(
            fullJson,
            imported.OutputAssetPath,
            splitExports,
            session.ClassName,
            session.Stem,
            imported.OutputFiles);
    }

    /// <summary>
    /// Reads every property of an item definition or DataTable as a readable tree (structs, arrays,
    /// maps, enums, text, names and object references).
    /// </summary>
    public static IReadOnlyList<ItemPropertyNode> ReadPropertyTree(string assetPath, string? mappingsPath = null, EngineVersion requestedEngine = EngineVersion.UNKNOWN)
    {
        var fullPath = Path.GetFullPath(assetPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Asset file not found.", fullPath);
        }

        UAssetWorkbench workbench;
        try
        {
            workbench = UAssetWorkbench.Open(fullPath, requestedEngine, mappingsPath);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            var fmodelSidecar = Path.ChangeExtension(fullPath, ".json");
            if (File.Exists(fmodelSidecar) && FModelJsonItemService.LooksLikeFModelJson(fmodelSidecar))
            {
                var json = FModelJsonItemService.Read(fmodelSidecar);
                return json.Properties
                    .Select(entry => new ItemPropertyNode(
                        entry.RawName,
                        entry.Kind.ToString(),
                        entry.DisplayValue,
                        entry.RawValue,
                        false,
                        []))
                    .ToList();
            }

            throw new InvalidDataException(
                $"Could not read '{Path.GetFileName(fullPath)}': {exception.Message}",
                exception);
        }

        if (workbench.IsRawMode)
        {
            // Raw mode (unversioned without matching .usmap, Zen export without mappings) still has
            // a readable raw tree: FUnversionedHeader, schema indices, name references, embedded
            // strings, name table and hex preview. Expose it instead of failing the Properties command.
            if (workbench.ExportCount == 0)
            {
                throw new InvalidDataException(
                    $"'{Path.GetFileName(fullPath)}' is in raw mode and has no export to display. {workbench.RawModeReason}");
            }

            return workbench.BuildExportTree(0).Select(ToRawItemPropertyNode).ToList();
        }

        var asset = workbench.Asset;
        var export = asset.Exports.FirstOrDefault(item => item is UAssetAPI.ExportTypes.NormalExport) as UAssetAPI.ExportTypes.NormalExport;
        if (export is null)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(fullPath)}' has no readable export.");
        }

        var properties = new List<ItemPropertyNode>(ItemPropertyTree.BuildList(export.Data, asset));
        if (export is UAssetAPI.ExportTypes.DataTableExport table && table.Table?.Data is not null)
        {
            foreach (var row in table.Table.Data)
            {
                var rowName = row.Name?.ToString() ?? string.Empty;
                var rowType = row.StructType?.ToString() ?? "Struct";
                var fields = ItemPropertyTree.BuildList(row.Value ?? [], asset);
                var summary = $"{fields.Count} field(s)";
                properties.Add(new ItemPropertyNode(rowName, $"Row · {rowType}", summary, summary, false, fields));
            }
        }

        return properties;
    }

    private static ItemPropertyNode ToRawItemPropertyNode(UAssetTreeNode node)
    {
        var children = node.Children.Select(ToRawItemPropertyNode).ToList();
        var displayValue = string.IsNullOrWhiteSpace(node.Value) ? node.Type : node.Value;
        return new ItemPropertyNode(node.Name, node.Type, displayValue, node.Value, false, children);
    }

    /// <summary>Serializes an exported JSON string to a stable full-property snapshot for roundtrip checks.</summary>
    public static string CaptureAssetSnapshot(UAsset asset)
    {
        var builder = new StringBuilder();
        foreach (var export in asset.Exports)
        {
            builder.Append(export.ObjectName).Append('|').Append(export.GetExportClassType()).Append('|');
            if (export is UAssetAPI.ExportTypes.NormalExport normal)
            {
                builder.Append(UAssetPropertySnapshot.CaptureList(normal.Data));
            }
            else if (export is UAssetAPI.ExportTypes.DataTableExport table && table.Table is not null)
            {
                builder.Append(UAssetPropertySnapshot.CaptureRows(table.Table.Data));
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }
}
