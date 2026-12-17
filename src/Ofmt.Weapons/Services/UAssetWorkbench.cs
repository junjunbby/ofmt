using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ofmt.Core.Text;
using Ofmt.Weapons.Models;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace Ofmt.Weapons.Services;

/// <summary>
/// Generic UAsset workbench (the UAssetGUI core): reads .uasset/.uexp pairs and single-file assets,
/// exposes header, name map, imports, exports and a recursive property tree, edits every common
/// property type, and exports JSON or a verified binary copy. The source file is never overwritten.
/// </summary>
public sealed class UAssetWorkbench
{
    private static IReadOnlyList<string> AddPropertyKindList => UAssetPropertyTypeCatalog.AddPropertyKindList;

    private UAsset _asset;
    private readonly EngineVersion _requestedEngine;
    private readonly Usmap? _mappings;
    private readonly string? _mappingsPath;
    private readonly Dictionary<string, string> _mapStructTypeOverrides = new(StringComparer.Ordinal);
    private readonly ZenPackage? _zen;
    private readonly ZenBinding? _zenBinding;
    private readonly string? _legacyRawModeReason;
    private Dictionary<string, byte[]> _baselineFiles = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _baselineLeaves = new(StringComparer.Ordinal);

    private UAssetWorkbench(
        UAsset asset,
        string sourceAssetPath,
        string? sourceUexpPath,
        EngineVersion requestedEngine,
        string? mappingsPath,
        Usmap? mappings,
        IReadOnlyDictionary<string, string> mapStructTypeOverrides,
        ZenPackage? zen = null,
        ZenBinding? zenBinding = null,
        string? legacyRawModeReason = null)
    {
        _asset = asset;
        SourceAssetPath = sourceAssetPath;
        SourceUexpPath = sourceUexpPath;
        _requestedEngine = requestedEngine;
        _mappingsPath = mappingsPath;
        _mappings = mappings;
        _zen = zen;
        _zenBinding = zenBinding;
        _legacyRawModeReason = legacyRawModeReason;
        foreach (var pair in mapStructTypeOverrides)
        {
            _mapStructTypeOverrides[pair.Key] = pair.Value;
        }
        AssetBytes = new FileInfo(sourceAssetPath).Length;
        UexpBytes = sourceUexpPath is not null && File.Exists(sourceUexpPath) ? new FileInfo(sourceUexpPath).Length : 0;
        SourceSha256 = Sha256OfFile(sourceAssetPath);
        _baselineFiles = new Dictionary<string, byte[]>(UAssetRoundTripGuard.Capture(sourceAssetPath), StringComparer.OrdinalIgnoreCase);
        _baselineLeaves = CaptureLeafState();
    }

    public string SourceAssetPath { get; }
    public string? SourceUexpPath { get; }
    public bool HasSeparateUexp => SourceUexpPath is not null && File.Exists(SourceUexpPath);
    public long AssetBytes { get; }
    public long UexpBytes { get; }
    public string SourceSha256 { get; }
    public EngineVersion RequestedEngineVersion => _requestedEngine;
    public EngineVersion DetectedEngineVersion => _asset.GetEngineVersion();
    public string? MappingsPath => _mappingsPath;
    public IReadOnlyDictionary<string, string> MapStructTypeOverrides => _mapStructTypeOverrides;
    public bool IsDirty { get; private set; }

    /// <summary>Marks in-memory changes made outside SetValue as modified so Zen saves rebuild the package instead of copying the baseline.</summary>
    public void MarkModified() => IsDirty = true;
    public string? LastSavedPath { get; private set; }
    public string SourceFileName => Path.GetFileName(SourceAssetPath);
    public int ExportCount => _asset.Exports?.Count ?? 0;
    public int ImportCount => _zenBinding?.ZenImportCount ?? (_asset.Imports?.Count ?? 0);
    public bool IsZenIoStore => _zen is not null;
    public ZenPackage? ZenPackage => _zen;
    public bool IsZenRawMode => _zenBinding?.IsRawMode ?? false;
    public bool IsLegacyRawMode => _legacyRawModeReason is not null;
    public bool IsRawMode => IsZenRawMode || IsLegacyRawMode;
    public string? ZenRawModeReason => _zenBinding?.RawModeReason;
    public string? RawModeReason => _zenBinding?.RawModeReason ?? _legacyRawModeReason;
    public string ContainerFormat => _zen is null ? "Legacy UAsset" : _zen.DetectionMessage;
    public int NameCount => _asset.GetNameMapIndexList()?.Count ?? 0;
    public UAsset Asset => _asset;
    public static IReadOnlyList<string> AddPropertyKinds => AddPropertyKindList;

    /// <summary>Central numeric-kind classification shared by the tree metadata and add dialogs.</summary>
    public static bool IsNumericKind(string? kind) => UAssetPropertyTypeCatalog.IsNumericKind(kind);

    public static UAssetWorkbench Open(
        string path,
        EngineVersion requestedEngine = EngineVersion.UNKNOWN,
        string? mappingsPath = null,
        IReadOnlyDictionary<string, string>? mapStructTypeOverrides = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidOperationException("Choose a .uasset or .uexp file.");
        }

        var trimmed = path.Trim().Trim('"');
        var full = SafeFullPath(trimmed, "asset");
        if (full.EndsWith(".umap", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(full)}' is an Unreal map/level package (.umap). OFMT's UAsset workbench reads and writes .uasset/.uexp assets only; it does not parse or modify maps. Open the level in Unreal Engine or UAssetGUI, or export individual assets (.uasset/.uexp) instead.");
        }

        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Asset file not found: {full}", full);
        }

        string assetPath;
        string? uexpPath = null;
        if (full.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            uexpPath = full;
            assetPath = Path.ChangeExtension(full, ".uasset");
            if (!File.Exists(assetPath))
            {
                throw new InvalidOperationException(
                    $"'{Path.GetFileName(full)}' has no matching '{Path.GetFileName(assetPath)}' in the same folder. UAssetAPI reads the .uasset header and appends the .uexp payload; copy both files together.");
            }
        }
        else if (full.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            assetPath = full;
            var companion = Path.ChangeExtension(full, ".uexp");
            if (File.Exists(companion))
            {
                uexpPath = companion;
            }
        }
        else
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(full)}' is not a .uasset or .uexp file. Choose an exported asset file (with its .uexp companion when split) or a .usmap mappings file.");
        }

        var assetInfo = new FileInfo(assetPath);
        if (assetInfo.Length == 0)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(assetPath)}' is empty (0 bytes), so it contains no UAsset package. Export the asset again from FModel or copy the original file; nothing was opened.");
        }

        if (uexpPath is not null && new FileInfo(uexpPath).Length == 0)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(uexpPath)}' is empty (0 bytes). A split asset needs its payload; export both .uasset and .uexp again or remove the broken .uexp if the asset is single-file.");
        }

        UAssetOpenGuard.ValidatePreflight(assetPath);
        if (uexpPath is not null)
        {
            UAssetOpenGuard.ValidateAssetFile(uexpPath, isUexp: true);
        }

        string? fullMappings = null;
        Usmap? mappings = null;
        if (!string.IsNullOrWhiteSpace(mappingsPath))
        {
            fullMappings = SafeFullPath(mappingsPath.Trim().Trim('"'), "mappings");
            if (!File.Exists(fullMappings))
            {
                throw new FileNotFoundException($"Mappings file not found: {fullMappings}", fullMappings);
            }

            try
            {
                mappings = new Usmap(fullMappings);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException($"Mappings '{Path.GetFileName(fullMappings)}' could not be loaded: {exception.Message} Check that it is a complete .usmap file for this engine version.", exception);
            }
        }

        var normalizedOverrides = new Dictionary<string, string>(StringComparer.Ordinal);
        if (mapStructTypeOverrides is not null)
        {
            foreach (var pair in mapStructTypeOverrides)
            {
                var cleanName = (pair.Key ?? string.Empty).Trim();
                var cleanValue = NormalizeMapStructOverrideValue(pair.Value);
                if (cleanName.Length > 0 && cleanValue is not null)
                {
                    normalizedOverrides[cleanName] = cleanValue;
                }
            }
        }

        // Zen/IoStore exports have no legacy UAsset signature; detect them before the legacy reader.
        var sourceBytes = File.ReadAllBytes(assetPath);
        var zen = ZenPackage.TryParse(sourceBytes, out _);
        if (zen is not null)
        {
            zen.AttachSourcePath(assetPath);
            ZenBinding binding;
            try
            {
                binding = ZenAssetAdapter.Bind(zen, mappings, requestedEngine);
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    $"{zen.DetectionMessage}: Zen package could not be read: {exception.Message}", exception);
            }

            binding.Asset.FilePath = assetPath;
            return new UAssetWorkbench(binding.Asset, assetPath, null, requestedEngine, fullMappings, mappings, normalizedOverrides, zen, binding);
        }

        UAsset asset;
        string? legacyRawModeReason = null;
        UAsset ReadLegacyAsset(EngineVersion engine)
        {
            try
            {
                return CreateAndRead(assetPath, engine, mappings, normalizedOverrides);
            }
            catch (Exception exception) when (mappings is null && (exception is InvalidMappingsException || exception.InnerException is InvalidMappingsException))
            {
                legacyRawModeReason =
                    "No mappings loaded: This legacy asset stores unversioned properties whose names and types cannot be read without matching .usmap mappings. " +
                    "Header, names, imports and exports are readable; exports appear as raw data with FUnversionedHeader, names and strings. Open with --mappings <file.usmap>.";
                return CreateAndRead(assetPath, engine, mappings, normalizedOverrides, skipParsingExports: true);
            }
        }

        try
        {
            if (requestedEngine == EngineVersion.UNKNOWN)
            {
                try
                {
                    asset = ReadLegacyAsset(EngineVersion.UNKNOWN);
                }
                catch (UnknownEngineVersionException)
                {
                    asset = ReadLegacyAsset(EngineVersion.VER_UE4_26);
                }
            }
            else
            {
                asset = ReadLegacyAsset(requestedEngine);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            var hint = assetInfo.Length < 32
                ? "The file is very small and may be truncated; export it again."
                : "Check the engine version, add the matching .usmap mappings for unversioned assets, or keep both .uasset and .uexp together.";
            throw new InvalidDataException(
                $"Could not read '{Path.GetFileName(assetPath)}' with engine version {UAssetEngineVersions.Label(requestedEngine)}: {exception.Message} {hint}",
                exception);
        }

        var rawFallbackExports = asset.Exports?
            .Select((export, index) => (Export: export, Index: index))
            .Where(item => item.Export is RawExport)
            .ToList() ?? [];
        if (rawFallbackExports.Count > 0)
        {
            if (mappings is null && asset.HasUnversionedProperties && legacyRawModeReason is null)
            {
                legacyRawModeReason =
                    "No mappings loaded: This legacy asset stores unversioned properties whose names and types cannot be read without matching .usmap mappings. " +
                    "Header, names, imports and exports are readable; exports appear as raw data with FUnversionedHeader, names and strings. Open with --mappings <file.usmap>.";
            }
            else if (legacyRawModeReason is null)
            {
                var first = rawFallbackExports[0];
                var exportName = first.Export.ObjectName?.ToString() ?? $"(export #{first.Index})";
                var rawSize = (first.Export as RawExport)?.Data?.Length ?? first.Export.SerialSize;
                throw new InvalidDataException(
                    $"Could not read '{Path.GetFileName(assetPath)}': export #{first.Index} '{exportName}' at offset {first.Export.SerialOffset} ({rawSize} byte(s)) " +
                    "could not be decoded and was only kept as raw bytes. The file may be truncated/corrupt or the engine version/.usmap mappings may not match this asset. " +
                    "No properties were shown silently; check the engine version, export the asset again or load the matching .usmap.");
            }
        }

        UAssetOpenGuard.ValidateHeaderCounts(
            Path.GetFileName(assetPath),
            assetInfo.Length,
            asset.GetNameMapIndexList()?.Count ?? 0,
            asset.Imports?.Count ?? 0,
            asset.Exports?.Count ?? 0);
        UAssetOpenGuard.ValidateNames(
            asset.GetNameMapIndexList().Select(entry => entry?.ToString()),
            Path.GetFileName(assetPath));

        return new UAssetWorkbench(asset, assetPath, uexpPath, requestedEngine, fullMappings, mappings, normalizedOverrides,
            legacyRawModeReason: legacyRawModeReason);
    }

    private static UAsset CreateAndRead(
        string assetPath,
        EngineVersion engineVersion,
        Usmap? mappings,
        IReadOnlyDictionary<string, string> overrides,
        bool skipParsingExports = false)
    {
        var asset = new UAsset(engineVersion, mappings)
        {
            FilePath = assetPath,
            CustomSerializationFlags = skipParsingExports ? CustomSerializationFlags.SkipParsingExports : CustomSerializationFlags.None,
        };
        ApplyMapStructTypeOverrides(asset, overrides);
        asset.Read(asset.PathToReader(assetPath));
        return asset;
    }

    /// <summary>
    /// Parses UAssetGUI-style map struct type overrides. Accepts lines of the form
    /// "MapPropertyName=KeyStruct:ValueStruct" (semicolon or newline separated). An empty side
    /// is allowed, for example "Items=:LinearColor" or "Ids=Guid:".
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseMapStructOverrides(string? text) =>
        UAssetClipboardCodec.ParseMapStructOverrides(text);

    public static string FormatMapStructOverrides(IEnumerable<KeyValuePair<string, string>>? overrides) =>
        UAssetClipboardCodec.FormatMapStructOverrides(overrides);

    private static string? NormalizeMapStructOverrideValue(string? value) =>
        UAssetClipboardCodec.NormalizeMapStructOverrideValue(value);

    private static void ApplyMapStructTypeOverrides(UAsset asset, IReadOnlyDictionary<string, string> overrides) =>
        UAssetClipboardCodec.ApplyMapStructTypeOverrides(asset, overrides);

    private static string SafeFullPath(string path, string what)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidOperationException(
                $"The {what} path '{path}' is not a valid file path: {exception.Message} Choose a shorter local path without invalid characters.", exception);
        }
    }

    // ----------------------------------------------------------------- header / maps

    public IReadOnlyList<UAssetHeaderField> ReadHeaderFields()
    {
        var fields = new List<UAssetHeaderField>();
        void Add(string group, string label, string value)
        {
            var description = StudioDescriptions.HeaderDescription(label);
            if (string.IsNullOrEmpty(description) && string.Equals(group, "Custom versions", StringComparison.Ordinal))
            {
                description = $"Custom version counter for {label}. It records which engine/game layout revision this asset was saved with; changing it can break reading.";
            }

            fields.Add(new UAssetHeaderField(group, label, value, NumberHighlighter.ContainsNumber(value)) { Description = description });
        }

        Add("File", "Source asset", SourceAssetPath);
        Add("File", "Source .uexp", HasSeparateUexp ? SourceUexpPath! : "(single-file or no .uexp)");
        var sourceUbulk = Path.ChangeExtension(SourceAssetPath, ".ubulk");
        var sourceUptnl = Path.ChangeExtension(SourceAssetPath, ".uptnl");
        Add("File", "Source .ubulk", sourceUbulk is not null && File.Exists(sourceUbulk) ? sourceUbulk : "(none)");
        Add("File", "Source .uptnl", sourceUptnl is not null && File.Exists(sourceUptnl) ? sourceUptnl : "(none)");
        Add("File", "Asset bytes", AssetBytes.ToString(CultureInfo.InvariantCulture));
        Add("File", ".uexp bytes", UexpBytes.ToString(CultureInfo.InvariantCulture));
        Add("File", "SHA-256", SourceSha256);
        Add("File", "Requested engine", UAssetEngineVersions.Label(_requestedEngine));
        Add("File", "Detected engine", UAssetEngineVersions.Label(DetectedEngineVersion));
        Add("File", "Mappings", _mappingsPath ?? "(none)");
        if (_legacyRawModeReason is not null)
        {
            Add("File", "Write support", "read-only properties (raw fallback without mappings); unchanged save preserves raw bytes");
            Add("Package", "Raw mode note", _legacyRawModeReason);
        }
        if (_zen is not null)
        {
            Add("File", "Container format", _zen.DetectionMessage);
            Add("File", "Write support", IsZenRawMode
                ? "read-only properties (raw mode without mappings); container write preserves raw bytes"
                : "read/write (single-file Zen-IoStore .uasset)");
            Add("Zen", "Layout", _zen.LayoutLabel);
            Add("Zen", "Package name (summary)", _zen.PackagePath);
            Add("Zen", "Header size", _zen.HeaderSize.ToString(CultureInfo.InvariantCulture));
            Add("Zen", "Cooked header size", _zen.CookedHeaderSize.ToString(CultureInfo.InvariantCulture));
            Add("Zen", "Package flags", $"0x{_zen.PackageFlags:x8}");
            Add("Zen", "Name map entries", _zen.Names.Count.ToString(CultureInfo.InvariantCulture));
            Add("Zen", "Import map entries", _zen.ImportMap.Count.ToString(CultureInfo.InvariantCulture));
            Add("Zen", "Export map entries", _zen.ExportMap.Count.ToString(CultureInfo.InvariantCulture));
            Add("Zen", "Bundle entries", _zen.BundleEntries.Count.ToString(CultureInfo.InvariantCulture));
            var opaqueTrailingBytes = _zenBinding?.ExportTrailingData.Sum(data => (long)data.Length) ?? 0;
            if (opaqueTrailingBytes > 0)
            {
                Add("Zen", "Opaque export trailer", $"{opaqueTrailingBytes} byte(s) preserved (inline material shader maps/resources)");
            }
            if (_zen.Layout == ZenLayoutKind.Ue5Modern)
            {
                if (_zen.HasVersioningInfo)
                {
                    Add("Zen", "Has versioning info", "true");
                    if (_zen.VersionInfo is { } version)
                    {
                        Add("Zen", "Zen version", version.ZenVersion.ToString(CultureInfo.InvariantCulture));
                        Add("Zen", "File version UE4", version.FileVersionUe4.ToString(CultureInfo.InvariantCulture));
                        Add("Zen", "File version UE5", version.FileVersionUe5.ToString(CultureInfo.InvariantCulture));
                        Add("Zen", "Licensee version", version.LicenseeVersion.ToString(CultureInfo.InvariantCulture));
                    }
                }
                else
                {
                    Add("Zen", "Has versioning info", "false");
                }

                Add("Zen", "Cell maps", _zen.HasCellOffsets ? "present" : "absent");
                Add("Zen", "Imported public export hashes offset", _zen.ImportedPublicExportHashesOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Import map offset", _zen.ImportMapOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Export map offset", _zen.ExportMapOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Export bundle entries offset", _zen.ExportBundleEntriesOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Dependency bundle headers offset", _zen.DependencyBundleHeadersOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Dependency bundle entries offset", _zen.DependencyBundleEntriesOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Imported package names offset", _zen.ImportedPackageNamesOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Export data start", _zen.HeaderSize.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                Add("Zen", "Name map names offset", _zen.NameMapNamesOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Name map names size", _zen.NameMapNamesSize.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Name map hashes offset", _zen.NameMapHashesOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Name map hashes size", _zen.NameMapHashesSize.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Import map offset", _zen.ImportMapOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Export map offset", _zen.ExportMapOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Export bundles offset", _zen.ExportBundlesOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Graph data offset", _zen.GraphDataOffset.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Graph data size", _zen.GraphDataSize.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Bundle headers", _zen.LegacyBundleHeaders.Count.ToString(CultureInfo.InvariantCulture));
                Add("Zen", "Export data start", _zen.HeaderSize.ToString(CultureInfo.InvariantCulture));
            }

            if (IsZenRawMode && !string.IsNullOrWhiteSpace(ZenRawModeReason))
            {
                Add("Zen", "Raw mode note", ZenRawModeReason!);
            }
        }

        Add("Package", "Legacy file version", _asset.LegacyFileVersion.ToString(CultureInfo.InvariantCulture));
        Add("Package", "Licensee UE version", _asset.FileVersionLicenseeUE.ToString(CultureInfo.InvariantCulture));
        Add("Package", "Is unversioned", _asset.IsUnversioned.ToString());
        Add("Package", "Object version UE4", ((int)_asset.ObjectVersion).ToString(CultureInfo.InvariantCulture));
        Add("Package", "Object version UE5", ((int)_asset.ObjectVersionUE5).ToString(CultureInfo.InvariantCulture));
        Add("Package", "Has unversioned properties", _asset.HasUnversionedProperties.ToString());
        Add("Package", "Package flags", _asset.PackageFlags.ToString());
        Add("Package", "Package GUID", _asset.PackageGuid.ToString());
        Add("Package", "Package source", _asset.PackageSource.ToString(CultureInfo.InvariantCulture));
        Add("Package", "Folder / package name", _asset.FolderName?.ToString() ?? "(none)");
        Add("Package", "Info", string.IsNullOrEmpty(_asset.Info) ? "(empty)" : _asset.Info);
        Add("Package", "Appended null bytes", _asset.AppendedNullBytes.ToString(CultureInfo.InvariantCulture));

        Add("Counts", "Name map entries", NameCount.ToString(CultureInfo.InvariantCulture));
        Add("Counts", "Imports", ImportCount.ToString(CultureInfo.InvariantCulture));
        Add("Counts", "Exports", ExportCount.ToString(CultureInfo.InvariantCulture));
        Add("Counts", "Soft object paths", (_asset.SoftObjectPathList?.Count ?? 0).ToString(CultureInfo.InvariantCulture));
        Add("Counts", "Searchable names", (_asset.SearchableNames?.Count ?? 0).ToString(CultureInfo.InvariantCulture));
        Add("Counts", "Thumbnails", (_asset.Thumbnails?.Count ?? 0).ToString(CultureInfo.InvariantCulture));
        Add("Counts", "Gatherable text", (_asset.GatherableTextData?.Count ?? 0).ToString(CultureInfo.InvariantCulture));

        Add("Custom versions", "Custom version count", (_asset.CustomVersionContainer?.Count ?? 0).ToString(CultureInfo.InvariantCulture));
        if (_asset.CustomVersionContainer is not null)
        {
            foreach (var customVersion in _asset.CustomVersionContainer)
            {
                var label = customVersion.FriendlyName
                    ?? (customVersion.Name is not null ? customVersion.Name.ToString() : customVersion.Key.ToString());
                Add("Custom versions", label, customVersion.Version.ToString(CultureInfo.InvariantCulture));
            }
        }

        return fields;
    }

    public IReadOnlyList<UAssetNameEntry> ReadNameMap()
    {
        var names = _asset.GetNameMapIndexList();
        if (names is null)
        {
            return [];
        }

        return names.Select((name, index) => new UAssetNameEntry(index, name?.ToString() ?? string.Empty)).ToList();
    }

    public IReadOnlyList<UAssetImportEntry> ReadImports()
    {
        var imports = _asset.Imports;
        if (imports is null)
        {
            return [];
        }

        var count = Math.Min(imports.Count, ImportCount);
        var list = new List<UAssetImportEntry>(count);
        for (var i = 0; i < count; i++)
        {
            var import = imports[i];
            var className = import.ClassName?.ToString() ?? "?";
            var objectName = import.ObjectName?.ToString() ?? "?";
            var outer = DescribePackageIndex(import.OuterIndex);
            var package = DescribePackagePath(i);
            var summary = $"{className} '{objectName}' · Outer: {outer} · Package: {package}";
            list.Add(new UAssetImportEntry(i, className, objectName, outer, package, summary));
        }

        return list;
    }

    public IReadOnlyList<UAssetExportEntry> ReadExports()
    {
        var exports = _asset.Exports;
        if (exports is null)
        {
            return [];
        }

        var list = new List<UAssetExportEntry>(exports.Count);
        for (var i = 0; i < exports.Count; i++)
        {
            var export = exports[i];
            var objectName = export.ObjectName?.ToString() ?? "?";
            var className = export is RawExport && (export.ClassIndex is null || export.ClassIndex.IsNull())
                ? "RawExport"
                : export.GetExportClassType()?.ToString() ?? "?";
            var outer = DescribePackageIndex(export.OuterIndex);
            var kind = export.GetType().Name;
            int propertyCount = export switch
            {
                DataTableExport table => (table.Data?.Count ?? 0) + (table.Table?.Data?.Count ?? 0),
                NormalExport normal => normal.Data?.Count ?? 0,
                _ => 0,
            };
            var summary = export switch
            {
                DataTableExport table =>
                    $"{className} '{objectName}' · {table.Table?.Data?.Count ?? 0} row(s) · {table.Data?.Count ?? 0} propert(ies) · Outer: {outer}",
                NormalExport normal =>
                    $"{className} '{objectName}' · {normal.Data?.Count ?? 0} propert(ies) · Outer: {outer}",
                RawExport raw =>
                    $"{className} '{objectName}' · raw export · {raw.Data?.Length ?? 0} byte(s) · Outer: {outer}",
                _ => $"{className} '{objectName}' · {export.SerialSize} byte(s) · Outer: {outer}",
            };
            var trailingBytes = _zenBinding is not null && i < _zenBinding.ExportTrailingData.Count ? _zenBinding.ExportTrailingData[i].Length : 0;
            if (trailingBytes > 0)
            {
                summary += $" · opaque trailer {trailingBytes} byte(s) preserved";
            }
            list.Add(new UAssetExportEntry(i, objectName, className, outer, export.SerialSize, export.SerialOffset, propertyCount, kind, summary)
            {
                TrailingDataBytes = trailingBytes,
            });
        }

        return list;
    }

    private string DescribePackagePath(int importIndex)
    {
        try
        {
            var path = UAssetSession.ResolvePackagePathFromImport(_asset, FPackageIndex.FromImport(importIndex));
            return string.IsNullOrWhiteSpace(path) ? "(none)" : path;
        }
        catch
        {
            return _asset.Imports[importIndex].PackageName?.ToString() ?? "(none)";
        }
    }

    private string DescribePackageIndex(FPackageIndex? index)
    {
        if (index is null || index.IsNull())
        {
            return "(package)";
        }

        try
        {
            if (index.IsImport())
            {
                var import = index.ToImport(_asset);
                var name = import.ObjectName?.ToString() ?? "?";
                var path = UAssetSession.ResolvePackagePathFromImport(_asset, index);
                return !string.IsNullOrWhiteSpace(path) && !string.Equals(path, name, StringComparison.Ordinal)
                    ? $"{name}  [{path}] (import)"
                    : $"{name} (import)";
            }

            if (index.IsExport())
            {
                var export = index.ToExport(_asset);
                return $"{export.ObjectName} (export)";
            }
        }
        catch
        {
            // fall through to the raw index
        }

        return $"#{index.Index}";
    }

    // ----------------------------------------------------------------- tree

    public IReadOnlyList<UAssetTreeNode> BuildExportTree(int exportIndex, string? filter = null, bool hideReadOnly = false)
    {
        var export = GetExport(exportIndex);
        var nodes = BuildRootNodes(exportIndex, export);
        if (hideReadOnly)
        {
            nodes = FilterReadOnlyLeaves(nodes);
        }

        if (!string.IsNullOrWhiteSpace(filter))
        {
            nodes = FilterNodes(nodes, filter.Trim());
        }

        return nodes;
    }

    private static List<UAssetTreeNode> FilterReadOnlyLeaves(IEnumerable<UAssetTreeNode> nodes)
    {
        var result = new List<UAssetTreeNode>();
        foreach (var node in nodes)
        {
            var children = FilterReadOnlyLeaves(node.Children);
            if (node.Editable || children.Count > 0 || node.ValueKind == UAssetValueKinds.Row)
            {
                result.Add(node with { Children = children });
            }
        }

        return result;
    }

    private List<UAssetTreeNode> BuildRootNodes(int exportIndex, Export export)
    {
        var nodes = new List<UAssetTreeNode>();
        if (export is DataTableExport table)
        {
            if (table.Table?.Data is not null)
            {
                for (var i = 0; i < table.Table.Data.Count; i++)
                {
                    nodes.Add(BuildRowNode(exportIndex, $"Rows[{i}]", table.Table.Data[i]));
                }
            }

            if (table.Data is not null)
            {
                for (var i = 0; i < table.Data.Count; i++)
                {
                    nodes.Add(BuildNode(exportIndex, $"Data[{i}]", table.Data[i]));
                }
            }
        }
        else if (export is NormalExport normal)
        {
            if (normal.Data is not null)
            {
                for (var i = 0; i < normal.Data.Count; i++)
                {
                    nodes.Add(BuildNode(exportIndex, $"Data[{i}]", normal.Data[i]));
                }
            }
        }
        else if (export is RawExport raw)
        {
            var rawBytes = raw.Data ?? [];
            var bytes = rawBytes.Length;
            var children = BuildRawExportChildren(exportIndex, rawBytes);
            nodes.Add(new UAssetTreeNode(
                exportIndex, "Raw", "Raw data", "RawExport", $"{bytes} byte(s)", string.Empty,
                UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
                "Raw binary export. Edit it in UAssetGUI or the source tool; OFMT saves it unchanged. Open this node for the FUnversionedHeader, name references and readable strings.", children));
        }
        else
        {
            nodes.Add(new UAssetTreeNode(
                exportIndex, "Raw", export.ObjectName?.ToString() ?? "Export", export.GetType().Name,
                $"{export.SerialSize} byte(s)", string.Empty, UAssetValueKinds.Raw, false, false,
                UAssetAddKinds.None, false, false,
                "This export type is not a property container. OFMT keeps it unchanged on save; use UAssetGUI for specialised editors.", []));
        }

        if (nodes.Count == 0)
        {
            var className = export.GetExportClassType()?.ToString() ?? export.GetType().Name;
            var value = export is DataTableExport
                ? $"0 rows · 0 properties · {export.SerialSize} byte(s)"
                : $"0 properties · {export.SerialSize} byte(s)";
            nodes.Add(new UAssetTreeNode(
                exportIndex, "Export", export.ObjectName?.ToString() ?? "Export", className,
                value, string.Empty,
                UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
                "This export has a valid header and class but no rows or serialized properties. OFMT keeps it unchanged on save.", []));
        }

        return nodes;
    }

    private List<UAssetTreeNode> BuildRawExportChildren(int exportIndex, byte[] rawBytes)
    {
        var children = new List<UAssetTreeNode>();
        var header = ZenPackage.InspectUnversionedHeader(rawBytes);
        var headerChildren = new List<UAssetTreeNode>();
        if (header.Error is null)
        {
            int i = 0;
            foreach (var schemaIndex in header.PresentSchemaIndices)
            {
                headerChildren.Add(new UAssetTreeNode(
                    exportIndex, $"Raw/SchemaIndex[{i}]", $"Schema index {schemaIndex}", "Unversioned property (schema index)",
                    "present", string.Empty, UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
                    "Schema property index from the FUnversionedHeader. Load the matching .usmap mapping to resolve the property name, type and value.", []));
                i++;
            }
        }

        var headerValue = header.Error is null
            ? $"{header.FragmentCount} fragment(s), {header.PresentSchemaIndices.Count} schema propert(ies), values at offset {header.ValuesOffset}"
            : $"unreadable: {header.Error}";
        children.Add(new UAssetTreeNode(
            exportIndex, "Raw/UnversionedHeader", "Unversioned properties", "FUnversionedHeader", headerValue, string.Empty,
            UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
            header.Error is null
                ? "The export starts with a valid FUnversionedHeader. Schema indices are visible, but without matching .usmap mappings the property names and typed values cannot be decoded; raw data is preserved unchanged."
                : "No valid FUnversionedHeader was found at the export start. The raw export is still preserved unchanged; load matching .usmap mappings for typed properties.",
            headerChildren));

        var rawNames = _zen is { Names.Count: > 0 } zenNames
            ? zenNames.Names
            : _asset.GetNameMapIndexList()?.Select(name => name?.ToString() ?? string.Empty).ToList() ?? [];
        if (rawNames.Count > 0)
        {
            var references = ZenPackage.FindRawNameReferences(rawBytes, rawNames);
            var referenceChildren = new List<UAssetTreeNode>();
            int ri = 0;
            foreach (var reference in references)
            {
                referenceChildren.Add(new UAssetTreeNode(
                    exportIndex, $"Raw/NameRef[{ri}]", reference.Name, $"FName reference #{reference.NameIndex}",
                    $"first offset {reference.FirstOffset}, {reference.Occurrences} match(es)", string.Empty,
                    UAssetValueKinds.Name, false, false, UAssetAddKinds.None, false, false,
                    "Heuristic FName reference scan of the raw export bytes. Matches are informational; the export data stays byte-identical.", []));
                ri++;
            }
            children.Add(new UAssetTreeNode(
                exportIndex, "Raw/NameReferences", "Name references", "FName scan",
                referenceChildren.Count == 0 ? "(none)" : $"{referenceChildren.Count} name(s)", string.Empty,
                UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
                "Names from the package name map that appear as index references inside the raw export.", referenceChildren));

            var strings = ZenPackage.ExtractRawStrings(rawBytes);
            var stringChildren = new List<UAssetTreeNode>();
            int si = 0;
            foreach (var entry in strings)
            {
                stringChildren.Add(new UAssetTreeNode(
                    exportIndex, $"Raw/String[{si}]", entry.Text, "Readable string", $"offset {entry.Offset}", string.Empty,
                    UAssetValueKinds.String, false, false, UAssetAddKinds.None, false, false,
                    "Readable ASCII/UTF-16 string found in the raw export bytes.", []));
                si++;
            }
            children.Add(new UAssetTreeNode(
                exportIndex, "Raw/Strings", "Embedded strings", "String scan",
                stringChildren.Count == 0 ? "(none)" : $"{stringChildren.Count} string(s)", string.Empty,
                UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
                "Readable strings found in the raw export bytes.", stringChildren));

            var namesChildren = new List<UAssetTreeNode>();
            for (int ni = 0; ni < rawNames.Count; ni++)
            {
                namesChildren.Add(new UAssetTreeNode(
                    exportIndex, $"Raw/NameTable[{ni}]", rawNames[ni], "Name map entry", $"index {ni}", string.Empty,
                    UAssetValueKinds.Name, false, false, UAssetAddKinds.None, false, false,
                    "Entry from the package name map (index used by FName references).", []));
            }
            children.Add(new UAssetTreeNode(
                exportIndex, "Raw/NameTableText", "Name table text (concatenated)",
                "Name map", string.Concat(rawNames), string.Empty,
                UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
                "Raw concatenated name table text. The name batch stores names back-to-back in one string pool, which also makes plain text search find names across entry boundaries.",
                namesChildren));
        }

        var hexChildren = new List<UAssetTreeNode>();
        const int MaxHexPreviewBytes = 512;
        var hexLength = Math.Min(rawBytes.Length, MaxHexPreviewBytes);
        for (int offset = 0; offset < hexLength; offset += 16)
        {
            var count = Math.Min(16, hexLength - offset);
            var slice = rawBytes.AsSpan(offset, count).ToArray();
            var hex = string.Join(' ', slice.Select(value => value.ToString("X2", CultureInfo.InvariantCulture)));
            var ascii = new string(slice.Select(value => value is >= 0x20 and <= 0x7E ? (char)value : '.').ToArray());
            hexChildren.Add(new UAssetTreeNode(
                exportIndex, $"Raw/HexLine[{offset / 16}]", $"0x{offset:X4}", "Hex bytes",
                $"{offset:X4}: {hex,-47}  {ascii}", string.Empty,
                UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
                "Raw export bytes as hex and printable ASCII so unreadable values stay visible without mappings.", []));
        }

        children.Add(new UAssetTreeNode(
            exportIndex, "Raw/HexPreview", "Raw hex preview", "Hex dump",
            rawBytes.Length == 0 ? "(empty)" : $"{hexLength} of {rawBytes.Length} byte(s), 16 bytes per line", string.Empty,
            UAssetValueKinds.Raw, false, false, UAssetAddKinds.None, false, false,
            rawBytes.Length > MaxHexPreviewBytes
                ? $"First {MaxHexPreviewBytes} raw bytes as hex. The full export is {rawBytes.Length} byte(s); bytes beyond the preview stay preserved unchanged."
                : "Complete raw export bytes as hex with printable ASCII. Raw bytes stay preserved unchanged on save.",
            hexChildren));

        return children;
    }

    private UAssetTreeNode BuildRowNode(int exportIndex, string path, StructPropertyData row)
    {
        var fields = BuildListNodes(exportIndex, $"{path}/Fields", row.Value);
        return new UAssetTreeNode(
            exportIndex, path, row.Name?.ToString() ?? "(row)", $"Row · {row.StructType}",
            fields.Count == 0 ? "(empty row)" : $"{fields.Count} field(s)",
            string.Empty, UAssetValueKinds.Row, false, false, UAssetAddKinds.StructField,
            true, true,
            "DataTable row. Add, edit, duplicate or delete fields; delete the row to remove it from the table.",
            fields);
    }

    private List<UAssetTreeNode> BuildListNodes(int exportIndex, string basePath, IEnumerable<PropertyData>? properties)
    {
        var nodes = new List<UAssetTreeNode>();
        if (properties is null)
        {
            return nodes;
        }

        var index = 0;
        foreach (var property in properties)
        {
            nodes.Add(BuildNode(exportIndex, $"{basePath}[{index}]", property));
            index++;
        }

        return nodes;
    }

    private UAssetTreeNode BuildNode(int exportIndex, string path, PropertyData property, string? nameOverride = null)
    {
        UAssetOpenGuard.ValidateDepthFromPath(path);
        var name = nameOverride ?? property.Name?.ToString() ?? "(unnamed)";
        var hint = string.Empty;
        var children = new List<UAssetTreeNode>();

        switch (property)
        {
            case FloatPropertyData floatData:
                return Leaf(exportIndex, path, name, "Float", FormatSingle(floatData.Value), UAssetValueKinds.Number, isNumeric: true);
            case DoublePropertyData doubleData:
                return Leaf(exportIndex, path, name, "Double", doubleData.Value.ToString("G17", CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case Int8PropertyData int8Data:
                return Leaf(exportIndex, path, name, "Int8", int8Data.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case Int16PropertyData int16Data:
                return Leaf(exportIndex, path, name, "Int16", int16Data.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case IntPropertyData intData:
                return Leaf(exportIndex, path, name, "Int", intData.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case Int64PropertyData int64Data:
                return Leaf(exportIndex, path, name, "Int64", int64Data.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case UInt16PropertyData uint16Data:
                return Leaf(exportIndex, path, name, "UInt16", uint16Data.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case UInt32PropertyData uint32Data:
                return Leaf(exportIndex, path, name, "UInt32", uint32Data.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case UInt64PropertyData uint64Data:
                return Leaf(exportIndex, path, name, "UInt64", uint64Data.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case BoolPropertyData boolData:
                return Leaf(exportIndex, path, name, "Bool", boolData.Value ? "true" : "false", UAssetValueKinds.Boolean);
            case BytePropertyData byteData:
                if (byteData.ByteType == BytePropertyType.FName)
                {
                    var rawEnum = byteData.EnumValue?.ToString() ?? "None";
                    return Leaf(exportIndex, path, name, $"Byte · {byteData.EnumType}", ShortEnum(rawEnum), UAssetValueKinds.Enum, rawValue: rawEnum,
                        hint: "Enum stored in a byte. Enter a value name (with or without Enum:: prefix).");
                }

                return Leaf(exportIndex, path, name, "Byte", byteData.Value.ToString(CultureInfo.InvariantCulture), UAssetValueKinds.Number, isNumeric: true);
            case EnumPropertyData enumData:
            {
                var rawEnum = enumData.Value?.ToString() ?? "None";
                return Leaf(exportIndex, path, name, $"Enum · {enumData.EnumType}", ShortEnum(rawEnum), UAssetValueKinds.Enum, rawValue: rawEnum,
                    hint: "Enter the value name. The Enum:: prefix is kept when the original value uses one.");
            }
            case NamePropertyData nameData:
                return Leaf(exportIndex, path, name, "Name", nameData.Value?.ToString() ?? "None", UAssetValueKinds.Name);
            case StrPropertyData strData:
                return Leaf(exportIndex, path, name, "String", strData.Value?.ToString() ?? string.Empty, UAssetValueKinds.String);
            case TextPropertyData textData:
            {
                var raw = FormatText(textData);
                var editable = IsEditableText(textData);
                return Leaf(exportIndex, path, name, $"Text · {textData.HistoryType}", raw, UAssetValueKinds.Text, editable,
                    rawValue: raw,
                    hint: editable
                        ? textData.HistoryType == TextHistoryType.StringTableEntry
                            ? "String table text. Edit as TableId::Key (for example ItemNames::Rifle_01)."
                            : "Editable text (Base / None history)."
                        : "Format/transform text histories keep nested FText arguments (SourceFmt, Arguments/ArgumentsData, FormatOptions) that OFMT does not edit yet; they stay unchanged on save. Use UAssetGUI or edit the JSON export.",
                    children: BuildTextChildren(exportIndex, path, textData));
            }
            case SoftObjectPropertyData softData:
            {
                var raw = FormatSoftObjectPath(softData.Value);
                var usesList = (_asset.SoftObjectPathList?.Count ?? 0) > 0;
                return Leaf(exportIndex, path, name, "SoftObject", raw, UAssetValueKinds.SoftObject, true, rawValue: raw,
                    hint: usesList
                        ? "Asset path as /Game/Path/Asset.Asset[:SubObject]. This asset uses SoftObjectPathList: editing updates the shared list entry used by this property."
                        : "Asset path as /Game/Path/Asset.Asset[:SubObject].");
            }
            case SoftObjectPathPropertyData softPathData:
            {
                var raw = FormatSoftObjectPathProperty(softPathData);
                return Leaf(exportIndex, path, name, $"SoftObjectPath · {softPathData.PropertyType}", raw, UAssetValueKinds.SoftObjectPath, true, rawValue: raw,
                    hint: "Asset path as /Game/Path/Asset.Asset[:SubObject] (legacy soft object path / soft class path). Empty or None clears it.");
            }
            case AssetObjectPropertyData assetObjectData:
            {
                var raw = assetObjectData.Value?.ToString() ?? string.Empty;
                return Leaf(exportIndex, path, name, "AssetObject", raw, UAssetValueKinds.AssetObject, true, rawValue: raw,
                    hint: "Asset object path string (legacy AssetObjectProperty). Edit as a plain path.");
            }
            case ObjectPropertyData objectData:
            {
                var rawIndex = objectData.Value?.Index ?? 0;
                var objectDisplay = objectData.Value is null || objectData.Value.IsNull()
                    ? "(null)"
                    : DescribePackageIndex(objectData.Value);
                return Leaf(exportIndex, path, name, "Object", objectDisplay, UAssetValueKinds.Object,
                    isNumeric: true,
                    rawValue: rawIndex.ToString(CultureInfo.InvariantCulture),
                    hint: "Package index: positive = export (1-based), negative = import (-1 = first import), 0 = null.");
            }
            case StructPropertyData structData:
            {
                children = BuildListNodes(exportIndex, $"{path}/Fields", structData.Value);
                return new UAssetTreeNode(
                    exportIndex, path, name, $"Struct · {structData.StructType}",
                    children.Count == 0 ? "(empty struct)" : $"{children.Count} field(s)",
                    string.Empty, UAssetValueKinds.Struct, false, false, UAssetAddKinds.StructField, true, true,
                    "Struct container. Open it to edit fields, add a field, duplicate or delete it.", children);
            }
            case RawStructPropertyData rawStruct:
            {
                var bytes = rawStruct.Value ?? [];
                return Leaf(exportIndex, path, name, $"RawStruct · {rawStruct.StructType}", $"{bytes.Length} byte(s)", UAssetValueKinds.RawStruct, true,
                    rawValue: FormatHex(bytes),
                    hint: "Raw struct bytes. Edit as hex bytes, for example 01 02 FF (spaces are optional). Keep the byte layout of the named struct type (for example Guid = 16 bytes, Vector = 12 bytes); if the bytes do not match a known engine struct, UAssetAPI may read the field back as raw data. Save a copy and read it back to verify.", children: []);
            }
            case SetPropertyData setData:
            {
                children = BuildListNodes(exportIndex, $"{path}/Elements", setData.Value);
                return new UAssetTreeNode(
                    exportIndex, path, name, $"Set · {setData.ArrayType}",
                    children.Count == 0 ? "(empty set)" : $"{children.Count} element(s)",
                    string.Empty, UAssetValueKinds.Set, false, false, UAssetAddKinds.SetElement, true, true,
                    "Set container. Add an element, edit or delete existing elements.", children);
            }
            case ArrayPropertyData arrayData:
            {
                children = BuildListNodes(exportIndex, $"{path}/Elements", arrayData.Value);
                return new UAssetTreeNode(
                    exportIndex, path, name, $"Array · {arrayData.ArrayType}",
                    children.Count == 0 ? "(empty array)" : $"{children.Count} element(s)",
                    string.Empty, UAssetValueKinds.Array, false, false, UAssetAddKinds.ArrayElement, true, true,
                    "Array container. Add an element, edit or delete existing elements.", children);
            }
            case MapPropertyData mapData:
            {
                var entryCount = mapData.Value?.Count ?? 0;
                var entryKeys = mapData.Value?.Keys.ToList() ?? [];
                for (var i = 0; i < entryCount; i++)
                {
                    var keyProperty = entryKeys[i];
                    var valueProperty = mapData.Value![i];
                    var entryPath = $"{path}/Entries[{i}]";
                    var keyText = ShortDisplay(keyProperty);
                    var valueText = ShortDisplay(valueProperty);
                    var entryChildren = new List<UAssetTreeNode>
                    {
                        BuildNode(exportIndex, $"{entryPath}/Key", keyProperty, "Key"),
                        BuildNode(exportIndex, $"{entryPath}/Value", valueProperty, "Value"),
                    };
                    children.Add(new UAssetTreeNode(
                        exportIndex, entryPath, $"{keyText}", $"Map entry · {mapData.KeyType} → {mapData.ValueType}",
                        $"{keyText} → {valueText}", string.Empty, UAssetValueKinds.MapEntry, false, false,
                        UAssetAddKinds.None, true, true,
                        "Map entry. Edit Key or Value below; duplicate or delete the whole entry here.", entryChildren));
                }

                return new UAssetTreeNode(
                    exportIndex, path, name, $"Map · {mapData.KeyType} → {mapData.ValueType}",
                    children.Count == 0 ? "(empty map)" : $"{children.Count} entry/entries",
                    string.Empty, UAssetValueKinds.Map, false, false, UAssetAddKinds.MapEntry, true, true,
                    "Map container. Add a key/value pair, or edit, duplicate and delete entries.", children);
            }
            case GameplayTagContainerPropertyData tagData:
            {
                var tags = tagData.Value ?? [];
                var rawTags = string.Join(", ", tags.Select(tag => tag?.ToString() ?? string.Empty));
                return Leaf(exportIndex, path, name, "GameplayTagContainer", rawTags.Length == 0 ? "(empty)" : rawTags,
                    UAssetValueKinds.GameplayTagContainer, editable: true, rawValue: rawTags,
                    hint: "Comma-separated gameplay tags, for example Damage.Type.Physical, Weapon.Rarity.Legendary.");
            }
            case DelegatePropertyData delegateData:
            {
                var formatted = FormatDelegate(delegateData.Value);
                return Leaf(exportIndex, path, name, "Delegate", formatted, UAssetValueKinds.Delegate, true, rawValue: formatted,
                    hint: "Delegate reference. Edit as Object=<packageIndex>; Delegate=<FunctionName>, for example Object=-1; Delegate=OnLegacy.");
            }
            case MulticastDelegatePropertyData multicastData:
            {
                var formatted = FormatMulticastDelegate(multicastData.Value);
                return Leaf(exportIndex, path, name, "MulticastDelegate",
                    multicastData.Value is { Length: > 0 } ? $"{multicastData.Value.Length} delegate(s)" : "(empty)",
                    UAssetValueKinds.Delegate, true, rawValue: formatted,
                    hint: "Multicast delegate list. Edit as one or more entries separated by '|', each Object=<packageIndex>; Delegate=<FunctionName>. Empty clears the list.");
            }
            case FieldPathPropertyData fieldPathData:
            {
                var formatted = FormatFieldPathEdit(fieldPathData.Value);
                return Leaf(exportIndex, path, name, "FieldPath", FormatFieldPath(fieldPathData.Value), UAssetValueKinds.FieldPath, true, rawValue: formatted,
                    hint: "Field path. Edit as Owner=<packageIndex>; InnerField:OuterField (field names from inner to outer, colon separated; leave the names empty for an empty path).");
            }
            case UnknownPropertyData unknown:
            {
                var bytes = unknown.Value ?? [];
                return Leaf(exportIndex, path, name, $"Unknown · {unknown.SerializingPropertyType}", $"{bytes.Length} byte(s)", UAssetValueKinds.Raw, true,
                    rawValue: UAssetRoundTripGuard.FormatHex(bytes),
                    hint: "Unknown or unsupported property type. Edit the raw value as hex bytes, for example 01 02 FF (spaces optional). The type tag is kept unchanged; save a copy and read it back to verify.");
            }
            default:
                if (StructuredValueCodec.TryDescribeMaterialInput(property, out var materialInputType, out var materialInputText))
                {
                    return Leaf(exportIndex, path, name, $"Struct · {materialInputType}", materialInputText,
                        UAssetValueKinds.Struct, editable: false, rawValue: materialInputText,
                        hint: "Material graph input (expression reference, output pin, mask and constant fallback). The connected expression is stored outside the serialized properties; this value stays unchanged on save.");
                }

                if (StructuredValueCodec.TryDescribe(property, out var structuredType, out var structuredText))
                {
                    var isHex = structuredType == "Raw bytes";
                    return Leaf(exportIndex, path, name,
                        $"{property.PropertyType?.ToString() ?? property.GetType().Name.Replace("PropertyData", string.Empty)} · {structuredType}",
                        isHex ? $"{structuredText.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length} byte(s)" : structuredText,
                        UAssetValueKinds.Raw, true, isHex: false,
                        rawValue: structuredText,
                        hint: isHex
                            ? "Raw byte fallback. Edit as hex bytes, for example 01 02 FF (spaces optional)."
                            : "Structured value. Edit as Name=Value pairs separated by commas (for example X=1, Y=2, Z=3) or as positional values in field order.");
                }

                var fallbackBytes = TrySerializePropertyValue(property);
                if (fallbackBytes is not null)
                {
                    return Leaf(exportIndex, path, name,
                        $"Hex · {property.PropertyType?.ToString() ?? property.GetType().Name.Replace("PropertyData", string.Empty)}",
                        $"{fallbackBytes.Length} byte(s)", UAssetValueKinds.Raw, true,
                        rawValue: UAssetRoundTripGuard.FormatHex(fallbackBytes),
                        hint: "Raw hex fallback for a property type without a structured editor. Edit as hex bytes, for example 01 02 FF (spaces optional). The type tag is kept; save a copy and read it back to verify.");
                }

                return Leaf(exportIndex, path, name, property.PropertyType?.ToString() ?? property.GetType().Name.Replace("PropertyData", string.Empty),
                    property.RawValue?.ToString() ?? property.ToString() ?? "(value)", UAssetValueKinds.Raw, false,
                    hint: "This property type could not be serialized for a hex fallback and is kept unchanged on save. The value is preserved byte-for-byte and shown in the JSON export.");
        }

        UAssetTreeNode Leaf(
            int exportIndex,
            string nodePath,
            string nodeName,
            string type,
            string value,
            string kind,
            bool editable = true,
            bool isNumeric = false,
            string? rawValue = null,
            string hint = "",
            List<UAssetTreeNode>? children = null,
            bool isHex = false)
        {
            var rule = WeaponPropertyCatalog.RuleFor(nodeName);
            var label = rule is not null && !string.Equals(rule.Label, nodeName, StringComparison.Ordinal) ? rule.Label : string.Empty;
            var unit = rule?.Unit ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(label) && !string.IsNullOrWhiteSpace(unit) && !hint.Contains(unit, StringComparison.Ordinal))
            {
                hint = string.IsNullOrWhiteSpace(hint) ? $"{label} · unit: {unit}" : $"{label} · unit: {unit}. {hint}";
            }
            else if (!string.IsNullOrWhiteSpace(label) && string.IsNullOrWhiteSpace(hint))
            {
                hint = label;
            }

            return new UAssetTreeNode(
                exportIndex, nodePath, nodeName, type, value, rawValue ?? value, kind, editable, isNumeric,
                UAssetAddKinds.None, true, true, hint, children ?? [])
            {
                Label = label,
                Unit = unit,
            };
        }
    }

    private static UAssetTreeNode BuildTextChild(int exportIndex, string path, string name, string type, string value) =>
        new(exportIndex, path, name, type, value, value, UAssetValueKinds.String, false, false,
            UAssetAddKinds.None, false, false, "Text metadata is read-only.", []);

    private List<UAssetTreeNode> BuildTextChildren(int exportIndex, string path, TextPropertyData text)
    {
        var children = new List<UAssetTreeNode>();
        if (text.Namespace is not null)
        {
            children.Add(BuildTextChild(exportIndex, $"{path}/Fields[0]", "Namespace", "Name", text.Namespace.ToString()));
        }

        if (text.TableId is not null)
        {
            children.Add(BuildTextChild(exportIndex, $"{path}/Fields[{children.Count}]", "TableId", "Name", text.TableId.ToString()));
        }

        if (text.CultureInvariantString is not null)
        {
            children.Add(BuildTextChild(exportIndex, $"{path}/Fields[{children.Count}]", "SourceString", "String", text.CultureInvariantString.ToString()));
        }

        return children;
    }

    private static List<UAssetTreeNode> FilterNodes(IEnumerable<UAssetTreeNode> nodes, string filter)
    {
        var result = new List<UAssetTreeNode>();
        foreach (var node in nodes)
        {
            var selfMatch =
                node.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                node.Type.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                node.Value.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                node.Path.Contains(filter, StringComparison.OrdinalIgnoreCase);
            var matchingChildren = FilterNodes(node.Children, filter);
            if (selfMatch || matchingChildren.Count > 0)
            {
                result.Add(node with { Children = matchingChildren });
            }
        }

        return result;
    }

    // ----------------------------------------------------------------- value edits

    public string SetValue(int exportIndex, string path, string newValue)
    {
        var property = ResolveProperty(exportIndex, path);
        var displayName = PropertyDisplayName(path, property);
        var before = ShortDisplay(property);
        var original = DeepClone(property);
        var input = newValue ?? string.Empty;
        try
        {
            if (IsHexFallbackProperty(property))
            {
                var bytes = UAssetRoundTripGuard.ParseHex(input);
                var replacement = CreateHexFallbackProperty(property, bytes);
                ReplacePropertyAtPath(exportIndex, path, replacement);
                property = replacement;
                VerifyReadBack(property, path, displayName, input);
            }
            else
            {
                ApplyLeafValue(property, input, path);
                VerifyReadBack(property, path, displayName, input);
            }
        }
        catch (NotSupportedException exception)
        {
            RestorePropertyValue(exportIndex, path, original);
            throw new NotSupportedException($"Asset '{SourceFileName}', property '{displayName}', value '{input}': {exception.Message}", exception);
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException or InvalidDataException)
        {
            RestorePropertyValue(exportIndex, path, original);
            var context = $"Asset '{SourceFileName}', property '{displayName}', value '{input}': ";
            if (exception is InvalidDataException)
            {
                throw new InvalidDataException(context + exception.Message, exception);
            }

            throw new InvalidOperationException(context + exception.Message, exception);
        }

        IsDirty = true;
        return $"{displayName}: {before} → {ShortDisplay(property)}";
    }

    /// <summary>
    /// Re-serializes the edited property to JSON and reads it back into a fresh PropertyData.

    /// Any difference between the written and read-back value blocks the edit and restores the old value.

    /// </summary>
    private void VerifyReadBack(PropertyData property, string path, string displayName, string input)
    {
        var expected = ShortDisplay(property);
        string json;
        PropertyData? readBack;
        try
        {
            EnsureSerializationNames(_asset);
            json = _asset.SerializeJsonObject(property, false);
            readBack = _asset.DeserializeJsonObject<PropertyData>(json);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"read-back failed for property '{displayName}' after writing '{input}': {exception.Message}", exception);
        }

        if (readBack is null)
        {
            throw new InvalidDataException($"read-back returned no property for '{displayName}' after writing '{input}'.");
        }

        var actual = ShortDisplay(readBack);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"read-back mismatch (wrote '{expected}', read '{actual}').");
        }
    }

    private void RestorePropertyValue(int exportIndex, string path, PropertyData original)
    {
        try
        {
            ReplacePropertyAtPath(exportIndex, path, original);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Keep the original error path; the restore is best-effort only.
        }
    }

    private void ReplacePropertyAtPath(int exportIndex, string path, PropertyData replacement)
    {
        var tokens = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0 || !TryParseIndexedToken(tokens[0], out var rootKind, out var rootIndex))
        {
            throw new InvalidOperationException($"'{path}' is not a property path.");
        }

        if (tokens.Length == 1)
        {
            ReplaceLeafProperty(exportIndex, path, replacement);
            return;
        }

        if (tokens.Length >= 2 && (tokens[^1] == "Key" || tokens[^1] == "Value") &&
            TryParseIndexedToken(tokens[^2], out var entryKind, out var entryIndex) && entryKind == "Entries")
        {
            var map = ResolveProperty(exportIndex, string.Join('/', tokens[..^2])) as MapPropertyData
                ?? throw new InvalidOperationException($"'{path}' does not point into a map.");
            var keys = map.Value.Keys.ToList();
            if (entryIndex < 0 || entryIndex >= keys.Count)
            {
                throw new InvalidOperationException($"Map entry {entryIndex} no longer exists for '{path}'.");
            }

            var key = keys[entryIndex];
            if (tokens[^1] == "Value")
            {
                map.Value[key] = replacement;
                return;
            }

            var value = map.Value[key];
            map.Value.Remove(key);
            map.Value.Add(replacement, value);
            return;
        }

        PropertyData parent;
        try
        {
            parent = ResolveProperty(exportIndex, string.Join('/', tokens[..^1]));
        }
        catch (Exception)
        {
            ReplaceLeafProperty(exportIndex, path, replacement);
            return;
        }

        if (!TryParseIndexedToken(tokens[^1], out var kind, out var index))
        {
            throw new InvalidOperationException($"'{path}' does not end in Fields[], Elements[] or Entries[].");
        }

        switch (kind)
        {
            case "Fields" when parent is StructPropertyData structure && structure.Value is not null:
                structure.Value[index] = replacement;
                return;
            case "Elements" when parent is ArrayPropertyData array && array.Value is not null:
                array.Value[index] = replacement;
                return;
            case "Elements" when parent is SetPropertyData set && set.Value is not null:
                set.Value[index] = replacement;
                return;
            default:
                throw new InvalidOperationException($"Cannot restore '{path}' into {parent.GetType().Name}.");
        }
    }

    private bool IsHexFallbackProperty(PropertyData property)
    {
        if (property is FloatPropertyData or DoublePropertyData or Int8PropertyData or Int16PropertyData or IntPropertyData
            or Int64PropertyData or UInt16PropertyData or UInt32PropertyData or UInt64PropertyData or BoolPropertyData
            or BytePropertyData or EnumPropertyData or NamePropertyData or StrPropertyData or TextPropertyData
            or SoftObjectPropertyData or SoftObjectPathPropertyData or AssetObjectPropertyData or RawStructPropertyData
            or DelegatePropertyData or MulticastDelegatePropertyData or FieldPathPropertyData or GameplayTagContainerPropertyData
            or UnknownPropertyData or ObjectPropertyData or StructPropertyData or ArrayPropertyData or MapPropertyData
            or SetPropertyData)
        {
            return false;
        }

        return !StructuredValueCodec.TryDescribe(property, out _, out _);
    }

    private byte[]? TrySerializePropertyValue(PropertyData property)
    {
        try
        {
            using var stream = new MemoryStream();
            using (var writer = new AssetBinaryWriter(stream, _asset))
            {
                property.Write(writer, includeHeader: false);
            }

            return stream.ToArray();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return null;
        }
    }

    private PropertyData CreateHexFallbackProperty(PropertyData property, byte[] bytes)
    {
        if (property is StructPropertyData structure)
        {
            return new RawStructPropertyData(structure.Name)
            {
                StructType = structure.StructType,
                StructGUID = structure.StructGUID,
                SerializeNone = structure.SerializeNone,
                Value = bytes,
            };
        }

        var typeName = property.PropertyType?.ToString() ?? property.GetType().Name.Replace("PropertyData", string.Empty);
        if (typeName.Equals("StructProperty", StringComparison.Ordinal) || property.GetType().Namespace?.Contains("Structs", StringComparison.Ordinal) == true)
        {
            return new RawStructPropertyData(property.Name)
            {
                StructType = FName.DefineDummy(_asset, typeName),
                Value = bytes,
            };
        }

        return new UnknownPropertyData(property.Name)
        {
            SerializingPropertyType = property.PropertyType ?? new FString(typeName),
            Value = bytes,
        };
    }

    private void ApplyLeafValue(PropertyData property, string input, string path)
    {
        var text = input.Trim();
        switch (property)
        {
            case FloatPropertyData data:
                data.Value = ParseSingle(text);
                break;
            case DoublePropertyData data:
                data.Value = ParseDouble(text);
                break;
            case Int8PropertyData data:
                data.Value = sbyte.Parse(RequireText(text, "Int8"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case Int16PropertyData data:
                data.Value = short.Parse(RequireText(text, "Int16"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case IntPropertyData data:
                data.Value = int.Parse(RequireText(text, "Int"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case Int64PropertyData data:
                data.Value = long.Parse(RequireText(text, "Int64"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case UInt16PropertyData data:
                data.Value = ushort.Parse(RequireText(text, "UInt16"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case UInt32PropertyData data:
                data.Value = uint.Parse(RequireText(text, "UInt32"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case UInt64PropertyData data:
                data.Value = ulong.Parse(RequireText(text, "UInt64"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case BoolPropertyData data:
                data.Value = ParseBool(text);
                break;
            case BytePropertyData data:
                if (data.ByteType == BytePropertyType.FName)
                {
                    data.EnumValue = NewName(NormalizeEnumValue(text, data.EnumValue?.ToString()));
                }
                else
                {
                    data.Value = byte.Parse(RequireText(text, "Byte (0-255)"), NumberStyles.Integer, CultureInfo.InvariantCulture);
                }

                break;
            case EnumPropertyData data:
                data.Value = NewName(NormalizeEnumValue(text, data.Value?.ToString()));
                break;
            case NamePropertyData data:
                data.Value = NewName(RequireText(text, "Name"));
                break;
            case StrPropertyData data:
                data.Value = new FString(input);
                break;
            case TextPropertyData data:
                ApplyText(data, input, path);
                break;
            case ObjectPropertyData data:
            {
                var indexText = RequireText(text, "Object package index");
                if (!int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                {
                    throw new InvalidOperationException($"'{input}' is not a package index. Use 0 (null), a positive export index or a negative import index (for example -1).");
                }

                if (index > (_asset.Exports?.Count ?? 0) || -index > (_asset.Imports?.Count ?? 0))
                {
                    throw new InvalidOperationException(
                        $"Package index {index} is outside this asset (exports: {_asset.Exports?.Count ?? 0}, imports: {_asset.Imports?.Count ?? 0}).");
                }

                data.Value = FPackageIndex.FromRawIndex(index);
                break;
            }
            case SoftObjectPropertyData data:
            {
                var oldPath = data.Value;
                var parsed = ParseSoftObjectPath(text);
                if ((_asset.SoftObjectPathList?.Count ?? 0) > 0)
                {
                    UpdateSoftObjectPathListEntry(oldPath, parsed);
                }

                data.Value = parsed;
                break;
            }
            case SoftObjectPathPropertyData data:
                ApplySoftObjectPathProperty(data, input);
                break;
            case AssetObjectPropertyData data:
                data.Value = new FString(text.Trim().Trim('"'));
                break;
            case RawStructPropertyData data:
                data.Value = ParseHexBytes(text);
                break;
            case DelegatePropertyData data:
                data.Value = ParseDelegateEntry(text);
                break;
            case MulticastDelegatePropertyData data:
                data.Value = ParseMulticastDelegates(text);
                break;
            case FieldPathPropertyData data:
                data.Value = ParseFieldPath(text);
                break;
            case GameplayTagContainerPropertyData data:
                data.Value = text.Length == 0
                    ? []
                    : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(NewName).ToArray();
                break;
            case UnknownPropertyData unknown:
                unknown.Value = UAssetRoundTripGuard.ParseHex(text);
                break;
            case StructPropertyData:
            case ArrayPropertyData:
            case MapPropertyData:
                throw new NotSupportedException($"'{path}' is a container. Edit its fields or elements instead of the container itself.");
            default:
                if (StructuredValueCodec.TryApply(property, input, out var structuredError))
                {
                    break;
                }

                if (!string.IsNullOrWhiteSpace(structuredError))
                {
                    throw new FormatException(structuredError);
                }

                throw new NotSupportedException($"'{property.PropertyType}' has no editable value in OFMT ({path}). The value stays unchanged on save; use UAssetGUI or edit the JSON export for this property type.");
        }
    }

    private void ApplyText(TextPropertyData data, string input, string path)
    {
        if (!IsEditableText(data))
        {
            throw new NotSupportedException(
                $"'{path}' uses Text history '{data.HistoryType}', which keeps nested FText arguments (SourceFmt, Arguments/ArgumentsData, FormatOptions) that OFMT does not edit yet. The value stays unchanged on save; use UAssetGUI or edit the JSON export.");
        }

        if (data.HistoryType == TextHistoryType.StringTableEntry)
        {
            var raw = input.Trim();
            var separator = raw.IndexOf("::", StringComparison.Ordinal);
            if (separator <= 0 || separator + 2 >= raw.Length)
            {
                throw new InvalidOperationException(
                    $"'{input}' is not a string-table text. Use TableId::Key, for example ItemNames::Rifle_01.");
            }

            var tableId = raw[..separator].Trim();
            var key = raw[(separator + 2)..].Trim();
            if (tableId.Length == 0 || key.Length == 0)
            {
                throw new InvalidOperationException("A string-table text needs both a table id and a key: TableId::Key.");
            }

            data.TableId = NewName(tableId);
            data.Value = new FString(key);
            return;
        }

        if (data.HistoryType == TextHistoryType.None)
        {
            // HistoryType.None serializes CultureInvariantString (with a has-string flag) in UE4.26+.
            data.Value = new FString(input);
            data.CultureInvariantString = new FString(input);
            return;
        }

        if (data.CultureInvariantString is not null || data.Value is null)
        {
            data.CultureInvariantString = new FString(input);
        }
        else
        {
            data.Value = new FString(input);
        }
    }

    private static bool IsEditableText(TextPropertyData data) =>
        data.HistoryType is TextHistoryType.None or TextHistoryType.Base or TextHistoryType.StringTableEntry;

    // ----------------------------------------------------------------- add / duplicate / delete

    public string AddProperty(int exportIndex, string name, string kind, string? value = null, string? structType = null)
    {
        if (GetExport(exportIndex) is not NormalExport normal)
        {
            throw new NotSupportedException("Only property exports (NormalExport / DataTableExport) can get new properties.");
        }

        var cleanName = ValidateMemberName(name);
        normal.Data ??= [];
        if (normal.Data.Any(property => string.Equals(property.Name?.ToString(), cleanName, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"A property named '{cleanName}' already exists in this export. Choose a different name.");
        }

        var created = CreateProperty(cleanName, kind, value, structType);
        normal.Data.Add(created);
        IsDirty = true;
        var path = $"Data[{normal.Data.Count - 1}]";
        return $"Added {created.PropertyType} '{cleanName}' at {path}";
    }

    public string AddStructField(int exportIndex, string structPath, string name, string kind, string? value = null, string? structType = null)
    {
        var container = ResolveProperty(exportIndex, structPath) as StructPropertyData
            ?? throw new InvalidOperationException($"'{structPath}' is not a struct, so it cannot get a field.");
        var cleanName = ValidateMemberName(name);
        if (container.Value is null)
        {
            container.Value = [];
        }

        if (container.Value.Any(field => string.Equals(field.Name?.ToString(), cleanName, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"A field named '{cleanName}' already exists in '{structPath}'.");
        }

        var created = CreateProperty(cleanName, kind, value, structType);
        container.Value.Add(created);
        IsDirty = true;
        return $"Added {created.PropertyType} '{cleanName}' at {structPath}/Fields[{container.Value.Count - 1}]";
    }

    public string AddArrayElement(int exportIndex, string arrayPath, string? value = null, string? structType = null)
    {
        var container = ResolveProperty(exportIndex, arrayPath);
        ArrayPropertyData array = container as SetPropertyData
            ?? container as ArrayPropertyData
            ?? throw new InvalidOperationException($"'{arrayPath}' is not an array or set, so it cannot get an element.");

        var typeName = NextNonEmpty(array.ArrayType?.ToString(), container is SetPropertyData ? "NameProperty" : "IntProperty");
        var kind = KindFromPropertyType(typeName);
        if (kind is null)
        {
            throw new NotSupportedException($"Elements of type '{typeName}' cannot be added here. Use UAssetGUI or JSON for this element type.");
        }

        var effectiveStructType = structType;
        if (kind == "Struct" && string.IsNullOrWhiteSpace(effectiveStructType))
        {
            effectiveStructType = array.DummyStruct?.StructType?.ToString();
        }

        var element = CreateProperty("Element", kind, value, effectiveStructType);
        var list = (array.Value ?? []).ToList();
        list.Add(element);
        array.Value = list.ToArray();
        IsDirty = true;
        return $"Added {typeName} element at {arrayPath}/Elements[{list.Count - 1}]";
    }

    public string AddMapEntry(int exportIndex, string mapPath, string? keyValue = null, string? valueValue = null,
        string? keyType = null, string? valueType = null, string? keyStructType = null, string? valueStructType = null)
    {
        var map = ResolveProperty(exportIndex, mapPath) as MapPropertyData
            ?? throw new InvalidOperationException($"'{mapPath}' is not a map, so it cannot get an entry.");
        map.Value ??= new TMap<PropertyData, PropertyData>();

        var keyTypeName = NextNonEmpty(keyType, map.KeyType?.ToString(), "IntProperty");
        var valueTypeName = NextNonEmpty(valueType, map.ValueType?.ToString(), "IntProperty");
        var keyKind = KindFromPropertyType(keyTypeName)
            ?? throw new NotSupportedException($"Map key type '{keyTypeName}' is not supported by the add dialog. Use UAssetGUI or JSON.");
        var valueKind = KindFromPropertyType(valueTypeName)
            ?? throw new NotSupportedException($"Map value type '{valueTypeName}' is not supported by the add dialog. Use UAssetGUI or JSON.");

        var keyProperty = CreateProperty("Key", keyKind, keyValue, keyStructType);
        var valueProperty = CreateProperty("Value", valueKind, valueValue, valueStructType);
        map.Value.Add(keyProperty, valueProperty);
        IsDirty = true;
        return $"Added map entry at {mapPath}/Entries[{map.Value.Count - 1}]";
    }

    public string AddTableRow(int exportIndex, string rowName, string? copyFromPath = null, string? structType = null)
    {
        if (GetExport(exportIndex) is not DataTableExport table || table.Table is null)
        {
            throw new InvalidOperationException($"Export {exportIndex} is not a DataTable export with rows.");
        }

        var cleanName = ValidateMemberName(rowName);
        var existingNames = table.Table.Data.Select(row => row.Name?.ToString() ?? string.Empty).ToList();
        if (existingNames.Any(existing => string.Equals(existing, cleanName, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"A row named '{cleanName}' already exists in this DataTable.");
        }

        StructPropertyData row;
        if (!string.IsNullOrWhiteSpace(copyFromPath))
        {
            var source = ResolveProperty(exportIndex, copyFromPath) as StructPropertyData
                ?? throw new InvalidOperationException($"'{copyFromPath}' is not a DataTable row.");
            row = (StructPropertyData)source.Clone();
            row.Name = NewName(cleanName);
        }
        else
        {
            var rowType = structType ?? table.Table.Data.FirstOrDefault()?.StructType?.ToString() ?? "Row";
            row = new StructPropertyData(NewName(cleanName))
            {
                StructType = NewName(rowType),
                Value = [],
            };
        }

        table.Table.Data.Add(row);
        IsDirty = true;
        return $"Added row '{cleanName}' at Rows[{table.Table.Data.Count - 1}]";
    }

    /// <summary>
    /// Adds one column to every row of a DataTable. All rows get a fresh property instance with the
    /// same kind, type hint and initial value, so the table stays consistent before it is saved.
    /// </summary>
    public string AddTableColumn(int exportIndex, string name, string kind, string? value = null, string? structType = null)
    {
        if (GetExport(exportIndex) is not DataTableExport table || table.Table?.Data is null)
        {
            throw new InvalidOperationException($"Export {exportIndex} is not a DataTable export with rows.");
        }

        var cleanName = ValidateMemberName(name);
        if (table.Table.Data.Count == 0)
        {
            throw new InvalidOperationException("Add at least one row before adding a column, so the column has a row layout to attach to.");
        }

        foreach (var existingRow in table.Table.Data)
        {
            if (existingRow.Value?.Any(field => string.Equals(field.Name?.ToString(), cleanName, StringComparison.Ordinal)) == true)
            {
                throw new InvalidOperationException($"A column named '{cleanName}' already exists in row '{existingRow.Name}'.");
            }
        }

        // Create every property before touching the rows: a bad value or type leaves the table unchanged.
        var columns = new List<PropertyData>(table.Table.Data.Count);
        foreach (var _ in table.Table.Data)
        {
            columns.Add(CreateProperty(cleanName, kind, value, structType));
        }

        var fieldIndex = 0;
        for (var i = 0; i < table.Table.Data.Count; i++)
        {
            var row = table.Table.Data[i];
            row.Value ??= [];
            row.Value.Add(columns[i]);
            fieldIndex = row.Value.Count - 1;
        }

        IsDirty = true;
        var created = columns[0];
        return $"Added {created.PropertyType} column '{cleanName}' to {table.Table.Data.Count} row(s) at Rows[0]/Fields[{fieldIndex}]";
    }

    /// <summary>
    /// Links an item/export to a DataTable row. The handle is a DataTableRowHandle struct with
    /// DataTable (object reference to the table asset) and RowName (row key). An existing handle is
    /// updated in place; if none exists, a new handle property is created on this export.
    /// </summary>
    public string LinkDataTableRow(int exportIndex, string tablePath, string rowName, string? handleName = null, string? packagePath = null, bool forceNewHandle = false)
    {
        if (string.IsNullOrWhiteSpace(tablePath))
        {
            throw new InvalidOperationException("Choose the DataTable .uasset file to link.");
        }

        var tableFull = Path.GetFullPath(tablePath.Trim().Trim('"'));
        if (tableFull.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            tableFull = Path.ChangeExtension(tableFull, ".uasset");
        }

        if (!tableFull.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The linked DataTable must be a .uasset file.");
        }

        if (!File.Exists(tableFull))
        {
            throw new FileNotFoundException($"DataTable file not found: {tableFull}", tableFull);
        }

        var tableStem = Path.GetFileNameWithoutExtension(tableFull);
        var target = Open(tableFull);
        var targetTable = target._asset.Exports?.OfType<DataTableExport>().FirstOrDefault()
            ?? throw new InvalidOperationException($"'{Path.GetFileName(tableFull)}' contains no DataTable export.");
        var cleanRow = ValidateMemberName(rowName);
        var targetRows = targetTable.Table?.Data ?? [];
        if (!targetRows.Any(row => string.Equals(row.Name?.ToString(), cleanRow, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"DataTable '{tableStem}' has no row named '{cleanRow}'. Add that row first, then link the item to it.");
        }

        if (GetExport(exportIndex) is not NormalExport export)
        {
            throw new InvalidOperationException($"Export {exportIndex} cannot hold a DataTableRowHandle.");
        }

        export.Data ??= [];
        StructPropertyData? handle = null;
        if (!forceNewHandle && !string.IsNullOrWhiteSpace(handleName))
        {
            var cleanHandle = ValidateMemberName(handleName);
            handle = export.Data.OfType<StructPropertyData>()
                .FirstOrDefault(property => string.Equals(property.Name?.ToString(), cleanHandle, StringComparison.Ordinal));
            if (handle is not null && !string.Equals(handle.StructType?.ToString(), "DataTableRowHandle", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Property '{cleanHandle}' already exists but is a '{handle.StructType}' struct, not a DataTableRowHandle.");
            }
        }
        else if (!forceNewHandle)
        {
            handle = export.Data.OfType<StructPropertyData>()
                .FirstOrDefault(property => string.Equals(property.StructType?.ToString(), "DataTableRowHandle", StringComparison.Ordinal));
        }

        var createdHandle = false;
        if (handle is null)
        {
            var cleanHandle = string.IsNullOrWhiteSpace(handleName) ? "ItemData" : ValidateMemberName(handleName);
            if (export.Data.Any(property => string.Equals(property.Name?.ToString(), cleanHandle, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException($"A property named '{cleanHandle}' already exists in this export.");
            }

            handle = new StructPropertyData(NewName(cleanHandle))
            {
                StructType = NewName("DataTableRowHandle"),
                Value = [],
            };
            export.Data.Add(handle);
            createdHandle = true;
        }

        handle.Value ??= [];
        var dataTableField = handle.Value.OfType<ObjectPropertyData>()
            .FirstOrDefault(property => string.Equals(property.Name?.ToString(), "DataTable", StringComparison.Ordinal));
        if (dataTableField is null)
        {
            dataTableField = new ObjectPropertyData(NewName("DataTable")) { Value = FPackageIndex.FromRawIndex(0) };
            handle.Value.Add(dataTableField);
        }

        var rowNameField = handle.Value.OfType<NamePropertyData>()
            .FirstOrDefault(property => string.Equals(property.Name?.ToString(), "RowName", StringComparison.Ordinal));
        if (rowNameField is null)
        {
            rowNameField = new NamePropertyData(NewName("RowName")) { Value = NewName("None") };
            handle.Value.Add(rowNameField);
        }

        _asset.Imports ??= [];
        var existingImport = dataTableField.Value is { } importIndex && importIndex.IsImport()
            ? importIndex.ToImport(_asset)
            : null;
        string effectivePackage;
        if (existingImport is not null && string.Equals(existingImport.ClassName?.ToString(), "DataTable", StringComparison.Ordinal))
        {
            existingImport.ObjectName = NewName(tableStem);
            var outerPackage = existingImport.OuterIndex is { } outerIndex && outerIndex.IsImport()
                ? outerIndex.ToImport(_asset)
                : null;
            if (outerPackage is not null)
            {
                if (!string.IsNullOrWhiteSpace(packagePath))
                {
                    effectivePackage = NormalizePackagePath(packagePath, tableStem);
                }
                else
                {
                    var oldPackage = outerPackage.ObjectName?.ToString() ?? string.Empty;
                    var slash = oldPackage.LastIndexOf('/');
                    effectivePackage = slash >= 0 ? oldPackage[..(slash + 1)] + tableStem : $"/Game/Athena/Items/{tableStem}";
                }

                outerPackage.ObjectName = NewName(effectivePackage);
            }
            else
            {
                effectivePackage = string.IsNullOrWhiteSpace(packagePath) ? $"/Game/Athena/Items/{tableStem}" : NormalizePackagePath(packagePath, tableStem);
            }

            // Keep the import's optional PackageName field in sync for assets that serialize it.
            if (existingImport.PackageName is not null)
            {
                existingImport.PackageName = NewName(effectivePackage);
            }
        }
        else
        {
            effectivePackage = string.IsNullOrWhiteSpace(packagePath)
                ? $"/Game/Athena/Items/{tableStem}"
                : NormalizePackagePath(packagePath, tableStem);
            var packageImport = new Import("/Script/CoreUObject", "Package", FPackageIndex.FromRawIndex(0), effectivePackage, false, _asset);
            _asset.Imports.Add(packageImport);
            var tableImport = new Import("/Script/Engine", "DataTable", FPackageIndex.FromImport(_asset.Imports.Count - 1), tableStem, false, _asset);
            _asset.Imports.Add(tableImport);
            dataTableField.Value = FPackageIndex.FromImport(_asset.Imports.Count - 1);
        }

        rowNameField.Value = NewName(cleanRow);
        IsDirty = true;
        var dataIndex = export.Data.IndexOf(handle);
        var action = createdHandle ? "Created handle and linked" : "Linked";
        return $"{action} '{handle.Name}' to DataTable '{tableStem}' row '{cleanRow}' ({effectivePackage}) at Data[{dataIndex}]";
    }

    private static string NormalizePackagePath(string packagePath, string tableStem)
    {
        var clean = packagePath.Trim().Replace('\\', '/');
        if (!clean.StartsWith('/'))
        {
            clean = "/" + clean;
        }

        if (!clean.EndsWith("/" + tableStem, StringComparison.Ordinal))
        {
            clean = clean.TrimEnd('/') + "/" + tableStem;
        }

        return clean;
    }

    /// <summary>
    /// Creates a brand-new UE 4.26 DataTable asset from scratch: imports, DataTableExport, RowStruct
    /// reference and optionally a first empty row. The file is written to a staging folder, read
    /// back and only then moved to the target path, so a failed creation never leaves a broken file.
    /// </summary>
    public static UAssetBinarySaveResult CreateDataTable(
        string outputAssetPath,
        string? tableName = null,
        string rowStructName = "FortItemRow",
        string? firstRowName = null,
        bool splitExports = true,
        bool overwrite = false,
        IReadOnlyList<DataTableColumnTemplate>? columns = null)
    {
        if (string.IsNullOrWhiteSpace(outputAssetPath))
        {
            throw new InvalidOperationException("Choose an output .uasset path for the new DataTable.");
        }

        var full = Path.GetFullPath(outputAssetPath.Trim().Trim('"'));
        if (full.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            full = Path.ChangeExtension(full, ".uasset");
        }

        if (!full.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            full += ".uasset";
        }

        var cleanTable = ValidateMemberName(string.IsNullOrWhiteSpace(tableName) ? Path.GetFileNameWithoutExtension(full) : tableName);
        var cleanStruct = ValidateMemberName(string.IsNullOrWhiteSpace(rowStructName) ? "FortItemRow" : rowStructName);
        var cleanFirstRow = string.IsNullOrWhiteSpace(firstRowName) ? null : ValidateMemberName(firstRowName);
        if (columns is { Count: > 0 } && cleanFirstRow is null)
        {
            throw new InvalidOperationException("Choose a first row name before adding schema columns to a new DataTable.");
        }

        var candidates = new[] { full, Path.ChangeExtension(full, ".uexp"), Path.ChangeExtension(full, ".ubulk"), Path.ChangeExtension(full, ".uptnl") };
        var existing = candidates.Where(File.Exists).ToList();
        if (existing.Count > 0 && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output already exists ({string.Join(", ", existing.Select(Path.GetFileName))}). Choose a new path so existing files are never overwritten, or enable overwrite for your own output copy. Nothing was written.");
        }

        var asset = new UAsset(EngineVersion.VER_UE4_26)
        {
            LegacyFileVersion = -7,
            PackageFlags = EPackageFlags.PKG_Cooked | EPackageFlags.PKG_FilterEditorOnly,
        };
        asset.ClearNameIndexList();
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(UAsset).GetField("AdditionalPackagesToCook", flags)?.SetValue(asset, new List<FString>());
        typeof(UAsset).GetField("doWeHaveAssetRegistryData", flags)?.SetValue(asset, false);
        typeof(UAsset).GetField("doWeHaveWorldTileInfo", flags)?.SetValue(asset, false);
        asset.AdditionalFiles = [];
        asset.Generations = [new FGenerationInfo(0, 0)];
        asset.ChunkIDs = [];
        asset.Imports = [];
        asset.UseSeparateBulkDataFiles = splitExports;

        Import AddImport(string classPackage, string className, FPackageIndex outer, string name)
        {
            var import = new Import(classPackage, className, outer, name, false, asset);
            asset.Imports.Add(import);
            return import;
        }

        AddImport("/Script/CoreUObject", "Package", FPackageIndex.FromRawIndex(0), "/Script/Engine");
        AddImport("/Script/CoreUObject", "Class", FPackageIndex.FromImport(0), "DataTable");
        AddImport("/Script/CoreUObject", "Package", FPackageIndex.FromRawIndex(0), "/Script/FortniteGame");
        AddImport("/Script/CoreUObject", "ScriptStruct", FPackageIndex.FromImport(2), cleanStruct);

        var export = new DataTableExport
        {
            Asset = asset,
            Extras = [],
            ObjectName = new FName(asset, cleanTable),
            ClassIndex = FPackageIndex.FromImport(1),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            Table = new UDataTable(),
        };
        export.Data =
        [
            new ObjectPropertyData(new FName(asset, "RowStruct")) { Value = FPackageIndex.FromImport(3) },
        ];

        if (cleanFirstRow is not null)
        {
            var firstRow = new StructPropertyData(new FName(asset, cleanFirstRow))
            {
                StructType = new FName(asset, cleanStruct),
                Value = [],
            };
            if (columns is { Count: > 0 })
            {
                foreach (var column in columns)
                {
                    var cleanColumn = ValidateMemberName(column.Name);
                    if (firstRow.Value.Any(field => string.Equals(field.Name?.ToString(), cleanColumn, StringComparison.Ordinal)))
                    {
                        throw new InvalidOperationException($"The schema contains the column '{cleanColumn}' more than once.");
                    }

                    firstRow.Value.Add(CreateSchemaProperty(asset, column with { Name = cleanColumn }));
                }
            }

            export.Table.Data.Add(firstRow);
        }

        asset.Exports = [export];
        foreach (var name in new[]
                 {
                     "None", "ObjectProperty", "StructProperty", "IntProperty", "FloatProperty", "BoolProperty",
                     "NameProperty", "StrProperty", "TextProperty", "DataTable", "RowStruct", "Package",
                     cleanTable, cleanStruct, cleanFirstRow ?? "None",
                 }.Distinct(StringComparer.Ordinal))
        {
            asset.AddNameReference(new FString(name));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var stagingDir = Path.Combine(Path.GetTempPath(), "ofmt-uasset-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDir);
        var stagedFull = Path.Combine(stagingDir, Path.GetFileName(full));
        try
        {
            EnsureSerializationNames(asset);
            asset.UseSeparateBulkDataFiles = splitExports;
            try
            {
                asset.Write(stagedFull);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException($"UAssetAPI could not write the new DataTable '{cleanTable}': {exception.Message}", exception);
            }

            if (!File.Exists(stagedFull) || new FileInfo(stagedFull).Length == 0)
            {
                throw new InvalidDataException("UAssetAPI did not create a non-empty .uasset file for the new DataTable.");
            }

            var stagedUexp = Path.ChangeExtension(stagedFull, ".uexp");
            if (splitExports && (!File.Exists(stagedUexp) || new FileInfo(stagedUexp).Length == 0))
            {
                throw new InvalidDataException("Split creation did not create a non-empty .uexp file for the new DataTable.");
            }

            UAssetWorkbench reopened;
            try
            {
                reopened = Open(stagedFull, EngineVersion.VER_UE4_26);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException($"The new DataTable could not be read back: {exception.Message}", exception);
            }

            if (!reopened._asset.Exports.OfType<DataTableExport>().Any())
            {
                throw new InvalidDataException("The new DataTable did not read back as a DataTable export.");
            }

            CommitStagedAsset(stagingDir, full, overwrite);
        }
        finally
        {
            TryDeleteDirectory(stagingDir);
        }

        var outputs = candidates.Where(File.Exists).ToList();
        var bytes = new FileInfo(full).Length;
        var rowCount = cleanFirstRow is null ? 0 : 1;
        return new UAssetBinarySaveResult(
            full,
            splitExports,
            outputs,
            bytes,
            outputs.Sum(path => new FileInfo(path).Length),
            Sha256OfFile(full),
            $"Created DataTable '{cleanTable}' (struct {cleanStruct}, {rowCount} row(s), {(splitExports ? "split .uasset + .uexp" : "single .uasset")}): {string.Join(", ", outputs.Select(Path.GetFileName))}. Read-back check passed.");
    }

    public string DuplicateNode(int exportIndex, string path)
    {
        var (tokens, lastKind, index) = ParsePathTail(path);
        var parentPath = string.Join('/', tokens.Take(tokens.Length - 1));
        var export = GetExport(exportIndex);

        switch (lastKind)
        {
            case "Data":
            {
                var normal = export as NormalExport ?? throw new InvalidOperationException("This export has no Data list.");
                var clone = DeepClone(normal.Data[index]);
                normal.Data.Insert(index + 1, clone);
                IsDirty = true;
                return $"Duplicated '{normal.Data[index + 1].Name}' at Data[{index + 1}]";
            }
            case "Rows":
            {
                var table = export as DataTableExport ?? throw new InvalidOperationException("This export is not a DataTable export.");
                var source = table.Table.Data[index];
                var clone = (StructPropertyData)DeepClone(source);
                var baseName = source.Name?.ToString() ?? "Row";
                var unique = MakeUniqueName(baseName + "_Copy", table.Table.Data.Select(row => row.Name?.ToString() ?? string.Empty));
                clone.Name = NewName(unique);
                table.Table.Data.Insert(index + 1, clone);
                IsDirty = true;
                return $"Duplicated row as '{unique}' at Rows[{index + 1}]";
            }
            case "Fields":
            {
                var parent = ResolveProperty(exportIndex, parentPath) as StructPropertyData
                    ?? throw new InvalidOperationException("Parent path is not a struct.");
                var clone = DeepClone(parent.Value[index]);
                var unique = MakeUniqueName(parent.Value[index].Name + "_Copy", parent.Value.Select(field => field.Name?.ToString() ?? string.Empty));
                clone.Name = NewName(unique);
                parent.Value.Insert(index + 1, clone);
                IsDirty = true;
                return $"Duplicated field as '{unique}' at {parentPath}/Fields[{index + 1}]";
            }
            case "Elements":
            {
                var parent = ResolveProperty(exportIndex, parentPath) as ArrayPropertyData
                    ?? throw new InvalidOperationException("Parent path is not an array or set.");
                var clone = DeepClone(parent.Value[index]);
                var list = parent.Value.ToList();
                list.Insert(index + 1, clone);
                parent.Value = list.ToArray();
                IsDirty = true;
                return $"Duplicated element at {parentPath}/Elements[{index + 1}]";
            }
            case "Entries":
            {
                var map = ResolveProperty(exportIndex, parentPath) as MapPropertyData
                    ?? throw new InvalidOperationException("Parent path is not a map.");
                var key = map.Value.Keys.ElementAt(index);
                var value = map.Value[index];
                map.Value.Add(DeepClone(key), DeepClone(value));
                IsDirty = true;
                return $"Duplicated map entry at {parentPath}/Entries[{map.Value.Count - 1}]";
            }
            default:
                throw new NotSupportedException("Only properties, struct fields, array/set elements, map entries and DataTable rows can be duplicated. Duplicate the whole map entry instead of its Key or Value.");
        }
    }

    private static PropertyData DeepClone(PropertyData property)
    {
        switch (property)
        {
            case StructPropertyData structure:
                return new StructPropertyData((FName)structure.Name.Clone())
                {
                    StructType = structure.StructType is null ? null! : new FName(structure.StructType.Asset, structure.StructType.Value, structure.StructType.Number),
                    Value = (structure.Value ?? []).Select(DeepClone).ToList(),
                };
            case SetPropertyData set:
                return new SetPropertyData((FName)set.Name.Clone())
                {
                    ArrayType = set.ArrayType is null ? null! : new FName(set.ArrayType.Asset, set.ArrayType.Value, set.ArrayType.Number),
                    Value = (set.Value ?? []).Select(DeepClone).ToArray(),
                    DummyStruct = set.DummyStruct is null ? null! : (StructPropertyData)DeepClone(set.DummyStruct),
                    ElementsToRemove = set.ElementsToRemove is null ? null! : set.ElementsToRemove.Select(DeepClone).ToArray(),
                };
            case ArrayPropertyData array:
                return new ArrayPropertyData((FName)array.Name.Clone())
                {
                    ArrayType = array.ArrayType is null ? null! : new FName(array.ArrayType.Asset, array.ArrayType.Value, array.ArrayType.Number),
                    Value = (array.Value ?? []).Select(DeepClone).ToArray(),
                    DummyStruct = array.DummyStruct is null ? null! : (StructPropertyData)DeepClone(array.DummyStruct),
                };
            case MapPropertyData map:
            {
                var clone = new MapPropertyData((FName)map.Name.Clone())
                {
                    KeyType = map.KeyType,
                    ValueType = map.ValueType,
                    Value = new TMap<PropertyData, PropertyData>(),
                    KeysToRemove = map.KeysToRemove is null ? null! : map.KeysToRemove.Select(DeepClone).ToArray(),
                };
                if (map.Value is not null)
                {
                    foreach (var key in map.Value.Keys)
                    {
                        clone.Value.Add(DeepClone(key), DeepClone(map.Value[key]));
                    }
                }

                return clone;
            }
            default:
                return (PropertyData)property.Clone();
        }
    }

    public string DeleteNode(int exportIndex, string path)
    {
        var (tokens, lastKind, index) = ParsePathTail(path);
        var parentPath = string.Join('/', tokens.Take(tokens.Length - 1));
        var export = GetExport(exportIndex);

        switch (lastKind)
        {
            case "Data":
            {
                var normal = export as NormalExport ?? throw new InvalidOperationException("This export has no Data list.");
                var removed = normal.Data[index];
                normal.Data.RemoveAt(index);
                IsDirty = true;
                return $"Deleted '{removed.Name}' from {path}";
            }
            case "Rows":
            {
                var table = export as DataTableExport ?? throw new InvalidOperationException("This export is not a DataTable export.");
                var removed = table.Table.Data[index];
                table.Table.Data.RemoveAt(index);
                IsDirty = true;
                return $"Deleted row '{removed.Name}' from {path}";
            }
            case "Fields":
            {
                var parent = ResolveProperty(exportIndex, parentPath) as StructPropertyData
                    ?? throw new InvalidOperationException("Parent path is not a struct.");
                var removed = parent.Value[index];
                parent.Value.RemoveAt(index);
                IsDirty = true;
                return $"Deleted field '{removed.Name}' from {path}";
            }
            case "Elements":
            {
                var parent = ResolveProperty(exportIndex, parentPath) as ArrayPropertyData
                    ?? throw new InvalidOperationException("Parent path is not an array or set.");
                var list = parent.Value.ToList();
                list.RemoveAt(index);
                parent.Value = list.ToArray();
                IsDirty = true;
                return $"Deleted element at {path}";
            }
            case "Entries":
            {
                var map = ResolveProperty(exportIndex, parentPath) as MapPropertyData
                    ?? throw new InvalidOperationException("Parent path is not a map.");
                var key = map.Value.Keys.ElementAt(index);
                map.Value.Remove(key);
                IsDirty = true;
                return $"Deleted map entry at {path}";
            }
            default:
                throw new NotSupportedException("Delete the containing property, array/set element, map entry or DataTable row; individual map Key/Value rows cannot be deleted.");
        }
    }

    // ----------------------------------------------------------------- name references / clipboard / undo

    /// <summary>
    /// Renames every FName reference in the loaded asset whose name equals <paramref name="oldName"/>.
    /// This is the same operation as UAssetGUI "Replace all references in name map".
    /// </summary>
    public UAssetReplaceReferencesResult ReplaceAllReferences(string oldName, string newName)
    {
        var cleanOld = (oldName ?? string.Empty).Trim();
        var cleanNew = (newName ?? string.Empty).Trim();
        if (cleanOld.Length == 0)
        {
            throw new InvalidOperationException("Enter the existing name to replace. Open the NAME MAP tab to see all names in this asset.");
        }

        if (cleanNew.Length == 0)
        {
            throw new InvalidOperationException("Enter the new name. The name map cannot contain an empty name.");
        }

        if (string.Equals(cleanOld, cleanNew, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The new name '{cleanNew}' is identical to the old name. Enter a different name.");
        }

        if (cleanNew.Length > 1024)
        {
            throw new InvalidOperationException($"The new name is {cleanNew.Length} characters long. FName entries above 1024 characters are not supported by Unreal Engine; choose a shorter name.");
        }

        var allNames = CollectFNames(_asset);
        var replaced = 0;
        foreach (var fname in allNames)
        {
            if (fname is null)
            {
                continue;
            }

            string? currentValue = null;
            try
            {
                currentValue = fname.Value?.Value;
            }
            catch (InvalidOperationException)
            {
                continue;
            }
            catch (NullReferenceException)
            {
                continue;
            }

            if (!string.Equals(currentValue, cleanOld, StringComparison.Ordinal))
            {
                continue;
            }

            if (fname.Asset is null)
            {
                fname.Asset = _asset;
            }

            fname.Value = new FString(cleanNew);
            replaced++;
        }

        if (replaced > 0)
        {
            IsDirty = true;
        }

        var summary = replaced > 0
            ? $"Replaced {replaced} reference(s) to '{cleanOld}' with '{cleanNew}'. Save, then read the asset back and verify gameplay; references built at runtime from strings (for example DataTable keys kept in code) are not part of the package."
            : $"No FName reference in this asset uses '{cleanOld}'. Nothing was changed. Check the exact spelling in the NAME MAP tab (names are case-sensitive).";
        return new UAssetReplaceReferencesResult(cleanOld, cleanNew, replaced, summary);
    }

    public IReadOnlyList<UAssetSoftObjectPathEntry> ReadSoftObjectPaths()
    {
        var list = _asset.SoftObjectPathList;
        if (list is null || list.Count == 0)
        {
            return [];
        }

        return list.Select((path, index) => new UAssetSoftObjectPathEntry(index, FormatSoftObjectPath(path))).ToList();
    }

    /// <summary>Read-only flattened overview of package header, name map, soft paths, imports and exports.</summary>
    public IReadOnlyList<UAssetContainerRow> BuildContainerTree()
    {
        var rows = new List<UAssetContainerRow>
        {
            new(0, "Package", Path.GetFileName(SourceAssetPath), $"{ExportCount} export(s), {ImportCount} import(s), {NameCount} name(s)"),
        };

        foreach (var field in ReadHeaderFields())
        {
            rows.Add(new UAssetContainerRow(1, field.Group, field.Label, field.Value));
        }

        rows.Add(new UAssetContainerRow(0, "Map", $"Name Map ({NameCount})", ""));
        foreach (var entry in ReadNameMap())
        {
            rows.Add(new UAssetContainerRow(1, "Name", entry.IndexLabel, entry.Value));
        }

        var softPaths = ReadSoftObjectPaths();
        rows.Add(new UAssetContainerRow(0, "Map", $"Soft Object Path List ({softPaths.Count})", softPaths.Count == 0 ? "not stored for this asset" : ""));
        foreach (var entry in softPaths)
        {
            rows.Add(new UAssetContainerRow(1, "SoftObjectPath", $"#{entry.Index}", entry.Path));
        }

        var imports = ReadImports();
        rows.Add(new UAssetContainerRow(0, "Map", $"Imports ({imports.Count})", ""));
        foreach (var entry in imports)
        {
            rows.Add(new UAssetContainerRow(1, "Import", $"{entry.IndexLabel} {entry.ObjectName}", $"{entry.ClassName} · {entry.Summary}"));
        }

        var exports = ReadExports();
        rows.Add(new UAssetContainerRow(0, "Map", $"Exports ({exports.Count})", ""));
        foreach (var entry in exports)
        {
            rows.Add(new UAssetContainerRow(1, "Export", $"{entry.IndexLabel} {entry.ObjectName}", $"{entry.ClassName} · {entry.Summary}"));
        }

        return rows;
    }

    /// <summary>Counts rows and columns of a DataTable export without building its full property tree.</summary>
    public UAssetDataTableShape GetDataTableShape(int exportIndex)
    {
        var export = GetExport(exportIndex);
        if (export is not DataTableExport table || table.Table?.Data is null)
        {
            throw new InvalidOperationException($"Export +{exportIndex + 1} '{export.ObjectName}' is not a DataTable export with rows.");
        }

        var rows = table.Table.Data;
        var columnNames = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var maxColumns = 0;
        foreach (var row in rows)
        {
            if (row.Value is null)
            {
                continue;
            }

            maxColumns = Math.Max(maxColumns, row.Value.Count);
            foreach (var field in row.Value)
            {
                var name = field.Name?.ToString() ?? string.Empty;
                if (name.Length > 0 && seen.Add(name))
                {
                    columnNames.Add(name);
                }
            }
        }

        return new UAssetDataTableShape(rows.Count, Math.Max(maxColumns, columnNames.Count), columnNames);
    }

    // ----------------------------------------------------------------- clipboard / undo

    /// <summary>
    /// Copies one property, DataTable row, struct field, array/set element or map entry into a
    /// self-contained clipboard payload that can be pasted into this asset or another asset.
    /// </summary>
    public UAssetClipboardPayload CopyNodeToClipboard(int exportIndex, string path)
    {
        var export = GetExport(exportIndex);
        var (_, lastKind, index) = ParsePathTail(path);
        if (lastKind == "Entries")
        {
            var parentPath = ParentPath(path);
            var map = ResolveProperty(exportIndex, parentPath) as MapPropertyData
                ?? throw new InvalidOperationException($"'{path}' is not a map entry.");
            var key = map.Value.Keys.ElementAt(index);
            var value = map.Value[index];
            return new UAssetClipboardPayload
            {
                Kind = UAssetClipboardKinds.MapEntry,
                SourceAsset = Path.GetFileName(SourceAssetPath),
                SourceExport = $"+{exportIndex + 1} {export.ObjectName}",
                SourcePath = path,
                Summary = $"map entry {index} ({key.PropertyType} -> {value.PropertyType})",
                KeyJson = _asset.SerializeJsonObject(key, false),
                ValueJson = _asset.SerializeJsonObject(value, false),
            };
        }

        var property = ResolveProperty(exportIndex, path);
        return new UAssetClipboardPayload
        {
            Kind = UAssetClipboardKinds.Property,
            SourceAsset = Path.GetFileName(SourceAssetPath),
            SourceExport = $"+{exportIndex + 1} {export.ObjectName}",
            SourcePath = path,
            Summary = $"{property.PropertyType} property '{property.Name}'",
            PropertyJson = _asset.SerializeJsonObject(property, false),
        };
    }

    public static string SerializeClipboard(UAssetClipboardPayload payload) =>
        UAssetClipboardCodec.SerializeClipboard(payload);

    public static UAssetClipboardPayload ParseClipboard(string? clipboardText) =>
        UAssetClipboardCodec.ParseClipboard(clipboardText);

    /// <summary>
    /// Pastes a clipboard payload. An empty <paramref name="targetPath"/> appends to the export root
    /// (Data list or DataTable rows); a struct/row appends a field, an array/set appends an element
    /// and a map appends an entry. The returned message ends with " at &lt;path&gt;" so callers can
    /// select the new row.
    /// </summary>
    public string PasteClipboard(int exportIndex, string? targetPath, UAssetClipboardPayload payload)
    {
        if (payload is null)
        {
            throw new InvalidOperationException("Nothing is on the clipboard. Copy a property, row, element or map entry first.");
        }

        var export = GetExport(exportIndex);
        var target = (targetPath ?? string.Empty).Trim();
        if (target.Length > 0)
        {
            var entryMatch = Regex.Match(target, @"^(.*)/Entries\[\d+\]$");
            if (entryMatch.Success)
            {
                target = entryMatch.Groups[1].Value;
            }
        }

        if (target.Length == 0)
        {
            if (payload.Kind != UAssetClipboardKinds.Property)
            {
                throw new InvalidOperationException(
                    "Select a map to paste a map entry. Select a struct, DataTable row, array or set to paste a normal property.");
            }

            var rootProperty = DeserializeClipboardProperty(payload.PropertyJson, "property");
            AdoptImportedNames(rootProperty);
            if (export is DataTableExport table && table.Table?.Data is not null)
            {
                if (rootProperty is not StructPropertyData rowStruct)
                {
                    throw new InvalidOperationException(
                        "The root of a DataTable export holds rows (structs). Copy a DataTable row, or select a row/struct/array/map in the target asset and paste this property there. Nothing was changed.");
                }

                var baseName = rootProperty.Name?.ToString() ?? "Row";
                var unique = MakeUniqueName(baseName, table.Table.Data.Select(row => row.Name?.ToString() ?? string.Empty));
                rowStruct.Name = NewName(unique);
                table.Table.Data.Add(rowStruct);
                IsDirty = true;
                return $"Pasted row '{unique}' from clipboard at Rows[{table.Table.Data.Count - 1}]";
            }

            if (export is NormalExport normal)
            {
                var baseName = rootProperty.Name?.ToString() ?? "Property";
                var unique = MakeUniqueName(baseName, normal.Data.Select(item => item.Name?.ToString() ?? string.Empty));
                rootProperty.Name = NewName(unique);
                normal.Data.Add(rootProperty);
                IsDirty = true;
                return $"Pasted property '{unique}' from clipboard at Data[{normal.Data.Count - 1}]";
            }

            throw new InvalidOperationException(
                $"Export +{exportIndex + 1} '{export.ObjectName}' ({export.GetType().Name}) has no editable property list. Select an export with Data or DataTable rows.");
        }

        var container = ResolveProperty(exportIndex, target);
        switch (container)
        {
            case StructPropertyData structure:
            {
                if (payload.Kind != UAssetClipboardKinds.Property)
                {
                    throw new InvalidOperationException("A map entry can only be pasted into a map. Copy a normal property instead.");
                }

                var imported = DeserializeClipboardProperty(payload.PropertyJson, "property");
                AdoptImportedNames(imported);
                var baseName = imported.Name?.ToString() ?? "Field";
                var unique = MakeUniqueName(baseName, structure.Value.Select(field => field.Name?.ToString() ?? string.Empty));
                imported.Name = NewName(unique);
                structure.Value.Add(imported);
                IsDirty = true;
                return $"Pasted field '{unique}' from clipboard at {target}/Fields[{structure.Value.Count - 1}]";
            }
            case ArrayPropertyData array:
            {
                if (payload.Kind != UAssetClipboardKinds.Property)
                {
                    throw new InvalidOperationException("A map entry can only be pasted into a map. Copy a normal property instead.");
                }

                var imported = DeserializeClipboardProperty(payload.PropertyJson, "element");
                AdoptImportedNames(imported);
                var list = array.Value.ToList();
                list.Add(imported);
                array.Value = list.ToArray();
                IsDirty = true;
                return $"Pasted element '{imported.Name}' from clipboard at {target}/Elements[{list.Count - 1}]";
            }
            case MapPropertyData map:
            {
                if (payload.Kind != UAssetClipboardKinds.MapEntry)
                {
                    throw new InvalidOperationException(
                        "Paste into a map needs a copied map entry. Select an entry row in the source asset and copy it, or select a struct, DataTable row, array or set for a normal property.");
                }

                var key = DeserializeClipboardProperty(payload.KeyJson, "map key");
                var value = DeserializeClipboardProperty(payload.ValueJson, "map value");
                AdoptImportedNames(key);
                AdoptImportedNames(value);
                map.Value.Add(key, value);
                IsDirty = true;
                return $"Pasted map entry from clipboard at {target}/Entries[{map.Value.Count - 1}]";
            }
            default:
                throw new InvalidOperationException(
                    $"'{target}' is a {container.PropertyType} leaf, not a container. Select a struct, DataTable row, array, set or map to paste into.");
        }
    }

    private PropertyData DeserializeClipboardProperty(string? json, string label)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException($"The clipboard entry has no {label} data. Copy it again inside OFMT.");
        }

        try
        {
            var property = _asset.DeserializeJsonObject<PropertyData>(json);
            if (property is null)
            {
                throw new InvalidOperationException("Deserialization returned no property.");
            }

            return property;
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidOperationException(
                $"The clipboard {label} could not be read for this asset: {exception.Message} Copy the entry again in OFMT.",
                exception);
        }
    }

    private void AdoptImportedNames(PropertyData imported)
    {
        foreach (var fname in CollectFNames(imported))
        {
            if (fname is null)
            {
                continue;
            }

            string? value;
            try
            {
                value = fname.Value?.Value;
            }
            catch (InvalidOperationException)
            {
                continue;
            }
            catch (NullReferenceException)
            {
                continue;
            }

            if (string.IsNullOrEmpty(value))
            {
                continue;
            }

            try
            {
                if (fname.IsDummy || fname.Asset != _asset)
                {
                    fname.Asset = _asset;
                    fname.Value = new FString(value);
                }
                else
                {
                    _asset.AddNameReference(new FString(value));
                }
            }
            catch (ArgumentException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    /// <summary>
    /// Collects every FName reachable from a root object. Unlike a plain reflection walk this
    /// skips properties whose getters are unsupported (for example indexers or write-only helpers),
    /// stops at FName/FString/primitives and guards against cycles, so it also works for assets
    /// with new/raw property types.
    /// </summary>
    private static List<FName> CollectFNames(object? root)
    {
        var found = new List<FName>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);

        void Visit(object? value)
        {
            if (value is null)
            {
                return;
            }

            if (value is FName name)
            {
                found.Add(name);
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
                catch (NotSupportedException)
                {
                }
                catch (InvalidOperationException)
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
        return found;
    }

    private static string ParentPath(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash > 0 ? path[..slash] : string.Empty;
    }

    /// <summary>Lists all property values that differ from the state at open or the last save.</summary>
    public IReadOnlyList<UAssetPendingChange> GetPendingChanges()
    {
        var current = CaptureLeafState();
        var keys = _baselineLeaves.Keys.Concat(current.Keys).Distinct(StringComparer.Ordinal).OrderBy(key => key, StringComparer.Ordinal);
        var changes = new List<UAssetPendingChange>();
        foreach (var key in keys)
        {
            _baselineLeaves.TryGetValue(key, out var oldValue);
            current.TryGetValue(key, out var newValue);
            if (string.Equals(oldValue, newValue, StringComparison.Ordinal))
            {
                continue;
            }

            var separator = key.IndexOf('|');
            var exportIndex = separator > 0 && int.TryParse(key[..separator], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            var path = separator >= 0 ? key[(separator + 1)..] : key;
            var name = path.Contains('/') ? path[(path.LastIndexOf('/') + 1)..] : path;
            var type = "Value";
            try
            {
                var property = ResolveProperty(exportIndex, path);
                name = property.Name?.ToString() ?? name;
                type = property.PropertyType?.ToString() ?? property.GetType().Name;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Added or removed path; keep the path-derived name.
            }

            changes.Add(new UAssetPendingChange(exportIndex, path, name, type, oldValue ?? string.Empty, newValue ?? string.Empty));
        }

        return changes;
    }

    private Dictionary<string, string> CaptureLeafState()
    {
        var state = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var exportIndex = 0; exportIndex < ExportCount; exportIndex++)
        {
            foreach (var node in FlattenNodes(BuildExportTree(exportIndex, filter: null, hideReadOnly: false)))
            {
                if (node.ValueKind is UAssetValueKinds.Struct or UAssetValueKinds.Array or UAssetValueKinds.Set or UAssetValueKinds.Map or UAssetValueKinds.MapEntry or UAssetValueKinds.Row)
                {
                    continue;
                }

                state[$"{exportIndex}|{node.Path}"] = node.RawValue ?? node.Value;
            }
        }

        return state;
    }

    private static IEnumerable<UAssetTreeNode> FlattenNodes(IEnumerable<UAssetTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in FlattenNodes(node.Children))
            {
                yield return child;
            }
        }
    }

    /// <summary>Captures the complete asset state as JSON for the undo/redo history.</summary>
    public UAssetUndoSnapshot CaptureUndoSnapshot(string description)
    {
        EnsureSerializationNames(_asset);
        var json = _asset.SerializeJson(false);
        return new UAssetUndoSnapshot(json, IsDirty, (description ?? string.Empty).Trim());
    }

    /// <summary>
    /// Captures the undo state before an edit. Simple leaf edits (a field, array element or top-level
    /// property value) store only that one property as a delta snapshot, which keeps undo history
    /// fast and small for large DataTables; everything else falls back to a full asset snapshot.
    /// </summary>
    public UAssetUndoSnapshot CaptureEditUndoSnapshot(int exportIndex, string? path, string description)
    {
        var clean = (description ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(path) && TryCapturePropertyDelta(exportIndex, path, out var deltaJson))
        {
            return new UAssetUndoSnapshot(deltaJson, IsDirty, clean, exportIndex, path);
        }

        return CaptureUndoSnapshot(clean);
    }

    private bool TryCapturePropertyDelta(int exportIndex, string path, out string json)
    {
        json = string.Empty;
        try
        {
            var tokens = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                return false;
            }

            var last = tokens[^1];
            var supported = tokens.Length == 1
                ? TryParseIndexedToken(last, out var rootKind, out _) && rootKind is "Data"
                : TryParseIndexedToken(last, out var leafKind, out _) && leafKind is "Fields" or "Elements";
            if (!supported)
            {
                return false;
            }

            EnsureSerializationNames(_asset);
            var property = ResolveProperty(exportIndex, path);
            json = _asset.SerializeJsonObject(property, false);
            return !string.IsNullOrWhiteSpace(json);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
        }
    }

    private void ReplaceLeafProperty(int exportIndex, string path, PropertyData replacement)
    {
        var tokens = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            throw new InvalidDataException($"The undo delta path '{path}' is empty. Nothing was restored.");
        }

        var export = GetExport(exportIndex);
        if (tokens.Length == 1)
        {
            if (!TryParseIndexedToken(tokens[0], out var rootKind, out var rootIndex))
            {
                throw new InvalidDataException($"The undo delta path '{path}' is not a property path. Nothing was restored.");
            }

            if (rootKind == "Data" && export is NormalExport normal && normal.Data is not null && rootIndex >= 0 && rootIndex < normal.Data.Count)
            {
                normal.Data[rootIndex] = replacement;
                return;
            }

            if (rootKind == "Rows" && export is DataTableExport table && table.Table?.Data is not null && rootIndex >= 0 && rootIndex < table.Table.Data.Count)
            {
                if (replacement is not StructPropertyData row)
                {
                    throw new InvalidDataException($"The undo delta for '{path}' is not a DataTable row. Nothing was restored.");
                }

                table.Table.Data[rootIndex] = row;
                return;
            }

            throw new InvalidDataException($"The undo delta path '{path}' no longer exists in this asset. Nothing was restored.");
        }

        var last = tokens[^1];
        if (!TryParseIndexedToken(last, out var kind, out var index))
        {
            throw new InvalidDataException($"The undo delta path '{path}' does not point to an editable leaf property. Nothing was restored.");
        }

        var parentPath = string.Join('/', tokens[..^1]);
        var parent = ResolveProperty(exportIndex, parentPath);
        if (kind == "Fields" && parent is StructPropertyData structure && structure.Value is not null)
        {
            if (index < 0 || index >= structure.Value.Count)
            {
                throw new InvalidDataException($"The undo delta path '{path}' no longer exists (field index {index}). Nothing was restored.");
            }

            structure.Value[index] = replacement;
            return;
        }

        if (kind == "Elements" && parent is ArrayPropertyData array && array.Value is not null)
        {
            if (index < 0 || index >= array.Value.Length)
            {
                throw new InvalidDataException($"The undo delta path '{path}' no longer exists (element index {index}). Nothing was restored.");
            }

            array.Value[index] = replacement;
            return;
        }

        throw new InvalidDataException($"The undo delta path '{path}' no longer matches the property tree. Nothing was restored.");
    }

    /// <summary>Restores an undo/redo snapshot into the live workbench.</summary>
    public string RestoreUndoSnapshot(UAssetUndoSnapshot snapshot)
    {
        if (snapshot is null || string.IsNullOrWhiteSpace(snapshot.Json))
        {
            throw new InvalidOperationException("The undo snapshot is empty. Nothing was restored.");
        }

        if (snapshot.IsDelta)
        {
            try
            {
                var replacement = DeserializeClipboardProperty(snapshot.Json, "undo property");
                AdoptImportedNames(replacement);
                ReplaceLeafProperty(snapshot.DeltaExportIndex!.Value, snapshot.DeltaPath!, replacement);
                IsDirty = snapshot.IsDirty;
                var deltaLabel = string.IsNullOrWhiteSpace(snapshot.Description) ? "previous value" : snapshot.Description;
                return $"Restored {deltaLabel} at {snapshot.DeltaPath} (delta undo, export +{snapshot.DeltaExportIndex + 1}). Save the asset to write this state.";
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    $"The undo delta could not be restored: {exception.Message} Save your work as a copy and reopen the asset if this repeats.", exception);
            }
        }

        UAsset restored;
        try
        {
            restored = UAsset.DeserializeJson(snapshot.Json);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"The undo snapshot could not be restored: {exception.Message} Save your work as a copy and reopen the asset if this repeats.", exception);
        }

        if (restored is null)
        {
            throw new InvalidDataException("The undo snapshot produced no asset. Nothing was restored.");
        }

        restored.FilePath = SourceAssetPath;
        restored.Mappings = _mappings;
        restored.UseSeparateBulkDataFiles = _asset.UseSeparateBulkDataFiles;
        ApplyMapStructTypeOverrides(restored, _mapStructTypeOverrides);
        _asset = restored;
        IsDirty = snapshot.IsDirty;
        var label = string.IsNullOrWhiteSpace(snapshot.Description) ? "previous state" : snapshot.Description;
        return $"Restored {label} ({ExportCount} export(s)). Save the asset to write this state.";
    }

    // ----------------------------------------------------------------- JSON / binary

    public string GetJson(bool formatted = true)
    {
        EnsureSerializationNames(_asset);
        return _asset.SerializeJson(formatted);
    }

    public UAssetJsonExportResult ExportJson(string outputJsonPath, bool formatted = true)
    {
        if (string.IsNullOrWhiteSpace(outputJsonPath))
        {
            throw new InvalidOperationException("Choose an output .json path.");
        }

        var full = Path.GetFullPath(outputJsonPath.Trim().Trim('"'));
        if (!full.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            full += ".json";
        }

        GuardNotSource(full, "JSON");
        var parent = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(parent);
        var json = GetJson(formatted);
        File.WriteAllText(full, json, new UTF8Encoding(false));
        var bytes = new FileInfo(full).Length;
        LastSavedPath = full;
        return new UAssetJsonExportResult(full, bytes, Sha256OfFile(full),
            $"Exported JSON ({ExportCount} export(s), {bytes} bytes): {full}");
    }

    public UAssetBinarySaveResult SaveBinary(string outputAssetPath, bool splitExports = true, bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(outputAssetPath))
        {
            throw new InvalidOperationException("Choose an output .uasset path.");
        }

        var full = Path.GetFullPath(outputAssetPath.Trim().Trim('"'));
        if (full.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Save the asset as .uasset. UAssetAPI writes the matching .uexp itself when split export is enabled.");
        }

        if (!full.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            full += ".uasset";
        }

        GuardNotSource(full, "binary asset");
        var uexp = Path.ChangeExtension(full, ".uexp");
        var ubulk = Path.ChangeExtension(full, ".ubulk");
        var uptnl = Path.ChangeExtension(full, ".uptnl");
        foreach (var candidate in new[] { full, uexp, ubulk, uptnl })
        {
            if (Directory.Exists(candidate))
            {
                throw new IOException($"Output path is a folder: {candidate}. Choose a .uasset file path; nothing was written.");
            }
        }

        var candidates = new[] { full, uexp, ubulk, uptnl }.Where(File.Exists).ToList();
        if (candidates.Count > 0 && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output already exists ({string.Join(", ", candidates.Select(Path.GetFileName))}). Choose a new path so existing files are never overwritten, or enable overwrite for your own output copy. Nothing was written.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var stagingDir = Path.Combine(Path.GetTempPath(), "ofmt-uasset-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDir);
        var stagedFull = Path.Combine(stagingDir, Path.GetFileName(full));
        var preservedBulkSidecars = new List<string>();
        try
        {
            var unchangedLeaves = _baselineLeaves.Count > 0 && GetPendingChanges().Count == 0;
            if (!IsDirty && unchangedLeaves && _baselineFiles.Count > 0 && (IsZenIoStore || IsLegacyRawMode || splitExports == UAssetRoundTripGuard.BaselineHasUexp(_baselineFiles)))
            {
                UAssetRoundTripGuard.WriteBaseline(_baselineFiles, stagedFull);
                var roundTripSummary = UAssetRoundTripGuard.VerifyStaged(_baselineFiles, stagedFull);
                CommitStagedAsset(stagingDir, full, overwrite);
                _baselineFiles = new Dictionary<string, byte[]>(UAssetRoundTripGuard.Capture(full), StringComparer.OrdinalIgnoreCase);
                _baselineLeaves = CaptureLeafState();
                IsDirty = false;
                LastSavedPath = full;
                var verifiedOutputs = new[] { full, uexp, ubulk, uptnl }.Where(File.Exists).ToList();
                var verifiedAssetBytes = new FileInfo(full).Length;
                return new UAssetBinarySaveResult(
                    full,
                    verifiedOutputs.Contains(uexp),
                    verifiedOutputs,
                    verifiedAssetBytes,
                    verifiedOutputs.Sum(file => new FileInfo(file).Length),
                    Sha256OfFile(full),
                    $"Saved {Path.GetFileName(full)} (unchanged asset, engine {UAssetEngineVersions.Label(DetectedEngineVersion)}, {ContainerFormat}): {string.Join(", ", verifiedOutputs.Select(Path.GetFileName))}. {roundTripSummary}");
            }

            if (_zen is not null)
            {
                EnsureSerializationNames(_asset);
                if (_zenBinding is null)
                {
                    throw new InvalidDataException("Zen-IoStore context is missing; reopen the asset.");
                }

                byte[] zenBytes;
                try
                {
                    var blobs = _zenBinding.SerializeExportBlobs(_asset);
                    var names = _asset.GetNameMapIndexList().Select(name => name?.ToString() ?? string.Empty).ToList();
                    _zen.ApplyExportObjectNames(_asset, names);
                    zenBytes = _zen.Rebuild(names, blobs);
                }
                catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
                {
                    throw new InvalidDataException(
                        $"Zen-IoStore asset could not be written ({_zen.LayoutLabel}): {exception.Message}", exception);
                }

                File.WriteAllBytes(stagedFull, zenBytes);
                preservedBulkSidecars = StagePreservedBulkSidecars(stagedFull);
                try
                {
                    var reopened = Open(stagedFull, _requestedEngine, _mappingsPath);
                    if (!reopened.IsZenIoStore)
                    {
                        throw new InvalidDataException("The written file was not detected as a Zen-IoStore asset on read-back.");
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
                {
                    throw new InvalidDataException(
                        $"Saved Zen-IoStore asset could not be read back: {exception.Message}", exception);
                }

                CommitStagedAsset(stagingDir, full, overwrite);
                _baselineFiles = new Dictionary<string, byte[]>(UAssetRoundTripGuard.Capture(full), StringComparer.OrdinalIgnoreCase);
                _baselineLeaves = CaptureLeafState();
                IsDirty = false;
                LastSavedPath = full;
                var zenOutputs = new[] { full, ubulk, uptnl }.Where(File.Exists).ToList();
                var zenAssetBytes = new FileInfo(full).Length;
                var zenSidecarNote = preservedBulkSidecars.Count == 0
                    ? string.Empty
                    : $" External bulk sidecar(s) preserved unchanged from source: {string.Join(", ", preservedBulkSidecars)}.";
                return new UAssetBinarySaveResult(full, false, zenOutputs, zenAssetBytes, zenOutputs.Sum(file => new FileInfo(file).Length), Sha256OfFile(full),
                    $"Saved {Path.GetFileName(full)} (Zen-IoStore, {_zen.LayoutLabel}, single .uasset, engine {UAssetEngineVersions.Label(DetectedEngineVersion)}, " +
                    $"{ExportCount} export(s)): {string.Join(", ", zenOutputs.Select(Path.GetFileName))}. Source untouched; read-back check passed.{zenSidecarNote}");
            }

            EnsureSerializationNames(_asset);
            _asset.UseSeparateBulkDataFiles = splitExports;
            try
            {
                _asset.Write(stagedFull);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    $"UAssetAPI could not write '{Path.GetFileName(full)}' ({UAssetEngineVersions.Label(DetectedEngineVersion)}, split={splitExports}): {exception.Message}",
                    exception);
            }

            if (!File.Exists(stagedFull) || new FileInfo(stagedFull).Length == 0)
            {
                throw new InvalidDataException("UAssetAPI did not create a non-empty .uasset file.");
            }

            var stagedUexp = Path.ChangeExtension(stagedFull, ".uexp");
            if (splitExports && (!File.Exists(stagedUexp) || new FileInfo(stagedUexp).Length == 0))
            {
                throw new InvalidDataException("Split save did not create a non-empty .uexp file.");
            }

            preservedBulkSidecars = StagePreservedBulkSidecars(stagedFull);
            try
            {
                Open(stagedFull, _requestedEngine, _mappingsPath);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    $"Saved files could not be read back: {exception.Message}", exception);
            }

            CommitStagedAsset(stagingDir, full, overwrite);
        }
        finally
        {
            TryDeleteDirectory(stagingDir);
        }

        var outputs = new[] { full, uexp, ubulk, uptnl }.Where(File.Exists).ToList();
        _baselineFiles = new Dictionary<string, byte[]>(UAssetRoundTripGuard.Capture(full), StringComparer.OrdinalIgnoreCase);
        _baselineLeaves = CaptureLeafState();
        IsDirty = false;
        LastSavedPath = full;
        var assetBytes = new FileInfo(full).Length;
        var totalBytes = outputs.Sum(file => new FileInfo(file).Length);
        var bulkSidecarNote = preservedBulkSidecars.Count == 0
            ? string.Empty
            : $" External bulk sidecar(s) preserved unchanged from source: {string.Join(", ", preservedBulkSidecars)}.";
        return new UAssetBinarySaveResult(full, splitExports, outputs, assetBytes, totalBytes, Sha256OfFile(full),
            $"Saved {Path.GetFileName(full)} ({(splitExports ? "split .uasset + .uexp" : "single .uasset")}, engine {UAssetEngineVersions.Label(DetectedEngineVersion)}, " +
            $"{ExportCount} export(s)): {string.Join(", ", outputs.Select(Path.GetFileName))}. Source untouched; read-back check passed.{bulkSidecarNote}");
    }

    public static UAssetJsonImportResult ImportJson(string jsonPath, string outputAssetPath, bool splitExports = true, bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            throw new InvalidOperationException("Choose a .json file to import.");
        }

        var fullJson = Path.GetFullPath(jsonPath.Trim().Trim('"'));
        if (!File.Exists(fullJson))
        {
            throw new FileNotFoundException($"JSON file not found: {fullJson}", fullJson);
        }

        if (string.IsNullOrWhiteSpace(outputAssetPath))
        {
            throw new InvalidOperationException("Choose an output .uasset path.");
        }

        var fullOutput = Path.GetFullPath(outputAssetPath.Trim().Trim('"'));
        if (fullOutput.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Import the JSON to a .uasset path; the matching .uexp is written automatically in split mode.");
        }

        if (!fullOutput.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            fullOutput += ".uasset";
        }

        if (string.Equals(fullOutput, fullJson, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Output asset path equals the JSON input path. Nothing was written.");
        }

        UAsset asset;
        try
        {
            asset = UAsset.DeserializeJson(File.ReadAllText(fullJson));
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException($"JSON import failed: {exception.Message}", exception);
        }

        if (asset.Exports is null || asset.Exports.Count == 0)
        {
            throw new InvalidDataException($"'{Path.GetFileName(fullJson)}' contains no UAsset exports.");
        }

        var uexp = Path.ChangeExtension(fullOutput, ".uexp");
        var outputsCandidates = new[] { fullOutput, uexp, Path.ChangeExtension(fullOutput, ".ubulk"), Path.ChangeExtension(fullOutput, ".uptnl") };
        var existing = outputsCandidates.Where(File.Exists).ToList();
        if (existing.Count > 0 && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output already exists ({string.Join(", ", existing.Select(Path.GetFileName))}). Choose a new output path or overwrite your own copy. Nothing was written.");
        }

        var externalBulk = new[] { Path.ChangeExtension(fullOutput, ".ubulk"), Path.ChangeExtension(fullOutput, ".uptnl") }
            .Where(File.Exists)
            .ToList();
        if (externalBulk.Count > 0)
        {
            throw new InvalidOperationException(
                $"Output has external bulk data sidecars ({string.Join(", ", externalBulk.Select(Path.GetFileName))}). JSON import cannot reproduce external bulk data, so these files would be lost. Import to a new path or remove the sidecar files explicitly. Nothing was written.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(fullOutput)!);
        var stagingDir = Path.Combine(Path.GetTempPath(), "ofmt-uasset-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDir);
        var stagedOutput = Path.Combine(stagingDir, Path.GetFileName(fullOutput));
        try
        {
            EnsureSerializationNames(asset);
            asset.UseSeparateBulkDataFiles = splitExports;
            try
            {
                asset.Write(stagedOutput);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException(
                    $"UAssetAPI could not write '{Path.GetFileName(fullOutput)}' from JSON: {exception.Message}", exception);
            }

            if (!File.Exists(stagedOutput) || new FileInfo(stagedOutput).Length == 0)
            {
                throw new InvalidDataException("UAssetAPI did not create a non-empty .uasset file from the JSON.");
            }

            var stagedUexp = Path.ChangeExtension(stagedOutput, ".uexp");
            if (splitExports && (!File.Exists(stagedUexp) || new FileInfo(stagedUexp).Length == 0))
            {
                throw new InvalidDataException("Split JSON import did not create a non-empty .uexp file.");
            }

            try
            {
                Open(stagedOutput, EngineVersion.UNKNOWN);
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                throw new InvalidDataException($"Imported asset could not be read back: {exception.Message}", exception);
            }

            CommitStagedAsset(stagingDir, fullOutput, overwrite);
        }
        finally
        {
            TryDeleteDirectory(stagingDir);
        }

        var outputs = outputsCandidates.Where(File.Exists).ToList();
        var bytes = new FileInfo(fullOutput).Length;
        return new UAssetJsonImportResult(fullJson, fullOutput, splitExports, outputs, bytes,
            $"Imported JSON to {Path.GetFileName(fullOutput)} ({(splitExports ? "split .uasset + .uexp" : "single .uasset")}, {asset.Exports.Count} export(s)): {string.Join(", ", outputs.Select(Path.GetFileName))}. Read-back check passed.");
    }

    private List<string> StagePreservedBulkSidecars(string stagedAssetPath)
    {
        var preserved = new List<string>();
        foreach (var extension in new[] { ".ubulk", ".uptnl" })
        {
            if (!_baselineFiles.TryGetValue(extension, out var bytes))
            {
                continue;
            }

            var target = Path.ChangeExtension(stagedAssetPath, extension);
            if (File.Exists(target))
            {
                continue;
            }

            File.WriteAllBytes(target, bytes);
            preserved.Add(extension);
        }

        return preserved;
    }

    private static void CommitStagedAsset(string stagingDirectory, string finalAssetPath, bool overwrite)
    {
        var finalDirectory = Path.GetDirectoryName(finalAssetPath)!;
        Directory.CreateDirectory(finalDirectory);
        var candidates = new[]
        {
            finalAssetPath,
            Path.ChangeExtension(finalAssetPath, ".uexp"),
            Path.ChangeExtension(finalAssetPath, ".ubulk"),
            Path.ChangeExtension(finalAssetPath, ".uptnl"),
        };
        foreach (var candidate in candidates)
        {
            if (Directory.Exists(candidate))
            {
                throw new IOException($"Output path is a folder: {candidate}. Choose a file path; nothing was written.");
            }
        }

        var existing = candidates.Where(File.Exists).ToList();
        if (existing.Count > 0 && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output already exists ({string.Join(", ", existing.Select(Path.GetFileName))}). Choose a new path so existing files are never overwritten, or enable overwrite for your own output copy. Nothing was written.");
        }

        var backupDirectory = Path.Combine(stagingDirectory, "_ofmt_backup_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backupDirectory);
        var backedUp = new List<(string Original, string Backup)>();
        var movedNew = new List<string>();
        try
        {
            foreach (var file in existing)
            {
                var backup = Path.Combine(backupDirectory, Path.GetFileName(file));
                File.Move(file, backup);
                backedUp.Add((file, backup));
            }

            foreach (var staged in Directory.GetFiles(stagingDirectory))
            {
                var target = Path.Combine(finalDirectory, Path.GetFileName(staged));
                File.Move(staged, target, overwrite: true);
                movedNew.Add(target);
            }
        }
        catch
        {
            foreach (var newFile in movedNew)
            {
                try
                {
                    if (File.Exists(newFile))
                    {
                        File.Delete(newFile);
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Best effort rollback; the original save error is rethrown below.
                }
            }

            foreach (var (original, backup) in backedUp)
            {
                try
                {
                    if (File.Exists(backup) && !File.Exists(original))
                    {
                        File.Move(backup, original);
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Best effort rollback; the original save error is rethrown below.
                }
            }

            throw;
        }
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// UAssetAPI writes property type tags as FName values and refuses to add names while it
    /// serializes. Newly created properties therefore register their type names (and nested
    /// struct/array/map type names) in the name map before the binary write starts.
    /// </summary>
    private static void EnsureSerializationNames(UAsset asset)
    {
        void Add(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "None" || value == "null")
            {
                return;
            }

            try
            {
                asset.AddNameReference(new FString(value));
            }
            catch (ArgumentException)
            {
                // Names that cannot be stored (for example empty after trimming) stay as they are.
            }
        }

        void AddFName(FName? fname)
        {
            if (fname is null)
            {
                return;
            }

            try
            {
                // Serialization stores the base name index plus the numeric instance number.
                // Only the base name belongs in the name map; adding the synthesized
                // ToString() form (for example "Row_1") bloats headers with unused names.
                Add(fname.Value?.ToString());
            }
            catch (InvalidOperationException)
            {
                Add(fname.ToString());
            }
        }

        void Visit(PropertyData? property)
        {
            if (property is null)
            {
                return;
            }

            Add(property.PropertyType?.ToString());
            switch (property)
            {
                case StructPropertyData structure:
                    Add(structure.StructType?.ToString());
                    foreach (var field in structure.Value ?? [])
                    {
                        Visit(field);
                    }
                    break;
                case ArrayPropertyData array:
                    Add(array.ArrayType?.ToString());
                    foreach (var element in array.Value ?? [])
                    {
                        Visit(element);
                    }
                    if (array.DummyStruct is not null)
                    {
                        Visit(array.DummyStruct);
                    }
                    if (array is SetPropertyData set)
                    {
                        foreach (var removed in set.ElementsToRemove ?? [])
                        {
                            Visit(removed);
                        }
                    }
                    break;
                case MapPropertyData map:
                    Add(map.KeyType?.ToString());
                    Add(map.ValueType?.ToString());
                    if (map.Value is not null)
                    {
                        foreach (var key in map.Value.Keys)
                        {
                            Visit(key);
                            Visit(map.Value[key]);
                        }
                    }
                    foreach (var removed in map.KeysToRemove ?? [])
                    {
                        Visit(removed);
                    }
                    break;
                case BytePropertyData byteData:
                    Add(byteData.EnumType?.ToString());
                    Add(byteData.EnumValue?.ToString());
                    break;
                case EnumPropertyData enumData:
                    Add(enumData.EnumType?.ToString());
                    break;
                case GameplayTagContainerPropertyData tags:
                    foreach (var tag in tags.Value ?? [])
                    {
                        Add(tag?.ToString());
                    }
                    break;
                case NamePropertyData nameData:
                    AddFName(nameData.Value);
                    break;
                case TextPropertyData textData:
                    Add(textData.TableId?.ToString());
                    Add(textData.Namespace?.ToString());
                    break;
            }
        }

        if (asset.Exports is null)
        {
            return;
        }

        foreach (var export in asset.Exports)
        {
            if (export is DataTableExport table && table.Table?.Data is not null)
            {
                foreach (var row in table.Table.Data)
                {
                    AddFName(row.Name);
                    // DataTable rows are raw structs: the row "StructProperty" type name is
                    // never written to the export blob, so only the row fields need names.
                    AddFName(row.StructType);
                    foreach (var field in row.Value ?? [])
                    {
                        Visit(field);
                    }
                }
            }

            if (export is NormalExport normal && normal.Data is not null)
            {
                foreach (var property in normal.Data)
                {
                    Visit(property);
                }
            }
        }
    }

    // ----------------------------------------------------------------- DataTable bulk tools

    public UAssetDataTableDocument ReadDataTableDocument(int exportIndex) =>
        UAssetDataTableTools.ReadDocument(this, exportIndex);

    public UAssetDataTableValidationResult ValidateDataTable(int exportIndex) =>
        UAssetDataTableTools.Validate(this, exportIndex);

    public UAssetDataTableExportResult ExportDataTableCsv(int exportIndex, string outputPath, bool overwrite = false) =>
        UAssetDataTableTools.ExportCsvFile(this, exportIndex, outputPath, overwrite);

    public UAssetDataTableExportResult ExportDataTableJson(int exportIndex, string outputPath, bool overwrite = false) =>
        UAssetDataTableTools.ExportJsonFile(this, exportIndex, outputPath, overwrite);

    public UAssetDataTableImportResult ImportDataTableCsv(int exportIndex, string csvText, UAssetDataTableImportOptions? options = null)
    {
        var result = UAssetDataTableTools.ImportCsv(this, exportIndex, csvText, options);
        MarkDirtyAfterImport(result);
        return result;
    }

    public UAssetDataTableImportResult ImportDataTableCsvFile(int exportIndex, string inputPath, UAssetDataTableImportOptions? options = null)
    {
        var result = UAssetDataTableTools.ImportCsvFile(this, exportIndex, inputPath, options);
        MarkDirtyAfterImport(result);
        return result;
    }

    public UAssetDataTableImportResult ImportDataTableJson(int exportIndex, string jsonText, UAssetDataTableImportOptions? options = null)
    {
        var result = UAssetDataTableTools.ImportJson(this, exportIndex, jsonText, options);
        MarkDirtyAfterImport(result);
        return result;
    }

    public UAssetDataTableImportResult ImportDataTableJsonFile(int exportIndex, string inputPath, UAssetDataTableImportOptions? options = null)
    {
        var result = UAssetDataTableTools.ImportJsonFile(this, exportIndex, inputPath, options);
        MarkDirtyAfterImport(result);
        return result;
    }

    public string RenameDataTableColumn(int exportIndex, string oldName, string newName)
    {
        var message = UAssetDataTableTools.RenameColumn(this, exportIndex, oldName, newName);
        IsDirty = true;
        return message;
    }

    public string DeleteDataTableColumn(int exportIndex, string name)
    {
        var message = UAssetDataTableTools.DeleteColumn(this, exportIndex, name);
        IsDirty = true;
        return message;
    }

    public string RenameDataTableRow(int exportIndex, string oldRowName, string newRowName)
    {
        var message = UAssetDataTableTools.RenameRow(this, exportIndex, oldRowName, newRowName);
        IsDirty = true;
        return message;
    }

    public string DuplicateDataTableRow(int exportIndex, string rowName, string? newRowName = null) =>
        UAssetDataTableTools.DuplicateRow(this, exportIndex, rowName, newRowName);

    private void MarkDirtyAfterImport(UAssetDataTableImportResult result)
    {
        if (result.RowsUpdated + result.RowsAdded + result.ColumnsAdded > 0)
        {
            IsDirty = true;
        }
    }

    /// <summary>Compares this asset with another opened asset.</summary>
    public UAssetDiffResult CompareWith(UAssetWorkbench other, bool changedOnly = false, string? filter = null) =>
        UAssetDiffService.Compare(this, other, changedOnly, filter);

    private void GuardNotSource(string fullOutput, string what)
    {
        var protectedPaths = new List<string> { SourceAssetPath };
        if (SourceUexpPath is not null)
        {
            protectedPaths.Add(SourceUexpPath);
        }

        foreach (var extension in new[] { ".uexp", ".ubulk", ".uptnl", ".json" })
        {
            protectedPaths.Add(Path.ChangeExtension(SourceAssetPath, extension));
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (protectedPaths.Any(path => string.Equals(Path.GetFullPath(path), fullOutput, comparison)))
        {
            throw new InvalidOperationException(
                $"Refusing to overwrite the source file with the {what} export. Choose another output path; the loaded asset stays untouched on disk.");
        }
    }

    // ----------------------------------------------------------------- helpers

    private Export GetExport(int exportIndex)
    {
        var exports = _asset.Exports;
        if (exports is null || exportIndex < 0 || exportIndex >= exports.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(exportIndex), $"Export {exportIndex} does not exist (exports: {exports?.Count ?? 0}).");
        }

        return exports[exportIndex];
    }

    private PropertyData ResolveProperty(int exportIndex, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidOperationException("No property path was given.");
        }

        if (!TryParseIndexedToken(path.Split('/', 2)[0], out var rootKind, out var rootIndex))
        {
            throw new InvalidOperationException($"'{path}' does not point to a property.");
        }

        var export = GetExport(exportIndex);
        PropertyData current;
        switch (rootKind)
        {
            case "Data":
                var normal = export as NormalExport ?? throw new InvalidOperationException("This export has no property Data list.");
                current = normal.Data[rootIndex];
                break;
            case "Rows":
                var table = export as DataTableExport ?? throw new InvalidOperationException("This export is not a DataTable export.");
                current = table.Table.Data[rootIndex];
                break;
            default:
                throw new InvalidOperationException($"'{rootKind}' is not an editable property list.");
        }

        var tokens = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 1; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (TryParseIndexedToken(token, out var kind, out var index))
            {
                switch (kind)
                {
                    case "Fields":
                    {
                        var fields = AsStruct(current, token).Value;
                        if (index < 0 || index >= fields.Count)
                        {
                            throw new ArgumentOutOfRangeException(nameof(path), $"Struct field index {index} does not exist in '{path}'.");
                        }

                        current = fields[index];
                        break;
                    }
                    case "Elements":
                    {
                        var elements = AsArray(current, token).Value;
                        if (index < 0 || index >= elements.Length)
                        {
                            throw new ArgumentOutOfRangeException(nameof(path), $"Array/set element index {index} does not exist in '{path}'.");
                        }

                        current = elements[index];
                        break;
                    }
                    case "Entries":
                    {
                        var map = current as MapPropertyData ?? throw new InvalidOperationException($"'{tokens[i - 1]}' is not a map, so '{token}' cannot be resolved.");
                        if (index < 0 || index >= map.Value.Count)
                        {
                            throw new ArgumentOutOfRangeException(nameof(path), $"Map entry index {index} does not exist.");
                        }

                        if (i + 1 >= tokens.Length || (tokens[i + 1] != "Key" && tokens[i + 1] != "Value"))
                        {
                            throw new InvalidOperationException("Map values are edited through Entries[i]/Key or Entries[i]/Value. Use the entry row to duplicate or delete it.");
                        }

                        i++;
                        current = tokens[i] == "Key" ? map.Value.Keys.ElementAt(index) : map.Value[index];
                        break;
                    }
                    default:
                        throw new InvalidOperationException($"Unknown path segment '{token}' in '{path}'.");
                }
            }
            else
            {
                throw new InvalidOperationException($"Unknown path segment '{token}' in '{path}'.");
            }
        }

        return current;
    }

    private static StructPropertyData AsStruct(PropertyData property, string token)
    {
        return property as StructPropertyData
            ?? throw new InvalidOperationException($"'{token}' requires a struct at that position, but found {property.PropertyType}.");
    }

    private static ArrayPropertyData AsArray(PropertyData property, string token)
    {
        return property as ArrayPropertyData
            ?? throw new InvalidOperationException($"'{token}' requires an array or set at that position, but found {property.PropertyType}.");
    }

    private static (string[] Tokens, string LastKind, int Index) ParsePathTail(string path)
    {
        var tokens = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0 || !TryParseIndexedToken(tokens[^1], out var kind, out var index))
        {
            throw new NotSupportedException($"'{path}' is not a removable or duplicable property, field, element, map entry or row.");
        }

        return (tokens, kind, index);
    }

    private static bool TryParseIndexedToken(string token, out string kind, out int index)
    {
        kind = string.Empty;
        index = 0;
        var match = Regex.Match(token, "^(Data|Rows|Fields|Elements|Entries)\\[(\\d+)\\]$");
        if (!match.Success)
        {
            return false;
        }

        kind = match.Groups[1].Value;
        return int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out index);
    }

    private PropertyData CreateProperty(string name, string kind, string? value, string? structType)
    {
        var cleanKind = NormalizeKind(kind);
        var fname = NewName(name);
        switch (cleanKind)
        {
            case "Bool":
            {
                var property = new BoolPropertyData(fname);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    property.Value = ParseBool(value.Trim());
                }

                return property;
            }
            case "Byte":
            {
                var property = new BytePropertyData(fname) { ByteType = BytePropertyType.Byte, EnumType = NewName("None") };
                if (!string.IsNullOrWhiteSpace(value))
                {
                    property.Value = byte.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                }

                return property;
            }
            case "Int8":
                return new Int8PropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? (sbyte)0 : sbyte.Parse(value.Trim(), CultureInfo.InvariantCulture) };
            case "Int16":
                return new Int16PropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? (short)0 : short.Parse(value.Trim(), CultureInfo.InvariantCulture) };
            case "Int":
                return new IntPropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? 0 : int.Parse(value.Trim(), CultureInfo.InvariantCulture) };
            case "Int64":
                return new Int64PropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? 0L : long.Parse(value.Trim(), CultureInfo.InvariantCulture) };
            case "UInt16":
                return new UInt16PropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? (ushort)0 : ushort.Parse(value.Trim(), CultureInfo.InvariantCulture) };
            case "UInt32":
                return new UInt32PropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? 0u : uint.Parse(value.Trim(), CultureInfo.InvariantCulture) };
            case "UInt64":
                return new UInt64PropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? 0ul : ulong.Parse(value.Trim(), CultureInfo.InvariantCulture) };
            case "Float":
                return new FloatPropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? 0f : ParseSingle(value.Trim()) };
            case "Double":
                return new DoublePropertyData(fname) { Value = string.IsNullOrWhiteSpace(value) ? 0d : ParseDouble(value.Trim()) };
            case "Enum":
            {
                if (string.IsNullOrWhiteSpace(structType))
                {
                    throw new InvalidOperationException("Adding an Enum property needs the enum type (for example EFortRarity).");
                }

                var enumType = NewName(structType.Trim());
                var enumValue = string.IsNullOrWhiteSpace(value) ? NewName("None") : NewName(value.Trim());
                return new EnumPropertyData(fname) { EnumType = enumType, Value = enumValue };
            }
            case "Name":
                return new NamePropertyData(fname) { Value = NewName(string.IsNullOrWhiteSpace(value) ? "None" : value.Trim()) };
            case "String":
                return new StrPropertyData(fname) { Value = new FString(value ?? string.Empty) };
            case "Text":
            {
                var text = value ?? string.Empty;
                return new TextPropertyData(fname)
                {
                    HistoryType = TextHistoryType.Base,
                    Flags = 0,
                    Value = new FString(string.Empty),
                    CultureInvariantString = new FString(text),
                };
            }
            case "Object":
            {
                var index = string.IsNullOrWhiteSpace(value) ? 0 : int.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (index > (_asset.Exports?.Count ?? 0) || -index > (_asset.Imports?.Count ?? 0))
                {
                    throw new InvalidOperationException($"Package index {index} is outside this asset.");
                }

                return new ObjectPropertyData(fname) { Value = FPackageIndex.FromRawIndex(index) };
            }
            case "SoftObject":
            {
                var property = new SoftObjectPropertyData(fname);
                property.Value = ParseSoftObjectPath(string.IsNullOrWhiteSpace(value) ? "None" : value.Trim());
                return property;
            }
            case "SoftObjectPath":
            {
                if (_asset.ObjectVersion < ObjectVersion.VER_UE4_ADDED_SOFT_OBJECT_PATH)
                {
                    var pathText = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
                    return new SoftObjectPathPropertyData(fname) { Path = new FString(pathText.Equals("None", StringComparison.OrdinalIgnoreCase) ? string.Empty : pathText) };
                }

                return new SoftObjectPathPropertyData(fname) { Value = ParseSoftObjectPath(string.IsNullOrWhiteSpace(value) ? "None" : value.Trim()) };
            }
            case "Struct":
            {
                if (string.IsNullOrWhiteSpace(structType))
                {
                    throw new InvalidOperationException("Adding a Struct property needs a struct type (for example WIDItemDefinition).");
                }

                return new StructPropertyData(fname) { StructType = NewName(structType.Trim()), Value = [] };
            }
            case "RawStruct":
            {
                if (string.IsNullOrWhiteSpace(structType))
                {
                    throw new InvalidOperationException("Adding a RawStruct property needs a struct type (for example Vector or Guid). The struct is stored as raw bytes without a schema.");
                }

                return new RawStructPropertyData(fname)
                {
                    StructType = NewName(structType.Trim()),
                    Value = ParseHexBytes(value ?? string.Empty),
                };
            }
            case "Delegate":
                return new DelegatePropertyData(fname) { Value = ParseDelegateEntry(string.IsNullOrWhiteSpace(value) ? "Object=0; Delegate=None" : value) };
            case "MulticastDelegate":
                return new MulticastDelegatePropertyData(fname) { Value = ParseMulticastDelegates(value ?? string.Empty) };
            case "FieldPath":
                return new FieldPathPropertyData(fname) { Value = ParseFieldPath(value ?? string.Empty) };
            case "Array":
                return new ArrayPropertyData(fname) { ArrayType = NewName(NextNonEmpty(structType, "IntProperty")), Value = [] };
            case "Set":
                return new SetPropertyData(fname) { ArrayType = NewName(NextNonEmpty(structType, "IntProperty")), Value = [], ElementsToRemove = [] };
            case "Map":
            {
                var separator = (structType ?? string.Empty).Split(':', 2, StringSplitOptions.TrimEntries);
                var keyType = separator.Length == 2 && separator[0].Length > 0 ? separator[0] : "IntProperty";
                var valueType = separator.Length == 2 && separator[1].Length > 0 ? separator[1] : "IntProperty";
                return new MapPropertyData(fname) { KeyType = NewName(keyType), ValueType = NewName(valueType), Value = new TMap<PropertyData, PropertyData>() };
            }
            case "GameplayTagContainer":
            {
                var tags = new GameplayTagContainerPropertyData(fname);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    tags.Value = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(NewName).ToArray();
                }

                return tags;
            }
            default:
                throw new NotSupportedException($"Property kind '{kind}' is not supported. Supported kinds: {string.Join(", ", AddPropertyKindList)}.");
        }
    }

    private static PropertyData CreateSchemaProperty(UAsset asset, DataTableColumnTemplate column)
    {
        var kind = NormalizeKind(column.Kind);
        var name = column.Name;
        var value = column.Value;
        var fname = NewSchemaName(asset, name);

        static FName NewSchemaName(UAsset asset, string text)
        {
            asset.AddNameReference(new FString(text));
            return new FName(asset, text);
        }

        switch (kind)
        {
            case "Bool":
                return new BoolPropertyData(fname)
                {
                    Value = !string.IsNullOrWhiteSpace(value) && ParseBool(value.Trim()),
                };
            case "Byte":
            {
                var property = new BytePropertyData(fname)
                {
                    ByteType = BytePropertyType.Byte,
                    EnumType = NewSchemaName(asset, "None"),
                };
                if (!string.IsNullOrWhiteSpace(value))
                {
                    property.Value = byte.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                }

                return property;
            }
            case "Int8":
                return new Int8PropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? (sbyte)0 : sbyte.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                };
            case "Int16":
                return new Int16PropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? (short)0 : short.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                };
            case "Int":
                return new IntPropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? 0 : int.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                };
            case "Int64":
                return new Int64PropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? 0L : long.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                };
            case "UInt16":
                return new UInt16PropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? (ushort)0 : ushort.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                };
            case "UInt32":
                return new UInt32PropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? 0u : uint.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                };
            case "UInt64":
                return new UInt64PropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? 0ul : ulong.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                };
            case "Float":
                return new FloatPropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? 0f : ParseSingle(value.Trim()),
                };
            case "Double":
                return new DoublePropertyData(fname)
                {
                    Value = string.IsNullOrWhiteSpace(value) ? 0d : ParseDouble(value.Trim()),
                };
            case "Enum":
            {
                if (string.IsNullOrWhiteSpace(column.StructType))
                {
                    throw new InvalidOperationException(
                        $"Schema column '{name}' uses kind '{column.Kind}' but has no enum type (for example EFortWeaponReloadType).");
                }

                var enumType = NewSchemaName(asset, column.StructType.Trim());
                var enumValue = NewSchemaName(asset, string.IsNullOrWhiteSpace(value) ? "None" : value.Trim());
                return new EnumPropertyData(fname) { EnumType = enumType, Value = enumValue };
            }
            case "Name":
                return new NamePropertyData(fname)
                {
                    Value = NewSchemaName(asset, string.IsNullOrWhiteSpace(value) ? "None" : value.Trim()),
                };
            case "String":
                return new StrPropertyData(fname) { Value = new FString(value ?? string.Empty) };
            case "Text":
                return new TextPropertyData(fname)
                {
                    HistoryType = TextHistoryType.Base,
                    Flags = 0,
                    Value = new FString(string.Empty),
                    CultureInvariantString = new FString(value ?? string.Empty),
                };
            case "Object":
            {
                var index = string.IsNullOrWhiteSpace(value)
                    ? 0
                    : int.Parse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                if (index > (asset.Exports?.Count ?? 0) || -index > (asset.Imports?.Count ?? 0))
                {
                    throw new InvalidOperationException(
                        $"Schema column '{name}' uses object package index {index}, which is outside the new asset (imports: {asset.Imports?.Count ?? 0}).");
                }

                return new ObjectPropertyData(fname) { Value = FPackageIndex.FromRawIndex(index) };
            }
            default:
                throw new NotSupportedException(
                    $"Schema column '{name}' uses kind '{column.Kind}', which is not supported when creating a standard schema table. Supported kinds: Bool, Byte, Int8, Int16, Int, Int64, UInt16, UInt32, UInt64, Float, Double, Enum, Name, String, Text, Object.");
        }
    }

    private static string NormalizeKind(string kind) => UAssetPropertyTypeCatalog.NormalizeKind(kind);

    private static string? KindFromPropertyType(string? typeName) => UAssetPropertyTypeCatalog.KindFromPropertyType(typeName);

    private FName NewName(string value)
    {
        var clean = (value ?? string.Empty).Trim();
        if (clean.Length == 0)
        {
            throw new InvalidOperationException("A name cannot be empty.");
        }

        _asset.AddNameReference(new FString(clean));
        return new FName(_asset, clean);
    }

    private static string ValidateMemberName(string? name)
    {
        var clean = (name ?? string.Empty).Trim();
        if (clean.Length == 0)
        {
            throw new InvalidOperationException("Enter a name first.");
        }

        if (clean.Length > 1024)
        {
            throw new InvalidOperationException(
                $"The name is {clean.Length} characters long. UAssetAPI supports names with up to 1024 characters; use a shorter name. Nothing was changed.");
        }

        if (clean.Contains('/') || clean.Contains('[') || clean.Contains(']'))
        {
            throw new InvalidOperationException("Names cannot contain '/', '[' or ']' because those characters separate tree paths.");
        }

        return clean;
    }

    private static string MakeUniqueName(string candidate, IEnumerable<string> existing)
    {
        var taken = existing.ToHashSet(StringComparer.Ordinal);
        if (!taken.Contains(candidate))
        {
            return candidate;
        }

        for (var i = 2; ; i++)
        {
            var next = $"{candidate}{i}";
            if (!taken.Contains(next))
            {
                return next;
            }
        }
    }

    private static string RequireText(string text, string label)
    {
        if (text.Length == 0)
        {
            throw new InvalidOperationException($"Enter a {label} value.");
        }

        return text;
    }

    private static float ParseSingle(string text)
    {
        if (!float.TryParse(RequireText(text, "number"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || float.IsNaN(result) || float.IsInfinity(result))
        {
            throw new InvalidOperationException($"'{text}' is not a valid Float. Use a plain number such as 35 or 25.07.");
        }

        return result;
    }

    private static double ParseDouble(string text)
    {
        if (!double.TryParse(RequireText(text, "number"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || double.IsNaN(result) || double.IsInfinity(result))
        {
            throw new InvalidOperationException($"'{text}' is not a valid Double. Use a plain number such as 35 or 25.07.");
        }

        return result;
    }

    private static bool ParseBool(string text) => text.Trim().ToLowerInvariant() switch
    {
        "true" or "1" or "yes" or "on" => true,
        "false" or "0" or "no" or "off" => false,
        _ => throw new InvalidOperationException($"'{text}' is not a Bool. Use true or false."),
    };

    private static string NormalizeEnumValue(string input, string? current)
    {
        var text = RequireText(input.Trim(), "enum value");
        if (text.Contains("::", StringComparison.Ordinal))
        {
            return text;
        }

        if (current is not null)
        {
            var separator = current.LastIndexOf("::", StringComparison.Ordinal);
            if (separator > 0)
            {
                return current[..(separator + 2)] + text;
            }
        }

        return text;
    }

    private FSoftObjectPath ParseSoftObjectPath(string input)
    {
        var text = input.Trim().Trim('"');
        if (text.Length == 0 || text.Equals("None", StringComparison.OrdinalIgnoreCase) || text.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return new FSoftObjectPath(null!, null!, new FString(string.Empty));
        }

        var subPath = string.Empty;
        var colon = text.IndexOf(':');
        if (colon >= 0)
        {
            subPath = text[(colon + 1)..];
            text = text[..colon];
        }

        string packageName;
        string assetName;
        var lastSlash = text.LastIndexOf('/');
        var lastDot = text.LastIndexOf('.');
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
            throw new InvalidOperationException($"'{input}' is not a soft object path. Use /Game/Path/Asset.Asset or /Game/Path/Asset.Asset:SubObject.");
        }

        // UE5.1+ stores PackageName and AssetName separately; older UE4/UE5.0 assets store the full
        // top-level object path ("/Game/Path/Asset.Asset") in the single AssetName field.
        if (_asset.ObjectVersionUE5 >= ObjectVersionUE5.FSOFTOBJECTPATH_REMOVE_ASSET_PATH_FNAMES)
        {
            return new FSoftObjectPath(NewName(packageName), NewName(assetName), new FString(subPath));
        }

        var fullPath = lastDot > lastSlash ? text : $"{packageName}.{assetName}";
        return new FSoftObjectPath(null!, NewName(fullPath), new FString(subPath));
    }

    private static string FormatSingle(float value) => value.ToString("G9", CultureInfo.InvariantCulture);
    private static string FormatDouble(double value) => value.ToString("G17", CultureInfo.InvariantCulture);

    private static string ShortEnum(string raw)
    {
        var separator = raw.LastIndexOf("::", StringComparison.Ordinal);
        return separator >= 0 ? raw[(separator + 2)..] : raw;
    }

    private static string FormatSoftObjectPath(FSoftObjectPath value)
    {
        try
        {
            var packageName = value.AssetPath.PackageName?.ToString();
            var assetName = value.AssetPath.AssetName?.ToString();
            string path;
            if (!string.IsNullOrEmpty(packageName) && !string.IsNullOrEmpty(assetName))
            {
                path = packageName.EndsWith('/') ? packageName + assetName : $"{packageName}.{assetName}";
            }
            else
            {
                path = assetName ?? packageName ?? "None";
            }

            var sub = value.SubPathString?.ToString();
            if (!string.IsNullOrEmpty(sub) && sub != "null")
            {
                path += ":" + sub;
            }

            return string.IsNullOrEmpty(path) ? "None" : path;
        }
        catch
        {
            return "None";
        }
    }

    private static string FormatFieldPath(FFieldPath? path)
    {
        if (path?.Path is null || path.Path.Length == 0)
        {
            return "(empty)";
        }

        var names = string.Join(":", path.Path.Select(name => name?.ToString() ?? "?"));
        return $"Owner {path.ResolvedOwner?.Index ?? 0} · {names}";
    }

    private static string FormatFieldPathEdit(FFieldPath? path)
    {
        var owner = path?.ResolvedOwner?.Index ?? 0;
        var names = path?.Path is { Length: > 0 }
            ? string.Join(":", path.Path.Select(name => name?.ToString() ?? string.Empty))
            : string.Empty;
        return $"Owner={owner}; {names}";
    }

    private FFieldPath ParseFieldPath(string input)
    {
        var text = input.Trim();
        if (text.Length == 0)
        {
            return new FFieldPath();
        }

        var match = Regex.Match(text, @"^Owner\s*=\s*(-?\d+)\s*;?\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
        {
            throw new InvalidOperationException(
                $"'{input}' is not a field path. Use Owner=<packageIndex>; InnerField:OuterField, for example Owner=-1; Health:Current.");
        }

        var owner = int.Parse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture);
        ValidatePackageIndex(owner, "FieldPath owner");
        var namesPart = match.Groups[2].Value.Trim();
        var names = namesPart.Length == 0
            ? []
            : namesPart.Split([':', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(NewName).ToArray();
        return new FFieldPath(names, FPackageIndex.FromRawIndex(owner));
    }

    private static string FormatDelegate(FDelegate? value)
    {
        if (value is null)
        {
            return "Object=0; Delegate=None";
        }

        return $"Object={value.Object?.Index ?? 0}; Delegate={value.Delegate?.ToString() ?? "None"}";
    }

    private FDelegate ParseDelegateEntry(string input)
    {
        var text = input.Trim();
        if (text.Length == 0)
        {
            throw new InvalidOperationException("Enter a delegate as Object=<packageIndex>; Delegate=<FunctionName>, for example Object=-1; Delegate=OnLegacy.");
        }

        var match = Regex.Match(
            text,
            @"^(?:Object\s*=\s*)?(-?\d+)\s*(?:(?:;|,)\s*Delegate\s*=\s*|:\s*|\s+)(.+)$",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
        {
            throw new InvalidOperationException(
                $"'{input}' is not a delegate. Use Object=<packageIndex>; Delegate=<FunctionName>, for example Object=-1; Delegate=OnLegacy.");
        }

        var index = int.Parse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture);
        ValidatePackageIndex(index, "Delegate object");
        var functionName = match.Groups[2].Value.Trim();
        if (functionName.Length == 0)
        {
            throw new InvalidOperationException("A delegate needs a function name after Object=<packageIndex>; Delegate=.");
        }

        return new FDelegate(FPackageIndex.FromRawIndex(index), NewName(functionName));
    }

    private static string FormatMulticastDelegate(FDelegate[]? value)
    {
        if (value is null || value.Length == 0)
        {
            return string.Empty;
        }

        return string.Join(" | ", value.Select(FormatDelegate));
    }

    private FDelegate[] ParseMulticastDelegates(string input)
    {
        var text = input.Trim();
        if (text.Length == 0)
        {
            return [];
        }

        var entries = text.Split('|', StringSplitOptions.TrimEntries);
        if (entries.Any(entry => entry.Length == 0))
        {
            throw new InvalidOperationException("Multicast delegates are separated by '|'. Remove empty entries, for example Object=-1; Delegate=A | Object=0; Delegate=B.");
        }

        return entries.Select(ParseDelegateEntry).ToArray();
    }

    private static string FormatHex(byte[]? bytes) =>
        bytes is null || bytes.Length == 0 ? string.Empty : Convert.ToHexString(bytes).Chunk(2).Select(chunk => new string(chunk)).Aggregate((left, right) => left + " " + right);

    private static byte[] ParseHexBytes(string input)
    {
        var clean = new string((input ?? string.Empty).Where(character => !char.IsWhiteSpace(character) && character != ',' && character != '-' && character != '_').ToArray());
        if (clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[2..];
        }

        if (clean.Length == 0)
        {
            return [];
        }

        if (clean.Length % 2 != 0)
        {
            throw new InvalidOperationException(
                $"Hex bytes need an even number of digits (got {clean.Length}). Enter pairs such as 01 02 FF; spaces are optional.");
        }

        if (clean.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new InvalidOperationException(
                "RawStruct accepts hex bytes only (0-9, A-F), for example 01 02 FF.");
        }

        return Convert.FromHexString(clean);
    }

    private static string FormatSoftObjectPathProperty(SoftObjectPathPropertyData data)
    {
        if (data.Path is not null)
        {
            var text = data.Path.ToString();
            return string.IsNullOrEmpty(text) ? "None" : text;
        }

        return FormatSoftObjectPath(data.Value);
    }

    private void ApplySoftObjectPathProperty(SoftObjectPathPropertyData data, string input)
    {
        var text = input.Trim().Trim('"');
        if (_asset.ObjectVersion < ObjectVersion.VER_UE4_ADDED_SOFT_OBJECT_PATH)
        {
            data.Path = new FString(text.Equals("None", StringComparison.OrdinalIgnoreCase) ? string.Empty : text);
            return;
        }

        var oldPath = data.Value;
        var parsed = ParseSoftObjectPath(text);
        if ((_asset.SoftObjectPathList?.Count ?? 0) > 0)
        {
            UpdateSoftObjectPathListEntry(oldPath, parsed);
        }

        data.Value = parsed;
    }

    private void UpdateSoftObjectPathListEntry(FSoftObjectPath oldPath, FSoftObjectPath newPath)
    {
        var list = _asset.SoftObjectPathList;
        if (list is null || list.Count == 0)
        {
            return;
        }

        var oldText = FormatSoftObjectPath(oldPath);
        var index = -1;
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(FormatSoftObjectPath(list[i]), oldText, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            throw new InvalidOperationException(
                $"The current path '{oldText}' was not found in this asset's SoftObjectPathList ({list.Count} entries), so the shared entry cannot be updated safely. Nothing was changed.");
        }

        list[index] = newPath;
    }

    private void ValidatePackageIndex(int index, string label)
    {
        if (index > (_asset.Exports?.Count ?? 0) || -index > (_asset.Imports?.Count ?? 0))
        {
            throw new InvalidOperationException(
                $"{label} package index {index} is outside this asset (exports: {_asset.Exports?.Count ?? 0}, imports: {_asset.Imports?.Count ?? 0}). Use 0 (null), a positive export index or a negative import index (for example -1).");
        }
    }

    private static string FormatText(TextPropertyData text)
    {
        try
        {
            return text.HistoryType switch
            {
                TextHistoryType.None => text.CultureInvariantString?.ToString() ?? text.Value?.ToString() ?? string.Empty,
                TextHistoryType.Base => text.CultureInvariantString?.ToString() ?? text.Value?.ToString() ?? string.Empty,
                TextHistoryType.StringTableEntry => $"{text.TableId}::{text.Value}",
                _ => text.CultureInvariantString?.ToString() ?? text.Value?.ToString() ?? $"({text.HistoryType})",
            };
        }
        catch
        {
            return $"({text.HistoryType})";
        }
    }

    private static string ShortDisplay(PropertyData property)
    {
        switch (property)
        {
            case FloatPropertyData data:
                return FormatSingle(data.Value);
            case DoublePropertyData data:
                return FormatDouble(data.Value);
            case Int8PropertyData data:
                return data.Value.ToString(CultureInfo.InvariantCulture);
            case Int16PropertyData data:
                return data.Value.ToString(CultureInfo.InvariantCulture);
            case IntPropertyData data:
                return data.Value.ToString(CultureInfo.InvariantCulture);
            case Int64PropertyData data:
                return data.Value.ToString(CultureInfo.InvariantCulture);
            case UInt16PropertyData data:
                return data.Value.ToString(CultureInfo.InvariantCulture);
            case UInt32PropertyData data:
                return data.Value.ToString(CultureInfo.InvariantCulture);
            case UInt64PropertyData data:
                return data.Value.ToString(CultureInfo.InvariantCulture);
            case BoolPropertyData data:
                return data.Value ? "true" : "false";
            case BytePropertyData data:
                return data.ByteType == BytePropertyType.FName
                    ? ShortEnum(data.EnumValue?.ToString() ?? "None")
                    : data.Value.ToString(CultureInfo.InvariantCulture);
            case EnumPropertyData data:
                return ShortEnum(data.Value?.ToString() ?? "None");
            case NamePropertyData data:
                return data.Value?.ToString() ?? "None";
            case StrPropertyData data:
                return Truncate(data.Value?.ToString() ?? string.Empty);
            case TextPropertyData data:
                return Truncate(FormatText(data));
            case ObjectPropertyData data:
                return (data.Value?.Index ?? 0).ToString(CultureInfo.InvariantCulture);
            case SoftObjectPropertyData data:
                return FormatSoftObjectPath(data.Value);
            case GameplayTagContainerPropertyData data:
                return string.Join(", ", (data.Value ?? []).Select(tag => tag?.ToString() ?? string.Empty));
            case StructPropertyData data:
                return $"{data.StructType}: {data.Value?.Count ?? 0} field(s)";
            case ArrayPropertyData data:
                return $"{data.ArrayType}[{data.Value?.Length ?? 0}]";
            case MapPropertyData data:
                return $"{data.Value?.Count ?? 0} entry/entries";
            case RawStructPropertyData data:
                return UAssetRoundTripGuard.FormatHex(data.Value);
            case UnknownPropertyData unknown:
                return UAssetRoundTripGuard.FormatHex(unknown.Value);
            default:
                if (StructuredValueCodec.TryDescribe(property, out var structuredType, out var structuredText))
                {
                    return structuredType == "Raw bytes" ? structuredText : $"{structuredType}: {structuredText}";
                }

                return property.PropertyType?.ToString() ?? property.GetType().Name;
        }

        static string Truncate(string text) => text.Length <= 90 ? text : text[..87] + "...";
    }

    private static string PropertyDisplayName(string path, PropertyData property)
    {
        var name = property.Name?.ToString();
        return string.IsNullOrWhiteSpace(name) ? path : $"{name} ({path})";
    }

    private static string NextNonEmpty(params string?[] values) => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? string.Empty;

    private static string Sha256OfFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
