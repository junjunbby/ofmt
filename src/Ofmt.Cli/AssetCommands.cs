using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofmt.Infrastructure.Settings;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.Cli;

/// <summary>
/// Generic UAsset workbench CLI (UAssetGUI counterpart): inspect header/name map/imports/exports,
/// print and filter the recursive property tree, edit values, add/duplicate/delete entries,
/// export/import UAssetAPI JSON and save verified split/single binary copies (never the source).
/// </summary>
public static class AssetCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly HashSet<string> ValueOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "out", "engine", "mappings", "json", "filter", "export", "value", "struct-type",         "key",
        "key-type", "value-type", "key-struct-type", "value-struct-type", "copy-from", "row-struct-type",
        "handle", "package", "name", "row-struct", "first-row", "map-overrides", "clipboard", "clipboard-out",
        "new-name",
    };

    private static readonly HashSet<string> FlagOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "overwrite", "single", "split", "compact", "names", "imports", "exports", "rows", "new-handle",
        "in-place", "hide-readonly", "no-schema", "add-columns", "create-rows", "recursive", "no-recursive",
        "changed-only",
    };

    public static int Run(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch (Exception exception) when (exception is IOException or System.Security.SecurityException or PlatformNotSupportedException)
        {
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
                "help" => Help(rest),
                "header" or "info" => Header(rest),
                "tree" or "properties" => Tree(rest),
                "set" => Set(rest),
                "add-property" => AddProperty(rest),
                "add-field" => AddField(rest),
                "add-element" => AddElement(rest),
                "add-map-entry" => AddMapEntry(rest),
                "add-row" => AddRow(rest),
                "add-column" => AddColumn(rest),
                "create-table" => CreateTable(rest),
                "link-table" => LinkTable(rest),
                "duplicate" or "copy" => Duplicate(rest),
                "delete" or "remove" => Delete(rest),
                "export-json" => ExportJson(rest),
                "import-json" => ImportJson(rest),
                "export-csv" => ExportDataTableCsv(rest),
                "import-csv" => ImportDataTableCsv(rest),
                "export-table-json" => ExportDataTableJson(rest),
                "import-table-json" => ImportDataTableJson(rest),
                "validate-table" => ValidateDataTable(rest),
                "rename-column" => RenameColumn(rest),
                "delete-column" => DeleteColumn(rest),
                "rename-row" => RenameRow(rest),
                "duplicate-row" => DuplicateRow(rest),
                "diff" => Diff(rest),
                "replace-references-folder" => ReplaceReferencesFolder(rest),
                "usmap-compare" => UsmapCompare(rest),
                "usmap-check" => UsmapCheck(rest),
                "replace-references" or "replace-all" => ReplaceReferences(rest),
                "copy-node" => CopyNode(rest),
                "paste-node" => PasteNode(rest),
                "patch-usmap" => PatchUsmap(rest),
                "usmap-info" => UsmapInfo(rest),
                "types" => Types(),
                "engines" or "versions" => Engines(),
                _ => Unknown(args[0]),
            };
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"ERROR: {exception.Message}");
            return 2;
        }
    }

    private static int Help(string[] args)
    {
        PrintHelp();
        return 0;
    }

    private static int Types()
    {
        Console.WriteLine("Addable property kinds (asset add-property / add-field / add-element / add-column):");
        Console.WriteLine("  " + string.Join(", ", UAssetWorkbench.AddPropertyKinds));
        foreach (var kind in UAssetWorkbench.AddPropertyKinds)
        {
            var note = StudioDescriptions.TypeDescription(kind);
            if (!string.IsNullOrWhiteSpace(note))
            {
                Console.WriteLine($"  {kind,-12} {note}");
            }
        }
        Console.WriteLine();
        Console.WriteLine("Type hints:");
        Console.WriteLine("  Enum                needs --struct-type <EnumName>; --value defaults to None");
        Console.WriteLine("  Struct              needs --struct-type <StructName>; add fields with asset add-field");
        Console.WriteLine("  Array / Set         --struct-type is the element type (IntProperty, FloatProperty, StructProperty, ...)");
        Console.WriteLine("  Map                 --struct-type KeyType:ValueType (for example NameProperty:IntProperty)");
        Console.WriteLine("  Text                Base text (source string), editable as plain text");
        Console.WriteLine("  Object              package index: 0 null, positive export, negative import (-1 = first import)");
        Console.WriteLine("  SoftObject          /Game/Path/Asset.Asset[:SubObject]; uses legacy single-field form on UE4/UE5.0");
        Console.WriteLine("  SoftObjectPath      /Game/Path/Asset.Asset[:SubObject] or None (soft object / soft class path)");
        Console.WriteLine("  RawStruct           needs --struct-type <StructName>; --value is hex bytes (for example 01 02 FF)");
        Console.WriteLine("  Delegate            --value \"Object=<packageIndex>; Delegate=<FunctionName>\"");
        Console.WriteLine("  MulticastDelegate   --value \"Object=-1; Delegate=A | Object=0; Delegate=B\" (empty = no entries)");
        Console.WriteLine("  FieldPath           --value \"Owner=<packageIndex>; InnerField:OuterField\"");
        Console.WriteLine();
        Console.WriteLine("Read-only in OFMT (kept unchanged on save; use UAssetGUI or JSON):");
        Console.WriteLine("  Format/transform Text histories (SourceFmt, Arguments/ArgumentsData, FormatOptions),");
        Console.WriteLine("  Unknown/Raw export payloads and raw property types without a structured editor.");
        return 0;
    }

    private static int Engines()
    {
        Console.WriteLine("Engine version choices for --engine:");
        foreach (var option in UAssetEngineVersions.Options)
        {
            Console.WriteLine($"  {option.Label,-8} {option.EnumName}");
        }

        Console.WriteLine("Dotted values such as 4.26 or 5.1 and raw EngineVersion numbers are accepted too.");
        return 0;
    }

    private static int Header(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing .uasset/.uexp path. Use: asset header <file> [--engine 4.26] [--mappings <file.usmap>] [--json <file>]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var header = workbench.ReadHeaderFields();
        var names = workbench.ReadNameMap();
        var imports = workbench.ReadImports();
        var exports = workbench.ReadExports();

        Console.WriteLine($"Asset: {workbench.SourceAssetPath}");
        if (workbench.IsZenIoStore)
        {
            Console.WriteLine($"  {workbench.ContainerFormat}");
        }
        Console.WriteLine($"  layout={(workbench.HasSeparateUexp ? "split (.uasset + .uexp)" : workbench.IsZenIoStore ? "single Zen-IoStore .uasset" : "single or header-only .uasset")}  uexp={(workbench.HasSeparateUexp ? workbench.UexpBytes.ToString(CultureInfo.InvariantCulture) + " bytes" : "none")}");
        Console.WriteLine();
        foreach (var group in header.GroupBy(field => field.Group))
        {
            Console.WriteLine($"[{group.Key}]");
            foreach (var field in group)
            {
                Console.WriteLine($"  {field.Label,-28} {field.Value}");
            }
        }

        if (parsed.Flags.Contains("names"))
        {
            Console.WriteLine();
            Console.WriteLine($"[Name map · {names.Count}]");
            foreach (var entry in names)
            {
                Console.WriteLine($"  [{entry.Index,4}] {entry.Value}");
            }
        }

        if (parsed.Flags.Contains("imports"))
        {
            Console.WriteLine();
            Console.WriteLine($"[Imports · {imports.Count}]");
            for (var i = 0; i < imports.Count; i++)
            {
                Console.WriteLine($"  [{i,3}] (-{i + 1}) {imports[i].Summary}");
            }
        }

        if (parsed.Flags.Contains("exports") || parsed.Flags.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine($"[Exports · {exports.Count}]");
            foreach (var export in exports)
            {
                Console.WriteLine($"  [{export.Index,3}] (+{export.Index + 1}) {export.Summary}  · {export.Kind} · size {export.SerialSize} @ {export.SerialOffset}");
            }
        }

        var jsonPath = Get(parsed.Options, "json");
        if (jsonPath is not null)
        {
            WriteJson(jsonPath, new
            {
                source = workbench.SourceAssetPath,
                split = workbench.HasSeparateUexp,
                requestedEngine = UAssetEngineVersions.Label(workbench.RequestedEngineVersion),
                detectedEngine = UAssetEngineVersions.Label(workbench.DetectedEngineVersion),
                header = header.Select(field => new { group = field.Group, label = field.Label, value = field.Value, isNumeric = field.IsNumeric }),
                nameMap = names.Select(entry => new { index = entry.Index, value = entry.Value }),
                imports = imports.Select(entry => new { index = entry.Index, packageIndex = -(entry.Index + 1), className = entry.ClassName, objectName = entry.ObjectName, outer = entry.Outer, packageName = entry.PackageName, summary = entry.Summary }),
                exports = exports.Select(entry => new { index = entry.Index, packageIndex = entry.Index + 1, objectName = entry.ObjectName, className = entry.ClassName, kind = entry.Kind, outer = entry.Outer, serialSize = entry.SerialSize, serialOffset = entry.SerialOffset, propertyCount = entry.PropertyCount, trailingDataBytes = entry.TrailingDataBytes, summary = entry.Summary }),
            });
        }

        return 0;
    }

    private static int Tree(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing .uasset/.uexp path. Use: asset tree <file> [--export <index>] [--filter <text>] [--json <file>]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        if (workbench.IsZenIoStore)
        {
            Console.WriteLine(workbench.ContainerFormat);
        }
        var filter = Get(parsed.Options, "filter");
        var exportOption = Get(parsed.Options, "export");
        var exports = workbench.ReadExports();
        var selected = new List<int>();
        if (exportOption is not null)
        {
            if (!int.TryParse(exportOption, NumberStyles.Integer, CultureInfo.InvariantCulture, out var exportIndex) || exportIndex < 0 || exportIndex >= exports.Count)
            {
                throw new InvalidOperationException($"--export '{exportOption}' is not a valid export index (0..{exports.Count - 1}).");
            }

            selected.Add(exportIndex);
        }
        else
        {
            selected.AddRange(exports.Select(export => export.Index));
        }

        var payload = new List<object>();
        foreach (var exportIndex in selected)
        {
            var export = exports[exportIndex];
            var nodes = workbench.BuildExportTree(exportIndex, filter, parsed.Flags.Contains("hide-readonly"));
            Console.WriteLine($"Export [{exportIndex}] (+{exportIndex + 1}) {export.ObjectName} · {export.Kind} · {export.ClassName}");
            Console.WriteLine($"  {export.Summary}");
            if (nodes.Count == 0)
            {
                Console.WriteLine(filter is null ? "  (no editable property rows)" : $"  (no rows match '{filter}')");
            }
            else
            {
                PrintNodes(nodes, 1, null, workbench);
            }

            payload.Add(new { export = exportIndex, objectName = export.ObjectName, className = export.ClassName, kind = export.Kind, nodes = ToJsonNodes(nodes) });
        }

        var jsonPath = Get(parsed.Options, "json");
        if (jsonPath is not null)
        {
            WriteJson(jsonPath, new { source = workbench.SourceAssetPath, filter, exports = payload });
        }

        return 0;
    }

    private static void PrintNodes(IReadOnlyList<UAssetTreeNode> nodes, int depth, string? label, UAssetWorkbench workbench)
    {
        foreach (var node in nodes)
        {
            var indent = new string(' ', depth * 2);
            Console.WriteLine($"{indent}{(label is null ? string.Empty : label)}{node.Name} [{node.Type}] = {node.Value}");
            var details = new List<string>();
            if (node.Editable)
            {
                details.Add("editable");
            }

            if (node.IsNumeric)
            {
                details.Add("number");
            }

            if (!string.IsNullOrEmpty(node.AddKind))
            {
                details.Add("add:" + node.AddKind);
            }

            if (node.CanDelete)
            {
                details.Add("delete");
            }

            if (node.CanDuplicate)
            {
                details.Add("duplicate");
            }

            Console.WriteLine($"{indent}  path={node.Path}{(details.Count > 0 ? "  [" + string.Join(", ", details) + "]" : string.Empty)}");
            if (node.Children.Count > 0)
            {
                PrintNodes(node.Children, depth + 1, null, workbench);
            }
        }
    }

    private static object ToJsonNodes(IReadOnlyList<UAssetTreeNode> nodes) =>
        nodes.Select(node => new
        {
            path = node.Path,
            name = node.Name,
            type = node.Type,
            value = node.Value,
            rawValue = node.RawValue,
            valueKind = node.ValueKind,
            editable = node.Editable,
            isNumeric = node.IsNumeric,
            addKind = node.AddKind,
            canDelete = node.CanDelete,
            canDuplicate = node.CanDuplicate,
            hint = node.Hint,
            children = ToJsonNodes(node.Children),
        }).ToList();

    private static int Set(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 4)
        {
            Console.Error.WriteLine("ERROR: use: asset set <file> <exportIndex> <path> <value> --out <copy.uasset> [--single|--split] [--overwrite] [--engine 4.26] [--mappings <file.usmap>]");
            return 1;
        }

        var exportIndex = ParseExportIndex(parsed.Positional[1]);
        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.SetValue(exportIndex, parsed.Positional[2], parsed.Positional[3]);
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int AddProperty(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 4)
        {
            Console.Error.WriteLine("ERROR: use: asset add-property <file> <exportIndex> <name> <kind> [--value <v>] [--struct-type <type>] --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.AddProperty(
            ParseExportIndex(parsed.Positional[1]),
            parsed.Positional[2],
            parsed.Positional[3],
            Get(parsed.Options, "value"),
            Get(parsed.Options, "struct-type"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int AddField(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 5)
        {
            Console.Error.WriteLine("ERROR: use: asset add-field <file> <exportIndex> <structPath> <name> <kind> [--value <v>] [--struct-type <type>] --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.AddStructField(
            ParseExportIndex(parsed.Positional[1]),
            parsed.Positional[2],
            parsed.Positional[3],
            parsed.Positional[4],
            Get(parsed.Options, "value"),
            Get(parsed.Options, "struct-type"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int AddElement(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset add-element <file> <exportIndex> <arrayOrSetPath> [--value <v>] [--struct-type <type>] --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.AddArrayElement(
            ParseExportIndex(parsed.Positional[1]),
            parsed.Positional[2],
            Get(parsed.Options, "value"),
            Get(parsed.Options, "struct-type"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int AddMapEntry(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset add-map-entry <file> <exportIndex> <mapPath> [--key <k>] [--value <v>] [--key-type <T>] [--value-type <T>] [--key-struct-type <S>] [--value-struct-type <S>] --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.AddMapEntry(
            ParseExportIndex(parsed.Positional[1]),
            parsed.Positional[2],
            Get(parsed.Options, "key"),
            Get(parsed.Options, "value"),
            Get(parsed.Options, "key-type"),
            Get(parsed.Options, "value-type"),
            Get(parsed.Options, "key-struct-type"),
            Get(parsed.Options, "value-struct-type"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int AddRow(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset add-row <file> <exportIndex> <rowName> [--copy-from <rowPath>] [--struct-type <rowStruct>] --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.AddTableRow(
            ParseExportIndex(parsed.Positional[1]),
            parsed.Positional[2],
            Get(parsed.Options, "copy-from"),
            Get(parsed.Options, "struct-type") ?? Get(parsed.Options, "row-struct-type"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int AddColumn(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 4)
        {
            Console.Error.WriteLine("ERROR: use: asset add-column <file> <exportIndex> <name> <kind> [--value <v>] [--struct-type <type>] --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.AddTableColumn(
            ParseExportIndex(parsed.Positional[1]),
            parsed.Positional[2],
            parsed.Positional[3],
            Get(parsed.Options, "value"),
            Get(parsed.Options, "struct-type"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int CreateTable(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 0)
        {
            Console.Error.WriteLine("ERROR: use: asset create-table --out <new.uasset> [--name <TableName>] [--row-struct <Struct>] [--first-row <rowName>] [--no-schema] [--single|--split] [--overwrite]");
            return 1;
        }

        var output = Get(parsed.Options, "out");
        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: create-table needs --out <new.uasset>.");
            return 1;
        }

        var split = !parsed.Flags.Contains("single");
        var tableNameOption = Get(parsed.Options, "name");
        var rowStructOption = Get(parsed.Options, "row-struct");
        var schemaLookupName = string.IsNullOrWhiteSpace(tableNameOption)
            ? Path.GetFileNameWithoutExtension(output)
            : tableNameOption;
        var resolvedSchema = DataTableSchemas.Resolve(schemaLookupName, rowStructOption);
        var schema = parsed.Flags.Contains("no-schema") ? null : resolvedSchema;
        var rowStruct = resolvedSchema?.RowStruct ?? rowStructOption ?? "FortItemRow";
        var result = UAssetWorkbench.CreateDataTable(
            output,
            tableNameOption,
            rowStruct,
            Get(parsed.Options, "first-row"),
            split,
            parsed.Flags.Contains("overwrite"),
            schema?.Columns);
        Console.WriteLine(result.Summary);
        if (schema is not null)
        {
            Console.WriteLine($"Standard schema prefilled: {schema.Columns.Count} column(s) for {schema.RowStruct}.");
        }
        foreach (var path in result.OutputFiles)
        {
            Console.WriteLine($"  output={path}");
        }

        return 0;
    }

    private static int LinkTable(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 4)
        {
            Console.Error.WriteLine("ERROR: use: asset link-table <file> <exportIndex> <table.uasset> <rowName> [--handle <name>] [--new-handle] [--package <folderOrPackage>] --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.LinkDataTableRow(
            ParseExportIndex(parsed.Positional[1]),
            parsed.Positional[2],
            parsed.Positional[3],
            Get(parsed.Options, "handle"),
            Get(parsed.Options, "package"),
            parsed.Flags.Contains("new-handle"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int Duplicate(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset duplicate <file> <exportIndex> <path> --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.DuplicateNode(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2]);
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int Delete(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset delete <file> <exportIndex> <path> --out <copy.uasset>");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.DeleteNode(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2]);
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int ReplaceReferences(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset replace-references <file> <oldName> <newName> --out <copy.uasset> [--single|--split] [--overwrite] [--engine ...] [--mappings ...] [--map-overrides ...]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var result = workbench.ReplaceAllReferences(parsed.Positional[1], parsed.Positional[2]);
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  replaced={result.ReplacedCount}");
        return Save(workbench, parsed);
    }

    private static int CopyNode(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset copy-node <file> <exportIndex> <path> --clipboard-out <entry.json> [--engine ...] [--mappings ...] [--map-overrides ...]");
            return 1;
        }

        var clipboardOut = Get(parsed.Options, "clipboard-out");
        if (string.IsNullOrWhiteSpace(clipboardOut))
        {
            Console.Error.WriteLine("ERROR: --clipboard-out <entry.json> is required so the copied entry can be pasted into another asset with: asset paste-node <file> <exportIndex> [targetPath] --clipboard <entry.json> --out <copy.uasset>");
            return 1;
        }

        var fullClipboard = Path.GetFullPath(clipboardOut.Trim().Trim('"'));
        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var payload = workbench.CopyNodeToClipboard(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2]);
        Directory.CreateDirectory(Path.GetDirectoryName(fullClipboard)!);
        File.WriteAllText(fullClipboard, UAssetWorkbench.SerializeClipboard(payload), new UTF8Encoding(false));
        Console.WriteLine($"Copied {payload.Summary} from {payload.SourceAsset} ({payload.SourcePath}).");
        Console.WriteLine($"  clipboard={fullClipboard}  kind={payload.Kind}");
        Console.WriteLine("Paste it with: asset paste-node <file> <exportIndex> [targetPath] --clipboard <entry.json> --out <copy.uasset>");
        return 0;
    }

    private static int PasteNode(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count is not (2 or 3))
        {
            Console.Error.WriteLine("ERROR: use: asset paste-node <file> <exportIndex> [targetPath] --clipboard <entry.json> --out <copy.uasset> [--single|--split] [--overwrite]");
            return 1;
        }

        var clipboardPath = Get(parsed.Options, "clipboard");
        if (string.IsNullOrWhiteSpace(clipboardPath))
        {
            Console.Error.WriteLine("ERROR: --clipboard <entry.json> is required. Create it with: asset copy-node <file> <exportIndex> <path> --clipboard-out <entry.json>");
            return 1;
        }

        var fullClipboard = Path.GetFullPath(clipboardPath.Trim().Trim('"'));
        if (!File.Exists(fullClipboard))
        {
            throw new FileNotFoundException($"Clipboard file not found: {fullClipboard}. Create it with asset copy-node first.", fullClipboard);
        }

        var payload = UAssetWorkbench.ParseClipboard(File.ReadAllText(fullClipboard));
        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var targetPath = parsed.Positional.Count == 3 ? parsed.Positional[2] : null;
        var message = workbench.PasteClipboard(ParseExportIndex(parsed.Positional[1]), targetPath, payload);
        Console.WriteLine(message);
        Console.WriteLine("NOTE: object package indices (imports/exports) and soft object paths are asset-specific; verify references after pasting between different assets.");
        return Save(workbench, parsed);
    }

    private static int PatchUsmap(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 1)
        {
            Console.Error.WriteLine("ERROR: use: asset patch-usmap <source.usmap> --engine <version> [--out <copy.usmap>] [--in-place] [--overwrite]");
            return 1;
        }

        var engine = UAssetEngineVersions.Parse(Get(parsed.Options, "engine"));
        var result = UsmapPatcher.PatchVersion(
            parsed.Positional[0],
            engine,
            Get(parsed.Options, "out"),
            parsed.Flags.Contains("in-place"),
            parsed.Flags.Contains("overwrite"));
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  source={result.SourcePath}");
        Console.WriteLine($"  output={result.OutputPath}");
        if (!string.IsNullOrEmpty(result.BackupPath))
        {
            Console.WriteLine($"  backup={result.BackupPath}");
        }

        Console.WriteLine($"  version={result.VersionLabel}");
        return 0;
    }

    private static int UsmapInfo(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 1)
        {
            Console.Error.WriteLine("ERROR: use: asset usmap-info <file.usmap>");
            return 1;
        }

        Console.WriteLine(UsmapPatcher.Describe(parsed.Positional[0]));
        return 0;
    }

    private static int ExportJson(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 1)
        {
            Console.Error.WriteLine("ERROR: use: asset export-json <file.uasset|file.uexp> [--out <file.json>] [--compact] [--engine 4.26] [--mappings <file.usmap>]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var output = Get(parsed.Options, "out")
            ?? Path.Combine(Environment.CurrentDirectory, Path.GetFileNameWithoutExtension(workbench.SourceAssetPath) + ".json");
        var result = workbench.ExportJson(output, formatted: !parsed.Flags.Contains("compact"));
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  source={workbench.SourceAssetPath}");
        Console.WriteLine($"  bytes={result.Bytes}  sha256={result.Sha256}");
        Console.WriteLine("Edit the JSON (all structs, arrays, sets, maps, enums, text and references are included) and import it with: asset import-json <file.json> --out <copy.uasset>");
        return 0;
    }

    private static int ImportJson(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 1)
        {
            Console.Error.WriteLine("ERROR: use: asset import-json <file.json> --out <copy.uasset> [--single|--split] [--overwrite]");
            return 1;
        }

        var output = Get(parsed.Options, "out");
        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: --out <copy.uasset> is required so nothing is overwritten by accident.");
            return 1;
        }

        var split = !parsed.Flags.Contains("single");
        var result = UAssetWorkbench.ImportJson(parsed.Positional[0], output, split, parsed.Flags.Contains("overwrite"));
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  json={result.JsonPath}");
        Console.WriteLine($"  output={result.OutputAssetPath}  split={result.SplitExports}  assetBytes={result.AssetBytes}");
        foreach (var file in result.OutputFiles)
        {
            Console.WriteLine($"  file: {file}");
        }

        return 0;
    }

    private static int ExportDataTableCsv(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 2)
        {
            Console.Error.WriteLine("ERROR: use: asset export-csv <file> <exportIndex> --out <file.csv> [--overwrite] [--engine ...] [--mappings ...] [--map-overrides ...]");
            return 1;
        }

        var output = Get(parsed.Options, "out");
        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: --out <file.csv> is required.");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var result = workbench.ExportDataTableCsv(ParseExportIndex(parsed.Positional[1]), output, parsed.Flags.Contains("overwrite"));
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  format={result.Format} rows={result.RowCount} columns={result.ColumnCount} output={result.OutputPath}");
        return 0;
    }

    private static int ExportDataTableJson(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 2)
        {
            Console.Error.WriteLine("ERROR: use: asset export-table-json <file> <exportIndex> --out <file.json> [--overwrite] [--engine ...] [--mappings ...] [--map-overrides ...]");
            return 1;
        }

        var output = Get(parsed.Options, "out");
        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: --out <file.json> is required.");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var result = workbench.ExportDataTableJson(ParseExportIndex(parsed.Positional[1]), output, parsed.Flags.Contains("overwrite"));
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  format={result.Format} rows={result.RowCount} columns={result.ColumnCount} output={result.OutputPath}");
        return 0;
    }

    private static UAssetDataTableImportOptions ReadImportOptions(ParsedArgs parsed) =>
        new(parsed.Flags.Contains("add-columns"), parsed.Flags.Contains("create-rows"));

    private static int ImportDataTableCsv(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset import-csv <file> <exportIndex> <input.csv> --out <copy.uasset> [--add-columns] [--create-rows] [--single|--split] [--overwrite] [--engine ...]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var result = workbench.ImportDataTableCsvFile(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2], ReadImportOptions(parsed));
        PrintImportResult(result);
        return Save(workbench, parsed);
    }

    private static int ImportDataTableJson(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset import-table-json <file> <exportIndex> <input.json> --out <copy.uasset> [--add-columns] [--create-rows] [--single|--split] [--overwrite] [--engine ...]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var result = workbench.ImportDataTableJsonFile(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2], ReadImportOptions(parsed));
        PrintImportResult(result);
        return Save(workbench, parsed);
    }

    private static void PrintImportResult(UAssetDataTableImportResult result)
    {
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  rowsUpdated={result.RowsUpdated} rowsAdded={result.RowsAdded} columnsAdded={result.ColumnsAdded}");
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"  warning: {warning}");
        }
    }

    private static int ValidateDataTable(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 2)
        {
            Console.Error.WriteLine("ERROR: use: asset validate-table <file> <exportIndex> [--json [<file>]] [--engine ...] [--mappings ...] [--map-overrides ...]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var exportIndex = ParseExportIndex(parsed.Positional[1]);
        var result = workbench.ValidateDataTable(exportIndex);
        if (JsonRequested(parsed))
        {
            EmitJson(parsed, new
            {
                source = workbench.SourceAssetPath,
                exportIndex,
                valid = result.IsValid,
                errorCount = result.ErrorCount,
                warningCount = result.WarningCount,
                summary = result.Summary,
                issues = result.Issues.Select(issue => new { severity = issue.Severity, code = issue.Code, message = issue.Message, row = issue.Row, column = issue.Column }),
            });
        }
        else
        {
            Console.WriteLine(result.Summary);
            Console.WriteLine($"  valid={result.IsValid} errors={result.ErrorCount} warnings={result.WarningCount}");
            foreach (var issue in result.Issues)
            {
                Console.WriteLine($"  [{issue.Severity}] {issue.Code}: {issue.Message}");
            }
        }

        return result.IsValid ? 0 : 2;
    }

    private static int RenameColumn(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 4)
        {
            Console.Error.WriteLine("ERROR: use: asset rename-column <file> <exportIndex> <oldName> <newName> --out <copy.uasset> [--single|--split] [--overwrite]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.RenameDataTableColumn(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2], parsed.Positional[3]);
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int DeleteColumn(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset delete-column <file> <exportIndex> <name> --out <copy.uasset> [--single|--split] [--overwrite]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.DeleteDataTableColumn(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2]);
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int RenameRow(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 4)
        {
            Console.Error.WriteLine("ERROR: use: asset rename-row <file> <exportIndex> <oldRowName> <newRowName> --out <copy.uasset> [--single|--split] [--overwrite]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.RenameDataTableRow(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2], parsed.Positional[3]);
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int DuplicateRow(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset duplicate-row <file> <exportIndex> <rowName> [--new-name <name>] --out <copy.uasset> [--single|--split] [--overwrite]");
            return 1;
        }

        var workbench = OpenWorkbench(parsed.Positional[0], parsed.Options);
        var message = workbench.DuplicateDataTableRow(ParseExportIndex(parsed.Positional[1]), parsed.Positional[2], Get(parsed.Options, "new-name"));
        Console.WriteLine(message);
        return Save(workbench, parsed);
    }

    private static int Diff(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 2)
        {
            Console.Error.WriteLine("ERROR: use: asset diff <left> <right> [--changed-only] [--filter <text>] [--json [<file>]] [--engine ...] [--mappings ...] [--map-overrides ...]");
            return 1;
        }

        var result = UAssetDiffService.CompareFiles(
            parsed.Positional[0],
            parsed.Positional[1],
            UAssetEngineVersions.Parse(Get(parsed.Options, "engine")),
            Get(parsed.Options, "mappings"),
            ReadMapOverrides(parsed.Options),
            parsed.Flags.Contains("changed-only"),
            Get(parsed.Options, "filter"));
        if (JsonRequested(parsed))
        {
            EmitJson(parsed, result);
            return 0;
        }

        Console.WriteLine(result.Summary);
        Console.WriteLine($"  entries={result.TotalEntries} changed={result.ChangedCount} added={result.AddedCount} removed={result.RemovedCount} unchanged={result.UnchangedCount}");
        foreach (var entry in result.Entries)
        {
            Console.WriteLine($"{entry.ChangeLabel,-9} {entry.DisplayPath} [{entry.Type}] {entry.Name}");
            if (entry.IsChanged)
            {
                Console.WriteLine($"          left : {entry.LeftValue}");
                Console.WriteLine($"          right: {entry.RightValue}");
            }
            else
            {
                Console.WriteLine($"          value: {entry.LeftValue}");
            }
        }

        return 0;
    }

    private static int ReplaceReferencesFolder(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 3)
        {
            Console.Error.WriteLine("ERROR: use: asset replace-references-folder <folder> <oldName> <newName> --out <outputFolder> [--recursive|--no-recursive] [--overwrite] [--single|--split] [--engine ...] [--mappings ...] [--map-overrides ...] [--json [<file>]]");
            return 1;
        }

        var output = Get(parsed.Options, "out");
        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: --out <outputFolder> is required so source assets are never modified.");
            return 1;
        }

        var options = new UAssetBatchReplaceOptions
        {
            EngineVersion = UAssetEngineVersions.Parse(Get(parsed.Options, "engine")),
            MappingsPath = Get(parsed.Options, "mappings"),
            MapStructTypeOverrides = ReadMapOverrides(parsed.Options),
            Recursive = !parsed.Flags.Contains("no-recursive"),
            Overwrite = parsed.Flags.Contains("overwrite"),
            SplitExports = parsed.Flags.Contains("single") ? false : parsed.Flags.Contains("split") ? true : null,
        };
        var result = UAssetDiffService.ReplaceReferencesInFolder(parsed.Positional[0], parsed.Positional[1], parsed.Positional[2], output, options);
        if (JsonRequested(parsed))
        {
            EmitJson(parsed, result);
            return result.FailedCount > 0 ? 2 : 0;
        }

        Console.WriteLine(result.Summary);
        Console.WriteLine($"  files={result.FileCount} saved={result.SavedCount} noMatch={result.NoMatchCount} failed={result.FailedCount} replaced={result.TotalReplaced}");
        foreach (var item in result.Items)
        {
            Console.WriteLine($"  [{item.Status}] {item.RelativePath} replaced={item.ReplacedCount}{(string.IsNullOrWhiteSpace(item.OutputPath) ? string.Empty : " -> " + item.OutputPath)}");
            if (!string.IsNullOrWhiteSpace(item.Message))
            {
                Console.WriteLine($"      {item.Message}");
            }
        }

        return result.FailedCount > 0 ? 2 : 0;
    }

    private static int UsmapCompare(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 2)
        {
            Console.Error.WriteLine("ERROR: use: asset usmap-compare <left.usmap> <right.usmap> [--json [<file>]]");
            return 1;
        }

        var result = UsmapTools.Compare(parsed.Positional[0], parsed.Positional[1]);
        if (JsonRequested(parsed))
        {
            EmitJson(parsed, result);
            return 0;
        }

        Console.WriteLine(result.Summary);
        Console.WriteLine($"  left={result.LeftVersionLabel} right={result.RightVersionLabel} versionsMatch={result.VersionsMatch}");
        Console.WriteLine($"  added={result.AddedCount} removed={result.RemovedCount} changed={result.ChangedCount}");
        foreach (var difference in result.VersionDifferences)
        {
            Console.WriteLine($"  version: {difference}");
        }

        foreach (var change in result.AllChanges)
        {
            Console.WriteLine($"  {change.Kind} {change.Name}: {change.Change} (left='{change.LeftValue}', right='{change.RightValue}')");
        }

        return 0;
    }

    private static int UsmapCheck(string[] args)
    {
        var parsed = Parse(args);
        if (parsed.Positional.Count != 2)
        {
            Console.Error.WriteLine("ERROR: use: asset usmap-check <mappings.usmap> <asset.uasset|asset.uexp> [--engine ...] [--json [<file>]]");
            return 1;
        }

        var result = UsmapTools.CheckAsset(parsed.Positional[0], parsed.Positional[1], UAssetEngineVersions.Parse(Get(parsed.Options, "engine")));
        if (JsonRequested(parsed))
        {
            EmitJson(parsed, result);
            return result.Compatible ? 0 : 2;
        }

        Console.WriteLine(result.Summary);
        Console.WriteLine($"  compatible={result.Compatible} assetUnversioned={result.AssetIsUnversioned}");
        Console.WriteLine($"  mappings={result.MappingVersionLabel} (UE4 {(int)result.MappingObjectVersionUE4}/UE5 {(int)result.MappingObjectVersionUE5}) asset={result.AssetVersionLabel} (UE4 {result.AssetObjectVersionUE4}/UE5 {result.AssetObjectVersionUE5})");
        foreach (var issue in result.Issues)
        {
            Console.WriteLine($"  issue: {issue}");
        }

        return result.Compatible ? 0 : 2;
    }

    private static bool JsonRequested(ParsedArgs parsed) =>
        parsed.Flags.Contains("json") || !string.IsNullOrWhiteSpace(Get(parsed.Options, "json"));

    private static void EmitJson(ParsedArgs parsed, object payload)
    {
        var path = Get(parsed.Options, "json");
        if (!string.IsNullOrWhiteSpace(path))
        {
            WriteJson(path, payload);
        }
        else
        {
            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
        }
    }

    private static IReadOnlyDictionary<string, string> ReadMapOverrides(Dictionary<string, string> options)
    {
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var pair in AppSettings.Load().MapStructTypeOverrides)
            {
                overrides[pair.Key] = pair.Value;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"NOTE: Settings could not be read for map struct type overrides ({exception.Message}); using command-line overrides only.");
        }

        var overrideOption = Get(options, "map-overrides");
        if (!string.IsNullOrWhiteSpace(overrideOption))
        {
            var overrideText = overrideOption.Trim();
            if (overrideText.StartsWith('@'))
            {
                var overrideFile = Path.GetFullPath(overrideText[1..].Trim().Trim('"'));
                if (!File.Exists(overrideFile))
                {
                    throw new FileNotFoundException($"Map struct type override file not found: {overrideFile}", overrideFile);
                }

                overrideText = File.ReadAllText(overrideFile);
            }

            foreach (var pair in UAssetWorkbench.ParseMapStructOverrides(overrideText))
            {
                overrides[pair.Key] = pair.Value;
            }
        }

        return overrides;
    }

    private static UAssetWorkbench OpenWorkbench(string path, Dictionary<string, string> options)
    {
        var engine = UAssetEngineVersions.Parse(Get(options, "engine"));
        return UAssetWorkbench.Open(path, engine, Get(options, "mappings"), ReadMapOverrides(options));
    }

    private static int Save(UAssetWorkbench workbench, ParsedArgs parsed)
    {
        var output = Get(parsed.Options, "out");
        if (string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine("ERROR: edits are in memory only; pass --out <copy.uasset> (the source is never overwritten).");
            return 1;
        }

        var split = parsed.Flags.Contains("single") ? false : parsed.Flags.Contains("split") || workbench.HasSeparateUexp;
        var result = workbench.SaveBinary(output, split, parsed.Flags.Contains("overwrite"));
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  output={result.OutputAssetPath}  split={result.SplitExports}  assetBytes={result.AssetBytes}  totalBytes={result.TotalBytes}");
        Console.WriteLine($"  sha256={result.Sha256}");
        foreach (var file in result.OutputFiles)
        {
            Console.WriteLine($"  file: {file}");
        }

        return 0;
    }

    private static int ParseExportIndex(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0
            ? index
            : throw new InvalidOperationException($"'{text}' is not a valid export index (0-based, see asset header).");

    private static ParsedArgs Parse(string[] args)
    {
        var positional = new List<string>();
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var argument = args[i];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                positional.Add(argument);
                continue;
            }

            var name = argument[2..];
            if (name.Equals("json", StringComparison.OrdinalIgnoreCase) &&
                (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal)))
            {
                flags.Add(name);
                continue;
            }

            if (ValueOptions.Contains(name))
            {
                if (i + 1 >= args.Length)
                {
                    throw new InvalidOperationException($"Option --{name} needs a value.");
                }

                options[name] = args[++i];
            }
            else if (FlagOptions.Contains(name))
            {
                flags.Add(name);
            }
            else
            {
                throw new InvalidOperationException($"Unknown option '{argument}'. Use: asset help");
            }
        }

        return new ParsedArgs(positional, options, flags);
    }

    private static string? Get(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out var value) ? value : null;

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
        Console.Error.WriteLine($"Unknown asset command: {command}");
        PrintHelp();
        return 1;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            OFMT UAsset workbench CLI (local files only; source files are never overwritten)

            asset header <file.uasset|file.uexp> [--engine auto|4.26|5.1|...] [--mappings <file.usmap>]
                         [--names] [--imports] [--exports] [--json <file>]
                General information (file versions, package flags, GUID, sizes, SHA-256, custom versions),
                name map, imports and exports. --uexp input resolves the matching .uasset automatically.

            asset tree <file> [--export <index>] [--filter <text>] [--hide-readonly] [--engine ...] [--mappings ...] [--json <file>]
                Recursive property tree: structs, arrays, sets, maps, DataTable rows, enums, text and
                references. Each row prints its stable path for set/add/duplicate/delete.

            asset set <file> <exportIndex> <path> <value> --out <copy.uasset> [--single|--split] [--overwrite]
                Edit one value: Float/Double/Int*/UInt*/Bool/Byte/Enum/Name/String/Text/Object/SoftObject/
                SoftObjectPath/AssetObject/RawStruct (hex)/Delegate/MulticastDelegate/FieldPath/StringTable
                text/GameplayTagContainer, including nested Fields[i], Elements[i], Entries[i].Key/.Value, Rows[i].

            Common options: [--engine auto|4.26|5.1|...] [--mappings <file.usmap>]
                           [--map-overrides "MapProp=KeyStruct:ValueStruct;Other=:ValueStruct" | @file]
                --map-overrides tells UAssetAPI how to read maps that hold structs without a schema
                (UAssetGUI MapStructTypeOverride); lines/files may use ";" or newlines. Overrides saved in
                OFMT Settings are applied automatically; --map-overrides takes precedence.

            asset replace-references <file> <oldName> <newName> --out <copy.uasset> [...]
                UAssetGUI "Replace all references": renames every FName in the asset that uses oldName.

            asset copy-node <file> <exportIndex> <path> --clipboard-out <entry.json> [...]
            asset paste-node <file> <exportIndex> [targetPath] --clipboard <entry.json> --out <copy.uasset> [...]
                Copy a property, DataTable row, struct field, array/set element or map entry into a clipboard
                JSON file and paste it into the same or another asset. Without targetPath the entry is appended
                to the export root (Data list or DataTable rows). A struct/row appends a field, an array/set an
                element and a map a copied map entry. New names are added to the target name map; package
                indices and soft paths are asset-specific, so verify them after pasting between assets.

            asset patch-usmap <source.usmap> --engine <version> [--out <copy.usmap>] [--in-place] [--overwrite]
                Patch a copy of a .usmap with Unreal version information (UAssetGUI ".usmap patch with current
                version info"). Without --out, --in-place is required and a .bak backup is written; the result
                is read back and checked. Needs a concrete --engine version (not auto).

            asset usmap-info <file.usmap>
                Show format version, UE4/UE5 object versions, counts, size and SHA-256 prefix.

            asset add-property <file> <exportIndex> <name> <kind> [--value <v>] [--struct-type <type>] --out <copy.uasset>
            asset add-field <file> <exportIndex> <structPath> <name> <kind> [--value <v>] [--struct-type <type>] --out <copy.uasset>
            asset add-element <file> <exportIndex> <arrayOrSetPath> [--value <v>] [--struct-type <type>] --out <copy.uasset>
            asset add-map-entry <file> <exportIndex> <mapPath> [--key <k>] [--value <v>]
                                [--key-type <T>] [--value-type <T>] [--key-struct-type <S>] [--value-struct-type <S>] --out <copy.uasset>
            asset add-row <file> <exportIndex> <rowName> [--copy-from <rowPath>] [--struct-type <rowStruct>] --out <copy.uasset>
            asset add-column <file> <exportIndex> <name> <kind> [--value <v>] [--struct-type <type>] --out <copy.uasset>
                Add properties, struct fields, array/set elements, map entries and DataTable rows.
                add-column adds one field to every row of a DataTable export at once.

            asset create-table --out <new.uasset> [--name <TableName>] [--row-struct <Struct>] [--first-row <rowName>]
                               [--no-schema] [--single|--split] [--overwrite]
                Create a brand-new UE 4.26 DataTable .uasset (default struct FortItemRow, optional first empty
                row, default split .uasset + .uexp). Known row structs get the standard schema prefilled
                (FortRangedWeaponStats for weapons, FortItemRow for items); --no-schema leaves the row empty.
                Written to staging, read back, then moved to --out. New tables need no cooking or pak.

            asset link-table <file> <exportIndex> <table.uasset> <rowName> [--handle <name>] [--new-handle] [--package <folderOrPackage>] --out <copy.uasset>
                Set or create a DataTableRowHandle (DataTable + RowName) on an export so the item points at a
                row in an existing DataTable. The row must exist; the table file is never modified.
                --new-handle forces a new handle with --handle <name> and fails if that name already exists.

            asset duplicate <file> <exportIndex> <path> --out <copy.uasset>
                Deep-copy a property, struct field, array/set element, map entry or DataTable row.

            asset delete <file> <exportIndex> <path> --out <copy.uasset>
                Delete a property, struct field, array/set element, map entry or DataTable row.

            asset export-json <file> [--out <file.json>] [--compact] [--engine ...] [--mappings ...]
                Export the complete asset as UAssetAPI JSON (same format as UAssetGUI tojson).

            asset import-json <file.json> --out <copy.uasset> [--single|--split] [--overwrite]
                Import UAssetAPI JSON (UAssetGUI fromjson compatible) and verify the written copy by reading it back.

            asset export-csv <file> <exportIndex> --out <file.csv> [--overwrite] [--engine ...]
            asset export-table-json <file> <exportIndex> --out <file.json> [--overwrite] [--engine ...]
                Export a DataTable export to portable CSV or JSON (lossless cell text).
            asset import-csv <file> <exportIndex> <input.csv> --out <copy.uasset> [--add-columns] [--create-rows] [--single|--split] [--overwrite]
            asset import-table-json <file> <exportIndex> <input.json> --out <copy.uasset> [--add-columns] [--create-rows] [--single|--split] [--overwrite]
                Validate the whole CSV/JSON first and import it into the DataTable. New columns/rows need
                --add-columns / --create-rows; on any error the table stays untouched.
            asset validate-table <file> <exportIndex> [--json [<file>]]
                Validate the DataTable: duplicate rows, missing/duplicate columns and wrong cell types (exit 2 on errors).
            asset rename-column <file> <exportIndex> <old> <new> --out <copy.uasset>
            asset delete-column <file> <exportIndex> <name> --out <copy.uasset>
            asset rename-row <file> <exportIndex> <old> <new> --out <copy.uasset>
            asset duplicate-row <file> <exportIndex> <row> [--new-name <name>] --out <copy.uasset>
                Bulk-edit DataTable columns and rows, then save a verified copy.

            asset diff <left> <right> [--changed-only] [--filter <text>] [--json [<file>]] [--engine ...] [--mappings ...] [--map-overrides ...]
                Compare two assets and list added, removed, changed and unchanged values (--changed-only hides unchanged).
            asset replace-references-folder <folder> <oldName> <newName> --out <outputFolder> [--recursive|--no-recursive] [--overwrite] [--single|--split] [--engine ...] [--mappings ...] [--map-overrides ...] [--json [<file>]]
                Replace every reference to oldName in all .uasset files of a folder tree, writing verified copies
                below --out (never into the source folder). Exit 2 if any file failed.

            asset usmap-compare <left.usmap> <right.usmap> [--json [<file>]]
                Compare two .usmap mappings (versions, names, enums and schemas).
            asset usmap-check <mappings.usmap> <asset.uasset|asset.uexp> [--engine ...] [--json [<file>]]
                Check whether the mappings' object versions fit the asset header (exit 2 when incompatible).

            asset types
                List addable property kinds, type hints and property types that stay read-only (use UAssetGUI/JSON).

            asset engines
                List engine version choices.

            Save options (all mutating commands): --out is required; --single writes one .uasset, --split
            writes .uasset + .uexp (default follows the source layout); --overwrite replaces your own output
            copy; the loaded source path and its companion files are always refused. Every save is read back
            with UAssetAPI before success is reported.
            """);
    }

    private sealed record ParsedArgs(List<string> Positional, Dictionary<string, string> Options, HashSet<string> Flags);
}
