using System.Text;
using System.Text.Json;
using Ofmt.Core.Models;
using Ofmt.Infrastructure.Settings;
using Ofmt.Pipeline;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.Cli;

/// <summary>
/// Phase 5 item studio CLI: every item kind, UAssetAPI full JSON, readable property tree,
/// inventory/viewport data, local tool detection, classic pak and retoc IoStore wrappers.
/// Only local files are read; external tools are used when they exist and reported honestly when missing.
/// </summary>
public static class ItemCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch (Exception exception) when (exception is IOException or System.Security.SecurityException or PlatformNotSupportedException)
        {
            // Keep the current console encoding when output redirection does not allow UTF-8.
        }

        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintHelp();
            return 0;
        }

        try
        {
            var rest = args.Skip(1).ToArray();
            return args[0].ToLowerInvariant() switch
            {
                "tools" => Tools(rest),
                "inspect" => Inspect(rest),
                "scan" => Scan(rest),
                "properties" or "props" => Properties(rest),
                "export-json" => ExportJson(rest),
                "import-json" => ImportJson(rest),
                "fmodel-import" => FModelImport(rest),
                "viewport" => Viewport(rest),
                "descriptions" => Descriptions(rest),
                "create-table" => CreateItemTable(rest),
                "link-table" => LinkItemTable(rest),
                "custom" => Custom(rest),
                "cook" => await Cook(rest),
                "build" => await WeaponCommands.RunAsync(["build", .. rest]),
                "pak" => PakDispatch(rest),
                "pak-info" => PakInfo(rest),
                "pak-list" => PakList(rest),
                "pak-extract" => PakExtract(rest),
                "pak-pack" => PakPack(rest),
                "pak-verify" => PakVerify(rest),
                "retoc" => RetocDispatch(rest),
                "retoc-info" => RetocSimple("info", rest),
                "retoc-list" => RetocSimple("list", rest),
                "retoc-verify" => RetocSimple("verify", rest),
                "retoc-to-legacy" => RetocToLegacy(rest),
                "retoc-to-zen" => RetocToZen(rest),
                "export-model" => await ExportModel(rest),
                "open-uassetgui" => OpenUAssetGui(rest),
                "fmodel" => OpenFModel(rest),
                _ => Unknown(args[0]),
            };
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"ERROR: {exception.Message}");
            return 2;
        }
    }

    private static int Tools(string[] args)
    {
        var jsonPath = ReadOption(args, "--json");
        var settings = AppSettings.Load();
        var options = BuildToolOptions(settings);
        var tools = new StudioToolDetector().DetectAll(options);
        Console.WriteLine($"Settings: {AppSettings.ResolvePath(null)}");
        Console.WriteLine("Local tool detection (configured paths first, then auto-detection; only local files; nothing is downloaded):");
        Console.WriteLine(StudioToolDetector.FormatReport(tools));
        Console.WriteLine();
        Console.WriteLine("Fallbacks: OFMT's own reader/editor and built-in PakReader/PakBuilder work without UAssetGUI, FModel or repak.");
        Console.WriteLine("IoStore (UE4_26) read/pack/convert and independent pak checks need retoc/repak when installed.");
        if (jsonPath is not null)
        {
            WriteJson(jsonPath, new
            {
                generatedUtc = DateTimeOffset.UtcNow,
                tools = tools.Select(tool => new
                {
                    kind = tool.Kind.ToString(),
                    name = tool.Name,
                    tool.Found,
                    executablePath = tool.ExecutablePath,
                    version = tool.Version,
                    message = tool.Message,
                    downloadUrl = tool.DownloadUrl,
                    downloadHint = tool.DownloadHint,
                    searchedLocations = tool.SearchedLocations,
                }),
            });
        }

        return 0;
    }

    private static int Inspect(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing path. Use: items inspect <path>");
            return 1;
        }

        var info = WeaponContainerInspector.Inspect(args[0]);
        Console.WriteLine($"Path: {info.RootPath}");
        Console.WriteLine($"Container: {info.Summary}");
        Console.WriteLine($"UsesIoStore: {info.UsesIoStore}");
        Console.WriteLine($"HasClassicPak: {info.HasClassicPak}");
        Console.WriteLine($"Loose item candidates: {info.LooseWeaponCandidateCount}");
        Console.WriteLine($"Version evidence: {info.EvidenceText}");
        Console.WriteLine($"Paks folder: {WeaponContainerInspector.ResolvePaksFolder(info.RootPath) ?? "not found"}");
        foreach (var note in info.Notes)
        {
            Console.WriteLine($"NOTE: {note}");
        }

        Console.WriteLine();
        var tools = new StudioToolDetector().DetectAll(BuildToolOptions(AppSettings.Load()));
        Console.WriteLine(StudioToolDetector.FormatReport(tools));
        return 0;
    }


    private static bool HasDanglingOption(IReadOnlyList<string> positional, string usage)
    {
        var dangling = positional.FirstOrDefault(value => value.StartsWith("--", StringComparison.Ordinal));
        if (dangling is null)
        {
            return false;
        }

        Console.Error.WriteLine($"ERROR: option '{dangling}' is missing a value or is not valid here. Use: {usage}");
        return true;
    }

    private static int Scan(string[] args)
    {
        var positional = new List<string>();
        string? jsonPath = null;
        string? detail = null;
        string? kindText = null;
        string? search = null;
        string? rarity = null;
        string? focusText = null;
        string? cacheDirectory = null;
        string? mappingsPath = null;
        var onlySupported = false;
        var onlyWithModel = false;
        var onlyWithLinked = false;
        var useCache = true;
        var forceRefresh = false;
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument)
            {
                case "--json" when index + 1 < args.Length:
                    jsonPath = args[++index];
                    break;
                case "--detail" when index + 1 < args.Length:
                    detail = args[++index];
                    break;
                case "--kind" when index + 1 < args.Length:
                    kindText = args[++index];
                    break;
                case "--search" when index + 1 < args.Length:
                    search = args[++index];
                    break;
                case "--rarity" when index + 1 < args.Length:
                    rarity = args[++index];
                    break;
                case "--focus" when index + 1 < args.Length:
                    focusText = args[++index];
                    break;
                case "--cache" when index + 1 < args.Length:
                    cacheDirectory = args[++index];
                    break;
                case "--mappings" when index + 1 < args.Length:
                    mappingsPath = args[++index];
                    break;
                case "--no-cache":
                    useCache = false;
                    break;
                case "--refresh":
                    forceRefresh = true;
                    break;
                case "--only-supported":
                    onlySupported = true;
                    break;
                case "--with-model":
                    onlyWithModel = true;
                    break;
                case "--with-linked-data":
                    onlyWithLinked = true;
                    break;
                default:
                    positional.Add(argument);
                    break;
            }
        }

        if (HasDanglingOption(positional, "items scan <fileOrFolder> [--json <file>] [--mappings <file.usmap>] [--detail <mode>] [--kind <kind>] [--search <text>] [--rarity <rarity>] [--focus <focus>] [--cache <dir>] [--no-cache] [--refresh] [--only-supported] [--with-model] [--with-linked-data]"))
        {
            return 1;
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing source path. Use: items scan <fileOrFolder> [--json <file>] [--mappings <file.usmap>]");
            return 1;
        }

        ItemKind? kind = null;
        if (!string.IsNullOrWhiteSpace(kindText))
        {
            kind = ItemKindLabels.Parse(kindText);
            if (kind == ItemKind.Unknown)
            {
                throw new InvalidOperationException(
                    $"Unknown item kind '{kindText}'. Use: weapon, ammo, consumable, trap, utility, pickaxe, glider, backbling, dance, emote, character, cosmetic, item, unsupported.");
            }
        }

        ItemFocus? focus = null;
        if (!string.IsNullOrWhiteSpace(focusText))
        {
            if (focusText.Trim().Equals("all", StringComparison.OrdinalIgnoreCase) || focusText.Trim().Equals("any", StringComparison.OrdinalIgnoreCase))
            {
                focus = null;
            }
            else
            {
                focus = ItemFocusLabels.Parse(focusText)
                    ?? throw new InvalidOperationException("Unknown focus '" + focusText + "'. Use: gameplay, cosmetic or all.");
            }
        }

        var options = new ItemScanOptions
        {
            UseCache = useCache,
            CacheDirectory = cacheDirectory,
            ForceRefresh = forceRefresh,
            ResolveNearbyDataTables = true,
        };
        var lastPrinted = -1;
        var progress = new InlineProgress<ItemScanProgress>(value =>
        {
            if (value.Completed == 0 || value.Completed == value.Total || value.Completed - lastPrinted >= 25)
            {
                lastPrinted = value.Completed;
                Console.Error.WriteLine($"[{value.Completed}/{value.Total}] {Path.GetFileName(value.CurrentFile)}");
            }
        });

        var result = new WeaponAssetReader { MappingsPath = mappingsPath }.Scan(positional[0], options, progress, CancellationToken.None);
        Console.WriteLine($"Source: {result.SourcePath}");
        Console.WriteLine($"Container: {result.Container.Summary}");
        Console.WriteLine($"Version evidence: {result.Container.EvidenceText}");
        Console.WriteLine($"Result: {result.Summary}");
        Console.WriteLine($"Duration: {result.DurationMs} ms  ·  From cache: {(result.FromCache ? "yes" : "no")}  ·  Parallel: {options.MaxDegreeOfParallelism}");
        Console.WriteLine($"DataTables loaded: {(result.DataTablesFound.Count == 0 ? "none" : string.Join(", ", result.DataTablesFound))}");
        foreach (var warning in result.Container.Notes.Concat(result.Warnings))
        {
            Console.WriteLine($"WARN: {warning}");
        }

        foreach (var issue in result.Issues)
        {
            Console.WriteLine($"ERROR: {Path.GetFileName(issue.Path)}: {issue.Message}");
        }

        Console.WriteLine($"Focus: {result.Items.Count(item => item.IsGameplayItem)} weapons & gameplay  ·  {result.Items.Count(item => item.IsCosmeticItem)} cosmetics (readable)  ·  {result.Items.Count(item => item.Focus == ItemFocus.Other)} other");

        var filter = new ItemInventoryFilter
        {
            Search = search,
            Kind = kind,
            Focus = focus,
            Rarity = rarity,
            OnlySupported = onlySupported,
            OnlyWithModel = onlyWithModel,
            OnlyWithLinkedData = onlyWithLinked,
        };
        var filtered = ItemInventory.Filter(result.Items, filter);
        Console.WriteLine($"Inventory: {filtered.Count} shown / {result.Items.Count} item(s)  ·  supported {result.Items.Count(item => item.Supported)}  ·  with model {result.Items.Count(item => !string.IsNullOrWhiteSpace(item.ModelPath))}  ·  with icon {result.Items.Count(item => !string.IsNullOrWhiteSpace(item.IconPath))}");
        Console.WriteLine();

        foreach (var item in filtered)
        {
            if (detail is not null &&
                !item.Id.Equals(detail, StringComparison.OrdinalIgnoreCase) &&
                !item.FileName.Equals(detail, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var model = !string.IsNullOrWhiteSpace(item.ModelPath) ? Path.GetFileName(item.ModelPath) : "no model";
            var icon = !string.IsNullOrWhiteSpace(item.IconPath) ? Path.GetFileName(item.IconPath) : "no icon";
            Console.WriteLine(
                $"{item.ItemKindLabel,-14} {(item.Supported ? "OK  " : "N/A ")} {item.Id}  |  {item.DisplayName}  |  {item.RarityText}  |  {model}  |  {icon}");
            if (!item.Supported && !string.IsNullOrWhiteSpace(item.SupportNote))
            {
                Console.WriteLine($"  SUPPORT: {item.SupportNote}");
            }

            if (detail is not null)
            {
                Console.WriteLine($"  file={item.FilePath}");
                Console.WriteLine($"  class={item.ClassName}  table={item.StatTableName ?? "—"}  row={item.StatRowName ?? "—"}  linkedData={item.HasLinkedStats}");
                foreach (var warning in item.Warnings)
                {
                    Console.WriteLine($"  WARN: {warning}");
                }

                if (!string.IsNullOrWhiteSpace(item.PreviewNote))
                {
                    Console.WriteLine($"  PREVIEW: {item.PreviewNote}");
                }

                foreach (var property in item.Properties)
                {
                    Console.WriteLine(
                        $"  [{property.AssetRoleLabel}] {property.RawName} = {property.RawValue}  ->  {property.DisplayValue}{(property.Editable ? "  (editable)" : string.Empty)}");
                }
            }
        }

        if (detail is not null && !filtered.Any(item =>
                item.Id.Equals(detail, StringComparison.OrdinalIgnoreCase) ||
                item.FileName.Equals(detail, StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine($"No item matched --detail '{detail}'.");
        }

        if (jsonPath is not null)
        {
            WriteJson(jsonPath, new
            {
                sourcePath = result.SourcePath,
                container = result.Container,
                dataTablesFound = result.DataTablesFound,
                importedPakFiles = result.ImportedPakFiles,
                candidateAssetCount = result.CandidateAssetCount,
                nonWeaponAssetCount = result.NonWeaponAssetCount,
                fromCache = result.FromCache,
                durationMs = result.DurationMs,
                warnings = result.Warnings,
                issues = result.Issues,
                inventory = new
                {
                    total = result.Items.Count,
                    shown = filtered.Count,
                    supported = result.Items.Count(item => item.Supported),
                    unsupported = result.Items.Count(item => !item.Supported),
                    withModel = result.Items.Count(item => !string.IsNullOrWhiteSpace(item.ModelPath)),
                    withIcon = result.Items.Count(item => !string.IsNullOrWhiteSpace(item.IconPath)),
                    kinds = result.Items.GroupBy(item => item.ItemKindLabel).ToDictionary(group => group.Key, group => group.Count()),
                },
                items = filtered.Select(item => new
                {
                    id = item.Id,
                    displayName = item.DisplayName,
                    fileName = item.FileName,
                    filePath = item.FilePath,
                    relativePath = item.RelativePath,
                    contentRelativePath = item.ContentRelativePath,
                    className = item.ClassName,
                    itemKind = item.ItemKind.ToString(),
                    itemKindLabel = item.ItemKindLabel,
                    supported = item.Supported,
                    supportNote = item.SupportNote,
                    isWeapon = item.IsWeapon,
                    rarity = item.Rarity,
                    rarityText = item.RarityText,
                    modelPath = item.ModelPath,
                    modelFormat = item.ModelFormat,
                    iconPath = item.IconPath,
                    previewNote = item.PreviewNote,
                    statTableName = item.StatTableName,
                    statRowName = item.StatRowName,
                    statTablePath = item.StatTablePath,
                    hasLinkedStats = item.HasLinkedStats,
                    stats = item.Stats,
                    warnings = item.Warnings,
                    properties = item.Properties.Select(property => new
                    {
                        assetRole = property.AssetRole,
                        rawName = property.RawName,
                        label = property.Label,
                        rawValue = property.RawValue,
                        displayValue = property.DisplayValue,
                        kind = property.Kind.ToString(),
                        editable = property.Editable,
                        options = property.Options,
                    }),
                }),
            });
        }

        return result.Issues.Count > 0 && result.Items.Count == 0 ? 2 : 0;
    }

    private static int Properties(string[] args)
    {
        var positional = new List<string>();
        string? jsonPath = null;
        string? mappings = null;
        string? engineText = null;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json" when index + 1 < args.Length:
                    jsonPath = args[++index];
                    break;
                case "--mappings" when index + 1 < args.Length:
                    mappings = args[++index];
                    break;
                case "--engine" when index + 1 < args.Length:
                    engineText = args[++index];
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (HasDanglingOption(positional, "items properties <file.uasset> [--json <file>] [--mappings <file.usmap>] [--engine 4.26]"))
        {
            return 1;
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing .uasset path. Use: items properties <file.uasset> [--json <file>] [--mappings <file.usmap>] [--engine 4.26]");
            return 1;
        }

        var tree = ItemJsonService.ReadPropertyTree(positional[0], mappings, UAssetEngineVersions.Parse(engineText));
        Console.WriteLine($"Properties: {positional[0]} ({tree.Count} top-level)");
        PrintNodes(tree, 0);
        if (jsonPath is not null)
        {
            WriteJson(jsonPath, new { path = Path.GetFullPath(positional[0]), properties = tree });
        }

        return 0;
    }

    private static void PrintNodes(IReadOnlyList<ItemPropertyNode> nodes, int depth)
    {
        foreach (var node in nodes)
        {
            var indent = new string(' ', depth * 2);
            var raw = node.RawValue == node.DisplayValue || string.IsNullOrWhiteSpace(node.RawValue)
                ? string.Empty
                : $"  [raw {node.RawValue}]";
            Console.WriteLine($"{indent}{node.Name} ({node.Type}) = {node.DisplayValue}{raw}{(node.Editable ? "  (editable)" : string.Empty)}");
            if (node.Children.Count > 0)
            {
                PrintNodes(node.Children, depth + 1);
            }
        }
    }

    private static int ExportJson(string[] args)
    {
        var positional = new List<string>();
        string? output = null;
        string? mappings = null;
        string? engineText = null;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--mappings" when index + 1 < args.Length:
                    mappings = args[++index];
                    break;
                case "--engine" when index + 1 < args.Length:
                    engineText = args[++index];
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (HasDanglingOption(positional, "items export-json <file.uasset> [--out <file.json>] [--mappings <file.usmap>] [--engine 4.26]"))
        {
            return 1;
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing .uasset path. Use: items export-json <file.uasset> [--out <file.json>] [--mappings <file.usmap>] [--engine 4.26]");
            return 1;
        }

        var source = Path.GetFullPath(positional[0]);
        output ??= Path.Combine(Environment.CurrentDirectory, Path.GetFileNameWithoutExtension(source) + ".json");
        var result = ItemJsonService.ExportJson(source, output, UAssetEngineVersions.Parse(engineText), mappings);
        Console.WriteLine($"JSON exported: {result.JsonPath}");
        Console.WriteLine($"  source={result.SourceAssetPath}");
        Console.WriteLine($"  class={result.ClassName}  item={result.ItemId ?? "—"}  bytes={result.Bytes}");
        Console.WriteLine($"  sha256={result.Sha256}");
        Console.WriteLine("Edit the JSON (all structs, arrays, enums, text and references are included), then import it with: items import-json <file.json> or build with --item-json <file.json>.");
        return 0;
    }

    private static int ImportJson(string[] args)
    {
        var positional = new List<string>();
        string? output = null;
        var split = true;
        var overwrite = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--single":
                    split = false;
                    break;
                case "--split":
                    split = true;
                    break;
                case "--overwrite":
                    overwrite = true;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (HasDanglingOption(positional, "items import-json <file.json> [--out <file.uasset>] [--single] [--overwrite]"))
        {
            return 1;
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing JSON path. Use: items import-json <file.json> [--out <file.uasset>] [--single] [--overwrite]");
            return 1;
        }

        var jsonPath = Path.GetFullPath(positional[0]);
        output ??= Path.Combine(Path.GetDirectoryName(jsonPath)!, Path.GetFileNameWithoutExtension(jsonPath) + ".uasset");
        var result = ItemJsonService.ImportJson(jsonPath, output, split, overwrite);
        var record = WeaponAssetReader.ReadSingleForValidation(result.OutputAssetPath);
        Console.WriteLine($"JSON imported: {result.JsonPath}");
        Console.WriteLine($"  output={result.OutputAssetPath}  split={result.SplitExports}  class={result.ClassName}  item={result.ItemId ?? "—"}");
        Console.WriteLine($"  readback: {record.ItemKindLabel}  supported={record.Supported}  displayName={record.DisplayName}  rarity={record.RarityText}");
        foreach (var file in result.OutputFiles)
        {
            Console.WriteLine($"  file: {file}");
        }

        foreach (var warning in record.Warnings)
        {
            Console.WriteLine($"WARN: {warning}");
        }

        return 0;
    }

    private static int FModelImport(string[] args)
    {
        var positional = new List<string>();
        string? itemId = null;
        string? mappingsPath = null;
        string? jsonOut = null;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--item" or "--weapon" when index + 1 < args.Length:
                    itemId = args[++index];
                    break;
                case "--mappings" when index + 1 < args.Length:
                    mappingsPath = args[++index];
                    break;
                case "--json" when index + 1 < args.Length:
                    jsonOut = args[++index];
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        const string usage = "items fmodel-import <item.uasset|folder> <fmodel.json> [--item <id>] [--mappings <file.usmap>] [--json <file>]";
        if (HasDanglingOption(positional, usage) || positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: " + usage);
            return 1;
        }

        if (positional.Count < 2)
        {
            Console.Error.WriteLine("ERROR: " + usage);
            return 1;
        }

        var scanned = new WeaponAssetReader { MappingsPath = mappingsPath }
            .Scan(positional[0], new ItemScanOptions { ResolveNearbyDataTables = true, UseCache = false });
        var target = PickItem(scanned, itemId, "items fmodel-import");
        if (target is null)
        {
            return 2;
        }

        var json = FModelJsonItemService.Read(positional[1]);
        var result = FModelJsonItemService.ApplyToRecord(target, json, mappingsPath);
        var updated = result.Record;
        Console.WriteLine($"FModel JSON: {Path.GetFileName(json.JsonPath)} -> {updated.DisplayName} ({updated.ClassName})");
        Console.WriteLine($"  folder={Path.GetDirectoryName(json.JsonPath)}  package={json.PackagePath}");
        Console.WriteLine($"  table={updated.StatTableName ?? "—"}  row={updated.StatRowName ?? "—"}  tablePath={updated.StatTablePath ?? "—"}  stats={result.StatCount}  linked={updated.HasLinkedStats}");
        Console.WriteLine($"  model={(string.IsNullOrWhiteSpace(updated.ModelPath) ? "none" : updated.ModelPath)}  icon={(string.IsNullOrWhiteSpace(updated.IconPath) ? "none" : updated.IconPath)}");
        if (!string.IsNullOrWhiteSpace(updated.PreviewNote))
        {
            Console.WriteLine($"  preview: {updated.PreviewNote}");
        }

        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"  WARN: {warning}");
        }

        var editableStats = updated.Properties.Where(property => property.AssetRole == WeaponRoles.Stats && property.Editable).ToList();
        Console.WriteLine($"  properties={updated.Properties.Count}  editableStats={editableStats.Count}");
        foreach (var property in updated.Properties.Where(property => property.AssetRole == WeaponRoles.Weapon).Take(40))
        {
            Console.WriteLine($"  [item] {property.RawName} = {property.DisplayValue}");
        }

        foreach (var property in editableStats.Take(20))
        {
            Console.WriteLine($"  [stat] {property.RawName} = {property.DisplayValue} [raw {property.RawValue}]");
        }

        if (jsonOut is not null)
        {
            WriteJson(jsonOut, new
            {
                jsonPath = json.JsonPath,
                itemId = target.Id,
                record = updated,
                statCount = result.StatCount,
                warnings = result.Warnings,
            });
        }

        return 0;
    }

    private static int Viewport(string[] args)
    {
        var positional = new List<string>();
        string? itemId = null;
        string? jsonPath = null;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--item" or "--weapon" when index + 1 < args.Length:
                    itemId = args[++index];
                    break;
                case "--json" when index + 1 < args.Length:
                    jsonPath = args[++index];
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (HasDanglingOption(positional, "items viewport <fileOrFolder> [--item <id>] [--json <file>]"))
        {
            return 1;
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing source path. Use: items viewport <fileOrFolder> [--item <id>] [--json <file>]");
            return 1;
        }

        var scan = new WeaponAssetReader().Scan(positional[0], new ItemScanOptions { ResolveNearbyDataTables = true });
        var item = PickItem(scan, itemId, "items viewport");
        if (item is null)
        {
            return 2;
        }

        var payload = ItemViewportPayloadBuilder.Build(item);
        Console.WriteLine($"Viewport payload: {payload.ViewportName}");
        Console.WriteLine($"  kind={payload.Kind}  rarity={payload.RarityText}  class={payload.ClassName}  supported={payload.Supported}");
        Console.WriteLine($"  model={(payload.HasModel ? payload.ModelPath : "none")}  format={payload.ModelFormat ?? "—"}");
        Console.WriteLine($"  icon={(payload.HasIcon ? payload.IconPath : "none")}");
        if (payload.CardStats.Count > 0)
        {
            Console.WriteLine("  card:");
            foreach (var stat in payload.CardStats)
            {
                Console.WriteLine($"    {stat.Label}: {stat.Value}");
            }
        }

        Console.WriteLine($"  hint={payload.Hint}");
        if (jsonPath is not null)
        {
            WriteJson(jsonPath, payload);
        }

        return 0;
    }

    private static WeaponRecord? PickItem(WeaponFolderScanResult scan, string? itemId, string command)
    {
        foreach (var warning in scan.Warnings)
        {
            Console.Error.WriteLine($"WARN: {warning}");
        }

        if (itemId is not null)
        {
            var found = scan.Items.FirstOrDefault(item =>
                item.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase) ||
                item.FileName.Equals(itemId, StringComparison.OrdinalIgnoreCase));
            if (found is null)
            {
                Console.Error.WriteLine(
                    $"ERROR: item '{itemId}' was not found. Available: {string.Join(", ", scan.Items.Select(item => item.Id))}");
            }

            return found;
        }

        if (scan.Items.Count == 1)
        {
            return scan.Items[0];
        }

        if (scan.Items.Count == 0)
        {
            Console.Error.WriteLine($"ERROR: no readable item definitions were found for {command}.");
            return null;
        }

        Console.Error.WriteLine(
            $"ERROR: multiple items found; choose one with --item <id>: {string.Join(", ", scan.Items.Select(item => item.Id))}");
        return null;
    }

    private static int PakDispatch(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Console.WriteLine("""
                items pak <info|list|extract|pack|verify> ...
                items pak-info <file.pak>
                items pak-list <file.pak>
                items pak-extract <file.pak> <outputDir>
                items pak-pack <stagingDir> <output.pak>
                items pak-verify <file.pak>
                Uses repak when installed (unpack/info/list cross-check); read/list/pack/verify otherwise use the built-in UAssetAPI PakReader/PakBuilder.
                """);
            return 0;
        }

        var rest = args.Skip(1).ToArray();
        return args[0].ToLowerInvariant() switch
        {
            "info" or "read" => PakInfo(rest),
            "list" => PakList(rest),
            "extract" or "unpack" => PakExtract(rest),
            "pack" => PakPack(rest),
            "verify" => PakVerify(rest),
            _ => Unknown($"pak {args[0]}"),
        };
    }

    private static int PakInfo(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing .pak path. Use: items pak-info <file.pak>");
            return 1;
        }

        var info = new PakToolService(configuredRepakPath: AppSettings.Load().RepakPath).ReadPak(args[0]);
        Console.WriteLine($"Pak: {info.Path}");
        Console.WriteLine($"  version={info.Version}  mountPoint={info.MountPoint}  files={info.FileCount}  bytes={info.SizeBytes}");
        return 0;
    }

    private static int PakList(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing .pak path. Use: items pak-list <file.pak>");
            return 1;
        }

        var entries = new PakToolService(configuredRepakPath: AppSettings.Load().RepakPath).ListPak(args[0]);
        foreach (var entry in entries)
        {
            Console.WriteLine(entry);
        }

        Console.WriteLine($"{entries.Count} file(s).");
        return 0;
    }

    private static int PakExtract(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing .pak path. Use: items pak-extract <file.pak> <outputDir>");
            return 1;
        }

        var pak = Path.GetFullPath(args[0]);
        var output = args.Length > 1
            ? Path.GetFullPath(args[1])
            : Path.Combine(Environment.CurrentDirectory, Path.GetFileNameWithoutExtension(pak) + "_extracted");
        var extracted = new PakToolService(configuredRepakPath: AppSettings.Load().RepakPath).ExtractPak(pak, output);
        Console.WriteLine($"Extracted {extracted.Count} file(s) to {output}");
        foreach (var file in extracted)
        {
            Console.WriteLine($"  {Path.GetRelativePath(output, file)}");
        }

        return 0;
    }

    private static int PakPack(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing staging folder. Use: items pak-pack <stagingDir> <output.pak>");
            return 1;
        }

        var staging = Path.GetFullPath(args[0]);
        var output = args.Length > 1
            ? Path.GetFullPath(args[1])
            : Path.Combine(Environment.CurrentDirectory, Path.GetFileName(staging.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) + ".pak");
        var result = new PakToolService(configuredRepakPath: AppSettings.Load().RepakPath).PackDirectory(staging, output);
        Console.WriteLine($"Pak packed: {result.PakPath} ({result.Entries.Count} entries)");
        foreach (var line in result.Verification)
        {
            Console.WriteLine($"  {line}");
        }

        return 0;
    }

    private static int PakVerify(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing .pak path. Use: items pak-verify <file.pak>");
            return 1;
        }

        var verification = new PakToolService(configuredRepakPath: AppSettings.Load().RepakPath).VerifyPak(args[0]);
        Console.WriteLine($"Pak verified: {verification.Path}");
        Console.WriteLine($"  version={verification.Version}  mountPoint={verification.MountPoint}  files={verification.FileCount}");
        foreach (var check in verification.Checks)
        {
            Console.WriteLine($"  {check}");
        }

        return 0;
    }

    private static int RetocDispatch(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Console.WriteLine("""
                items retoc <info|list|verify|to-legacy|to-zen> ...
                items retoc-info <file.utoc>
                items retoc-list <file.utoc>
                items retoc-verify <file.utoc>
                items retoc-to-legacy <inputPaksFolderOrUtoc> <outputDir> [--filter <x>] [--keep-shaders] [--version UE4_26]
                items retoc-to-zen <stagingDir> <output.utoc> [--version UE4_26]
                Needs retoc_cli on this PC (https://github.com/trumank/retoc/releases). No fake IoStore result is produced.
                """);
            return 0;
        }

        var rest = args.Skip(1).ToArray();
        return args[0].ToLowerInvariant() switch
        {
            "info" => RetocSimple("info", rest),
            "list" => RetocSimple("list", rest),
            "verify" => RetocSimple("verify", rest),
            "to-legacy" or "tolegacy" => RetocToLegacy(rest),
            "to-zen" or "tozen" => RetocToZen(rest),
            _ => Unknown($"retoc {args[0]}"),
        };
    }

    private static int RetocSimple(string action, string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"ERROR: missing .utoc path. Use: items retoc-{action} <file.utoc>");
            return 1;
        }

        var service = new RetocToolService(configuredRetocPath: AppSettings.Load().RetocPath);
        var result = action switch
        {
            "info" => service.Info(args[0]),
            "list" => service.List(args[0]),
            "verify" => service.Verify(args[0]),
            _ => throw new InvalidOperationException($"Unknown retoc action '{action}'."),
        };
        if (!string.IsNullOrWhiteSpace(result.StdOut))
        {
            Console.WriteLine(result.StdOut.TrimEnd());
        }

        if (!string.IsNullOrWhiteSpace(result.StdErr))
        {
            Console.Error.WriteLine(result.StdErr.TrimEnd());
        }

        Console.WriteLine($"retoc {action} exit {result.ExitCode} ({service.ExecutablePath})");
        return result.Success ? 0 : 2;
    }

    private static int RetocToLegacy(string[] args)
    {
        var positional = new List<string>();
        var filters = new List<string>();
        var includeShaders = false;
        var version = RetocToolService.DefaultVersion;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--filter" when index + 1 < args.Length:
                    filters.Add(args[++index]);
                    break;
                case "--keep-shaders":
                case "--shaders":
                    includeShaders = true;
                    break;
                case "--version" when index + 1 < args.Length:
                    version = args[++index];
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count < 2)
        {
            Console.Error.WriteLine("ERROR: use: items retoc-to-legacy <inputPaksFolderOrUtoc> <outputDir> [--filter <x>] [--keep-shaders]");
            return 1;
        }

        var service = new RetocToolService(configuredRetocPath: AppSettings.Load().RetocPath);
        var result = service.ToLegacy(positional[0], positional[1], version, filters, includeShaders);
        Console.WriteLine($"retoc to-legacy ({version}) exit {result.ExitCode}: {result.OutputFiles.Count} file(s) in {Path.GetFullPath(positional[1])}");
        foreach (var file in result.OutputFiles)
        {
            Console.WriteLine($"  {file}");
        }

        return 0;
    }

    private static int RetocToZen(string[] args)
    {
        var positional = new List<string>();
        var version = RetocToolService.DefaultVersion;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--version" when index + 1 < args.Length:
                    version = args[++index];
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count < 2)
        {
            Console.Error.WriteLine("ERROR: use: items retoc-to-zen <stagingDir> <output.utoc> [--version UE4_26]");
            return 1;
        }

        var service = new RetocToolService(configuredRetocPath: AppSettings.Load().RetocPath);
        var result = service.ToZen(positional[0], positional[1], version);
        Console.WriteLine($"retoc to-zen ({version}) exit {result.ExitCode}: {result.OutputFiles.Count} file(s)");
        foreach (var file in result.OutputFiles)
        {
            Console.WriteLine($"  {file}");
        }

        return 0;
    }

    private static async Task<int> ExportModel(string[] args)
    {
        var positional = new List<string>();
        string? itemId = null;
        string? outputDirectory = null;
        string? blenderPath = null;
        var scale = 1.0;
        var noTextures = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--item" or "--weapon" when index + 1 < args.Length:
                    itemId = args[++index];
                    break;
                case "--out" when index + 1 < args.Length:
                    outputDirectory = args[++index];
                    break;
                case "--blender" when index + 1 < args.Length:
                    blenderPath = args[++index];
                    break;
                case "--scale" when index + 1 < args.Length:
                    scale = double.Parse(args[++index], System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--no-textures":
                    noTextures = true;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing item .uasset, item folder or model path. Use: items export-model <source> [--item <id>] [--out <dir>] [--blender <path>]");
            return 1;
        }

        var source = Path.GetFullPath(positional[0]);
        if (!File.Exists(source) && !Directory.Exists(source))
        {
            Console.Error.WriteLine($"ERROR: source not found: {source}");
            return 2;
        }

        string? modelPath;
        WeaponRecord? item = null;
        var extension = Path.GetExtension(source).ToLowerInvariant();
        if (extension is ".obj" or ".fbx" or ".glb" or ".gltf")
        {
            modelPath = source;
        }
        else if (File.Exists(source) && extension == ".uasset")
        {
            item = WeaponAssetReader.ReadSingleForValidation(source);
            modelPath = item.ModelPath;
            if (modelPath is null && itemId is not null && !item.Id.Equals(itemId, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"ERROR: '{source}' is '{item.Id}', not '{itemId}'.");
                return 2;
            }
        }
        else
        {
            var scan = new WeaponAssetReader().Scan(source, new ItemScanOptions { ResolveNearbyDataTables = true });
            item = PickItem(scan, itemId, "items export-model");
            if (item is null)
            {
                return 2;
            }

            modelPath = item.ModelPath;
        }

        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
        {
            Console.Error.WriteLine(
                $"ERROR: no 3D model resolved for {(item is null ? Path.GetFileName(source) : item.Id)}. " +
                (item?.PreviewNote ?? "Export the mesh with FModel/Blender or place <stem>.obj/.fbx/.glb/.gltf next to the asset, or add <stem>.preview.json."));
            return 2;
        }

        var stem = item?.Id ?? Path.GetFileNameWithoutExtension(modelPath);
        var output = outputDirectory is null
            ? Path.Combine(Environment.CurrentDirectory, "artifacts", "phase5", "models", stem)
            : Path.GetFullPath(outputDirectory);
        var settings = AppSettings.Load();
        var blender = new StudioToolDetector().Detect(StudioToolKind.Blender, BuildToolOptions(settings));
        blenderPath ??= settings.BlenderPath;
        if (blenderPath is null && !blender.Found)
        {
            Console.Error.WriteLine($"ERROR: Blender was not found for FBX export. {blender.Message} Blender-free options: use the .obj/.glb model directly or pass --blender <blender.exe>.");
            return 2;
        }

        Console.WriteLine($"Model: {modelPath}");
        if (item is not null)
        {
            Console.WriteLine($"Item: {item.Id} ({item.ItemKindLabel}, {item.DisplayName})");
        }

        Console.WriteLine($"Output: {output}");
        var pipeline = new PrototypePipeline();
        var request = new PipelineRequest(modelPath, output, blenderPath ?? blender.ExecutablePath, scale, !noTextures);
        var progress = new InlineProgress<PipelineProgress>(value =>
            Console.WriteLine($"[{value.Step}/{value.TotalSteps}] {value.Stage}: {value.Message}"));
        var analysis = await pipeline.AnalyzeAsync(request, progress, CancellationToken.None);
        if (!analysis.Success)
        {
            foreach (var error in analysis.Errors)
            {
                Console.Error.WriteLine($"ERROR {error.Code}: {error.Message}");
            }

            return 2;
        }

        var report = await pipeline.ExportAsync(analysis, progress, CancellationToken.None);
        Console.WriteLine($"Status: {report.Status}");
        Console.WriteLine($"FBX: {report.Fbx?.FbxPath ?? "not created"}");
        Console.WriteLine($"Report: {report.ReportPath}");
        foreach (var warning in report.Warnings)
        {
            Console.WriteLine($"WARN {warning.Code}: {warning.Message}");
        }

        foreach (var error in report.Errors)
        {
            Console.Error.WriteLine($"ERROR {error.Code}: {error.Message}");
        }

        return report.Status is PipelineStatus.Success or PipelineStatus.CompletedWithWarnings ? 0 : 2;
    }

    private static int OpenUAssetGui(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing .uasset path. Use: items open-uassetgui <file.uasset>");
            return 1;
        }

        StudioToolLauncher.OpenInUAssetGui(args[0], BuildToolOptions(AppSettings.Load()));
        Console.WriteLine($"UAssetGUI opened with {Path.GetFullPath(args[0])}");
        return 0;
    }

    private static int OpenFModel(string[] args)
    {
        string? hint = null;
        if (args.Length > 0)
        {
            var full = Path.GetFullPath(args[0]);
            if (File.Exists(full))
            {
                full = Path.GetDirectoryName(full)!;
            }

            hint = Directory.Exists(Path.Combine(full, "Paks")) ? Path.Combine(full, "Paks") : full;
        }

        StudioToolLauncher.OpenInFModel(BuildToolOptions(AppSettings.Load()));
        Console.WriteLine(hint is null
            ? "FModel launched. Select your local Paks folder in FModel."
            : $"FModel launched. Select your local Paks folder in FModel (for example {hint}); FModel has no supported folder command-line argument. Then export the assets you need and open the exported folder in OFMT.");
        return 0;
    }

    private static StudioToolDetectionOptions BuildToolOptions(AppSettings settings)
    {
        var paths = new Dictionary<StudioToolKind, string>();
        void Add(StudioToolKind kind, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                paths[kind] = value!;
            }
        }

        Add(StudioToolKind.UAssetGui, settings.UAssetGuiPath);
        Add(StudioToolKind.FModel, settings.FModelPath);
        Add(StudioToolKind.Blender, settings.BlenderPath);
        Add(StudioToolKind.Retoc, settings.RetocPath);
        Add(StudioToolKind.Repak, settings.RepakPath);
        return new StudioToolDetectionOptions { ConfiguredPaths = paths };
    }

    private static int Descriptions(string[] args)
    {
        var positional = new List<string>();
        string? output = null;
        var install = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--install":
                    install = true;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count != 1)
        {
            Console.Error.WriteLine("ERROR: use: items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]");
            return 1;
        }

        var result = StudioDescriptionExtractor.Extract(positional[0]);
        Console.WriteLine($"Source: {result.SourcePath}");
        Console.WriteLine($"Assets scanned: {result.AssetsScanned}");
        Console.WriteLine($"Real asset fields: {result.Fields.Count}");
        Console.WriteLine($"Real item descriptions: {result.Items.Count}");
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"WARN: {warning}");
        }

        if (output is not null)
        {
            var written = StudioDescriptionExtractor.WriteCatalog(output, result);
            Console.WriteLine($"Catalog written: {written}");
        }

        if (install)
        {
            var installed = StudioDescriptionExtractor.Install(result, output);
            Console.WriteLine($"Installed for OFMT: {installed}");
            Console.WriteLine("Real asset descriptions now take precedence over the curated English fallback.");
        }

        if (output is null && !install)
        {
            foreach (var item in result.Items.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                Console.WriteLine($"  {item.Key}: {item.Value}");
            }

            Console.WriteLine("Use --out <descriptions.json> to write the catalog or --install to activate it in OFMT.");
        }

        return 0;
    }

    private static int CreateItemTable(string[] args)
    {
        var positional = new List<string>();
        string? output = null;
        string? name = null;
        string? rowStruct = null;
        string? row = null;
        string? linkOut = null;
        var prefill = true;
        var link = true;
        var split = true;
        var overwrite = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--name" when index + 1 < args.Length:
                    name = args[++index];
                    break;
                case "--row-struct" when index + 1 < args.Length:
                    rowStruct = args[++index];
                    break;
                case "--row" when index + 1 < args.Length:
                    row = args[++index];
                    break;
                case "--link-out" when index + 1 < args.Length:
                    linkOut = args[++index];
                    break;
                case "--no-schema":
                    prefill = false;
                    break;
                case "--no-link":
                    link = false;
                    break;
                case "--single":
                    split = false;
                    break;
                case "--split":
                    split = true;
                    break;
                case "--overwrite":
                    overwrite = true;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count != 1 || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: use: items create-table <item.uasset> --out <table.uasset> [--name <Table>] [--row-struct <Struct>] [--row <rowName>] [--no-schema] [--no-link] [--link-out <itemCopy.uasset>] [--single|--split] [--overwrite]");
            return 1;
        }

        var item = WeaponAssetReader.ReadSingleForValidation(Path.GetFullPath(positional[0]));
        var result = ItemDataTableService.CreateForItem(
            item,
            output,
            name,
            rowStruct,
            row,
            prefill,
            link,
            linkOut,
            split,
            overwrite);
        Console.WriteLine(result.Message);
        Console.WriteLine($"Table: {result.Table.OutputAssetPath} ({result.ColumnCount} schema column(s), struct {result.RowStruct}, row {result.RowName})");
        foreach (var file in result.Table.OutputFiles)
        {
            Console.WriteLine($"  output={file}");
        }

        if (result.Link is not null)
        {
            Console.WriteLine($"Linked item copy: {result.Link.OutputPath} (handle {result.Link.HandleName}, package {result.Link.PackagePath})");
            foreach (var line in result.Link.Verification)
            {
                Console.WriteLine($"  {line}");
            }
        }

        return 0;
    }

    private static int LinkItemTable(string[] args)
    {
        var positional = new List<string>();
        string? output = null;
        string? handle = null;
        string? package = null;
        var forceNew = false;
        var split = true;
        var overwrite = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--handle" when index + 1 < args.Length:
                    handle = args[++index];
                    break;
                case "--package" when index + 1 < args.Length:
                    package = args[++index];
                    break;
                case "--new-handle":
                    forceNew = true;
                    break;
                case "--single":
                    split = false;
                    break;
                case "--split":
                    split = true;
                    break;
                case "--overwrite":
                    overwrite = true;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count != 3 || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: use: items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset> [--handle <name>] [--package <folderOrPackage>] [--new-handle] [--single|--split] [--overwrite]");
            return 1;
        }

        var result = ItemDataTableService.LinkItemToTable(
            positional[0],
            positional[1],
            positional[2],
            output,
            handle,
            package,
            forceNew,
            split,
            overwrite);
        Console.WriteLine(result.Message);
        Console.WriteLine($"Linked item copy: {result.OutputPath}");
        foreach (var line in result.Verification)
        {
            Console.WriteLine($"  {line}");
        }

        return 0;
    }

    private static int Custom(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            Console.WriteLine("""
                items custom build <manifest.json> --out <dir> [--base-registry <AssetRegistry.bin>] [--no-registry]
                                    [--mappings <file.usmap>] [--overwrite] [--json <file>]
                    Validate user-provided templates (CID/EID/HID/HS/CP, Montage, SoundCue), stage them
                    under FortniteGame/Content with patched object/name references, write
                    custom-items.manifest.json and create or update AssetRegistry.bin.
                    OFMT ships no Fortnite game assets; see docs/CUSTOM_ITEMS.md.

                items custom registry <contentRootFolder> --out <AssetRegistry.bin> [--base <registry.bin>]
                                       [--mappings <file.usmap>] [--overwrite] [--json <file>]
                    Scan .uasset files under a content root (or FortniteGame/Content) and write or update
                    an AssetRegistry.bin for all packages.
                """);
            return 0;
        }

        var rest = args.Skip(1).ToArray();
        return args[0].ToLowerInvariant() switch
        {
            "build" or "pack" => CustomBuild(rest),
            "registry" or "registry-build" or "index" => CustomRegistry(rest),
            _ => Unknown($"custom {args[0]}"),
        };
    }

    private static int CustomBuild(string[] args)
    {
        var positional = new List<string>();
        string? output = null;
        string? baseRegistry = null;
        string? mappings = null;
        string? jsonPath = null;
        var writeRegistry = true;
        var overwrite = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--base-registry" or "--base" when index + 1 < args.Length:
                    baseRegistry = args[++index];
                    break;
                case "--mappings" or "--usmap" when index + 1 < args.Length:
                    mappings = args[++index];
                    break;
                case "--json" when index + 1 < args.Length:
                    jsonPath = args[++index];
                    break;
                case "--no-registry":
                    writeRegistry = false;
                    break;
                case "--overwrite":
                    overwrite = true;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count != 1 || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: use: items custom build <manifest.json> --out <dir> [--base-registry <AssetRegistry.bin>] [--no-registry] [--mappings <file.usmap>] [--overwrite] [--json <file>]");
            return 1;
        }

        var result = CustomItemPackService.Build(
            positional[0],
            output,
            baseRegistry,
            overwrite,
            writeRegistry,
            mappings);
        Console.WriteLine($"Custom item pack: {result.Assets.Count} asset(s) -> {result.OutputDirectory}");
        Console.WriteLine($"Content: {result.ContentDirectory}");
        foreach (var asset in result.Assets)
        {
            Console.WriteLine($"  [{asset.Role}] {asset.AssetName}  ({asset.ClassName})");
            Console.WriteLine($"      package: {asset.PackageName}");
            Console.WriteLine($"      object:  {asset.ObjectPath}");
            foreach (var file in asset.OutputFiles)
            {
                Console.WriteLine($"      file:    {file}");
            }

            if (asset.DependsOn.Count > 0)
            {
                Console.WriteLine($"      depends: {string.Join(", ", asset.DependsOn)}");
            }
        }

        if (result.RegistryPath is not null)
        {
            Console.WriteLine($"AssetRegistry: {result.RegistryPath} ({result.RegistryEntryCount} entries, {result.RegistryAddedCount} added, {result.RegistryUpdatedCount} updated)");
        }
        else
        {
            Console.WriteLine("AssetRegistry: skipped (--no-registry)");
        }

        Console.WriteLine($"Manifest: {result.ManifestPath}");
        foreach (var line in result.Verification)
        {
            Console.WriteLine($"  {line}");
        }

        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"WARN: {warning}");
        }

        if (jsonPath is not null)
        {
            WriteJson(jsonPath, new
            {
                outputDirectory = result.OutputDirectory,
                contentDirectory = result.ContentDirectory,
                manifestPath = result.ManifestPath,
                registryPath = result.RegistryPath,
                registryEntryCount = result.RegistryEntryCount,
                registryAddedCount = result.RegistryAddedCount,
                registryUpdatedCount = result.RegistryUpdatedCount,
                assets = result.Assets,
                verification = result.Verification,
                warnings = result.Warnings,
            });
        }

        return 0;
    }

    private static int CustomRegistry(string[] args)
    {
        var positional = new List<string>();
        string? output = null;
        string? baseRegistry = null;
        string? mappings = null;
        string? jsonPath = null;
        var overwrite = false;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--out" when index + 1 < args.Length:
                    output = args[++index];
                    break;
                case "--base" or "--base-registry" when index + 1 < args.Length:
                    baseRegistry = args[++index];
                    break;
                case "--mappings" or "--usmap" when index + 1 < args.Length:
                    mappings = args[++index];
                    break;
                case "--json" when index + 1 < args.Length:
                    jsonPath = args[++index];
                    break;
                case "--overwrite":
                    overwrite = true;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count != 1 || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: use: items custom registry <contentRootFolder> --out <AssetRegistry.bin> [--base <registry.bin>] [--mappings <file.usmap>] [--overwrite] [--json <file>]");
            return 1;
        }

        var result = CustomItemPackService.BuildRegistryFromFolder(
            positional[0],
            output,
            baseRegistry,
            overwrite,
            mappings);
        Console.WriteLine($"AssetRegistry: {result.OutputPath} ({result.TotalEntries} entries, {result.AddedEntries} added, {result.UpdatedEntries} updated from {result.ScannedAssetCount} .uasset file(s))");
        Console.WriteLine($"Content root: {result.ContentRoot}");
        foreach (var line in result.Verification)
        {
            Console.WriteLine($"  {line}");
        }

        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"WARN: {warning}");
        }

        if (jsonPath is not null)
        {
            WriteJson(jsonPath, new
            {
                contentRoot = result.ContentRoot,
                outputPath = result.OutputPath,
                scannedAssetCount = result.ScannedAssetCount,
                addedEntries = result.AddedEntries,
                updatedEntries = result.UpdatedEntries,
                totalEntries = result.TotalEntries,
                warnings = result.Warnings,
                verification = result.Verification,
            });
        }

        return 0;
    }

    private static async Task<int> Cook(string[] args)
    {
        var positional = new List<string>();
        string? project = null;
        string? editor = null;
        string? staging = null;
        string? name = null;
        string? containerText = null;
        string? paks = null;
        string? jsonPath = null;
        string? platform = null;
        var timeoutMinutes = 60.0;
        var deploy = false;
        var dryRun = false;
        var iterate = true;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--project" when index + 1 < args.Length:
                    project = args[++index];
                    break;
                case "--editor" when index + 1 < args.Length:
                    editor = args[++index];
                    break;
                case "--staging" when index + 1 < args.Length:
                    staging = args[++index];
                    break;
                case "--name" when index + 1 < args.Length:
                    name = args[++index];
                    break;
                case "--container" when index + 1 < args.Length:
                    containerText = args[++index];
                    break;
                case "--paks" when index + 1 < args.Length:
                    paks = args[++index];
                    break;
                case "--json" when index + 1 < args.Length:
                    jsonPath = args[++index];
                    break;
                case "--platform" when index + 1 < args.Length:
                    platform = args[++index];
                    break;
                case "--timeout" when index + 1 < args.Length:
                    if (!double.TryParse(args[++index], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out timeoutMinutes) || timeoutMinutes <= 0)
                    {
                        Console.Error.WriteLine("ERROR: --timeout needs a positive number of minutes.");
                        return 1;
                    }

                    break;
                case "--deploy":
                    deploy = true;
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--no-iterate":
                    iterate = false;
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count != 0)
        {
            Console.Error.WriteLine("ERROR: use: items cook [--project <file.uproject>] [--editor <UnrealEditor-Cmd.exe>] [--staging <dir>] [--name <modName>] [--container classic|iostore] [--paks <folder>] [--deploy] [--timeout <minutes>] [--json <file>] [--dry-run]");
            return 1;
        }

        var settings = AppSettings.Load();
        project ??= settings.UnrealProjectPath;
        editor ??= settings.UnrealEditorPath;
        staging ??= settings.CookStagingRoot;
        paks ??= settings.PaksFolder;
        var container = (containerText ?? "classic").Trim().ToLowerInvariant() switch
        {
            "classic" or "pak" => WeaponContainerOutput.ClassicPak,
            "iostore" or "zen" or "utoc" => WeaponContainerOutput.IoStore,
            _ => (WeaponContainerOutput?)null,
        };
        if (container is null)
        {
            Console.Error.WriteLine("ERROR: --container must be 'classic' or 'iostore'.");
            return 1;
        }

        if (deploy && string.IsNullOrWhiteSpace(paks))
        {
            Console.Error.WriteLine("ERROR: --deploy needs a Paks folder. Set PAKS FOLDER in Settings → PATHS & TOOLS or pass --paks <folder>.");
            return 1;
        }

        var request = new UnrealCookRequest
        {
            EditorPath = editor,
            ProjectPath = project,
            StagingRoot = staging,
            ModName = string.IsNullOrWhiteSpace(name) ? "OfmtCook" : name!,
            ContainerOutput = container.Value,
            PaksFolder = deploy ? paks : null,
            TargetPlatform = string.IsNullOrWhiteSpace(platform) ? UnrealCookService.DefaultTargetPlatform : platform!,
            Iterate = iterate,
            Timeout = TimeSpan.FromMinutes(timeoutMinutes),
            RepakPath = settings.RepakPath,
            RetocPath = settings.RetocPath,
        };

        if (dryRun)
        {
            var resolvedEditor = UnrealCookService.ResolveEditorExecutable(request.EditorPath);
            if (resolvedEditor is null)
            {
                Console.Error.WriteLine("ERROR: Unreal Editor executable (UnrealEditor-Cmd.exe) was not found. Set UNREAL EDITOR in Settings → PATHS & TOOLS or pass --editor <UnrealEditor-Cmd.exe>.");
                return 1;
            }

            if (string.IsNullOrWhiteSpace(project) || !File.Exists(project.Trim().Trim('"')))
            {
                Console.Error.WriteLine("ERROR: Unreal project (.uproject) was not found. Set UNREAL PROJECT in Settings → PATHS & TOOLS or pass --project <file.uproject>.");
                return 1;
            }

            var projectFull = Path.GetFullPath(project.Trim().Trim('"'));
            var cookArgs = UnrealCookService.BuildCookArguments(projectFull, request.TargetPlatform, request.Iterate);
            Console.WriteLine("Dry run: no Unreal process was started.");
            Console.WriteLine($"Editor: {resolvedEditor}");
            Console.WriteLine($"Project: {projectFull}");
            Console.WriteLine($"Command: {UnrealCookService.FormatCommandLine(resolvedEditor, cookArgs)}");
            return 0;
        }

        try
        {
            var progress = new InlineProgress<UnrealCookProgress>(value =>
            {
                if (value.LogLine is null)
                {
                    Console.WriteLine($"[{value.Stage} {value.Percent:0}%] {value.Message}");
                }
            });
            var result = await new UnrealCookService().CookAsync(request, progress, CancellationToken.None);
            Console.WriteLine();
            Console.WriteLine($"Cook OK: {result.CommandLine}");
            Console.WriteLine($"Cooked content: {result.CookedContentPath}");
            Console.WriteLine($"Log: {result.LogPath}");
            Console.WriteLine($"Package: {result.Package.PrimaryOutputPath}");
            if (result.Deployment is not null)
            {
                Console.WriteLine($"Deployed: {string.Join(", ", result.Deployment.DeployedFiles.Select(Path.GetFileName))} -> {result.Deployment.PaksFolder}");
            }

            foreach (var line in result.Verification)
            {
                Console.WriteLine($"  {line}");
            }

            foreach (var warning in result.Warnings)
            {
                Console.WriteLine($"WARN: {warning}");
            }

            if (jsonPath is not null)
            {
                WriteJson(jsonPath, new
                {
                    editor = result.EditorPath,
                    project = result.ProjectPath,
                    cookedContent = result.CookedContentPath,
                    stagingDirectory = result.StagingDirectory,
                    outputDirectory = result.OutputDirectory,
                    logPath = result.LogPath,
                    commandLine = result.CommandLine,
                    exitCode = result.ExitCode,
                    durationSeconds = Math.Round(result.Duration.TotalSeconds, 2),
                    package = new
                    {
                        result.Package.ModName,
                        result.Package.PakBaseName,
                        result.Package.PakPath,
                        result.Package.UtocPath,
                        result.Package.UcasPath,
                        result.Package.OutputFiles,
                        result.Package.ManifestPath,
                    },
                    deployment = result.Deployment is null
                        ? null
                        : new { result.Deployment.PaksFolder, result.Deployment.DeployedFiles, result.Deployment.Verification },
                    verification = result.Verification,
                    warnings = result.Warnings,
                });
            }

            return 0;
        }
        catch (UnrealCookException exception)
        {
            Console.Error.WriteLine($"ERROR: {exception.Message}");
            if (!string.IsNullOrWhiteSpace(exception.LogPath))
            {
                Console.Error.WriteLine($"LOG: {exception.LogPath}");
            }

            return 1;
        }
    }

    private static string? ReadOption(string[] values, string name)
    {
        var index = Array.FindIndex(values, value => string.Equals(value, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < values.Length ? values[index + 1] : null;
    }

    private static void WriteJson<T>(string path, T payload)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, JsonSerializer.Serialize(payload, JsonOptions), new UTF8Encoding(false));
        Console.WriteLine($"JSON written: {fullPath}");
    }

    private static bool IsHelp(string value) => value is "-h" or "--help" or "/?" or "help";

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"Unknown items command: {command}");
        PrintHelp();
        return 1;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            OFMT Phase 5 item studio CLI (local files only; no game files are downloaded)

            items tools [--json <file>]
                Detect UAssetGUI, FModel, repak, retoc and Blender on this PC; print download hints when missing.

            items inspect <path>
                Inspect a build/Paks/export folder (loose .uasset, classic .pak, IoStore .utoc/.ucas) and tool status.

            items scan <fileOrFolder> [--focus gameplay|cosmetic|all] [--kind <kind>] [--search <text>]
                       [--rarity <text>] [--only-supported] [--with-model] [--with-linked-data]
                       [--detail <id>] [--cache <dir>] [--no-cache] [--refresh] [--json <file>]
                       [--mappings <file.usmap>]
                Read all item kinds in parallel with progress. Focus (default all): weapons and gameplay
                items = weapons, ammo, consumables, traps, utility and generic ItemDefinitions (full
                workflow); cosmetics = pickaxes, gliders, back bling, dances, emotes, characters/skins
                (readable, not expanded). Unsupported items stay clearly marked and read-only.
                Resolves preview OBJ/FBX/GLB/glTF and PNG icons and caches by file timestamps.

            items properties <file.uasset> [--json <file>] [--mappings <file.usmap>] [--engine 4.26|...]
                Print the full readable property tree (structs, arrays, maps, enums, text, references).

            items export-json <file.uasset> [--out <file.json>] [--mappings <file.usmap>] [--engine 4.26|...]
                Export the complete asset via UAssetAPI JSON (split/single .uasset/.uexp/Zen input).

            items import-json <file.json> [--out <file.uasset>] [--single] [--overwrite]
                Import edited UAssetAPI JSON back to .uasset (+ .uexp in split mode) and verify it.
                Existing output files are refused unless --overwrite is given explicitly.

            items viewport <fileOrFolder> [--item <id>] [--json <file>]
                Build the viewport payload for an item: in-game style card (name, rarity colour,
                icon, ammo type, description, stats) plus model and honest no-model hint.

            items fmodel-import <item.uasset|folder> <fmodel.json> [--item <id>]
                                [--mappings <file.usmap>] [--json <file>]
                Import an FModel item JSON (stats only): read DataList / WeaponStatHandle /
                Properties, load the linked stat row from the local DataTable and report the
                editable stat values and resolved model/icon.

            items build <fileOrFolder> [--item <id>] [--item-json <file.json>]
                        [--set <[Role.]Property=Value> ...]
                        [--replace-item <idOrFile> | --replace-custom <file.uasset>]
                        [--edited-wid <file.uasset>] [--edited-table <file.uasset>]
                        [--name <modName>] [--out <workspaceDir>] [--container classic|iostore]
                        [--build-folder <path>] [--paks <PaksFolder>]
                Same diff/build/verify/deploy pipeline for every supported item kind. --item-json imports
                your edited JSON, validates it, stages it under the target name and builds/deploys.

            items export-model <file.uasset|folder|model> [--item <id>] [--out <dir>]
                               [--blender <path>] [--scale <value>] [--no-textures]
                Export the resolved item model to FBX through the existing Blender pipeline
                (place OBJ/FBX/GLB/glTF next to the asset or use <stem>.preview.json).

            items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]
                Read real assets and extract item description texts (Description / ShortDescription)
                and field names. --out writes descriptions.json; --install activates it in OFMT
                so real asset texts take precedence over the curated English fallback.

            items create-table <item.uasset> --out <table.uasset> [--name <Table>] [--row-struct <Struct>]
                              [--row <rowName>] [--no-schema] [--no-link] [--link-out <itemCopy.uasset>]
                              [--single|--split] [--overwrite]
                Create a new DataTable for the selected item with the standard schema prefilled
                (FortRangedWeaponStats for weapons, FortItemRow otherwise), then link the item to the
                new row and save a linked item copy. New tables are plain .uasset/.uexp files under
                /Game/Athena/Items/<Table>; no cooking or pak is needed.

            items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset>
                             [--handle <name>] [--package <folderOrPackage>] [--new-handle]
                             [--single|--split] [--overwrite]
                Link an existing item to a row of an existing DataTable and save a verified copy.
                The original item file is never overwritten.

            items custom build <manifest.json> --out <dir> [--base-registry <AssetRegistry.bin>] [--no-registry]
                                [--mappings <file.usmap>] [--overwrite] [--json <file>]
                Validate user-provided templates (CID/EID/HID/HS/CP, Montage, SoundCue), stage them
                under FortniteGame/Content with patched object/name references, write
                custom-items.manifest.json and create or update AssetRegistry.bin. OFMT ships no
                game assets; see docs/CUSTOM_ITEMS.md for the manifest format and what to prepare.

            items custom registry <contentRootFolder> --out <AssetRegistry.bin> [--base <registry.bin>]
                                   [--mappings <file.usmap>] [--overwrite] [--json <file>]
                Scan .uasset files under a content root (or FortniteGame/Content) and write or update
                an AssetRegistry.bin for all packages.

            items cook [--project <file.uproject>] [--editor <UnrealEditor-Cmd.exe>] [--staging <dir>]
                       [--name <modName>] [--container classic|iostore] [--paks <folder>] [--deploy]
                       [--timeout <minutes>] [--json <file>] [--dry-run]
                Cook the Unreal project with UnrealEditor-Cmd.exe (same cook commandlet arguments as
                UFMT: -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow
                -Silent), stream progress to the console and a log file, stage the cooked Content under
                FortniteGame/Content, pack it and optionally deploy it to the Paks folder. Paths default
                to the global settings.json; missing paths fail with a clear hint where to set them.
                --dry-run prints the exact command line without starting Unreal.

            items pak-info <file.pak>       Read classic pak header/index.
            items pak-list <file.pak>       List pak entries.
            items pak-extract <file.pak> <outDir>
            items pak-pack <stagingDir> <out.pak>
            items pak-verify <file.pak>     Built-in full read + repak cross-check when repak is installed.

            items retoc-info|list|verify <file.utoc>
            items retoc-to-legacy <inputPaksFolderOrUtoc> <outDir> [--filter <x>] [--keep-shaders] [--version UE4_26]
            items retoc-to-zen <stagingDir> <out.utoc> [--version UE4_26]
                IoStore (UE4_26) operations through the local retoc executable; fails with a download hint if missing.

            items open-uassetgui <file.uasset>
                Open an asset in the local UAssetGUI installation (clear hint if it is not installed).

            items fmodel [path]
                Open the local FModel installation on a build/Paks folder; OFMT's own reader works without it.

            Legacy weapons commands remain available: weapons inspect|scan|build.
            """);
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;

        public InlineProgress(Action<T> handler) => _handler = handler;

        public void Report(T value) => _handler(value);
    }
}
