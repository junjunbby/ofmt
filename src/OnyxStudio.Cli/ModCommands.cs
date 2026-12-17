using System.Globalization;
using System.Text;
using System.Text.Json;
using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Cli;

/// <summary>Round B CLI commands: stat editor, presets, batch, registry/reference picker, preflight, install/rollback, one-click.</summary>
public static class ModCommands
{
    private static readonly HashSet<string> BooleanFlags = new(StringComparer.OrdinalIgnoreCase)
    {
        "--overwrite", "--single", "--split", "--force", "--no-overwrite", "--json-only",
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            PrintHelp();
            return Task.FromResult(0);
        }

        try
        {
            var command = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToArray();
            return Task.FromResult(command switch
            {
                "stat" => StatCommand(rest),
                "preset" or "presets" => PresetCommand(rest),
                "batch" => BatchCommand(rest),
                "registry" or "search" => RegistryCommand(rest),
                "refs" or "references" => ReferencesCommand(rest),
                "preflight" => PreflightCommand(rest),
                "install" => InstallCommand(rest),
                "uninstall" or "rollback" => UninstallCommand(rest),
                "oneclick" or "one-click" => OneClickCommand(rest),
                "clearsig" or "sig" => SignatureCommand(rest),
                _ => Unknown(args[0]),
            });
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"ERROR: {exception.Message}");
            return Task.FromResult(2);
        }
    }

    private static int SignatureCommand(string[] args)
    {
        if (args.Length == 0 || args[0] != "list")
        {
            Console.Error.WriteLine("ERROR: use: mod sig list <PaksFolder>");
            return 1;
        }

        var paks = Path.GetFullPath(args[1]);
        if (!Directory.Exists(paks))
        {
            throw new DirectoryNotFoundException($"Paks folder not found: {paks}");
        }

        var signatures = Directory.EnumerateFiles(paks, "*.sig", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Console.WriteLine($"Signatures in {paks}: {signatures.Count}");
        foreach (var signature in signatures)
        {
            Console.WriteLine($"  {Path.GetFileName(signature)}  {new FileInfo(signature).Length} bytes");
        }

        return 0;
    }

    private static int StatCommand(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("ERROR: use: mod stat <show|set> <weapon.uasset> ...");
            return 1;
        }

        var action = args[0].ToLowerInvariant();
        var weaponPath = args[1];
        var parsed = ParseOptions(args.Skip(2).ToArray());
        var usmap = Value(parsed, "--usmap");
        var table = Value(parsed, "--table");
        var editor = new WeaponStatEditor();
        var document = editor.Load(weaponPath, usmap, table);
        Console.WriteLine(document.Summary);
        Console.WriteLine($"  Weapon: {document.WeaponPath}");
        Console.WriteLine($"  Handle: {document.HandlePropertyName} -> {document.TableName} / {document.RowName}");
        Console.WriteLine($"  Table:  {document.TablePath}");
        if (action == "show")
        {
            foreach (var value in document.Values)
            {
                Console.WriteLine($"  {value.Name,-28} {value.Value,16}  {value.DisplayLabel}{(value.Editable ? "" : " (read-only)")}");
            }

            foreach (var warning in document.Warnings)
            {
                Console.WriteLine($"  WARN: {warning}");
            }

            return 0;
        }

        if (action != "set")
        {
            Console.Error.WriteLine($"ERROR: unknown stat action '{args[0]}'.");
            return 1;
        }

        var setValues = Values(parsed, "--set")
            .Select(text => text.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .Select(parts => new WeaponStatChange(parts[0].Trim(), parts[1].Trim()))
            .ToList();
        if (setValues.Count == 0)
        {
            Console.Error.WriteLine("ERROR: use --set Property=Value (repeatable), for example --set DmgMid=99.5 --set ClipSize=45.");
            return 1;
        }

        var output = Value(parsed, "--out") ?? throw new InvalidOperationException("Missing --out <table.uasset> for the DataTable override copy.");
        var result = editor.SaveOverride(document, output, setValues, splitExports: !parsed.ContainsKey("--single"), overwrite: parsed.ContainsKey("--overwrite"));
        Console.WriteLine(result.Summary);
        foreach (var line in result.Verification)
        {
            Console.WriteLine("  " + line);
        }

        return 0;
    }

    private static int PresetCommand(string[] args)
    {
        if (args.Length == 0 || args[0] == "list")
        {
            Console.WriteLine("Presets:");
            foreach (var preset in ModPresetLibrary.All)
            {
                Console.WriteLine($"  {preset.Id,-16} {preset.Name}: {preset.Description}");
                if (preset.ParameterName is not null)
                {
                    Console.WriteLine($"    {preset.ParameterName}: {string.Join(", ", preset.ParameterOptions)} (default {preset.DefaultParameter})");
                }
            }

            return 0;
        }

        if (args[0] != "apply" || args.Length < 3)
        {
            Console.Error.WriteLine("ERROR: use: mod preset list | mod preset apply <presetId> <weaponPath> [--param <value>] [--usmap <file>]");
            return 1;
        }

        var presetId = args[1];
        var weaponPath = Path.GetFullPath(args[2].Trim().Trim('"'));
        var parsed = ParseOptions(args.Skip(3).ToArray());
        var record = WeaponAssetReader.ReadSingleForValidation(weaponPath, Value(parsed, "--usmap"));
        var result = ModPresetLibrary.Apply(record, presetId, Value(parsed, "--param"));
        Console.WriteLine(result.Summary);
        foreach (var change in result.Changes)
        {
            Console.WriteLine($"  [{change.AssetRoleLabel}] {change.PropertyName}: {change.OldRaw} -> {change.NewRaw} ({change.Label})");
        }

        foreach (var skipped in result.Skipped)
        {
            Console.WriteLine("  skipped: " + skipped);
        }

        return 0;
    }

    private static int BatchCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: use: mod batch <presetId> <weaponPath> [<weaponPath> ...] [--param <value>] [--usmap <file>]");
            return 1;
        }

        var parsed = ParseOptions(args, out var positional);
        if (positional.Count < 2)
        {
            Console.Error.WriteLine("ERROR: use: mod batch <presetId> <weaponPath> [<weaponPath> ...]");
            return 1;
        }

        if (parsed.ContainsKey("--build"))
        {
            var workspace = Value(parsed, "--out") ?? throw new InvalidOperationException("Missing --out <workspace> for batch build.");
            var settings = AppSettings.Load();
            var paks = Value(parsed, "--paks");
            int? loadOrder = null;
            var orderText = Value(parsed, "--load-order");
            if (!string.IsNullOrWhiteSpace(orderText))
            {
                if (!int.TryParse(orderText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOrder))
                {
                    throw new InvalidOperationException("--load-order must be a number between 0 and 9999.");
                }

                loadOrder = parsedOrder;
            }

            var install = paks is not null && !parsed.ContainsKey("--no-install");
            var build = new BatchModWorkflow().Run(new BatchBuildRequest
            {
                WeaponPaths = positional.Skip(1).ToList(),
                ModNamePrefix = Value(parsed, "--name") ?? "BatchMod",
                PresetId = positional[0],
                PresetParameter = Value(parsed, "--param"),
                WorkspaceRoot = workspace,
                PaksFolder = install ? paks : null,
                Install = install,
                AllowOverwriteExisting = !parsed.ContainsKey("--no-overwrite"),
                MappingsPath = Value(parsed, "--usmap") ?? settings.MappingsPath,
                PakLoadOrder = loadOrder,
                RepakPath = Value(parsed, "--repak") ?? settings.RepakPath,
                UnrealPakPath = Value(parsed, "--unrealpak") ?? settings.UnrealPakPath,
                RetocPath = Value(parsed, "--retoc") ?? settings.RetocPath,
            });
            Console.WriteLine(build.Summary);
            foreach (var item in build.Items)
            {
                Console.WriteLine($"  [{(item.Success ? "OK" : "FAILED")}] {item.Message}");
                if (item.Result?.Build is { } package)
                {
                    Console.WriteLine($"      Package: {package.PakBaseName} -> {package.PakPath ?? package.OutputDirectory}");
                }

                if (item.Result?.Install is { } installed)
                {
                    Console.WriteLine($"      Manifest: {installed.ManifestPath}");
                }
            }

            return build.FailedCount == 0 ? 0 : 1;
        }

        var result = new BatchEditService().ApplyPreset(positional.Skip(1), positional[0], Value(parsed, "--param"), Value(parsed, "--usmap"));
        Console.WriteLine(result.Summary);
        foreach (var item in result.Items)
        {
            Console.WriteLine($"  [{(item.Success ? "OK" : "FAILED")}] {item.WeaponId}: {item.Message}");
            foreach (var change in item.Changes)
            {
                Console.WriteLine($"      {change.PropertyName}: {change.OldRaw} -> {change.NewRaw}");
            }
        }

        return result.FailedCount == 0 ? 0 : 1;
    }

    private static int RegistryCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: use: mod registry <AssetRegistry.bin|folder> [--query <text>] [--json <file>] [--max <n>]");
            return 1;
        }

        var parsed = ParseOptions(args, out var positional);
        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: AssetRegistry path required.");
            return 1;
        }

        var max = int.TryParse(Value(parsed, "--max"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedMax) ? parsedMax : 200;
        var result = AssetRegistrySearchService.Search(positional[0], Value(parsed, "--query"), max);
        Console.WriteLine(result.Summary);
        foreach (var entry in result.Entries)
        {
            Console.WriteLine($"  {entry.PackagePath}  [{entry.ClassName}]");
        }

        var jsonPath = Value(parsed, "--json");
        if (!string.IsNullOrWhiteSpace(jsonPath))
        {
            File.WriteAllText(Path.GetFullPath(jsonPath), JsonSerializer.Serialize(result, JsonOptions), new UTF8Encoding(false));
            Console.WriteLine("JSON written: " + Path.GetFullPath(jsonPath));
        }

        return 0;
    }

    private static int ReferencesCommand(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("ERROR: use: mod refs <AssetRegistry.bin|folder> <Mesh|Material|Texture|Sound|Weapon> [--query <text>]");
            return 1;
        }

        var parsed = ParseOptions(args.Skip(2).ToArray());
        var result = ReferencePicker.Pick(args[0], args[1], Value(parsed, "--query"));
        Console.WriteLine(result.Summary);
        foreach (var entry in result.Matches)
        {
            Console.WriteLine($"  {entry.PackagePath}  [{entry.ClassName}]");
        }

        return 0;
    }

    private static int PreflightCommand(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("ERROR: use: mod preflight <stagingFolder> <modName> [--load-order <n>] [--usmap <file>] [--engine <version>] [--empty-ok]");
            return 1;
        }

        var parsed = ParseOptions(args.Skip(2).ToArray());
        int? loadOrder = null;
        var loadOrderText = Value(parsed, "--load-order");
        if (!string.IsNullOrWhiteSpace(loadOrderText))
        {
            if (!int.TryParse(loadOrderText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOrder))
            {
                throw new InvalidOperationException("--load-order must be a number between 0 and 9999.");
            }

            loadOrder = parsedOrder;
        }

        var staging = Path.GetFullPath(args[0].Trim().Trim('"'));
        var hasContent = Directory.Exists(staging) && Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories).Any();
        var changes = hasContent
            ? new[] { new WeaponChange("RawAsset", "StagedContent", "Staged content", "", "present", "", "Staged content is present.") }
            : [];
        var report = ModPackagePreflight.Run(new ModPreflightRequest(
            args[1],
            staging,
            WeaponContainerOutput.ClassicPak,
            changes,
            MappingsPath: Value(parsed, "--usmap"),
            EngineVersion: Value(parsed, "--engine"),
            PakLoadOrder: loadOrder));
        Console.WriteLine(report.Summary);
        foreach (var check in report.Checks)
        {
            Console.WriteLine($"  [{check.State}] {check.Label}: {check.Detail}");
        }

        return report.Passed ? 0 : 1;
    }

    private static int InstallCommand(string[] args)
    {
        var parsed = ParseOptions(args, out var positional);
        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: use: mod install <package.pak|.utoc> [more package files] --paks <PaksFolder> [--sig <file>] [--no-overwrite] [--backup-root <dir>]");
            return 1;
        }

        var paks = Value(parsed, "--paks") ?? throw new InvalidOperationException("Missing --paks <PaksFolder>.");
        var files = positional.Select(path => Path.GetFullPath(path.Trim().Trim('"'))).ToList();
        var baseName = Value(parsed, "--name") ?? Path.GetFileNameWithoutExtension(files[0]);
        var installer = new ModInstallerService();
        var allowOverwrite = !parsed.ContainsKey("--no-overwrite");
        var report = installer.CheckConflicts(baseName, files, paks, Value(parsed, "--sig"));
        Console.WriteLine(report.Summary);
        foreach (var check in report.Checks)
        {
            Console.WriteLine("  " + check);
        }

        if (!report.CanProceed)
        {
            return 1;
        }

        var result = installer.Install(baseName, files, paks, allowOverwrite, Value(parsed, "--sig"), Value(parsed, "--backup-root"));
        Console.WriteLine(result.Summary);
        foreach (var line in result.Verification)
        {
            Console.WriteLine("  " + line);
        }

        Console.WriteLine("  Manifest: " + result.ManifestPath);
        return 0;
    }

    private static int UninstallCommand(string[] args)
    {
        var parsed = ParseOptions(args, out var positional);
        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: use: mod uninstall <baseName> --paks <PaksFolder> [--manifest <file>] [--backup-root <dir>] [--force]");
            return 1;
        }

        var paks = Value(parsed, "--paks") ?? throw new InvalidOperationException("Missing --paks <PaksFolder>.");
        var result = new ModInstallerService().Rollback(
            paks,
            positional[0],
            Value(parsed, "--manifest"),
            Value(parsed, "--backup-root"),
            parsed.ContainsKey("--force"));
        Console.WriteLine(result.Summary);
        foreach (var line in result.Verification)
        {
            Console.WriteLine("  " + line);
        }

        return 0;
    }

    private static int OneClickCommand(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("ERROR: use: mod oneclick <weapon.uasset> <presetId> --name <modName> --out <workspace> --paks <PaksFolder> [--load-order <n>] [--param <value>] [--usmap <file>] [--sig <file>] [--no-install]");
            return 1;
        }

        var parsed = ParseOptions(args.Skip(2).ToArray());
        int? loadOrder = 99;
        var loadOrderText = Value(parsed, "--load-order");
        if (!string.IsNullOrWhiteSpace(loadOrderText))
        {
            if (loadOrderText.Equals("none", StringComparison.OrdinalIgnoreCase) || loadOrderText.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                loadOrder = null;
            }
            else if (int.TryParse(loadOrderText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOrder))
            {
                loadOrder = parsedOrder;
            }
            else
            {
                throw new InvalidOperationException("--load-order must be a number between 0 and 9999, or 'none'.");
            }
        }

        var settings = AppSettings.Load();
        var result = new OneClickModWorkflow().Run(new OneClickModRequest
        {
            WeaponPath = args[0],
            PresetId = args[1],
            PresetParameter = Value(parsed, "--param"),
            ModName = Value(parsed, "--name") ?? "MeinMod",
            PakLoadOrder = loadOrder,
            WorkspaceRoot = Value(parsed, "--out") ?? throw new InvalidOperationException("Missing --out <workspace>."),
            PaksFolder = Value(parsed, "--paks"),
            Install = !parsed.ContainsKey("--no-install"),
            AllowOverwriteExisting = !parsed.ContainsKey("--no-overwrite"),
            MappingsPath = Value(parsed, "--usmap") ?? settings.MappingsPath,
            SignatureSourcePath = Value(parsed, "--sig"),
            BackupRoot = Value(parsed, "--backup-root"),
            BuildFolderPath = Value(parsed, "--build-folder"),
            RepakPath = Value(parsed, "--repak") ?? settings.RepakPath,
            UnrealPakPath = Value(parsed, "--unrealpak") ?? settings.UnrealPakPath,
            RetocPath = Value(parsed, "--retoc") ?? settings.RetocPath,
        });
        Console.WriteLine(result.Summary);
        Console.WriteLine($"  Package: {result.Build.PakBaseName}");
        Console.WriteLine($"  Output:  {result.Build.PakPath ?? result.Build.OutputDirectory}");
        foreach (var line in result.Build.Verification)
        {
            Console.WriteLine("  " + line);
        }

        if (result.Install is not null)
        {
            Console.WriteLine("  " + result.Install.Summary);
            Console.WriteLine("  Manifest: " + result.Install.ManifestPath);
        }

        return 0;
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"ERROR: unknown mod command '{command}'. Use: mod help");
        return 1;
    }

    private static Dictionary<string, List<string>> ParseOptions(string[] args) => ParseOptions(args, out _);

    private static Dictionary<string, List<string>> ParseOptions(string[] args, out List<string> positional)
    {
        positional = [];
        var options = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                positional.Add(arg);
                continue;
            }

            var name = arg;
            string? value = null;
            var equals = arg.IndexOf('=');
            if (equals > 0)
            {
                name = arg[..equals];
                value = arg[(equals + 1)..];
            }
            else if (!BooleanFlags.Contains(name) && index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = args[++index];
            }

            if (!options.TryGetValue(name, out var values))
            {
                values = [];
                options[name] = values;
            }

            values.Add(value ?? "true");
        }

        return options;
    }

    private static string? Value(Dictionary<string, List<string>> options, string name) =>
        options.TryGetValue(name, out var values) && values.Count > 0 ? values[^1] : null;

    private static IEnumerable<string> Values(Dictionary<string, List<string>> options, string name) =>
        options.TryGetValue(name, out var values) ? values : [];

    private static void PrintHelp()
    {
        Console.WriteLine("""
            Onyx Studio Mod Tools CLI (local files only)

            mod stat show <weapon.uasset> [--usmap <file>] [--table <file>]
                Read WeaponStatHandle, resolve the DataTable row and show labelled values.
            mod stat set <weapon.uasset> --set <Property=Value> [--set ...] --out <table.uasset>
                          [--table <file>] [--usmap <file>] [--single|--split] [--overwrite]
                Write changed values as a read-back-verified DataTable override copy.

            mod preset list
            mod preset apply <presetId> <weapon.uasset> [--param <value>] [--usmap <file>]
                Presets: op_weapon, infinite_ammo, rarity (--param Legendary etc.)

            mod batch <presetId> <weapon1.uasset> [<weapon2.uasset> ...] [--param <value>] [--usmap <file>]
                Prepare a preset for several assets and print per-asset results.
                Add --build --out <workspace> [--name <prefix>] [--paks <PaksFolder>] [--load-order <n>] [--no-install]
                to build one package per asset and optionally install all of them.

            mod registry <AssetRegistry.bin|folder> [--query <text>] [--max <n>] [--json <file>]
                Search packages immediately from AssetRegistry.bin without extracting packages.
            mod refs <AssetRegistry.bin|folder> <Mesh|Material|Texture|Sound|Weapon> [--query <text>]
                Reference picker by category.

            mod preflight <stagingFolder> <modName> [--load-order <n>] [--usmap <file>] [--engine <version>]
                Preflight: _P name, non-empty mod, layout FortniteGame/Content/..., assets readable, engine/mappings.

            mod install <package.pak|.utoc> [more package files] --paks <PaksFolder>
                        [--name <baseName>] [--sig <file>] [--no-overwrite] [--backup-root <dir>]
                Conflict check, backup existing files, copy package + renamed existing .sig, write manifest.
            mod uninstall <baseName> --paks <PaksFolder> [--manifest <file>] [--force]
                One-click rollback: remove installed files and restore backups.

            mod oneclick <weapon.uasset> <presetId> --name <modName> --out <workspace> --paks <PaksFolder>
                         [--load-order <n>] [--param <value>] [--usmap <file>] [--sig <file>] [--no-install]
                         [--unrealpak <UnrealPak.exe>] [--repak <repak>] [--retoc <retoc>]
                Load -> change -> build package (automatic _P, load order, .sig) -> install.
            """);
    }
}
