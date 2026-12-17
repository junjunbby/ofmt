using System.Text;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace Ofmt.Weapons.Services;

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
    /// <summary>
    /// Opaque bytes that follow the serialized UObject properties and optional ObjectGuid in a Zen
    /// export blob, such as inline material shader maps. They are not properties and are preserved
    /// verbatim when the export is rebuilt after an edit.
    /// </summary>
    public IReadOnlyList<byte[]> ExportTrailingData { get; }

    public ZenBinding(
        ZenPackage package,
        UAsset asset,
        bool isRawMode,
        string? rawModeReason,
        int zenImportCount,
        IReadOnlyList<string?> exportClassNames,
        IReadOnlyList<string?> exportSchemas,
        IReadOnlyList<byte[]>? exportTrailingData = null)
    {
        Package = package;
        Asset = asset;
        IsRawMode = isRawMode;
        RawModeReason = rawModeReason;
        ZenImportCount = zenImportCount;
        ExportClassNames = exportClassNames;
        ExportSchemas = exportSchemas;
        ExportTrailingData = exportTrailingData ?? [];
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
            if (i < ExportTrailingData.Count && ExportTrailingData[i].Length > 0)
            {
                stream.Write(ExportTrailingData[i]);
            }
            blobs[i] = stream.ToArray();
        }
        return blobs;
    }
}

public static class ZenAssetAdapter
{
    private const ulong ScriptIndexMask = 0x3FFF_FFFF_FFFF_FFFFuL;
    private const ulong ScriptIndexTag = 1uL << 62;
    private const ulong PackageImportTag = 2uL << 62;
    private const uint NameIndexMask = 0x3FFF_FFFFu;

    private sealed record ScriptObject(string FullName, string Name, string ModulePath, bool IsSchema);
    private sealed record PackageImportInfo(string PackagePath, string ObjectName);

    /// <summary>Computes the UE4.26 legacy object-path hash without the two-bit FPackageObjectIndex type tag.</summary>
    public static ulong ObjectPathHash(string fullName)
    {
        var normalized = fullName.Replace('.', '/').Replace(':', '/').ToLowerInvariant();
        var bytes = Encoding.Unicode.GetBytes(normalized);
        return ZenPackage.CityHash64(bytes) & ScriptIndexMask;
    }

    /// <summary>Computes the FPackageObjectIndex hash for a script object path (e.g. /Script/FortniteGame.FortItemDefinition).</summary>
    public static ulong ScriptObjectHash(string fullName) => ObjectPathHash(fullName) | ScriptIndexTag;

    /// <summary>Computes the FPackageObjectIndex hash for an imported package object (e.g. /Game/X/Asset.Asset).</summary>
    public static ulong PackageImportHash(string fullObjectPath) => ObjectPathHash(fullObjectPath) | PackageImportTag;

    public static ZenBinding Bind(ZenPackage zen, Usmap? mappings, EngineVersion requestedEngine)
    {
        var engine = zen.ResolveEngineVersion(requestedEngine);
        if (mappings is null)
        {
            return BindRaw(zen, engine,
                "No mappings loaded. Class names and unversioned properties cannot be read without matching .usmap mappings; header, names, imports and exports remain readable and properties are shown as raw data. Open with --mappings <file.usmap>.");
        }

        var scriptObjects = BuildScriptObjectMap(mappings, zen);
        var packageImports = BuildPackageImportMap(zen);
        var scriptPackages = BuildScriptPackageMap(zen);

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
                else if (scriptPackages.TryGetValue(raw, out var modulePath))
                {
                    asset.Imports.Add(CreateImport(asset, "Package", modulePath, modulePath, FPackageIndex.FromRawIndex(0)));
                }
                else
                {
                    asset.Imports.Add(CreateImport(asset, "ScriptImport", $"ScriptImport_0x{raw:x}", "None", FPackageIndex.FromRawIndex(0)));
                }
            }
            else if (type == 2)
            {
                if (packageImports.TryGetValue(raw, out var packageInfo))
                {
                    asset.Imports.Add(CreateImport(asset, "PackageImport", packageInfo.ObjectName, packageInfo.PackagePath, FPackageIndex.FromRawIndex(0)));
                    pendingModuleOuters.Add((importIndex, packageInfo.PackagePath));
                }
                else
                {
                    asset.Imports.Add(CreateImport(asset, "PackageImport", $"PackageImport_0x{raw:x}", "None", FPackageIndex.FromRawIndex(0)));
                }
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

        // Now append module/package imports and point resolved script and package imports at their outer package.
        foreach (var (importIndex, modulePath) in pendingModuleOuters)
        {
            int moduleIndex = GetOrCreateModuleImport(asset, moduleImports, modulePath);
            asset.Imports[importIndex].OuterIndex = FPackageIndex.FromImport(moduleIndex);
        }

        var exportClassNames = new string?[zen.ExportMap.Count];
        var exportSchemas = new string?[zen.ExportMap.Count];
        var exportBlobs = zen.ExportBlobs;
        var addedExports = new List<Export>(zen.ExportMap.Count);
        var exportTrailingData = new byte[zen.ExportMap.Count][];

        for (int i = 0; i < zen.ExportMap.Count; i++)
        {
            var mapEntry = zen.ExportMap[i];
            var objectName = mapEntry.ObjectNameText(zen.Names);
            if ((mapEntry.ObjectNameIndexAndType & NameIndexMask) >= (uint)zen.Names.Count)
            {
                throw new InvalidDataException(zen.DetectionMessage + $": Export #{i} references an invalid name (index {mapEntry.ObjectNameIndex}).");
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
                    ? $" (known as '{knownObject.FullName}', but no usable schema in the mappings)"
                    : string.Empty;
                throw new InvalidDataException(
                    $"{zen.DetectionMessage}: Export #{i} '{objectName}' has class index {hashText}{known}, which does not appear in the loaded mappings. " +
                    "Load the matching .usmap for this game/engine version (for example Fortnite mappings from FModel under Output/.data/mappings); without a matching class the properties of this export cannot be read.");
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

            exportTrailingData[i] = ParseExportBlob(asset, export, exportBlobs[i], zen, i, objectName, schema);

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

        return new ZenBinding(zen, asset, isRawMode: false, rawModeReason: null, zenImportCount, exportClassNames, exportSchemas, exportTrailingData);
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

    private static byte[] ParseExportBlob(UAsset asset, Export export, byte[] blob, ZenPackage zen, int exportIndex, string objectName, UsmapSchema schema)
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
                $"{zen.DetectionMessage}: Export #{exportIndex} '{objectName}' ({schema.Name}) could not be read with schema '{schema.ModulePath}.{schema.Name}': {ex.Message} " +
                "Check that the .usmap matches the engine version and game build.", ex);
        }

        byte[] opaqueTrailingData = [];
        if (stream.Position != stream.Length)
        {
            long remaining = stream.Length - stream.Position;
            if (IsInlineShaderMapClass(schema.Name))
            {
                // Cooked Materials and MaterialInstances serialize inline shader maps / material
                // resources after the regular UObject properties. Those bytes are not tagged
                // properties; keep them opaque so edits do not lose the compiled shader data.
                opaqueTrailingData = blob[(int)stream.Position..];
            }
            else
            {
                throw new InvalidDataException(
                    $"{zen.DetectionMessage}: Export #{exportIndex} '{objectName}' ({schema.Name}) was read with schema '{schema.ModulePath}.{schema.Name}', but {remaining} byte(s) remained unused. " +
                    "The mappings probably do not match this file/engine version exactly.");
            }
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

        return opaqueTrailingData;
    }

    private static bool IsInlineShaderMapClass(string schemaName) =>
        schemaName is "Material" or "MaterialInstance" or "MaterialInstanceConstant" or "MaterialInstanceDynamic" or "MaterialInstanceTimeVarying";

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

    private static readonly string[] DefaultScriptModules =
    [
        "/Script/FortniteGame",
        "/Script/Engine",
        "/Script/CoreUObject",
    ];

    private static Dictionary<ulong, PackageImportInfo> BuildPackageImportMap(ZenPackage zen)
    {
        var map = new Dictionary<ulong, PackageImportInfo>();
        var required = new HashSet<ulong>();
        foreach (var raw in zen.ImportMap)
        {
            if ((raw >> 62) == 2)
            {
                required.Add(raw & ScriptIndexMask);
            }
        }

        void AddCandidate(string fullObjectPath)
        {
            if (!fullObjectPath.StartsWith("/", StringComparison.Ordinal)) return;
            int dot = fullObjectPath.LastIndexOf('.');
            if (dot <= 0 || dot >= fullObjectPath.Length - 1) return;
            string packagePath = fullObjectPath[..dot];
            string objectName = fullObjectPath[(dot + 1)..];
            var hash = PackageImportHash(fullObjectPath);
            if (required.Count == 0 || required.Contains(hash & ScriptIndexMask))
            {
                map.TryAdd(hash, new PackageImportInfo(packagePath, objectName));
            }
        }

        var packagePaths = new List<string>();
        var bareNames = new List<string>();
        foreach (var rawName in zen.Names)
        {
            var name = rawName?.Trim();
            if (string.IsNullOrEmpty(name)) continue;
            if (!name.StartsWith("/", StringComparison.Ordinal))
            {
                bareNames.Add(name);
                continue;
            }

            if (name.Contains('.'))
            {
                AddCandidate(name);
                continue;
            }

            packagePaths.Add(name);
            // UE4.26 legacy imports hash the full object path (/Game/Path/Asset.Asset), while the
            // Zen name map contains both that path and the bare package path.
            int slash = name.LastIndexOf('/');
            if (slash >= 0 && slash + 1 < name.Length)
            {
                AddCandidate($"{name}.{name[(slash + 1)..]}");
            }
        }

        // Legacy import hashes use full FNames, including the numeric FName suffix that is not
        // present in the Zen name-map string (for example windsock_rgb_..._UV_2). Try numbered
        // package/object names before falling back to the broader bare-name scan.
        bool hasUnresolved = required.Any(hash => !map.ContainsKey(hash | PackageImportTag));
        if (hasUnresolved)
        {
            foreach (var packagePath in packagePaths)
            {
                int slash = packagePath.LastIndexOf('/');
                if (slash < 0 || slash + 1 >= packagePath.Length) continue;
                string baseName = packagePath[(slash + 1)..];
                for (int number = 1; number <= 32; number++)
                {
                    string suffix = $"_{number}";
                    string numberedPath = packagePath + suffix;
                    string numberedName = baseName + suffix;
                    AddCandidate($"{numberedPath}.{numberedName}");
                    AddCandidate($"{numberedPath}.{baseName}");
                    AddCandidate($"{packagePath}.{numberedName}");
                }
            }
            hasUnresolved = required.Any(hash => !map.ContainsKey(hash | PackageImportTag));
        }

        // Some imports store an object name that differs from the package file name (for example
        // /Engine/EngineResources/Black_Low.Black). The bare object name is still present in the
        // Zen name map, so try package-path + bare-name pairs when imports remain unresolved.
        if (hasUnresolved && (long)packagePaths.Count * bareNames.Count <= 250_000)
        {
            foreach (var packagePath in packagePaths)
            {
                foreach (var objectName in bareNames)
                {
                    AddCandidate($"{packagePath}.{objectName}");
                }
            }
        }

        return map;
    }

    private static Dictionary<ulong, string> BuildScriptPackageMap(ZenPackage zen)
    {
        var map = new Dictionary<ulong, string>();
        void Add(string? modulePath)
        {
            if (IsScriptModulePath(modulePath))
            {
                map.TryAdd(ScriptObjectHash(modulePath!), modulePath!);
            }
        }

        foreach (var module in DefaultScriptModules) Add(module);
        foreach (var rawName in zen.Names) Add(rawName?.Trim());
        return map;
    }

    private static Dictionary<ulong, ScriptObject> BuildScriptObjectMap(Usmap mappings, ZenPackage zen)
    {
        var map = new Dictionary<ulong, ScriptObject>();

        // Older Fortnite usmaps (format v0 without a PPTH extension) store schema names without
        // their module path. The Zen export map still references script classes by their full
        // /Script/Module.Class hash, so try the script modules the asset itself references.
        var candidateModules = new List<string>();
        var seenModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddModule(string? modulePath)
        {
            if (IsScriptModulePath(modulePath) && seenModules.Add(modulePath!))
            {
                candidateModules.Add(modulePath!);
            }
        }
        foreach (var module in DefaultScriptModules) AddModule(module);
        foreach (var name in zen.Names) AddModule(name?.Trim());
        foreach (var schema in mappings.Schemas.Values.Distinct()) AddModule(schema.ModulePath);
        foreach (var entry in mappings.EnumMap.Values) AddModule(entry.ModulePath);

        void AddScriptObject(string? name, string? modulePath, bool isSchema)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (!string.IsNullOrEmpty(modulePath))
            {
                string fullName = $"{modulePath}.{name}";
                map[ScriptObjectHash(fullName)] = new ScriptObject(fullName, name, modulePath, isSchema);
                return;
            }

            foreach (var module in candidateModules)
            {
                string fullName = $"{module}.{name}";
                map.TryAdd(ScriptObjectHash(fullName), new ScriptObject(fullName, name, module, isSchema));
            }
        }

        foreach (var entry in mappings.EnumMap.Values)
        {
            AddScriptObject(entry.Name, entry.ModulePath, isSchema: false);
        }
        void AddSchemaObject(string? name, string? modulePath)
        {
            if (string.IsNullOrEmpty(name)) return;
            AddScriptObject(name, modulePath, isSchema: true);
            // Zen export TemplateIndex references the class default object (Default__<Class>).
            AddScriptObject($"Default__{name}", modulePath, isSchema: false);
        }

        foreach (var schema in mappings.Schemas.Values.Distinct())
        {
            AddSchemaObject(schema.Name, schema.ModulePath);
        }
        return map;
    }

    private static bool IsScriptModulePath(string? value)
    {
        if (string.IsNullOrEmpty(value) || !value.StartsWith("/Script/", StringComparison.Ordinal) || value.Length <= "/Script/".Length)
        {
            return false;
        }

        return value.IndexOfAny(['/', '.', ':'], "/Script/".Length) < 0;
    }
}
