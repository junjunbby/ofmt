using Ofmt.Core;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofmt.Weapons.Models;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

public sealed class WeaponAssetReader
{
    /// <summary>Optional .usmap mappings path used when reading Zen-IoStore assets.</summary>
    public string? MappingsPath { get; set; }

    private readonly struct StatReference
    {
        public string? TableName { get; init; }
        public string? RowName { get; init; }
        public string? TablePackagePath { get; init; }
        public bool HasHandle { get; init; }
    }

    private sealed class TableCacheEntry
    {
        public required string FilePath { get; init; }
        public UAssetSession? Session { get; init; }
        public Dictionary<string, StructPropertyData> Rows { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, StructPropertyData> RowsIgnoreCase { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string? Error { get; init; }
    }

    private sealed class ScanCacheFile
    {
        public int Version { get; set; } = 1;

        public Dictionary<string, ScanCacheEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class ScanCacheEntry
    {
        public string Signature { get; set; } = string.Empty;

        public WeaponRecord Record { get; set; } = null!;
    }

    public sealed class PreviewResolution
    {
        public string? IconPath { get; init; }
        public string? ModelPath { get; init; }
        public string? ModelFormat { get; init; }
        public string? Note { get; init; }
    }

    private static readonly JsonSerializerOptions CacheJsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly string[] PreviewImageExtensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tga"];
    private static readonly string[] PreviewModelExtensions = [".obj", ".fbx", ".glb", ".gltf"];

    public WeaponFolderScanResult Scan(string path) =>
        Scan(path, null, null, CancellationToken.None);

    public WeaponFolderScanResult Scan(string path, ItemScanOptions? options) =>
        Scan(path, options, null, CancellationToken.None);

    /// <summary>
    /// Reads all item definitions in a folder/build/file in parallel, with progress, cancellation,
    /// preview resolution (OBJ/FBX/GLB/glTF + icon) and a timestamp-checked JSON index cache.
    /// </summary>
    public WeaponFolderScanResult Scan(
        string path,
        ItemScanOptions? options,
        IProgress<ItemScanProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("An item asset or folder path is required.", nameof(path));
        }

        options ??= new ItemScanOptions();
        cancellationToken.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
        {
            throw new FileNotFoundException("Item source path not found.", fullPath);
        }

        var container = WeaponContainerInspector.Inspect(fullPath);
        var issues = new List<WeaponScanIssue>();
        var warnings = new List<string>();
        var importedPakFiles = new List<string>();

        var isSingleUasset = File.Exists(fullPath) && fullPath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase);
        var isPakInput = File.Exists(fullPath) && fullPath.EndsWith(".pak", StringComparison.OrdinalIgnoreCase);
        string scanRoot;
        List<string> assetFiles = [];

        if (isSingleUasset)
        {
            scanRoot = Path.GetDirectoryName(fullPath)!;
            assetFiles.Add(fullPath);
        }
        else
        {
            scanRoot = File.Exists(fullPath) ? Path.GetDirectoryName(fullPath)! : fullPath;
            if (!isPakInput)
            {
                assetFiles.AddRange(EnumerateUassets(scanRoot, cancellationToken));
            }
        }

        var hasLooseCandidates = assetFiles.Any(ItemClassifier.IsItemCandidateName);
        if ((assetFiles.Count == 0 || !hasLooseCandidates) && !isSingleUasset)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pakPaths = isPakInput
                ? [fullPath]
                : EnumerateFiles(scanRoot, ".pak");
            if (pakPaths.Count > 0)
            {
                if (container.UsesIoStore)
                {
                    warnings.Add(
                        "IoStore containers (.utoc/.ucas) are present. OFMT does not unpack IoStore containers. " +
                        "Export item .uasset/.uexp files with FModel or retoc (to-legacy --version UE4_26) and open the exported folder.");
                }
                else
                {
                    var extracted = TryExtractWeaponFilesFromClassicPaks(pakPaths, issues, warnings, importedPakFiles);
                    if (extracted.Count > 0)
                    {
                        scanRoot = FindCacheRoot(extracted[0]);
                        assetFiles = [.. extracted.Where(file => file.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))];
                    }
                }
            }
        }

        if (assetFiles.Count == 0)
        {
            if (importedPakFiles.Count == 0 && warnings.Count == 0)
            {
                issues.Add(new WeaponScanIssue(fullPath,
                    "No .uasset files were found. Provide an exported item folder (for example WID_*, CID_*, EID_*, Pickaxe/Glider assets and their DataTables) or a folder with unencrypted classic .pak files."));
            }

            return new WeaponFolderScanResult(
                fullPath,
                container,
                [],
                [],
                issues,
                warnings,
                importedPakFiles,
                0,
                0)
            {
                DurationMs = stopwatch.ElapsedMilliseconds,
            };
        }

        var lookup = BuildAssetLookup(assetFiles);
        var candidates = assetFiles.Where(ItemClassifier.IsItemCandidateName).ToList();
        var nonWeaponCount = 0;
        if (candidates.Count == 0 && assetFiles.Count <= 300)
        {
            candidates = assetFiles;
        }
        else
        {
            nonWeaponCount = assetFiles.Count - candidates.Count;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var previewIndex = BuildPreviewLookup(scanRoot, cancellationToken, out var previewSignature);
        var cache = options.UseCache && !options.ForceRefresh
            ? LoadScanCache(scanRoot, options, warnings)
            : null;
        var tableCache = new ConcurrentDictionary<string, TableCacheEntry>(StringComparer.OrdinalIgnoreCase);
        var results = new ConcurrentBag<(string File, WeaponRecord? Record, WeaponScanIssue? Issue, bool NonWeapon, bool FromCache)>();
        var completed = 0;
        var cacheHits = 0;
        var total = candidates.Count;
        progress?.Report(new ItemScanProgress(0, total, string.Empty));

        Parallel.ForEach(
            candidates.OrderBy(file => file, StringComparer.OrdinalIgnoreCase),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Max(1, options.MaxDegreeOfParallelism),
                CancellationToken = cancellationToken,
            },
            file =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var isCandidate = ItemClassifier.IsItemCandidateName(file);
                try
                {
                    if (cache is not null &&
                        cache.Entries.TryGetValue(file, out var cached) &&
                        IsCacheRecordComplete(cached.Record) &&
                        string.Equals(cached.Signature, ComputeScanSignature(file, cached.Record, previewSignature, cancellationToken), StringComparison.Ordinal))
                    {
                        Interlocked.Increment(ref cacheHits);
                        results.Add((file, cached.Record, null, false, true));
                        return;
                    }

                    var localWarnings = new List<string>();
                    var record = ReadItem(file, scanRoot, lookup, tableCache, localWarnings, warnings, previewIndex, options.ResolveNearbyDataTables, MappingsPath, cancellationToken);
                    lock (warnings)
                    {
                        warnings.AddRange(localWarnings);
                    }

                    results.Add((file, record, null, false, false));
                    if (cache is not null)
                    {
                        var signature = ComputeScanSignature(file, record, previewSignature, cancellationToken);
                        lock (cache)
                        {
                            cache.Entries[file] = new ScanCacheEntry { Signature = signature, Record = record };
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (InvalidDataException exception)
                {
                    if (isCandidate)
                    {
                        results.Add((file, null, new WeaponScanIssue(file, exception.Message), false, false));
                    }
                    else
                    {
                        results.Add((file, null, null, true, false));
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    results.Add((file, null, new WeaponScanIssue(file, exception.Message), false, false));
                }
                finally
                {
                    var done = Interlocked.Increment(ref completed);
                    progress?.Report(new ItemScanProgress(done, total, Path.GetFileName(file)));
                }
            });

        cancellationToken.ThrowIfCancellationRequested();
        var items = new List<WeaponRecord>();
        foreach (var result in results)
        {
            if (result.Record is not null)
            {
                items.Add(result.Record);
            }
            else if (result.Issue is not null)
            {
                issues.Add(result.Issue);
            }
            else if (result.NonWeapon)
            {
                nonWeaponCount++;
            }
        }

        items = items
            .OrderBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        issues = issues.OrderBy(issue => issue.Path, StringComparer.OrdinalIgnoreCase).ToList();

        if (items.Count == 0)
        {
            warnings.Add("No item definitions (WID_*, CID_*, EID_*, Pickaxe, Glider, Backpack, generic ItemDefinition) were found in the selected source.");
        }

        if (cache is not null)
        {
            SaveScanCache(scanRoot, cache, options, warnings);
        }

        var tables = tableCache.Values
            .Where(entry => entry.Session is not null)
            .Select(entry => Path.GetFileName(entry.FilePath))
            .Concat(items.Where(item => !string.IsNullOrWhiteSpace(item.StatTablePath)).Select(item => Path.GetFileName(item.StatTablePath!)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new WeaponFolderScanResult(
            fullPath,
            container,
            items,
            tables,
            issues,
            warnings,
            importedPakFiles,
            candidates.Count,
            nonWeaponCount)
        {
            FromCache = total > 0 && cacheHits == total,
            DurationMs = stopwatch.ElapsedMilliseconds,
        };
    }

    public static WeaponRecord ReadSingleForValidation(string filePath, string? mappingsPath = null)
    {
        var fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Asset file not found.", fullPath);
        }

        if (!fullPath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Expected a .uasset file.");
        }

        var root = Path.GetDirectoryName(fullPath)!;
        var lookup = BuildAssetLookup([fullPath]);
        return ReadItem(
            fullPath,
            root,
            lookup,
            new ConcurrentDictionary<string, TableCacheEntry>(StringComparer.OrdinalIgnoreCase),
            [],
            [],
            BuildPreviewLookup(root, CancellationToken.None, out _),
            resolveNearbyDataTables: true,
            mappingsPath,
            CancellationToken.None);
    }

    /// <summary>
    /// Reads all rows of a stat DataTable (for example AthenaRangedWeapons) without scanning a whole folder.
    /// Used to diff and verify every row of a UAssetGUI-edited DataTable, not only the target weapon row.
    /// </summary>
    public static IReadOnlyList<WeaponDataTableRow> ReadDataTableRows(string tablePath, string? mappingsPath = null)
    {
        if (string.IsNullOrWhiteSpace(tablePath))
        {
            throw new ArgumentException("A DataTable file path is required.", nameof(tablePath));
        }

        var fullPath = Path.GetFullPath(tablePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Asset file not found.", fullPath);
        }

        if (!fullPath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Expected a .uasset DataTable file.");
        }

        var session = UAssetSession.OpenDataTable(fullPath, mappingsPath);
        return session.DataTable.Table.Data
            .Select(row => new WeaponDataTableRow(
                row.Name.ToString(),
                row.Value.Select(property => BuildProperty(WeaponRoles.Stats, fullPath, property, session.Asset)).ToList()))
            .ToList();
    }

    /// <summary>
    /// Reads one row of a stat DataTable (for example AthenaRangedWeapons) without scanning a whole folder.
    /// Used for UAssetGUI-edited DataTable files and their diff preview.
    /// </summary>
    public static IReadOnlyList<WeaponProperty> ReadDataTableRowProperties(string tablePath, string rowName, string? mappingsPath = null)
    {
        if (string.IsNullOrWhiteSpace(tablePath))
        {
            throw new ArgumentException("A DataTable file path is required.", nameof(tablePath));
        }

        if (string.IsNullOrWhiteSpace(rowName))
        {
            throw new InvalidDataException("A row name is required to read a DataTable row.");
        }

        var fullPath = Path.GetFullPath(tablePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Asset file not found.", fullPath);
        }

        if (!fullPath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Expected a .uasset DataTable file.");
        }

        var session = UAssetSession.OpenDataTable(fullPath, mappingsPath);
        var row = session.FindRow(rowName);
        if (row is null)
        {
            var names = session.DataTable.Table.Data
                .Take(12)
                .Select(item => item.Name.ToString())
                .ToList();
            var available = names.Count == 0
                ? "(none)"
                : string.Join(", ", names) + (session.DataTable.Table.Data.Count > names.Count ? ", …" : string.Empty);
            throw new InvalidDataException(
                $"Row '{rowName}' was not found in DataTable '{Path.GetFileName(fullPath)}'. Rows present: {available}.");
        }

        return row.Value
            .Select(property => BuildProperty(WeaponRoles.Stats, fullPath, property, session.Asset))
            .ToList();
    }

    private static WeaponRecord ReadItem(
        string filePath,
        string scanRoot,
        Dictionary<string, List<string>> lookup,
        ConcurrentDictionary<string, TableCacheEntry> tableCache,
        List<string> itemWarnings,
        List<string> scanWarnings,
        Dictionary<string, List<string>> previewIndex,
        bool resolveNearbyDataTables,
        string? mappingsPath,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        UAssetSession session;
        try
        {
            session = UAssetSession.OpenItem(filePath, mappingsPath);
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException or IOException or UnauthorizedAccessException or IndexOutOfRangeException or ArgumentException)
        {
            var jsonPath = Path.ChangeExtension(filePath, ".json");
            if (File.Exists(jsonPath) && FModelJsonItemService.LooksLikeFModelJson(jsonPath))
            {
                var fallbackJson = FModelJsonItemService.Read(jsonPath);
                var fallbackRef = new StatReference
                {
                    TableName = fallbackJson.TableName,
                    RowName = fallbackJson.RowName,
                    TablePackagePath = fallbackJson.TablePackagePath,
                    HasHandle = !string.IsNullOrWhiteSpace(fallbackJson.TableName) || !string.IsNullOrWhiteSpace(fallbackJson.RowName),
                };
                var fallbackTable = FindTableFile(fallbackRef, filePath, lookup) ?? FindTableFileNearby(fallbackRef.TableName, filePath);
                var fallbackRecord = FModelJsonItemService.BuildFallbackRecord(
                    filePath,
                    scanRoot,
                    jsonPath,
                    mappingsPath,
                    fallbackTable,
                    exception.Message);
                itemWarnings.Add(
                    $"'{Path.GetFileName(filePath)}' was loaded from the FModel JSON sidecar '{Path.GetFileName(jsonPath)}' because the .uasset did not match the current mappings.");
                return fallbackRecord;
            }

            throw;
        }

        var stem = session.Stem;
        var propertyNames = session.NormalExport.Data.Select(property => property.Name.ToString()).ToList();
        var structHandles = session.NormalExport.Data
            .OfType<StructPropertyData>()
            .Where(structProperty => structProperty.StructType?.ToString().Equals("DataTableRowHandle", StringComparison.OrdinalIgnoreCase) == true)
            .ToList();
        var classification = ItemClassifier.Classify(stem, session.ClassName, propertyNames, structHandles.Count > 0);
        if (classification.Kind == ItemKind.Unknown)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(filePath)}' is not an item definition known to OFMT (class '{session.ClassName}').");
        }

        if (!classification.Supported)
        {
            itemWarnings.Add(classification.SupportNote
                ?? $"Item kind '{classification.Kind.Label()}' is not supported for this asset.");
        }

        var properties = new List<WeaponProperty>();
        var warnings = new List<string>();
        if (!classification.Supported)
        {
            warnings.Add(classification.SupportNote
                ?? $"Item kind '{classification.Kind.Label()}' is not supported for this asset.");
        }

        var tags = new List<string>();
        var sha256 = ComputeSha256(filePath);

        string? rarity = null;
        string? ammoName = null;
        string? displayNameText = null;
        string? descriptionText = null;
        string? shortDescriptionText = null;
        var descriptionRank = int.MaxValue;
        var shortDescriptionRank = int.MaxValue;
        var ammoRank = int.MaxValue;
        PropertyData? handleProperty = null;
        StatReference statRef = default;
        string? statTablePath = null;
        string? statTableRelative = null;
        string? statTableClass = null;
        bool hasLinkedStats = false;
        StructPropertyData? statRow = null;

        foreach (var property in session.NormalExport.Data)
        {
            var rawName = property.Name.ToString();
            var built = BuildProperty(WeaponRoles.Weapon, session.FilePath, property, session.Asset);
            if (built.Kind == WeaponPropertyKind.Enum && rawName.Equals("Rarity", StringComparison.OrdinalIgnoreCase))
            {
                rarity = built.RawValue;
            }

            var descriptionMatch = AliasRank(rawName, DescriptionAliases);
            var shortDescriptionMatch = AliasRank(rawName, ShortDescriptionAliases);
            var ammoMatch = AliasRank(rawName, AmmoAliases);

            if (rawName.Equals("DisplayName", StringComparison.OrdinalIgnoreCase))
            {
                displayNameText ??= CleanDisplayName(built.DisplayValue);
            }

            if (descriptionMatch >= 0 && descriptionMatch < descriptionRank)
            {
                descriptionText = CleanDisplayName(built.DisplayValue);
                descriptionRank = descriptionMatch;
            }

            if (shortDescriptionMatch >= 0 && shortDescriptionMatch < shortDescriptionRank)
            {
                shortDescriptionText = CleanDisplayName(built.DisplayValue);
                shortDescriptionRank = shortDescriptionMatch;
            }

            if (ammoMatch >= 0 && ammoMatch < ammoRank)
            {
                ammoName = NormalizeAmmoName(built.RawValue);
                ammoRank = ammoMatch;
            }

            if (rawName == "WeaponStatHandle")
            {
                handleProperty = property;
                statRef = ParseStatReference(session.Asset, property);
            }
            else if (handleProperty is null &&
                     property is StructPropertyData candidateStruct &&
                     candidateStruct.StructType?.ToString().Equals("DataTableRowHandle", StringComparison.OrdinalIgnoreCase) == true)
            {
                handleProperty = property;
                statRef = ParseStatReference(session.Asset, property);
            }
            else if (rawName is "GameplayTags" or "AnalyticTags")
            {
                tags.AddRange(ExtractTags(property));
            }

            properties.Add(built);
        }

        // Real 14.60 WIDs keep AmmoData / DisplayName; other versions or exports may use
        // Description/AmmoType aliases. Surface unknown variants clearly instead of silently
        // dropping them, so the editor shows why a text/ammo value is empty.
        foreach (var property in session.NormalExport.Data)
        {
            var rawName = property.Name.ToString();
            if (rawName.Contains("Description", StringComparison.OrdinalIgnoreCase) &&
                AliasRank(rawName, DescriptionAliases) < 0 &&
                AliasRank(rawName, ShortDescriptionAliases) < 0)
            {
                warnings.Add(
                    $"WID property '{rawName}' looks like a description but is not a recognised property name. " +
                    $"OFMT reads {FormatAliasList(DescriptionAliases)} and {FormatAliasList(ShortDescriptionAliases)}; " +
                    "the editor leaves the description empty and changes to unknown properties are rejected.");
            }

            if (rawName.Contains("Ammo", StringComparison.OrdinalIgnoreCase) &&
                AliasRank(rawName, AmmoAliases) < 0)
            {
                warnings.Add(
                    $"WID property '{rawName}' looks like an ammo type but is not a recognised property name. " +
                    $"OFMT reads {FormatAliasList(AmmoAliases)}; the ammo chip stays empty.");
            }
        }

        if (classification.Supported && statRef.HasHandle)
        {
            var tableLabel = classification.Kind == ItemKind.Weapon ? "Stat table" : "Item DataTable";
            var tablePath = FindTableFile(statRef, filePath, lookup);
            if (tablePath is null && resolveNearbyDataTables)
            {
                tablePath = FindTableFileNearby(statRef.TableName, filePath);
            }
            if (tablePath is null)
            {
                warnings.Add(
                    $"{tableLabel} '{statRef.TableName ?? "?"}'{(statRef.TablePackagePath is null ? string.Empty : $" ({statRef.TablePackagePath})")} " +
                    $"for row '{statRef.RowName ?? "?"}' is not in the scanned folder. " +
                    "Values from that table cannot be shown or edited.");
            }
            else
            {
                statTablePath = tablePath;
                statTableRelative = GetContentRelativePath(tablePath);
                var cache = GetOrLoadTable(tablePath, tableCache, warnings, scanWarnings, mappingsPath);
                statTableClass = cache.Session?.ClassName;
                if (cache.Error is not null)
                {
                    warnings.Add($"Could not read stat table '{Path.GetFileName(tablePath)}': {cache.Error}");
                }
                else if (!cache.Rows.TryGetValue(statRef.RowName ?? string.Empty, out statRow) &&
                         !cache.RowsIgnoreCase.TryGetValue(statRef.RowName ?? string.Empty, out statRow))
                {
                    warnings.Add(
                        $"Stat row '{statRef.RowName ?? "?"}' was not found in '{Path.GetFileName(tablePath)}'. " +
                        "The DataTableRowHandle points to a row that is not present in this exported table.");
                }
                else
                {
                    hasLinkedStats = true;
                    foreach (var property in statRow.Value)
                    {
                        properties.Add(BuildProperty(WeaponRoles.Stats, tablePath, property, cache.Session!.Asset));
                    }
                }
            }
        }
        else if (classification.Supported && !statRef.HasHandle)
        {
            warnings.Add(classification.Kind == ItemKind.Weapon
                ? "The weapon asset has no WeaponStatHandle property. Only properties stored directly in the WID asset are available."
                : $"The {classification.Kind.Label().ToLowerInvariant()} asset has no DataTableRowHandle property. Only properties stored directly in the asset are available.");
        }

        if (!classification.Supported)
        {
            properties = properties
                .Select(property => property with { Editable = false, Options = null })
                .ToList();
        }

        var meshAssetNames = ExtractPreviewAssetNames(properties, icon: false);
        var iconAssetNames = ExtractPreviewAssetNames(properties, icon: true);
        var preview = ResolvePreview(filePath, previewIndex, cancellationToken, meshAssetNames, iconAssetNames);
        var statProperties = properties.Where(property => property.AssetRole == WeaponRoles.Stats).ToList();
        var stats = BuildSummary(statProperties);
        var displayName = !string.IsNullOrWhiteSpace(displayNameText) ? displayNameText! : stem;
        var contentRelative = GetContentRelativePath(filePath);
        return new WeaponRecord
        {
            Id = stem,
            DisplayName = displayName,
            Description = descriptionText,
            ShortDescription = shortDescriptionText,
            FileName = Path.GetFileName(filePath),
            FilePath = filePath,
            RelativePath = Path.GetRelativePath(scanRoot, filePath),
            ContentRelativePath = contentRelative,
            ClassName = session.ClassName,
            Sha256 = sha256,
            SizeBytes = new FileInfo(filePath).Length,
            Rarity = rarity,
            AmmoName = ammoName,
            StatTableName = statRef.TableName,
            StatRowName = statRef.RowName,
            StatTableImportPath = statRef.TablePackagePath,
            StatTablePath = statTablePath,
            StatTableContentRelativePath = statTableRelative,
            StatTableClassName = statTableClass,
            HasLinkedStats = hasLinkedStats,
            Stats = stats,
            Properties = properties,
            Warnings = warnings,
            Tags = tags.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            RawPropertyCount = session.NormalExport.Data.Count + (statRow?.Value.Count ?? 0),
            ItemKind = classification.Kind,
            Supported = classification.Supported,
            SupportNote = classification.SupportNote,
            IconPath = preview.IconPath,
            ModelPath = preview.ModelPath,
            ModelFormat = preview.ModelFormat,
            PreviewNote = preview.Note,
        };
    }

    private static TableCacheEntry GetOrLoadTable(
        string tablePath,
        ConcurrentDictionary<string, TableCacheEntry> tableCache,
        List<string> itemWarnings,
        List<string> scanWarnings,
        string? mappingsPath)
    {
        lock (tableCache)
        {
            if (tableCache.TryGetValue(tablePath, out var existing))
            {
                return existing;
            }

            try
            {
                var session = UAssetSession.OpenDataTable(tablePath, mappingsPath);
                var entry = new TableCacheEntry { FilePath = tablePath, Session = session };
                foreach (var row in session.DataTable.Table.Data)
                {
                    var key = row.Name.ToString();
                    entry.Rows[key] = row;
                    entry.RowsIgnoreCase[key] = row;
                }

                tableCache[tablePath] = entry;
                return entry;
            }
            catch (Exception exception) when (exception is InvalidDataException or FormatException or IOException or UnauthorizedAccessException)
            {
                var failed = new TableCacheEntry { FilePath = tablePath, Error = exception.Message };
                tableCache[tablePath] = failed;
                scanWarnings.Add($"DataTable '{Path.GetFileName(tablePath)}' could not be read: {exception.Message}");
                return failed;
            }
        }
    }

    /// <summary>
    /// Single-file scans only have one lookup entry. Find the linked DataTable in the asset folder,
    /// nearby DataTables folders or a parent folder so a single exported item still resolves its row.
    /// </summary>
    public static string? FindNearbyTable(string? tableName, string assetPath) => FindTableFileNearby(tableName, assetPath);

    public static string? FindTableFileNearby(string? tableName, string assetPath)
    {
        if (string.IsNullOrWhiteSpace(tableName))
        {
            return null;
        }

        var expected = tableName + ".uasset";
        try
        {
            var directory = new DirectoryInfo(Path.GetDirectoryName(assetPath)!);
            for (var depth = 0; depth <= 4 && directory is not null; depth++, directory = directory.Parent)
            {
                var direct = FindChildFileIgnoreCase(directory.FullName, expected);
                if (direct is not null)
                {
                    return direct;
                }

                foreach (var subfolder in new[] { "DataTables", "Tables", "Weapons", Path.Combine("Athena", "Items") })
                {
                    var candidateDirectory = Path.Combine(directory.FullName, subfolder);
                    if (!Directory.Exists(candidateDirectory))
                    {
                        continue;
                    }

                    var nested = FindChildFileIgnoreCase(candidateDirectory, expected);
                    if (nested is not null)
                    {
                        return nested;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        return null;
    }

    private static string? FindChildFileIgnoreCase(string directory, string fileName)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            if (Path.GetFileName(file).Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return file;
            }
        }

        return null;
    }

    private static string? FindTableFile(StatReference reference, string weaponPath, Dictionary<string, List<string>> lookup)
    {
        if (string.IsNullOrWhiteSpace(reference.TableName))
        {
            return null;
        }

        if (!lookup.TryGetValue(reference.TableName!, out var candidates) || candidates.Count == 0)
        {
            return null;
        }

        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        var weaponDirectory = Path.GetDirectoryName(weaponPath)!;
        var sameDirectory = candidates.FirstOrDefault(path =>
            Path.GetDirectoryName(path)!.Equals(weaponDirectory, StringComparison.OrdinalIgnoreCase));
        if (sameDirectory is not null)
        {
            return sameDirectory;
        }

        if (!string.IsNullOrWhiteSpace(reference.TablePackagePath))
        {
            var import = reference.TablePackagePath!
                .Replace('\\', '/')
                .TrimStart('/')
                .Replace("Game/", string.Empty, StringComparison.OrdinalIgnoreCase);
            var suffix = "." + import.Replace('/', '.').ToLowerInvariant();
            var relative = candidates.FirstOrDefault(path =>
            {
                var normalized = GetContentRelativePath(path).Replace('\\', '/').ToLowerInvariant();
                var withoutExtension = Path.ChangeExtension(normalized, null)!;
                return ("." + withoutExtension.Replace('/', '.')).EndsWith(suffix, StringComparison.Ordinal);
            });
            if (relative is not null)
            {
                return relative;
            }
        }

        return candidates.OrderBy(path => path.Length).First();
    }

    private static StatReference ParseStatReference(UAsset asset, PropertyData property)
    {
        if (property is not StructPropertyData wallet)
        {
            return default;
        }

        string? table = null;
        string? row = null;
        string? packagePath = null;

        foreach (var child in wallet.Value)
        {
            var name = child.Name.ToString();
            if (name.Equals("DataTable", StringComparison.Ordinal) && child is ObjectPropertyData tableProperty)
            {
                table = UAssetSession.ResolveTableName(asset, tableProperty.Value);
                packagePath = UAssetSession.ResolvePackagePathFromImport(asset, tableProperty.Value);
            }
            else if (name.Equals("RowName", StringComparison.Ordinal))
            {
                row = ReadNameLikeValue(child);
            }
        }

        return new StatReference
        {
            HasHandle = !string.IsNullOrWhiteSpace(table) || !string.IsNullOrWhiteSpace(row),
            TableName = table,
            RowName = row,
            TablePackagePath = packagePath,
        };
    }

    private static WeaponProperty BuildProperty(string assetRole, string assetPath, PropertyData property, UAsset asset)
    {
        var rawName = property.Name.ToString();
        var label = WeaponPropertyCatalog.LabelFor(rawName);
        var rule = WeaponPropertyCatalog.RuleFor(rawName);

        switch (property)
        {
            case FloatPropertyData floatProperty:
            {
                var raw = FormatFloat(floatProperty.Value);
                var display = AppendUnit(raw, rule?.Unit);
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Float, true, floatProperty.Value);
            }
            case IntPropertyData intProperty:
            {
                var raw = intProperty.Value.ToString(CultureInfo.InvariantCulture);
                var display = AppendUnit(raw, rule?.Unit);
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Integer, true, intProperty.Value);
            }
            case BoolPropertyData boolProperty:
            {
                var raw = boolProperty.Value ? "true" : "false";
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, boolProperty.Value ? "Yes" : "No", WeaponPropertyKind.Boolean, true);
            }
            case EnumPropertyData enumProperty:
            {
                var raw = enumProperty.Value?.ToString() ?? string.Empty;
                var enumType = enumProperty.EnumType?.ToString();
                var options = WeaponPropertyCatalog.OptionsFor(rawName, enumType);
                var editable = rawName is "Rarity" or "Tier";
                if (!editable && options is not null)
                {
                    options = null;
                }

                var display = raw.Contains("::", StringComparison.Ordinal) ? raw[(raw.LastIndexOf("::", StringComparison.Ordinal) + 2)..] : raw;
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Enum, editable, Options: options);
            }
            case TextPropertyData textProperty:
            {
                var (raw, display) = FormatText(textProperty);
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Text, false);
            }
            case NamePropertyData nameProperty:
            {
                var raw = nameProperty.Value?.ToString() ?? string.Empty;
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, raw, WeaponPropertyKind.Name, false);
            }
            case StrPropertyData stringProperty:
            {
                var raw = stringProperty.Value?.ToString() ?? string.Empty;
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, raw, WeaponPropertyKind.Text, false);
            }
            case SoftObjectPropertyData softProperty:
            {
                var raw = FormatSoftObject(softProperty);
                var display = DeriveObjectName(raw);
                if (!string.IsNullOrWhiteSpace(softProperty.Value.SubPathString?.ToString()))
                {
                    display += $"  (subpath {softProperty.Value.SubPathString})";
                }

                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Reference, false);
            }
            case ObjectPropertyData objectProperty:
            {
                var index = objectProperty.Value?.Index ?? 0;
                var raw = index.ToString(CultureInfo.InvariantCulture);
                var display = ResolveObjectDisplay(asset, objectProperty.Value);
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Reference, false);
            }
            case StructPropertyData structProperty:
            {
                var (raw, display) = FormatStruct(asset, rawName, structProperty);
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Reference, false);
            }
            case ArrayPropertyData arrayProperty:
            {
                var raw = $"{arrayProperty.Value.Length} item(s)";
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, raw, WeaponPropertyKind.Other, false);
            }
            default:
            {
                var raw = property.RawValue?.ToString() ?? string.Empty;
                var display = $"{property.PropertyType}  {raw}";
                return new WeaponProperty(assetRole, assetPath, rawName, label, raw, display, WeaponPropertyKind.Other, false);
            }
        }
    }

    private static (string Raw, string Display) FormatText(TextPropertyData text)
    {
        var key = text.Value?.ToString() ?? string.Empty;
        var invariant = text.CultureInvariantString?.ToString() ?? string.Empty;
        var raw = string.IsNullOrWhiteSpace(key) ? invariant : key;
        var display = text.HistoryType switch
        {
            TextHistoryType.Base => !string.IsNullOrWhiteSpace(invariant) ? invariant : $"[localized text key: {key}]",
            TextHistoryType.None => !string.IsNullOrWhiteSpace(invariant) ? invariant : $"[localized text key: {key}]",
            TextHistoryType.StringTableEntry => $"[string table {text.TableId}: {key}]",
            _ => $"[{text.HistoryType}] {(!string.IsNullOrWhiteSpace(invariant) ? invariant : key)}",
        };
        return (string.IsNullOrWhiteSpace(raw) ? display : raw, display);
    }

    private static string? CleanDisplayName(string value)
    {
        var trimmed = value.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith("[localized", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return trimmed;
    }

    private static (string Raw, string Display) FormatStruct(UAsset asset, string rawName, StructPropertyData property)
    {
        var children = property.Value ?? [];
        var parts = new List<string>();
        foreach (var child in children.Take(8))
        {
            var name = child.Name.ToString();
            var value = child switch
            {
                ObjectPropertyData objectProperty => ResolveObjectDisplay(asset, objectProperty.Value),
                NamePropertyData nameProperty => nameProperty.Value?.ToString() ?? string.Empty,
                StrPropertyData stringProperty => stringProperty.Value?.ToString() ?? string.Empty,
                FloatPropertyData floatProperty => FormatFloat(floatProperty.Value),
                IntPropertyData intProperty => intProperty.Value.ToString(CultureInfo.InvariantCulture),
                BoolPropertyData boolProperty => boolProperty.Value ? "true" : "false",
                GameplayTagContainerPropertyData tagContainer => string.Join(", ",
                    (tagContainer.Value ?? []).Select(tag => tag?.ToString()).Where(tag => !string.IsNullOrWhiteSpace(tag))),
                ArrayPropertyData arrayProperty => FormatSimpleArraySummary(arrayProperty),
                _ => child.RawValue?.ToString() ?? child.PropertyType.ToString(),
            };
            parts.Add($"{name}={value}");
        }

        if (children.Count > 8)
        {
            parts.Add($"… +{children.Count - 8}");
        }

        var summary = parts.Count == 0 ? "empty" : string.Join(", ", parts);
        var raw = summary;
        var dataTableDisplay = ResolveChildDisplay(asset, children, "DataTable");
        var rowNameDisplay = ResolveChildDisplay(asset, children, "RowName");
        var tagCount = rawName is "GameplayTags" or "AnalyticTags" ? ExtractTags(property).Count() : 0;
        var display = rawName switch
        {
            "WeaponStatHandle" => $"table {dataTableDisplay}  ·  row {rowNameDisplay}",
            "GameplayTags" or "AnalyticTags" => $"tag container ({tagCount} tag(s))",
            _ => $"{property.StructType}: {summary}",
        };
        return (raw, display);
    }

    private static IEnumerable<string> ExtractTags(PropertyData property)
    {
        if (property is not StructPropertyData structProperty)
        {
            yield break;
        }

        foreach (var child in structProperty.Value)
        {
            if (child is GameplayTagContainerPropertyData tagContainer)
            {
                foreach (var tag in tagContainer.Value ?? [])
                {
                    var text = tag?.ToString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        yield return text!;
                    }
                }
            }
            else if (child is ArrayPropertyData array)
            {
                foreach (var item in array.Value)
                {
                    var text = item switch
                    {
                        NamePropertyData nameProperty => nameProperty.Value?.ToString(),
                        StrPropertyData stringProperty => stringProperty.Value?.ToString(),
                        _ => item.RawValue?.ToString(),
                    };
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        yield return text!;
                    }
                }
            }
            else if (child is StructPropertyData nested)
            {
                foreach (var tag in ExtractTags(nested))
                {
                    yield return tag;
                }
            }
        }
    }

    private static string FormatSimpleArraySummary(ArrayPropertyData arrayProperty)
    {
        var values = arrayProperty.Value.Take(8).Select(item => item switch
        {
            NamePropertyData nameProperty => nameProperty.Value?.ToString() ?? string.Empty,
            StrPropertyData stringProperty => stringProperty.Value?.ToString() ?? string.Empty,
            FloatPropertyData floatProperty => FormatFloat(floatProperty.Value),
            IntPropertyData intProperty => intProperty.Value.ToString(CultureInfo.InvariantCulture),
            BoolPropertyData boolProperty => boolProperty.Value ? "true" : "false",
            EnumPropertyData enumProperty => enumProperty.Value?.ToString() ?? string.Empty,
            _ => item.RawValue?.ToString() ?? item.PropertyType?.ToString() ?? string.Empty,
        });
        var summary = string.Join(", ", values);
        return arrayProperty.Value.Length > 8 ? $"{summary}, … +{arrayProperty.Value.Length - 8}" : summary;
    }

    private static string FormatSoftObject(SoftObjectPropertyData property)
    {
        var assetName = property.Value.AssetPath.AssetName?.ToString();
        var packageName = property.Value.AssetPath.PackageName?.ToString();
        var path = !string.IsNullOrWhiteSpace(assetName) ? assetName! : packageName ?? string.Empty;
        var subPath = property.Value.SubPathString?.ToString();
        return string.IsNullOrWhiteSpace(subPath) ? path : $"{path}:{subPath}";
    }

    private static readonly string[] DescriptionAliases = ["Description", "ItemDescription", "LongDescription"];
    private static readonly string[] ShortDescriptionAliases = ["ShortDescription", "ShortDesc"];
    private static readonly string[] AmmoAliases = ["AmmoData", "AmmoType", "AmmoName", "AmmoClass", "Ammo"];

    private static int AliasRank(string name, string[] aliases)
    {
        for (var index = 0; index < aliases.Length; index++)
        {
            if (name.Equals(aliases[index], StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    private static string FormatAliasList(string[] aliases) => string.Join(", ", aliases);

    private static string? NormalizeAmmoName(string raw)
    {
        var value = (raw ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return null;
        }

        // SoftObject/AssetObject paths become the readable asset name; plain names/enums
        // (for example "Ammo:Heavy" or "EFortAmmoType::Rifle") stay intact.
        return value.Contains('/') || value.Contains('.') ? DeriveObjectName(value) : value;
    }

    private static string DeriveObjectName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "—";
        }

        var path = raw.Split(':', 2)[0];
        var lastDot = path.LastIndexOf('.');
        if (lastDot >= 0 && lastDot + 1 < path.Length)
        {
            return path[(lastDot + 1)..];
        }

        var lastSlash = path.LastIndexOf('/');
        return lastSlash >= 0 && lastSlash + 1 < path.Length ? path[(lastSlash + 1)..] : path;
    }

    private static string ResolveObjectDisplay(UAsset asset, FPackageIndex? index)
    {
        if (index is null || index.IsNull())
        {
            return "(null)";
        }

        if (index.IsImport())
        {
            try
            {
                var import = index.ToImport(asset);
                if (import is null)
                {
                    return $"import {index.Index} (unresolved)";
                }

                var path = UAssetSession.ResolvePackagePathFromImport(asset, index);
                return !string.IsNullOrWhiteSpace(path)
                    ? $"{import.ObjectName}  [{path}]"
                    : import.ObjectName.ToString();
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException or NullReferenceException)
            {
                return $"import {index.Index}";
            }
        }

        if (index.IsExport())
        {
            try
            {
                var export = index.ToExport(asset);
                return export?.ObjectName.ToString() ?? $"export {index.Index}";
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException or NullReferenceException)
            {
                return $"export {index.Index}";
            }
        }

        return index.Index.ToString(CultureInfo.InvariantCulture);
    }

    private static string ResolveChildDisplay(UAsset asset, List<PropertyData> children, string childName)
    {
        var child = children.FirstOrDefault(item => item.Name.ToString().Equals(childName, StringComparison.Ordinal));
        return child switch
        {
            null => "?",
            ObjectPropertyData objectProperty => ResolveObjectDisplay(asset, objectProperty.Value),
            NamePropertyData nameProperty => nameProperty.Value?.ToString() ?? "?",
            StrPropertyData stringProperty => stringProperty.Value?.ToString() ?? "?",
            _ => child.RawValue?.ToString() ?? "?",
        };
    }

    private static string ReadNameLikeValue(PropertyData property) => property switch
    {
        NamePropertyData nameProperty => nameProperty.Value?.ToString() ?? string.Empty,
        StrPropertyData stringProperty => stringProperty.Value?.ToString() ?? string.Empty,
        _ => property.RawValue?.ToString() ?? string.Empty,
    };

    private static WeaponStatSummary BuildSummary(List<WeaponProperty> stats)
    {
        double? Number(string rawName) => stats.FirstOrDefault(property => property.RawName == rawName)?.NumericValue;
        int? Integer(string rawName)
        {
            var value = Number(rawName);
            return value.HasValue ? (int)Math.Round(value.Value) : null;
        }

        var damageClose = Number("DmgPB");
        var damageMid = Number("DmgMid");
        var damageLong = Number("DmgLong");
        var fireRate = Number("FiringRate");
        var clip = Integer("ClipSize");
        var reload = Number("ReloadTime");
        var spareAmmo = Integer("MaxSpareAmmo");
        var pellets = Integer("BulletsPerCartridge") ?? Integer("CartridgePerFire") ?? 1;
        if (pellets <= 0)
        {
            pellets = 1;
        }

        var baseDamage = damageMid ?? damageClose ?? damageLong;
        var dps = baseDamage.HasValue && fireRate.HasValue
            ? baseDamage.Value * fireRate.Value * pellets
            : (double?)null;

        return new WeaponStatSummary(damageClose, damageMid, damageLong, fireRate, clip, reload, spareAmmo, pellets, dps);
    }

    private static string FormatFloat(float value) =>
        value.ToString("0.########", CultureInfo.InvariantCulture);

    private static string AppendUnit(string value, string? unit) =>
        string.IsNullOrWhiteSpace(unit) ? value : $"{value} {unit}";

    private static bool IsWeaponCandidateName(string path) => ItemClassifier.IsItemCandidateName(path);

    private static List<string> EnumerateUassets(string directory, CancellationToken cancellationToken = default) =>
        EnumerateAllFilesSafe(directory, cancellationToken)
            .Where(file => file.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase) &&
                           !file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static IEnumerable<string> EnumerateAllFilesSafe(string directory, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(directory);
        if (!Directory.Exists(root))
        {
            yield break;
        }

        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(current).ToList();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
            {
                continue;
            }

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return file;
            }

            try
            {
                foreach (var child in Directory.EnumerateDirectories(current))
                {
                    pending.Push(child);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
            {
                // Skip unreadable subdirectories; the rest of the folder stays usable.
            }
        }
    }

    public static WeaponStatSummary BuildStatSummary(IEnumerable<WeaponProperty> statProperties) =>
        BuildSummary(statProperties.Where(property => property.AssetRole == WeaponRoles.Stats).ToList());

    public static PreviewResolution ResolvePreviewForNames(
        string assetFilePath,
        IReadOnlyList<string> meshAssetNames,
        IReadOnlyList<string> iconAssetNames,
        string? scanRoot = null)
    {
        var full = Path.GetFullPath(assetFilePath);
        var root = string.IsNullOrWhiteSpace(scanRoot) ? Path.GetDirectoryName(full)! : Path.GetFullPath(scanRoot);
        var index = BuildPreviewLookup(root, CancellationToken.None, out _);
        return ResolvePreview(full, index, CancellationToken.None, meshAssetNames, iconAssetNames);
    }

    private static List<string> ExtractPreviewAssetNames(IEnumerable<WeaponProperty> properties, bool icon)
    {
        var names = new List<string>();
        foreach (var property in properties)
        {
            if (property.Kind != WeaponPropertyKind.Reference)
            {
                continue;
            }

            var reference = RawAssetReference.Parse(property.RawValue, property.RawName);
            if (reference is null)
            {
                continue;
            }

            if (icon && reference.IsIcon)
            {
                names.Add(reference.AssetName);
            }
            else if (!icon && reference.IsMesh)
            {
                names.Add(reference.AssetName);
            }
        }

        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static Dictionary<string, List<string>> BuildPreviewLookup(string scanRoot, CancellationToken cancellationToken, out string signature)
    {
        var lookup = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var signatureBuilder = new StringBuilder();
        foreach (var file in EnumerateAllFilesSafe(scanRoot, cancellationToken).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            var extension = Path.GetExtension(file);
            var isPreview = PreviewImageExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ||
                            PreviewModelExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
            if (!isPreview && !extension.Equals(".preview.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AppendFileStamp(signatureBuilder, file);
            if (!isPreview)
            {
                continue;
            }

            var stem = Path.GetFileNameWithoutExtension(file);
            if (!lookup.TryGetValue(stem, out var list))
            {
                list = [];
                lookup[stem] = list;
            }

            list.Add(file);
        }

        signature = signatureBuilder.ToString();
        return lookup;
    }

    private static PreviewResolution ResolvePreview(
        string assetPath,
        Dictionary<string, List<string>> previewIndex,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? meshAssetNames = null,
        IReadOnlyList<string>? iconAssetNames = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var assetDirectory = Path.GetDirectoryName(assetPath)!;
        var stem = Path.GetFileNameWithoutExtension(assetPath);
        string? sidecarModel = null;
        string? sidecarIcon = null;
        string? note = null;
        var sidecarPath = Path.ChangeExtension(assetPath, ".preview.json");
        if (File.Exists(sidecarPath))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(sidecarPath));
                if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    if (TryGetString(document.RootElement, "model", out var model)) sidecarModel = model;
                    if (TryGetString(document.RootElement, "icon", out var icon)) sidecarIcon = icon;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                note = $"Preview sidecar '{Path.GetFileName(sidecarPath)}' could not be read: {exception.Message}";
            }
        }

        string? iconPath = null;
        string? modelPath = null;
        string? modelFormat = null;
        if (!string.IsNullOrWhiteSpace(sidecarIcon))
        {
            var resolved = ResolveSidecarPath(assetDirectory, sidecarIcon!);
            if (resolved is not null && File.Exists(resolved))
            {
                iconPath = resolved;
            }
            else
            {
                note = $"Preview sidecar icon '{sidecarIcon}' was not found.";
            }
        }

        iconPath ??= FindPreviewFile(assetPath, previewIndex, ["", "_Icon"], PreviewImageExtensions, isModel: false);
        if (iconPath is null && iconAssetNames is not null)
        {
            foreach (var iconName in iconAssetNames)
            {
                iconPath = FindPreviewByStem(previewIndex, iconName, PreviewImageExtensions);
                if (iconPath is not null)
                {
                    break;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(sidecarModel))
        {
            var resolved = ResolveSidecarPath(assetDirectory, sidecarModel!);
            if (resolved is not null && File.Exists(resolved))
            {
                modelPath = resolved;
                modelFormat = Path.GetExtension(resolved).TrimStart('.').ToLowerInvariant();
            }
            else
            {
                note = $"Preview sidecar model '{sidecarModel}' was not found.";
            }
        }

        if (modelPath is null)
        {
            modelPath = FindPreviewFile(assetPath, previewIndex, ["", "_Model", "_Mesh"], PreviewModelExtensions, isModel: true);
            modelFormat = modelPath is null ? null : Path.GetExtension(modelPath).TrimStart('.').ToLowerInvariant();
        }

        if (modelPath is null && meshAssetNames is not null)
        {
            foreach (var meshName in meshAssetNames)
            {
                modelPath = FindPreviewByStem(previewIndex, meshName, PreviewModelExtensions);
                if (modelPath is not null)
                {
                    break;
                }
            }

            modelFormat = modelPath is null ? null : Path.GetExtension(modelPath).TrimStart('.').ToLowerInvariant();
        }

        if (modelPath is null)
        {
            var expectedMesh = meshAssetNames is { Count: > 0 }
                ? $" The asset references mesh '{meshAssetNames[0]}'. Export that mesh from FModel as {meshAssetNames[0]}.glb/.fbx/.obj next to the asset, or add {stem}.preview.json."
                : $" Export the mesh with FModel/Blender or place {stem}.obj, {stem}.fbx, {stem}.glb or {stem}.gltf next to the asset, or add {stem}.preview.json.";
            note ??= $"No 3D model resolved for {stem}.{expectedMesh}";
        }

        return new PreviewResolution
        {
            IconPath = iconPath is null ? null : Path.GetFullPath(iconPath),
            ModelPath = modelPath is null ? null : Path.GetFullPath(modelPath),
            ModelFormat = modelFormat,
            Note = note,
        };
    }

    private static string? FindPreviewByStem(
        Dictionary<string, List<string>> previewIndex,
        string stem,
        string[] extensions)
    {
        foreach (var candidateStem in new[] { stem, stem + "_Model", stem + "_Mesh" })
        {
            if (!previewIndex.TryGetValue(candidateStem, out var files))
            {
                continue;
            }

            var match = files.FirstOrDefault(file =>
                extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static string? FindPreviewFile(
        string assetPath,
        Dictionary<string, List<string>> previewIndex,
        string[] suffixes,
        string[] extensions,
        bool isModel)
    {
        var assetDirectory = Path.GetDirectoryName(assetPath)!;
        var stem = Path.GetFileNameWithoutExtension(assetPath);
        var subfolders = isModel ? new[] { "", "Previews", "Models" } : new[] { "", "Previews", "Icons" };
        foreach (var subfolder in subfolders)
        {
            var directory = subfolder.Length == 0 ? assetDirectory : Path.Combine(assetDirectory, subfolder);
            foreach (var suffix in suffixes)
            {
                foreach (var extension in extensions)
                {
                    var candidate = Path.Combine(directory, stem + suffix + extension);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        foreach (var suffix in suffixes)
        {
            if (!previewIndex.TryGetValue(stem + suffix, out var files))
            {
                continue;
            }

            var match = files.FirstOrDefault(file =>
                extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static string? ResolveSidecarPath(string assetDirectory, string value)
    {
        try
        {
            var trimmed = value.Trim().Trim('"');
            return Path.GetFullPath(Path.IsPathRooted(trimmed) ? trimmed : Path.Combine(assetDirectory, trimmed));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool TryGetString(JsonElement element, string name, out string value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                property.Value.ValueKind == JsonValueKind.String)
            {
                value = property.Value.GetString() ?? string.Empty;
                return !string.IsNullOrWhiteSpace(value);
            }
        }

        value = string.Empty;
        return false;
    }

    private static string CacheFilePath(string scanRoot, ItemScanOptions options)
    {
        var cacheDirectory = string.IsNullOrWhiteSpace(options.CacheDirectory)
            ? Path.Combine(OfmtIdentity.TempRoot, "item-index")
            : Path.GetFullPath(options.CacheDirectory);
        var keyBytes = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(scanRoot).ToLowerInvariant()));
        var key = Convert.ToHexString(keyBytes)[..16].ToLowerInvariant();
        return Path.Combine(cacheDirectory, $"items-{key}.json");
    }

    private static readonly object CacheWriteLock = new();

    private static ScanCacheFile? LoadScanCache(string scanRoot, ItemScanOptions options, List<string> warnings)
    {
        try
        {
            var path = CacheFilePath(scanRoot, options);
            if (!File.Exists(path))
            {
                return new ScanCacheFile();
            }

            var cache = JsonSerializer.Deserialize<ScanCacheFile>(File.ReadAllText(path), CacheJsonOptions);
            if (cache is null || cache.Version != 1 || cache.Entries is null)
            {
                return new ScanCacheFile();
            }

            return cache;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            warnings.Add($"Item index cache could not be read and will be rebuilt: {exception.Message}");
            return new ScanCacheFile();
        }
    }

    private static void SaveScanCache(string scanRoot, ScanCacheFile cache, ItemScanOptions options, List<string> warnings)
    {
        try
        {
            lock (CacheWriteLock)
            {
                var path = CacheFilePath(scanRoot, options);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var merged = new ScanCacheFile();
                if (File.Exists(path))
                {
                    try
                    {
                        var existing = JsonSerializer.Deserialize<ScanCacheFile>(File.ReadAllText(path), CacheJsonOptions);
                        if (existing is { Version: 1, Entries: not null })
                        {
                            foreach (var pair in existing.Entries)
                            {
                                merged.Entries[pair.Key] = pair.Value;
                            }
                        }
                    }
                    catch (Exception exception) when (exception is IOException or JsonException)
                    {
                        // A corrupt cache is replaced by the fresh entries.
                    }
                }

                foreach (var pair in cache.Entries)
                {
                    merged.Entries[pair.Key] = pair.Value;
                }

                var temp = path + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
                File.WriteAllText(temp, JsonSerializer.Serialize(merged, CacheJsonOptions), new UTF8Encoding(false));
                File.Move(temp, path, overwrite: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or JsonException)
        {
            warnings.Add($"Item index cache could not be written: {exception.Message}");
        }
    }

    private static bool IsCacheRecordComplete(WeaponRecord record) =>
        !record.Supported ||
        record.HasLinkedStats ||
        (string.IsNullOrWhiteSpace(record.StatTableName) && string.IsNullOrWhiteSpace(record.StatRowName));

    private static string ComputeScanSignature(string assetPath, WeaponRecord? record, string previewSignature, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var builder = new StringBuilder();
        builder.Append("previews:").Append(previewSignature).Append(';');
        AppendFileStamp(builder, assetPath);
        foreach (var companion in new[] { ".uexp", ".ubulk", ".uptnl" })
        {
            AppendFileStamp(builder, Path.ChangeExtension(assetPath, companion));
        }

        AppendFileStamp(builder, Path.ChangeExtension(assetPath, ".preview.json"));
        AppendFileStamp(builder, Path.ChangeExtension(assetPath, ".json"));
        if (record is not null)
        {
            if (!string.IsNullOrWhiteSpace(record.StatTablePath))
            {
                AppendFileStamp(builder, record.StatTablePath!);
                foreach (var companion in new[] { ".uexp", ".ubulk", ".uptnl" })
                {
                    AppendFileStamp(builder, Path.ChangeExtension(record.StatTablePath!, companion));
                }
            }

            if (!string.IsNullOrWhiteSpace(record.ModelPath)) AppendFileStamp(builder, record.ModelPath!);
            if (!string.IsNullOrWhiteSpace(record.IconPath)) AppendFileStamp(builder, record.IconPath!);
        }

        try
        {
            var directory = Path.GetDirectoryName(assetPath);
            builder.Append("dir:").Append(directory is not null && Directory.Exists(directory)
                ? Directory.GetLastWriteTimeUtc(directory).Ticks
                : 0).Append(';');
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            builder.Append("dir:?;");
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void AppendFileStamp(StringBuilder builder, string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                builder.Append("missing;").Append(path).Append(';');
                return;
            }

            var info = new FileInfo(path);
            builder.Append(path).Append(':').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks).Append(';');
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            builder.Append("error;").Append(path).Append(';');
        }
    }

    private static List<string> EnumerateFiles(string directory, string extension) =>
        Directory.EnumerateFiles(directory, "*" + extension, SearchOption.AllDirectories)
            .Where(file => !file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static Dictionary<string, List<string>> BuildAssetLookup(IEnumerable<string> assetFiles)
    {
        var lookup = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in assetFiles)
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            if (!lookup.TryGetValue(stem, out var list))
            {
                list = [];
                lookup[stem] = list;
            }

            list.Add(file);
        }

        return lookup;
    }

    public static string GetContentRelativePath(string filePath)
    {
        var normalized = Path.GetFullPath(filePath).Replace('\\', '/');
        foreach (var marker in new[] { "/FortniteGame/Content/", "/Content/" })
        {
            var index = normalized.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index >= 0)
            {
                return normalized[(index + marker.Length)..];
            }
        }

        return Path.GetFileName(normalized);
    }

    /// <summary>
    /// SHA-256 of an asset bundle: the .uasset file plus any existing split companions
    /// (.uexp, .ubulk, .uptnl), in that order with a separator. For a single-file asset the
    /// result is the plain SHA-256 of the .uasset file. Split UE4 packages can share an
    /// identical .uasset header while all changed values live in the .uexp companion, so
    /// content comparisons must include the companions.
    /// </summary>
    public static string ComputeSha256(string filePath)
    {
        var fullPath = Path.GetFullPath(filePath);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendFile(hash, fullPath);
        foreach (var extension in new[] { ".uexp", ".ubulk", ".uptnl" })
        {
            var companion = Path.ChangeExtension(fullPath, extension);
            if (!File.Exists(companion))
            {
                continue;
            }

            hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"|{extension}|"));
            AppendFile(hash, companion);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static void AppendFile(IncrementalHash hash, string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            hash.AppendData(buffer, 0, read);
        }
    }

    private static List<string> TryExtractWeaponFilesFromClassicPaks(
        List<string> pakPaths,
        List<WeaponScanIssue> issues,
        List<string> warnings,
        List<string> importedPakFiles)
    {
        var extracted = new List<string>();
        foreach (var pakPath in pakPaths)
        {
            try
            {
                using var stream = new FileStream(pakPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var reader = new PakBuilder().Reader(stream);
                var files = reader.Files();
                var wanted = files
                    .Where(path =>
                    {
                        if (!(path.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase) ||
                              path.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase)))
                        {
                            return false;
                        }

                        var name = Path.GetFileName(path);
                        return ItemClassifier.IsItemCandidateName(name) ||
                               name.Contains("Weapon", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("RangedWeapons", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("MeleeWeapons", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("AthenaItems", StringComparison.OrdinalIgnoreCase) ||
                               name.Contains("ItemTable", StringComparison.OrdinalIgnoreCase);
                    })
                    .ToList();
                if (wanted.Count == 0)
                {
                    continue;
                }

                var cacheRoot = Path.Combine(OfmtIdentity.TempRoot, "weapon_pak_cache",
                    Convert.ToHexString(SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes($"{pakPath}|{new FileInfo(pakPath).Length}|{File.GetLastWriteTimeUtc(pakPath):O}")))[..16].ToLowerInvariant());
                if (Directory.Exists(cacheRoot))
                {
                    Directory.Delete(cacheRoot, recursive: true);
                }

                var wroteAny = false;
                foreach (var virtualPath in wanted)
                {
                    var bytes = reader.Get(stream, virtualPath);
                    if (bytes is null)
                    {
                        continue;
                    }

                    var relative = virtualPath.Replace('\\', '/');
                    while (relative.StartsWith("../", StringComparison.Ordinal))
                    {
                        relative = relative[3..];
                    }

                    relative = relative.TrimStart('/');
                    if (relative.Contains(':', StringComparison.Ordinal) || relative.Split('/').Any(part => part == ".."))
                    {
                        continue;
                    }

                    if (relative.Length == 0)
                    {
                        continue;
                    }

                    var target = Path.Combine(cacheRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllBytes(target, bytes);
                    wroteAny = true;
                    if (relative.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
                    {
                        extracted.Add(target);
                    }
                }

                if (wroteAny)
                {
                    importedPakFiles.Add(Path.GetFileName(pakPath));
                }
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or
                DllNotFoundException or BadImageFormatException or TypeInitializationException)
            {
                var innermost = exception.GetBaseException();
                issues.Add(new WeaponScanIssue(pakPath,
                    $"Classic .pak could not be read ({innermost.Message}). " +
                    "Encrypted/signed paks and IoStore containers must be exported to .uasset/.uexp files first (for example with FModel or retoc)."));
            }
        }

        if (extracted.Count > 0)
        {
            warnings.Add($"Read {extracted.Count} asset file(s) directly from unencrypted classic .pak container(s): {string.Join(", ", importedPakFiles)}.");
        }

        return extracted;
    }

    private static string FindCacheRoot(string firstExtractedFile)
    {
        var directory = Path.GetDirectoryName(firstExtractedFile)!;
        var current = directory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (Path.GetFileName(current).Equals("FortniteGame", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetDirectoryName(current) ?? directory;
            }

            current = Path.GetDirectoryName(current);
        }

        return directory;
    }
}
