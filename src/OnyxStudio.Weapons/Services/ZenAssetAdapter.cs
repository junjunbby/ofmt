using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Binds a parsed <see cref="ZenPackage"/> to a synthetic UAssetAPI <see cref="UAsset"/> so the
/// existing unversioned property parser/writer and workbench tree/editing logic can be reused.
/// </summary>
public sealed class ZenBinding
{
    public ZenPackage Package { get; }
    public UAsset Asset { get; }
    public bool IsRawMode { get; }
    public string? RawModeReason { get; }
    public int ZenImportCount { get; }
    public IReadOnlyList<string?> ExportClassNames { get; }
    public IReadOnlyList<string?> ExportSchemas { get; }

    public ZenBinding(
        ZenPackage package,
        UAsset asset,
        bool isRawMode,
        string? rawModeReason,
        int zenImportCount,
        IReadOnlyList<string?> exportClassNames,
        IReadOnlyList<string?> exportSchemas)
    {
        Package = package;
        Asset = asset;
        IsRawMode = isRawMode;
        RawModeReason = rawModeReason;
        ZenImportCount = zenImportCount;
        ExportClassNames = exportClassNames;
        ExportSchemas = exportSchemas;
    }

    public byte[][] SerializeExportBlobs(UAsset? currentAsset = null)
    {
        var target = currentAsset ?? Asset;
        if (IsRawMode)
        {
            return target.Exports.Select(export => export is RawExport raw ? raw.Data ?? [] : []).ToArray();
        }

        var blobs = new byte[target.Exports.Count][];
        for (int i = 0; i < target.Exports.Count; i++)
        {
            using var stream = new MemoryStream();
            var writer = new AssetBinaryWriter(stream, target);
            target.Exports[i].Write(writer);
            writer.Flush();
            blobs[i] = stream.ToArray();
        }
        return blobs;
    }
}

public static class ZenAssetAdapter
{
    private const ulong ScriptIndexMask = 0x3FFF_FFFF_FFFF_FFFFuL;
    private const ulong ScriptIndexTag = 1uL << 62;
    private const uint NameIndexMask = 0x3FFF_FFFFu;

    private sealed record ScriptObject(string FullName, string Name, string ModulePath, bool IsSchema);

    /// <summary>Computes the FPackageObjectIndex hash for a script object path (e.g. /Script/FortniteGame.FortItemDefinition).</summary>
    public static ulong ScriptObjectHash(string fullName)
    {
        var normalized = fullName.Replace('.', '/').Replace(':', '/').ToLowerInvariant();
        var bytes = Encoding.Unicode.GetBytes(normalized);
        ulong hash = ZenPackage.CityHash64(bytes);
        return (hash & ScriptIndexMask) | ScriptIndexTag;
    }

    public static ZenBinding Bind(ZenPackage zen, Usmap? mappings, EngineVersion requestedEngine)
    {
        var engine = zen.ResolveEngineVersion(requestedEngine);
        if (mappings is null)
        {
            return BindRaw(zen, engine,
                "Keine Mappings geladen. Klassennamen und unversionierte Properties können ohne passende .usmap nicht gelesen werden; Header, Namen, Imports und Exporte sind lesbar, die Properties erscheinen als Raw-Daten. Mit --mappings <datei.usmap> öffnen.");
        }

        var scriptObjects = BuildScriptObjectMap(mappings);

        var asset = new UAsset(engine, mappings)
        {
            LegacyFileVersion = zen.Layout == ZenLayoutKind.Ue4Initial ? -7 : 0,
            PackageFlags = (EPackageFlags)zen.PackageFlags,
            FolderName = new FString(zen.PackagePath),
            Info = "Zen-IoStore"
        };
        if (zen.VersionInfo is not null)
        {
            var customVersions = zen.BuildCustomVersions();
            if (customVersions.Count > 0) asset.CustomVersionContainer = customVersions;
        }

        asset.ClearNameIndexList();
        foreach (var name in zen.Names)
        {
            asset.AddNameReference(new FString(name), true, true);
        }
        asset.Imports = [];
        asset.Exports = [];

        var moduleImports = new Dictionary<string, int>(StringComparer.Ordinal);
        var rawToImportIndex = new Dictionary<ulong, int>();
        var pendingModuleOuters = new List<(int ImportIndex, string ModulePath)>();
        int zenImportCount = zen.ImportMap.Count;

        // Create one synthetic import per Zen import map entry first, so negative property indices keep their alignment.
        for (int i = 0; i < zen.ImportMap.Count; i++)
        {
            ulong raw = zen.ImportMap[i];
            int importIndex = asset.Imports.Count;
            if (raw == 0 || raw == ulong.MaxValue)
            {
                asset.Imports.Add(CreateImport(asset, "Null", "None", "None", FPackageIndex.FromRawIndex(0)));
                continue;
            }

            ulong type = raw >> 62;
            if (type == 1)
            {
                if (scriptObjects.TryGetValue(raw, out var resolved))
                {
                    asset.Imports.Add(CreateImport(asset, "ScriptImport", resolved.Name, resolved.ModulePath, FPackageIndex.FromRawIndex(0)));
                    if (!string.IsNullOrEmpty(resolved.ModulePath) && resolved.ModulePath.StartsWith("/", StringComparison.Ordinal))
                    {
                        pendingModuleOuters.Add((importIndex, resolved.ModulePath));
                    }
                }
                else
                {
                    asset.Imports.Add(CreateImport(asset, "ScriptImport", $"ScriptImport_0x{raw:x}", "None", FPackageIndex.FromRawIndex(0)));
                }
            }
            else if (type == 2)
            {
                asset.Imports.Add(CreateImport(asset, "PackageImport", $"PackageImport_0x{raw:x}", "None", FPackageIndex.FromRawIndex(0)));
            }
            else if (type == 0)
            {
                asset.Imports.Add(CreateImport(asset, "Export", $"Export_0x{raw:x}", "None", FPackageIndex.FromRawIndex(0)));
            }
            else
            {
                asset.Imports.Add(CreateImport(asset, "Null", $"Null_0x{raw:x}", "None", FPackageIndex.FromRawIndex(0)));
            }
            rawToImportIndex.TryAdd(raw, importIndex);
        }

        // Now append module package imports and point resolved script imports at their module.
        foreach (var (importIndex, modulePath) in pendingModuleOuters)
        {
            int moduleIndex = GetOrCreateModuleImport(asset, moduleImports, modulePath);
            asset.Imports[importIndex].OuterIndex = FPackageIndex.FromImport(moduleIndex);
        }

        var exportClassNames = new string?[zen.ExportMap.Count];
        var exportSchemas = new string?[zen.ExportMap.Count];
        var exportBlobs = zen.ExportBlobs;
        var addedExports = new List<Export>(zen.ExportMap.Count);

        for (int i = 0; i < zen.ExportMap.Count; i++)
        {
            var mapEntry = zen.ExportMap[i];
            var objectName = mapEntry.ObjectNameText(zen.Names);
            if ((mapEntry.ObjectNameIndexAndType & NameIndexMask) >= (uint)zen.Names.Count)
            {
                throw new InvalidDataException(zen.DetectionMessage + $": Export #{i} verweist auf einen ungültigen Namen (Index {mapEntry.ObjectNameIndex}).");
            }

            UsmapSchema? schema = null;
            FPackageIndex classIndex;
            if (scriptObjects.TryGetValue(mapEntry.ClassIndex, out var classObject) && classObject.IsSchema &&
                mappings.GetSchemaFromName(classObject.Name, asset, classObject.ModulePath, false) is { } resolvedSchema)
            {
                schema = resolvedSchema;
                classIndex = EnsureClassImport(asset, mapEntry.ClassIndex, schema.Name, schema.ModulePath ?? classObject.ModulePath,
                    rawToImportIndex, moduleImports);
            }
            else
            {
                classIndex = FPackageIndex.FromRawIndex(0);
            }

            if (schema is null)
            {
                var hashText = $"0x{mapEntry.ClassIndex:x16}";
                string known = scriptObjects.TryGetValue(mapEntry.ClassIndex, out var knownObject)
                    ? $" (bekannt als '{knownObject.FullName}', aber kein nutzbares Schema in den Mappings)"
                    : string.Empty;
                throw new InvalidDataException(
                    $"{zen.DetectionMessage}: Export #{i} '{objectName}' hat den Klassenindex {hashText}{known}, der nicht in den geladenen Mappings vorkommt. " +
                    "Bitte die passende .usmap für dieses Spiel/diese Engine-Version laden (z. B. Fortnite-Mappings aus FModel unter Output/.data/mappings); ohne passende Klasse können die Properties dieses Exports nicht gelesen werden.");
            }

            Export export;
            if (schema.Name.Equals("DataTable", StringComparison.Ordinal))
            {
                export = new DataTableExport();
            }
            else
            {
                export = new NormalExport();
            }

            export.Asset = asset;
            export.ObjectName = new FName(asset, (int)mapEntry.ObjectNameIndex, (int)mapEntry.ObjectNameNumber);
            export.ClassIndex = classIndex;
            export.OuterIndex = TranslateIndex(mapEntry.OuterIndex, rawToImportIndex, zen.ExportMap.Count);
            export.SuperIndex = TranslateIndex(mapEntry.SuperIndex, rawToImportIndex, zen.ExportMap.Count);
            export.TemplateIndex = TranslateIndex(mapEntry.TemplateIndex, rawToImportIndex, zen.ExportMap.Count);
            export.ObjectFlags = (EObjectFlags)mapEntry.ObjectFlags;
            export.Extras = [];
            export.SerialSize = exportBlobs[i].Length;
            export.SerialOffset = (long)zen.HeaderSize + (long)mapEntry.CookedSerialOffset;

            ParseExportBlob(asset, export, exportBlobs[i], zen, i, objectName, schema);

            exportClassNames[i] = schema.Name;
            exportSchemas[i] = schema.ModulePath is null ? schema.Name : $"{schema.ModulePath}.{schema.Name}";
            addedExports.Add(export);
        }

        asset.Exports = addedExports;

        // Resolve property ancestries once all exports and imports exist.
        foreach (var export in asset.Exports)
        {
            export.ResolveAncestries(asset, new AncestryInfo());
        }

        return new ZenBinding(zen, asset, isRawMode: false, rawModeReason: null, zenImportCount, exportClassNames, exportSchemas);
    }

    private static ZenBinding BindRaw(ZenPackage zen, EngineVersion engine, string reason)
    {
        var asset = new UAsset(engine)
        {
            LegacyFileVersion = zen.Layout == ZenLayoutKind.Ue4Initial ? -7 : 0,
            PackageFlags = (EPackageFlags)zen.PackageFlags,
            FolderName = new FString(zen.PackagePath),
            Info = "Zen-IoStore (raw)"
        };
        if (zen.VersionInfo is not null)
        {
            var customVersions = zen.BuildCustomVersions();
            if (customVersions.Count > 0) asset.CustomVersionContainer = customVersions;
        }
        asset.ClearNameIndexList();
        foreach (var name in zen.Names)
        {
            asset.AddNameReference(new FString(name), true, true);
        }
        asset.Imports = [];
        asset.Exports = [];

        // Represent each Zen import map entry by a readable placeholder so import tables stay intact.
        var rawToImportIndex = new Dictionary<ulong, int>();
        for (int i = 0; i < zen.ImportMap.Count; i++)
        {
            ulong raw = zen.ImportMap[i];
            int importIndex = asset.Imports.Count;
            string className = raw == 0 || raw == ulong.MaxValue
                ? "Null"
                : (raw >> 62) switch { 0 => "Export", 1 => "ScriptImport", 2 => "PackageImport", _ => "Null" };
            string objectName = className == "Null" ? "None" : $"{className}_0x{raw:x}";
            asset.Imports.Add(CreateImport(asset, className, objectName, "None", FPackageIndex.FromRawIndex(0)));
            if (raw != 0 && raw != ulong.MaxValue)
            {
                rawToImportIndex.TryAdd(raw, importIndex);
            }
        }

        var classNames = new string?[zen.ExportMap.Count];
        var schemas = new string?[zen.ExportMap.Count];
        for (int i = 0; i < zen.ExportMap.Count; i++)
        {
            var mapEntry = zen.ExportMap[i];
            var rawExport = new RawExport(zen.ExportBlobs[i], asset, [])
            {
                ObjectName = new FName(asset, (int)mapEntry.ObjectNameIndex, (int)mapEntry.ObjectNameNumber),
                ClassIndex = FPackageIndex.FromRawIndex(0),
                OuterIndex = TranslateIndex(mapEntry.OuterIndex, rawToImportIndex, zen.ExportMap.Count),
                SuperIndex = TranslateIndex(mapEntry.SuperIndex, rawToImportIndex, zen.ExportMap.Count),
                TemplateIndex = TranslateIndex(mapEntry.TemplateIndex, rawToImportIndex, zen.ExportMap.Count),
                ObjectFlags = (EObjectFlags)mapEntry.ObjectFlags,
                SerialSize = zen.ExportBlobs[i].Length,
                SerialOffset = (long)zen.HeaderSize + (long)mapEntry.CookedSerialOffset,
                Data = zen.ExportBlobs[i]
            };
            asset.Exports.Add(rawExport);
            classNames[i] = "RawExport";
            schemas[i] = null;
        }

        return new ZenBinding(zen, asset, isRawMode: true, rawModeReason: reason, zen.ImportMap.Count, classNames, schemas);
    }

    private static void ParseExportBlob(UAsset asset, Export export, byte[] blob, ZenPackage zen, int exportIndex, string objectName, UsmapSchema schema)
    {
        using var stream = new MemoryStream(blob, writable: false);
        var reader = new AssetBinaryReader(stream, asset);
        try
        {
            export.Read(reader);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not InvalidDataException)
        {
            throw new InvalidDataException(
                $"{zen.DetectionMessage}: Export #{exportIndex} '{objectName}' ({schema.Name}) konnte mit Schema '{schema.ModulePath}.{schema.Name}' nicht gelesen werden: {ex.Message} " +
                "Prüfe, ob die .usmap zur Engine-Version und zum Spielstand passt.", ex);
        }

        if (stream.Position != stream.Length)
        {
            long remaining = stream.Length - stream.Position;
            throw new InvalidDataException(
                $"{zen.DetectionMessage}: Export #{exportIndex} '{objectName}' ({schema.Name}) wurde mit Schema '{schema.ModulePath}.{schema.Name}' gelesen, aber {remaining} Byte(s) blieben ungenutzt. " +
                "Die Mappings passen wahrscheinlich nicht exakt zu dieser Datei/Engine-Version.");
        }

        // DataTable rows carry a dummy StructType built from the RowStruct import name; replace it
        // with a real name-map FName so later schema lookups and serialization stay consistent.
        if (export is DataTableExport table && table.Table?.Data is not null)
        {
            foreach (var row in table.Table.Data)
            {
                if (row.StructType is { IsDummy: true })
                {
                    var structName = row.StructType.ToString();
                    if (!string.IsNullOrWhiteSpace(structName) && structName != "None")
                    {
                        row.StructType = new FName(asset, structName);
                    }
                }
            }
        }
    }

    private static FPackageIndex EnsureClassImport(
        UAsset asset,
        ulong raw,
        string schemaName,
        string modulePath,
        Dictionary<ulong, int> rawToImportIndex,
        Dictionary<string, int> moduleImports)
    {
        int importIndex;
        bool existing = rawToImportIndex.TryGetValue(raw, out importIndex);
        if (!existing)
        {
            importIndex = asset.Imports.Count;
            rawToImportIndex[raw] = importIndex;
            asset.Imports.Add(CreateImport(asset, "ScriptImport", schemaName, modulePath, FPackageIndex.FromRawIndex(0)));
        }
        var import = asset.Imports[importIndex];
        import.ClassName = FName.DefineDummy(asset, "ScriptImport");
        import.ObjectName = FName.DefineDummy(asset, schemaName);
        import.PackageName = FName.DefineDummy(asset, modulePath);
        if (!string.IsNullOrEmpty(modulePath) && modulePath.StartsWith("/", StringComparison.Ordinal))
        {
            int moduleIndex = GetOrCreateModuleImport(asset, moduleImports, modulePath);
            import.OuterIndex = FPackageIndex.FromImport(moduleIndex);
        }
        return FPackageIndex.FromImport(importIndex);
    }

    private static int GetOrCreateModuleImport(UAsset asset, Dictionary<string, int> moduleImports, string modulePath)
    {
        if (moduleImports.TryGetValue(modulePath, out int existing)) return existing;
        int index = asset.Imports.Count;
        moduleImports[modulePath] = index;
        var import = CreateImport(asset, "Package", modulePath, modulePath, FPackageIndex.FromRawIndex(0));
        import.PackageName = FName.DefineDummy(asset, modulePath);
        asset.Imports.Add(import);
        return index;
    }

    private static Import CreateImport(UAsset asset, string className, string objectName, string packageName, FPackageIndex outerIndex)
    {
        var import = new Import(
            FName.DefineDummy(asset, "None"),
            FName.DefineDummy(asset, className),
            outerIndex,
            FName.DefineDummy(asset, objectName),
            false)
        {
            PackageName = FName.DefineDummy(asset, packageName)
        };
        return import;
    }

    private static FPackageIndex TranslateIndex(ulong raw, Dictionary<ulong, int> rawToImportIndex, int exportCount)
    {
        if (raw == ulong.MaxValue) return FPackageIndex.FromRawIndex(0);
        ulong type = raw >> 62;
        if (type == 0)
        {
            ulong exportIndex = raw & 0x3FFF_FFFF_FFFF_FFFFu;
            if (exportIndex < (ulong)exportCount) return FPackageIndex.FromExport((int)exportIndex);
            return FPackageIndex.FromRawIndex(0);
        }
        if (rawToImportIndex.TryGetValue(raw, out int importIndex)) return FPackageIndex.FromImport(importIndex);
        return FPackageIndex.FromRawIndex(0);
    }

    private static Dictionary<ulong, ScriptObject> BuildScriptObjectMap(Usmap mappings)
    {
        var map = new Dictionary<ulong, ScriptObject>();
        foreach (var entry in mappings.EnumMap.Values)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            string modulePath = entry.ModulePath ?? string.Empty;
            string fullName = string.IsNullOrEmpty(modulePath) ? entry.Name : $"{modulePath}.{entry.Name}";
            ulong hash = ScriptObjectHash(fullName);
            map[hash] = new ScriptObject(fullName, entry.Name, modulePath, IsSchema: false);
        }
        foreach (var schema in mappings.Schemas.Values.Distinct())
        {
            if (string.IsNullOrEmpty(schema.Name)) continue;
            string modulePath = schema.ModulePath ?? string.Empty;
            string fullName = string.IsNullOrEmpty(modulePath) ? schema.Name : $"{modulePath}.{schema.Name}";
            ulong hash = ScriptObjectHash(fullName);
            map[hash] = new ScriptObject(fullName, schema.Name, modulePath, IsSchema: true);
        }
        return map;
    }
}
