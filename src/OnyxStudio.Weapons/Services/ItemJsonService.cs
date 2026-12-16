using System.Security.Cryptography;
using System.Text;
using OnyxStudio.Weapons.Models;
using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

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

        var text = File.ReadAllText(fullJson, Encoding.UTF8);
        UAsset asset;
        try
        {
            asset = UAsset.DeserializeJson(text);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(fullJson)}' is not a valid Onyx Studio/UAssetAPI asset JSON: {exception.Message}",
                exception);
        }

        if (asset.Exports is null || asset.Exports.Count == 0)
        {
            throw new InvalidDataException($"'{Path.GetFileName(fullJson)}' contains no UAsset exports.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(fullOutput)!);
        var uexp = Path.ChangeExtension(fullOutput, ".uexp");
        var existing = new[] { fullOutput, uexp, Path.ChangeExtension(fullOutput, ".ubulk"), Path.ChangeExtension(fullOutput, ".uptnl") }
            .Where(File.Exists)
            .ToList();
        if (existing.Count > 0 && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output asset already exists: {string.Join(", ", existing.Select(Path.GetFileName))}. " +
                "Choose a new output path so originals are never overwritten (CLI: pass --overwrite explicitly if you really mean to replace your own copy). Nothing was written.");
        }

        foreach (var stale in existing)
        {
            File.Delete(stale);
        }

        asset.UseSeparateBulkDataFiles = splitExports;
        try
        {
            asset.Write(fullOutput);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"UAssetAPI could not write '{Path.GetFileName(fullOutput)}' from JSON: {exception.Message}",
                exception);
        }

        if (!File.Exists(fullOutput) || new FileInfo(fullOutput).Length == 0)
        {
            throw new InvalidDataException("UAssetAPI did not create a non-empty .uasset file from the JSON.");
        }

        if (splitExports && (!File.Exists(uexp) || new FileInfo(uexp).Length == 0))
        {
            throw new InvalidDataException("Split JSON import did not create a non-empty .uexp file.");
        }

        var outputs = new[] { fullOutput, uexp, Path.ChangeExtension(fullOutput, ".ubulk"), Path.ChangeExtension(fullOutput, ".uptnl") }
            .Where(File.Exists)
            .ToList();

        // Verify the written asset can be parsed again before the caller builds from it.
        var session = UAssetSession.OpenItem(fullOutput);
        return new ItemJsonImportResult(
            fullJson,
            fullOutput,
            splitExports,
            session.ClassName,
            session.Stem,
            outputs);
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

        UAsset asset;
        try
        {
            asset = UAssetSession.IsZenFile(fullPath)
                ? UAssetSession.LoadAsset(fullPath, mappingsPath, requestedEngine)
                : new UAsset(fullPath, EngineVersion.UNKNOWN);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"Could not read '{Path.GetFileName(fullPath)}': {exception.Message}",
                exception);
        }

        var export = asset.Exports.FirstOrDefault(item => item is UAssetAPI.ExportTypes.NormalExport) as UAssetAPI.ExportTypes.NormalExport;
        if (export is null)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(fullPath)}' has no item definition export (DataTables can be inspected with weapons/item scan properties).");
        }

        return ItemPropertyTree.BuildList(export.Data, asset);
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
