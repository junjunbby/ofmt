using System.Globalization;
using System.Text.Json;
using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

public sealed record FModelJsonAssetRef(string PropertyPath, string ObjectPath, string PackagePath, string AssetName, bool IsMesh, bool IsIcon, bool IsSound, bool IsTexture);

public sealed record FModelJsonProperty(
    string RawName,
    string Label,
    string RawValue,
    string DisplayValue,
    WeaponPropertyKind Kind,
    double? NumericValue = null,
    FModelJsonAssetRef? AssetRef = null);

/// <summary>Parsed FModel item JSON (FortWeaponRangedItemDefinition, WID_*.json).</summary>
public sealed record FModelJsonItem(
    string JsonPath,
    string Id,
    string ClassName,
    string PackagePath,
    string ItemName,
    string? Description,
    string? Rarity,
    string? AmmoAssetName,
    string? TableName,
    string? TablePackagePath,
    string? RowName,
    IReadOnlyList<string> MeshAssetPaths,
    IReadOnlyList<string> IconAssetPaths,
    IReadOnlyList<FModelJsonAssetRef> AssetReferences,
    IReadOnlyList<FModelJsonProperty> Properties);

/// <summary>Result of applying an FModel JSON to a target item record.</summary>
public sealed record FModelJsonImportResult(
    FModelJsonItem Json,
    WeaponRecord Record,
    string? StatTablePath,
    int StatCount,
    IReadOnlyList<string> Warnings)
{
    public bool StatsImported => StatCount > 0;
}

/// <summary>
/// Reads FModel "Copy JSON" exports for item definitions. FModel writes an array with one object
/// carrying Type, Name, Package and Properties. DataList entries describe the modern item struct
/// (mesh, icon, sound, rarity). The WeaponStatHandle points to the linked DataTable row; the actual
/// stat values are read from the local DataTable when it is available.
/// </summary>
public static class FModelJsonItemService
{
    public static bool LooksLikeFModelJson(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                if (root.GetArrayLength() == 0)
                {
                    return false;
                }

                root = root[0];
            }

            return root.ValueKind == JsonValueKind.Object &&
                   TryGetPropertyIgnoreCase(root, "Properties", out _) &&
                   TryGetPropertyIgnoreCase(root, "Type", out _);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    public static FModelJsonItem Read(string jsonPath)
    {
        var fullPath = Path.GetFullPath(jsonPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("FModel JSON file not found.", fullPath);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(fullPath));
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"'{Path.GetFileName(fullPath)}' is not valid JSON: {exception.Message}", exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            {
                root = root[0];
            }

            if (root.ValueKind != JsonValueKind.Object || !TryGetPropertyIgnoreCase(root, "Properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException(
                    $"'{Path.GetFileName(fullPath)}' is not an FModel item JSON (expected an object with Type and Properties, as exported by FModel 'Copy JSON').");
            }

            var type = GetString(root, "Type") ?? "FortWeaponRangedItemDefinition";
            var id = GetString(root, "Name") ?? Path.GetFileNameWithoutExtension(fullPath);
            var package = GetString(root, "Package") ?? string.Empty;

            var flat = new List<FModelJsonProperty>();
            var refs = new List<FModelJsonAssetRef>();
            var top = properties.EnumerateObject().ToList();

            string? itemName = null;
            string? description = null;
            string? rarity = null;
            string? ammoAssetName = null;
            string? tableName = null;
            string? tablePackage = null;
            string? rowName = null;
            var meshPaths = new List<string>();
            var iconPaths = new List<string>();

            foreach (var property in top)
            {
                if (property.Name.Equals("ItemName", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.Equals("DisplayName", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.Equals("ItemDisplayName", StringComparison.OrdinalIgnoreCase))
                {
                    itemName ??= ReadText(property.Value);
                }
                else if (property.Name.Equals("ItemDescription", StringComparison.OrdinalIgnoreCase) ||
                         property.Name.Equals("Description", StringComparison.OrdinalIgnoreCase) ||
                         property.Name.Equals("ShortDescription", StringComparison.OrdinalIgnoreCase))
                {
                    description ??= ReadText(property.Value);
                }
                else if (property.Name.Equals("Rarity", StringComparison.OrdinalIgnoreCase))
                {
                    rarity ??= CleanEnum(ReadScalar(property.Value));
                }
                else if (property.Name.Equals("AmmoData", StringComparison.OrdinalIgnoreCase))
                {
                    var raw = ReadObjectPath(property.Value);
                    var parsed = RawAssetReference.Parse(raw, property.Name);
                    ammoAssetName ??= parsed?.AssetName;
                }
                else if (property.Name.Equals("WeaponStatHandle", StringComparison.OrdinalIgnoreCase) ||
                         property.Name.Equals("StatHandle", StringComparison.OrdinalIgnoreCase))
                {
                    ReadStatHandle(property.Value, ref tableName, ref tablePackage, ref rowName);
                }
            }

            // Flatten top-level properties and DataList entries. DataList entries are struct
            // fragments: [{ "PickupSkeletalMesh": {...}, ... }, { "Rarity": "..." }, ...].
            foreach (var property in top)
            {
                if (property.Name.Equals("WeaponStatHandle", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrWhiteSpace(rowName))
                    {
                        flat.Add(new FModelJsonProperty(
                            property.Name + ".RowName",
                            "Stat row",
                            rowName!,
                            rowName!,
                            WeaponPropertyKind.Name));
                    }

                    continue;
                }

                if (property.Name.Equals("DataList", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.Array)
                {
                    var index = 0;
                    foreach (var entry in property.Value.EnumerateArray())
                    {
                        if (entry.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var field in entry.EnumerateObject())
                            {
                                AddFlattened(flat, refs, $"DataList[{index}].{field.Name}", field.Name, field.Value, ref meshPaths, ref iconPaths);
                            }
                        }

                        index++;
                    }

                    continue;
                }

                AddFlattened(flat, refs, property.Name, property.Name, property.Value, ref meshPaths, ref iconPaths);
            }

            foreach (var entry in flat)
            {
                if (entry.RawName.EndsWith(".Rarity", StringComparison.OrdinalIgnoreCase) ||
                    entry.RawName.Equals("Rarity", StringComparison.OrdinalIgnoreCase))
                {
                    rarity ??= CleanEnum(entry.RawValue);
                }
            }

            var orderedMeshes = meshPaths
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(PriorityForMesh)
                .ToList();
            var orderedIcons = iconPaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return new FModelJsonItem(
                fullPath,
                id,
                type,
                package,
                itemName ?? id,
                description,
                rarity,
                ammoAssetName,
                tableName,
                tablePackage,
                rowName,
                orderedMeshes,
                orderedIcons,
                refs,
                flat);
        }
    }

    /// <summary>
    /// Applies an FModel JSON to a scanned item record: replaces the displayed item properties,
    /// switches the WeaponStatHandle to the JSON row when that row exists in the local DataTable,
    /// and loads the stat properties from the DataTable so they can be edited in OFMT.
    /// </summary>
    public static FModelJsonImportResult ApplyToRecord(
        WeaponRecord target,
        FModelJsonItem json,
        string? mappingsPath = null,
        string? explicitTablePath = null)
    {
        var warnings = new List<string>();
        var itemProps = json.Properties
            .Select(entry => new WeaponProperty(
                WeaponRoles.Weapon,
                json.JsonPath,
                entry.RawName,
                entry.Label,
                entry.RawValue,
                entry.DisplayValue,
                entry.Kind,
                Editable: false,
                NumericValue: entry.NumericValue))
            .ToList();

        var tableName = json.TableName ?? target.StatTableName;
        var rowName = json.RowName ?? target.StatRowName;
        var tablePath = explicitTablePath;
        if (string.IsNullOrWhiteSpace(tablePath))
        {
            if (!string.IsNullOrWhiteSpace(target.StatTablePath) &&
                string.Equals(target.StatTableName, tableName, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(target.StatTablePath))
            {
                tablePath = target.StatTablePath;
            }
            else
            {
                tablePath = WeaponAssetReader.FindNearbyTable(tableName, target.FilePath)
                    ?? WeaponAssetReader.FindNearbyTable(tableName, json.JsonPath);
            }
        }

        var statProps = new List<WeaponProperty>();
        string? tableClass = target.StatTableClassName;
        var hasStats = false;
        if (!string.IsNullOrWhiteSpace(tableName) && !string.IsNullOrWhiteSpace(rowName))
        {
            if (string.IsNullOrWhiteSpace(tablePath) || !File.Exists(tablePath))
            {
                warnings.Add(
                    $"Stat table '{tableName}' for JSON row '{rowName}' was not found next to the item or JSON. " +
                    "Place the exported DataTable (for example AthenaRangedWeapons.uasset) next to the item and import the JSON again.");
            }
            else
            {
                try
                {
                    statProps = WeaponAssetReader.ReadDataTableRowProperties(tablePath, rowName!, mappingsPath).ToList();
                    hasStats = statProps.Count > 0;
                    try
                    {
                        tableClass = UAssetSession.OpenDataTable(tablePath, mappingsPath).ClassName;
                    }
                    catch (Exception)
                    {
                        // Class name is cosmetic; row data is already loaded.
                    }
                }
                catch (Exception exception) when (exception is InvalidDataException or FormatException or IOException or UnauthorizedAccessException)
                {
                    warnings.Add(exception.Message);
                }
            }
        }
        else if (string.IsNullOrWhiteSpace(rowName))
        {
            warnings.Add("The FModel JSON has no WeaponStatHandle row. Stat values cannot be loaded from a DataTable.");
        }

        var preview = WeaponAssetReader.ResolvePreviewForNames(
            target.FilePath,
            json.MeshAssetPaths,
            json.IconAssetPaths);

        var properties = new List<WeaponProperty>(itemProps.Count + statProps.Count);
        properties.AddRange(itemProps);
        properties.AddRange(statProps);

        var classification = ItemClassifier.Classify(
            json.Id,
            json.ClassName,
            json.Properties.Select(entry => entry.RawName).ToList(),
            !string.IsNullOrWhiteSpace(rowName));

        var displayName = string.IsNullOrWhiteSpace(json.ItemName) ? target.DisplayName : json.ItemName;
        var updated = target with
        {
            DisplayName = displayName,
            Description = json.Description ?? target.Description,
            ClassName = string.IsNullOrWhiteSpace(json.ClassName) ? target.ClassName : json.ClassName,
            Rarity = json.Rarity ?? target.Rarity,
            AmmoName = json.AmmoAssetName ?? target.AmmoName,
            StatTableName = tableName,
            StatRowName = rowName,
            StatTableImportPath = json.TablePackagePath ?? target.StatTableImportPath,
            StatTablePath = tablePath,
            StatTableContentRelativePath = string.IsNullOrWhiteSpace(tablePath) ? null : WeaponAssetReader.GetContentRelativePath(tablePath),
            StatTableClassName = tableClass,
            HasLinkedStats = hasStats,
            Stats = WeaponAssetReader.BuildStatSummary(statProps),
            Properties = properties,
            Warnings = warnings,
            RawPropertyCount = json.Properties.Count + statProps.Count,
            ItemKind = classification.Kind == ItemKind.Unknown ? target.ItemKind : classification.Kind,
            Supported = target.Supported && classification.Supported,
            SupportNote = classification.SupportNote ?? target.SupportNote,
            IconPath = preview.IconPath ?? target.IconPath,
            ModelPath = preview.ModelPath ?? target.ModelPath,
            ModelFormat = preview.ModelFormat ?? target.ModelFormat,
            PreviewNote = preview.ModelPath is null ? preview.Note ?? target.PreviewNote : preview.Note,
        };

        return new FModelJsonImportResult(json, updated, tablePath, statProps.Count, warnings);
    }

    /// <summary>
    /// Fallback when the .uasset cannot be parsed with the current mappings (for example a newer
    /// Zen export next to an older .usmap): read the sibling FModel JSON named &lt;stem&gt;.json.
    /// </summary>
    public static WeaponRecord BuildFallbackRecord(
        string filePath,
        string scanRoot,
        string jsonPath,
        string? mappingsPath,
        string? tablePath,
        string? fallbackReason)
    {
        var json = Read(jsonPath);
        var full = Path.GetFullPath(filePath);
        var stem = Path.GetFileNameWithoutExtension(full);
        var size = File.Exists(full) ? new FileInfo(full).Length : 0;
        var placeholder = new WeaponRecord
        {
            Id = stem,
            DisplayName = json.ItemName,
            FileName = Path.GetFileName(full),
            FilePath = full,
            RelativePath = Path.GetRelativePath(scanRoot, full),
            ContentRelativePath = WeaponAssetReader.GetContentRelativePath(full),
            ClassName = json.ClassName,
            Sha256 = File.Exists(full) ? WeaponAssetReader.ComputeSha256(full) : string.Empty,
            SizeBytes = size,
            Rarity = json.Rarity,
            AmmoName = json.AmmoAssetName,
            StatTableName = json.TableName,
            StatRowName = json.RowName,
            StatTableImportPath = json.TablePackagePath,
            StatTablePath = tablePath,
            StatTableClassName = null,
            Supported = true,
            ItemKind = ItemKind.Unknown,
        };
        var result = ApplyToRecord(placeholder, json, mappingsPath, tablePath);
        var warnings = new List<string>();
        if (!string.IsNullOrWhiteSpace(fallbackReason))
        {
            warnings.Add(
                $"The .uasset could not be read with the current mappings ({fallbackReason}). " +
                $"Loaded the item through the FModel JSON sidecar '{Path.GetFileName(jsonPath)}' instead. " +
                "Direct .uasset edits or a WID pak build need mappings that match this asset's game build.");
        }

        warnings.AddRange(result.Warnings);
        var updated = result.Record with
        {
            Warnings = warnings,
            Supported = result.Record.ItemKind != ItemKind.Unsupported,
            SupportNote = result.Record.ItemKind == ItemKind.Unsupported
                ? $"Item kind '{result.Record.ItemKind.Label()}' is read-only."
                : result.Record.SupportNote,
        };
        if (!updated.HasLinkedStats && !string.IsNullOrWhiteSpace(json.RowName))
        {
            updated = updated with
            {
                Warnings = updated.Warnings.Append(
                    $"The JSON points to row '{json.RowName}' in '{json.TableName ?? "?"}', but that row is not in the available DataTable. " +
                    "Import a matching DataTable or change the WeaponStatHandle row in the JSON to a row that exists in your game build.").ToList(),
            };
        }

        return updated;
    }

    private static void AddFlattened(
        List<FModelJsonProperty> flat,
        List<FModelJsonAssetRef> refs,
        string path,
        string name,
        JsonElement value,
        ref List<string> meshPaths,
        ref List<string> iconPaths)
    {
        if (value.ValueKind == JsonValueKind.Null || value.ValueKind == JsonValueKind.Undefined)
        {
            return;
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            // Asset reference wrappers: AssetPathName/SubPathString, ObjectName/ObjectPath, Text, handle children.
            if (TryGetPropertyIgnoreCase(value, "AssetPathName", out var assetPathElement))
            {
                var rawPath = assetPathElement.ValueKind == JsonValueKind.String ? assetPathElement.GetString() ?? string.Empty : string.Empty;
                if (rawPath.Length > 0)
                {
                    AddReference(flat, refs, path, name, rawPath, ref meshPaths, ref iconPaths);
                }

                return;
            }

            if (TryGetPropertyIgnoreCase(value, "ObjectPath", out var objectPathElement) &&
                tryGetString(value, "ObjectName", out var objectName))
            {
                var rawPath = objectPathElement.ValueKind == JsonValueKind.String ? objectPathElement.GetString() ?? string.Empty : objectName;
                var displayName = objectName.Contains('\'')
                    ? objectName[(objectName.IndexOf('\'') + 1)..objectName.LastIndexOf('\'')]
                    : objectName;
                if (rawPath.Length > 0)
                {
                    var parsed = RawAssetReference.Parse(rawPath, path);
                    if (parsed is not null)
                    {
                        var assetRef = new FModelJsonAssetRef(path, rawPath, parsed.PackagePath, parsed.AssetName, parsed.IsMesh, parsed.IsIcon, parsed.IsSound, parsed.IsTexture);
                        refs.Add(assetRef);
                        if (assetRef.IsMesh) meshPaths.Add(parsed.AssetName);
                        if (assetRef.IsIcon) iconPaths.Add(parsed.AssetName);
                        flat.Add(new FModelJsonProperty(path, name, rawPath, displayName, WeaponPropertyKind.Reference, null, assetRef));
                        return;
                    }
                }
            }

            if (TryGetPropertyIgnoreCase(value, "SourceString", out _))
            {
                var text = ReadText(value);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    var raw = GetString(value, "Key") ?? text;
                    flat.Add(new FModelJsonProperty(path, name, raw, text, WeaponPropertyKind.Text));
                }

                return;
            }

            if (TryGetPropertyIgnoreCase(value, "CultureInvariantString", out var invariant))
            {
                if (invariant.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(invariant.GetString()))
                {
                    var text = invariant.GetString()!;
                    flat.Add(new FModelJsonProperty(path, name, text, text, WeaponPropertyKind.Text));
                }

                return;
            }

            foreach (var child in value.EnumerateObject())
            {
                AddFlattened(flat, refs, $"{path}.{child.Name}", name, child.Value, ref meshPaths, ref iconPaths);
            }

            return;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            var strings = new List<string>();
            var allStrings = true;
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    strings.Add(item.GetString() ?? string.Empty);
                }
                else
                {
                    allStrings = false;
                    AddFlattened(flat, refs, $"{path}[{index}]", name, item, ref meshPaths, ref iconPaths);
                }

                index++;
            }

            if (allStrings && strings.Count > 0)
            {
                var display = string.Join(", ", strings);
                flat.Add(new FModelJsonProperty(path, name, display, display, WeaponPropertyKind.Other));
            }

            return;
        }

        var scalarRaw = ReadScalar(value);
        var scalarDisplay = CleanEnum(scalarRaw) ?? scalarRaw;
        var kind = value.ValueKind switch
        {
            JsonValueKind.True or JsonValueKind.False => WeaponPropertyKind.Boolean,
            JsonValueKind.Number => value.TryGetInt64(out _) ? WeaponPropertyKind.Integer : WeaponPropertyKind.Float,
            _ => scalarRaw.Contains("::", StringComparison.Ordinal) ? WeaponPropertyKind.Enum : WeaponPropertyKind.Text,
        };
        double? numeric = null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var parsedNumber))
        {
            numeric = parsedNumber;
        }
        else if (kind == WeaponPropertyKind.Boolean)
        {
            numeric = value.GetBoolean() ? 1 : 0;
        }

        if (kind == WeaponPropertyKind.Boolean)
        {
            scalarDisplay = value.GetBoolean() ? "Yes" : "No";
        }

        flat.Add(new FModelJsonProperty(path, name, scalarRaw, scalarDisplay, kind, numeric));
    }

    private static void AddReference(
        List<FModelJsonProperty> flat,
        List<FModelJsonAssetRef> refs,
        string path,
        string name,
        string rawPath,
        ref List<string> meshPaths,
        ref List<string> iconPaths)
    {
        var parsed = RawAssetReference.Parse(rawPath, path);
        if (parsed is null)
        {
            return;
        }

        var assetRef = new FModelJsonAssetRef(path, rawPath, parsed.PackagePath, parsed.AssetName, parsed.IsMesh, parsed.IsIcon, parsed.IsSound, parsed.IsTexture);
        refs.Add(assetRef);
        if (assetRef.IsMesh) meshPaths.Add(parsed.AssetName);
        if (assetRef.IsIcon) iconPaths.Add(parsed.AssetName);
        flat.Add(new FModelJsonProperty(path, name, rawPath, parsed.AssetName, WeaponPropertyKind.Reference, null, assetRef));
    }

    private static void ReadStatHandle(JsonElement value, ref string? tableName, ref string? tablePackage, ref string? rowName)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var child in value.EnumerateObject())
        {
            if (child.Name.Equals("RowName", StringComparison.OrdinalIgnoreCase))
            {
                rowName ??= ReadScalar(child.Value);
                if (rowName is "None") rowName = null;
            }
            else if (child.Name.Equals("DataTable", StringComparison.OrdinalIgnoreCase))
            {
                if (child.Value.ValueKind == JsonValueKind.Object &&
                    TryGetPropertyIgnoreCase(child.Value, "ObjectPath", out var objectPathElement) &&
                    objectPathElement.ValueKind == JsonValueKind.String)
                {
                    var rawPath = objectPathElement.GetString() ?? string.Empty;
                    var parsed = RawAssetReference.Parse(rawPath, "DataTable");
                    tablePackage ??= parsed?.PackagePath;
                    tableName ??= parsed?.AssetName;
                    if (tableName is not null && tableName.EndsWith(".0", StringComparison.Ordinal))
                    {
                        tableName = tableName[..^2];
                    }
                }

                if (tableName is null &&
                    TryGetPropertyIgnoreCase(child.Value, "ObjectName", out var objectNameElement) &&
                    objectNameElement.ValueKind == JsonValueKind.String)
                {
                    var objectName = objectNameElement.GetString() ?? string.Empty;
                    if (objectName.Contains('\''))
                    {
                        tableName ??= objectName[(objectName.IndexOf('\'') + 1)..objectName.LastIndexOf('\'')];
                    }
                    else if (objectName.Length > 0)
                    {
                        tableName ??= objectName;
                    }
                }
            }
        }
    }

    private static string? ReadText(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            if (tryGetString(value, "LocalizedString", out var localized) && localized.Length > 0)
            {
                return localized;
            }

            if (tryGetString(value, "SourceString", out var source) && source.Length > 0)
            {
                return source;
            }

            if (tryGetString(value, "CultureInvariantString", out var invariant) && invariant.Length > 0)
            {
                return invariant;
            }
        }

        return null;
    }

    private static string ReadObjectPath(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? string.Empty;
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            if (tryGetString(value, "AssetPathName", out var assetPath) && assetPath.Length > 0)
            {
                return assetPath;
            }

            if (tryGetString(value, "ObjectPath", out var objectPath) && objectPath.Length > 0)
            {
                return objectPath;
            }
        }

        return string.Empty;
    }

    private static string ReadScalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => value.TryGetInt64(out var integer)
            ? integer.ToString(CultureInfo.InvariantCulture)
            : value.TryGetDouble(out var number) ? number.ToString(CultureInfo.InvariantCulture) : value.GetRawText(),
        _ => string.Empty,
    };

    private static string? CleanEnum(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var separator = value.LastIndexOf("::", StringComparison.Ordinal);
        return separator >= 0 ? value[(separator + 2)..] : value;
    }

    private static int PriorityForMesh(string assetName)
    {
        // Prefer pickup/preview mesh candidates over static/override variants.
        return assetName.Contains("Pump", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static bool tryGetString(JsonElement element, string name, out string value)
    {
        if (TryGetPropertyIgnoreCase(element, name, out var child) && child.ValueKind == JsonValueKind.String)
        {
            value = child.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static string? GetString(JsonElement element, string name) =>
        tryGetString(element, name, out var value) ? value : null;
}
