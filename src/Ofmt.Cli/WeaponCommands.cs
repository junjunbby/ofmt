using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofmt.Infrastructure.Settings;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.Cli;

public static class WeaponCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static Task<int> RunAsync(string[] args)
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
            return Task.FromResult(0);
        }

        try
        {
            return Task.FromResult(args[0].ToLowerInvariant() switch
            {
                "inspect" => Inspect(args.Skip(1).ToArray()),
                "scan" => Scan(args.Skip(1).ToArray()),
                "build" => Build(args.Skip(1).ToArray()),
                _ => Unknown(args[0]),
            });
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"ERROR: {exception.Message}");
            return Task.FromResult(2);
        }
    }

    private static int Inspect(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("ERROR: missing path. Use: weapons inspect <path>");
            return 1;
        }

        var info = WeaponContainerInspector.Inspect(args[0]);
        Console.WriteLine($"Path: {info.RootPath}");
        Console.WriteLine($"Container: {info.Summary}");
        Console.WriteLine($"UsesIoStore: {info.UsesIoStore}");
        Console.WriteLine($"HasClassicPak: {info.HasClassicPak}");
        Console.WriteLine($"Loose weapon candidates: {info.LooseWeaponCandidateCount}");
        Console.WriteLine($"Version evidence: {info.EvidenceText}");
        Console.WriteLine($"Paks folder: {WeaponContainerInspector.ResolvePaksFolder(info.RootPath) ?? "not found"}");
        foreach (var note in info.Notes)
        {
            Console.WriteLine($"NOTE: {note}");
        }

        var settings = AppSettings.Load();
        var retoc = IoStorePackService.FindRetoc(settings.RetocPath);
        var repak = PakPackService.FindRepak(settings.RepakPath);
        Console.WriteLine($"retoc: {retoc?.ExecutablePath ?? "not found"}");
        Console.WriteLine($"repak: {repak?.ExecutablePath ?? "not found"}");
        return 0;
    }

    private static int Scan(string[] args)
    {
        var positional = new List<string>();
        string? jsonPath = null;
        string? detail = null;
        string? mappingsPath = null;
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--json" when index + 1 < args.Length:
                    jsonPath = args[++index];
                    break;
                case "--detail" when index + 1 < args.Length:
                    detail = args[++index];
                    break;
                case "--mappings" or "--usmap" when index + 1 < args.Length:
                    mappingsPath = args[++index];
                    break;
                default:
                    positional.Add(args[index]);
                    break;
            }
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing source path. Use: weapons scan <assetOrFolder>");
            return 1;
        }

        var reader = new WeaponAssetReader { MappingsPath = mappingsPath };
        var result = reader.Scan(positional[0]);
        Console.WriteLine($"Source: {result.SourcePath}");
        Console.WriteLine($"Container: {result.Container.Summary}");
        Console.WriteLine($"Version evidence: {result.Container.EvidenceText}");
        Console.WriteLine($"Result: {result.Summary}");
        Console.WriteLine($"DataTables loaded: {(result.DataTablesFound.Count == 0 ? "none" : string.Join(", ", result.DataTablesFound))}");
        foreach (var warning in result.Container.Notes.Concat(result.Warnings))
        {
            Console.WriteLine($"WARN: {warning}");
        }

        foreach (var issue in result.Issues)
        {
            Console.WriteLine($"ERROR: {Path.GetFileName(issue.Path)}: {issue.Message}");
        }

        foreach (var weapon in result.Weapons)
        {
            if (detail is not null &&
                !weapon.Id.Equals(detail, StringComparison.OrdinalIgnoreCase) &&
                !weapon.FileName.Equals(detail, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Console.WriteLine();
            Console.WriteLine($"{weapon.Id}  |  {weapon.DisplayName}  |  {weapon.FileName}");
            Console.WriteLine($"  class={weapon.ClassName}  rarity={weapon.RarityText}  ammo={weapon.AmmoText}  table={weapon.StatTableName ?? "—"}  row={weapon.StatRowName ?? "—"}  linkedStats={weapon.HasLinkedStats}");
            Console.WriteLine($"  dmg={weapon.DamageText}  rof={weapon.FireRateText}  mag={weapon.MagazineText}  reload={weapon.ReloadText}  dps={weapon.Stats.CalculatedDps?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"}");
            Console.WriteLine($"  file={weapon.FilePath}");
            foreach (var warning in weapon.Warnings)
            {
                Console.WriteLine($"  WARN: {warning}");
            }

            if (detail is not null)
            {
                foreach (var property in weapon.Properties)
                {
                    Console.WriteLine($"  [{property.AssetRoleLabel}] {property.RawName} = {property.RawValue}  ->  {property.DisplayValue}{(property.Editable ? "  (editable)" : string.Empty)}");
                }
            }
        }

        if (jsonPath is not null)
        {
            var payload = new
            {
                sourcePath = result.SourcePath,
                container = result.Container,
                dataTablesFound = result.DataTablesFound,
                importedPakFiles = result.ImportedPakFiles,
                candidateAssetCount = result.CandidateAssetCount,
                nonWeaponAssetCount = result.NonWeaponAssetCount,
                warnings = result.Warnings,
                issues = result.Issues,
                weapons = result.Weapons.Select(weapon => new
                {
                    id = weapon.Id,
                    displayName = weapon.DisplayName,
                    fileName = weapon.FileName,
                    filePath = weapon.FilePath,
                    relativePath = weapon.RelativePath,
                    contentRelativePath = weapon.ContentRelativePath,
                    className = weapon.ClassName,
                    sha256 = weapon.Sha256,
                    sizeBytes = weapon.SizeBytes,
                    rarity = weapon.Rarity,
                    rarityText = weapon.RarityText,
                    ammoName = weapon.AmmoName,
                    statTableName = weapon.StatTableName,
                    statRowName = weapon.StatRowName,
                    statTableImportPath = weapon.StatTableImportPath,
                    statTablePath = weapon.StatTablePath,
                    hasLinkedStats = weapon.HasLinkedStats,
                    stats = weapon.Stats,
                    rawPropertyCount = weapon.RawPropertyCount,
                    warnings = weapon.Warnings,
                    properties = weapon.Properties.Select(property => new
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
            };
            var fullJsonPath = Path.GetFullPath(jsonPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullJsonPath)!);
            File.WriteAllText(fullJsonPath, JsonSerializer.Serialize(payload, JsonOptions), new UTF8Encoding(false));
            Console.WriteLine($"JSON written: {fullJsonPath}");
        }

        return result.Issues.Count > 0 && result.Weapons.Count == 0 ? 2 : 0;
    }

    private static int Build(string[] args)
    {
        var positional = new List<string>();
        var sets = new List<string>();
        string? weaponOption = null;
        string? replaceWeapon = null;
        string? replaceCustom = null;
        string? editedWid = null;
        string? editedTable = null;
        string? itemJson = null;
        string? name = null;
        int? pakLoadOrder = null;
        string? unrealPakPath = null;
        string? mappingsPath = null;
        string? outputRoot = null;
        string? containerOption = null;
        string? buildFolder = null;
        string? paksFolder = null;

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            string Next()
            {
                if (index + 1 >= args.Length)
                {
                    throw new InvalidOperationException($"Missing value after {argument}.");
                }

                return args[++index];
            }

            switch (argument)
            {
                case "--set":
                    sets.Add(Next());
                    break;
                case "--weapon":
                case "--item":
                    weaponOption = Next();
                    break;
                case "--replace-weapon":
                case "--replace-item":
                    replaceWeapon = Next();
                    break;
                case "--item-json":
                    itemJson = Next();
                    break;
                case "--replace-custom":
                    replaceCustom = Next();
                    break;
                case "--edited-wid":
                    editedWid = Next();
                    break;
                case "--edited-table":
                    editedTable = Next();
                    break;
                case "--name":
                    name = Next();
                    break;
                case "--load-order":
                    if (!int.TryParse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOrder))
                    {
                        throw new InvalidOperationException("--load-order must be a number between 0 and 9999.");
                    }

                    pakLoadOrder = parsedOrder;
                    break;
                case "--unrealpak":
                    unrealPakPath = Next();
                    break;
                case "--mappings":
                case "--usmap":
                    mappingsPath = Next();
                    break;
                case "--out":
                    outputRoot = Next();
                    break;
                case "--container":
                    containerOption = Next();
                    break;
                case "--build-folder":
                    buildFolder = Next();
                    break;
                case "--paks":
                    paksFolder = Next();
                    break;
                default:
                    if (argument.StartsWith("--", StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException($"Unknown option: {argument}");
                    }

                    positional.Add(argument);
                    break;
            }
        }

        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: missing source path. Use: weapons build <assetOrFolder> ...");
            return 1;
        }

        var hasEdited = editedWid is not null || editedTable is not null || itemJson is not null;
        var changeModes = (sets.Count > 0 ? 1 : 0) +
            (replaceWeapon is not null ? 1 : 0) +
            (replaceCustom is not null ? 1 : 0) +
            (hasEdited ? 1 : 0);
        if (changeModes == 0)
        {
            Console.Error.WriteLine(
                "ERROR: nothing to change. Add --set <Property=Value>, --replace-item, --replace-custom, --item-json, or --edited-wid/--edited-table.");
            return 1;
        }

        if (changeModes > 1)
        {
            Console.Error.WriteLine(
                "ERROR: use only one change mode: --set, --replace-item, --replace-custom, --item-json, or --edited-wid/--edited-table.");
            return 1;
        }

        if (itemJson is not null && (editedWid is not null || editedTable is not null))
        {
            Console.Error.WriteLine("ERROR: use --item-json instead of --edited-wid/--edited-table, not both.");
            return 1;
        }

        if (hasEdited && itemJson is null && string.IsNullOrWhiteSpace(editedWid) && string.IsNullOrWhiteSpace(editedTable))
        {
            Console.Error.WriteLine("ERROR: give a file after --edited-wid, --edited-table and/or --item-json.");
            return 1;
        }

        var reader = new WeaponAssetReader { MappingsPath = mappingsPath };
        var scan = reader.Scan(positional[0]);
        foreach (var warning in scan.Warnings)
        {
            Console.Error.WriteLine($"WARN: {warning}");
        }

        if (scan.Issues.Count > 0)
        {
            foreach (var issue in scan.Issues)
            {
                Console.Error.WriteLine($"ERROR: {Path.GetFileName(issue.Path)}: {issue.Message}");
            }
        }

        WeaponRecord? target;
        if (weaponOption is not null)
        {
            target = scan.Weapons.FirstOrDefault(weapon =>
                weapon.Id.Equals(weaponOption, StringComparison.OrdinalIgnoreCase) ||
                weapon.FileName.Equals(weaponOption, StringComparison.OrdinalIgnoreCase));
            if (target is null)
            {
                Console.Error.WriteLine($"ERROR: weapon '{weaponOption}' was not found. Available: {string.Join(", ", scan.Weapons.Select(weapon => weapon.Id))}");
                return 2;
            }
        }
        else if (scan.Weapons.Count == 1)
        {
            target = scan.Weapons[0];
        }
        else if (scan.Weapons.Count == 0)
        {
            Console.Error.WriteLine("ERROR: no readable WID weapon assets were found.");
            return 2;
        }
        else
        {
            Console.Error.WriteLine($"ERROR: multiple weapons found; choose one with --weapon <id>: {string.Join(", ", scan.Weapons.Select(weapon => weapon.Id))}");
            return 1;
        }

        var containerOutput = WeaponContainerOutput.ClassicPak;
        if (containerOption is not null)
        {
            containerOutput = containerOption.ToLowerInvariant() switch
            {
                "classic" or "pak" => WeaponContainerOutput.ClassicPak,
                "iostore" or "zen" => WeaponContainerOutput.IoStore,
                _ => throw new InvalidOperationException($"Unknown container '{containerOption}'. Use classic or iostore."),
            };
        }

        var mode = WeaponReplaceMode.EditProperties;
        WeaponRecord? replacementSource = null;
        var changes = new List<WeaponChange>();
        string? tempImportDirectory = null;
        if (replaceWeapon is not null)
        {
            mode = WeaponReplaceMode.ReplaceWithExisting;
            if (File.Exists(replaceWeapon) && replaceWeapon.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
            {
                replacementSource = WeaponAssetReader.ReadSingleForValidation(replaceWeapon, mappingsPath);
            }
            else
            {
                replacementSource = scan.Weapons.FirstOrDefault(weapon =>
                    weapon.Id.Equals(replaceWeapon, StringComparison.OrdinalIgnoreCase) ||
                    weapon.FileName.Equals(replaceWeapon, StringComparison.OrdinalIgnoreCase));
                if (replacementSource is null)
                {
                    Console.Error.WriteLine($"ERROR: replacement weapon '{replaceWeapon}' was not found in the scan. Use its WID id, its .uasset path, or scan a folder that contains it.");
                    return 2;
                }
            }

            changes = WeaponModPlanner.PlanReplacementChanges(target, replacementSource, mode).ToList();
        }
        else if (replaceCustom is not null)
        {
            mode = WeaponReplaceMode.CustomAsset;
            replacementSource = WeaponAssetReader.ReadSingleForValidation(replaceCustom, mappingsPath);
            changes = WeaponModPlanner.PlanReplacementChanges(target, replacementSource, mode).ToList();
        }
        else if (hasEdited)
        {
            mode = WeaponReplaceMode.UAssetGuiEdited;
            try
            {
                if (itemJson is not null)
                {
                    tempImportDirectory = Path.Combine(Path.GetTempPath(), "ofmt-item-json", Guid.NewGuid().ToString("N"));
                    var imported = ItemJsonService.ImportJson(
                        itemJson,
                        Path.Combine(tempImportDirectory, target.Id + ".uasset"),
                        splitExports: true);
                    editedWid = imported.OutputAssetPath;
                    Console.WriteLine($"Item JSON imported: {imported.JsonPath} -> {imported.OutputAssetPath} ({imported.ClassName})");
                }

                var prepared = WeaponEditedAssetInspector.Prepare(
                    target,
                    string.IsNullOrWhiteSpace(editedWid) ? null : editedWid,
                    string.IsNullOrWhiteSpace(editedTable) ? null : editedTable,
                    mappingsPath);
                editedWid = prepared.WeaponPath;
                editedTable = prepared.TablePath;
                changes = prepared.Changes.ToList();
                foreach (var warning in WeaponEditedAssetInspector.CollectWarnings(target, prepared.Weapon, prepared.TableRowProperties is not null))
                {
                    Console.WriteLine($"WARN: {warning}");
                }
            }
            catch
            {
                CleanupTempImportDirectory(tempImportDirectory);
                tempImportDirectory = null;
                throw;
            }
        }
        else
        {
            foreach (var set in sets)
            {
                var equals = set.IndexOf('=');
                if (equals <= 0)
                {
                    throw new InvalidOperationException($"Invalid --set value '{set}'. Use Property=Value or Role.Property=Value.");
                }

                var key = set[..equals].Trim();
                var value = set[(equals + 1)..].Trim();
                var role = string.Empty;
                var propertyName = key;
                var dot = key.LastIndexOf('.');
                if (dot > 0 && WeaponModPlanner.NormalizeRole(key[..dot]) is not null)
                {
                    role = key[..dot];
                    propertyName = key[(dot + 1)..];
                }

                if (role.Length == 0)
                {
                    var matches = target.Properties.Where(property => property.RawName.Equals(propertyName, StringComparison.Ordinal)).ToList();
                    if (matches.Count == 0)
                    {
                        throw new InvalidOperationException($"Property '{propertyName}' was not found in '{target.Id}'. Use Role.Property to be explicit.");
                    }

                    if (matches.Count > 1)
                    {
                        throw new InvalidOperationException($"Property '{propertyName}' exists in more than one asset; use Weapon.{propertyName} or Stats.{propertyName}.");
                    }

                    role = matches[0].AssetRole;
                }

                var change = WeaponModPlanner.PrepareChange(target, new WeaponPropertyEdit(role, propertyName, value));
                changes.Add(change);
            }
        }

        if ((mode is WeaponReplaceMode.ReplaceWithExisting or WeaponReplaceMode.CustomAsset) && replacementSource is null)
        {
            Console.Error.WriteLine("ERROR: replacement source was not resolved.");
            return 2;
        }

        var settings = AppSettings.Load();
        var workspace = string.IsNullOrWhiteSpace(outputRoot)
            ? (string.IsNullOrWhiteSpace(settings.WorkspaceRoot)
                ? Path.Combine(Environment.CurrentDirectory, "artifacts", "phase4", "weapon_mods")
                : Path.GetFullPath(settings.WorkspaceRoot!))
            : Path.GetFullPath(outputRoot);
        if (string.IsNullOrWhiteSpace(buildFolder))
        {
            buildFolder = settings.GameBuildPath;
        }

        if (string.IsNullOrWhiteSpace(paksFolder))
        {
            paksFolder = settings.PaksFolder;
        }
        var request = new WeaponModRequest
        {
            Target = target,
            Mode = mode,
            Changes = changes,
            ReplacementSource = replacementSource,
            CustomAssetPath = replaceCustom,
            EditedWeaponPath = editedWid,
            EditedDataTablePath = editedTable,
            ModName = name ?? $"OFMT_{target.Id}",
            PakLoadOrder = pakLoadOrder,
            WorkspaceRoot = workspace,
            ContainerOutput = containerOutput,
            BuildFolderPath = buildFolder,
            RepakPath = settings.RepakPath,
            MappingsPath = mappingsPath ?? settings.MappingsPath,
            UnrealPakPath = unrealPakPath ?? settings.UnrealPakPath,
            RetocPath = settings.RetocPath,
        };

        Console.WriteLine($"Target: {target.Id} ({target.FileName})");
        Console.WriteLine($"Mode: {mode}  ·  Container: {containerOutput}");
        Console.WriteLine("Diff (old → new, preview before writing):");
        for (var index = 0; index < changes.Count; index++)
        {
            var change = changes[index];
            Console.WriteLine($"  {index + 1}. [{change.AssetRoleLabel}] {change.DisplayLine}");
            Console.WriteLine($"     {change.DetailLine}");
        }

        WeaponModResult result;
        try
        {
            result = new WeaponModBuilder().Build(request);
        }
        finally
        {
            CleanupTempImportDirectory(tempImportDirectory);
        }

        Console.WriteLine();
        Console.WriteLine($"Mod: {result.PakBaseName} ({result.Changes.Count} verified change(s))");
        Console.WriteLine($"Workspace: {result.WorkspaceDirectory}");
        Console.WriteLine($"Output: {result.OutputDirectory}");
        Console.WriteLine($"Primary package: {result.PrimaryOutputPath}");
        Console.WriteLine($"Manifest: {result.ManifestPath}");
        Console.WriteLine($"Backup: {result.BackupDirectory}");
        foreach (var line in result.Verification)
        {
            Console.WriteLine($"VERIFY: {line}");
        }

        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"WARN: {warning}");
        }

        if (!string.IsNullOrWhiteSpace(paksFolder))
        {
            var deployment = new WeaponDeploymentService().Deploy(result, paksFolder);
            Console.WriteLine($"Deployed to: {deployment.PaksFolder}");
            foreach (var file in deployment.DeployedFiles)
            {
                Console.WriteLine($"  {file}");
            }

            foreach (var line in deployment.Verification)
            {
                Console.WriteLine($"DEPLOY: {line}");
            }
        }
        else
        {
            Console.WriteLine("Deploy skipped: no --paks folder given or configured in Settings → PATHS & TOOLS. Original files were never modified.");
        }

        return 0;
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"Unknown weapons command: {command}");
        PrintHelp();
        return 1;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            OFMT weapons CLI (local files only; no game files are downloaded)

            weapons inspect <path>
                Inspect a build/Paks/export folder: loose .uasset, classic .pak, IoStore .utoc/.ucas, version evidence.

            weapons scan <assetOrFolder> [--json <file>] [--detail <weaponId>]
                Read WID_* weapon assets and linked stat DataTable rows; print raw and readable values.

            weapons build <assetOrFolder> [--weapon <id>] ...
                --edited-wid <file.uasset>        UAssetGUI-edited weapon WID saved as a separate file
                --edited-table <file.uasset>      UAssetGUI-edited DataTable saved as a separate file
                                                  (needs the original linked DataTable/row in the scan; can be combined with --edited-wid)
                --set <Property=Value>            edit a property in OFMT (for example DmgMid=99.5 or Stats.DmgMid=99.5)
                --set <Role.Property=Value>       Weapon.Rarity=Legendary, Stats.ClipSize=45, etc.
                --replace-weapon <idOrFile>       insert another scanned/existing weapon WID at the target slot
                --replace-custom <file.uasset>    insert your own weapon WID at the target slot
                --name <modName>                  output name; *_P is appended once (default OFMT_<weaponId>)
                --load-order <n>                  optional pakchunk number 0-9999 -> pakchunk<n>_<name>_P.pak
                --unrealpak <UnrealPak.exe>       optional UE 4.26 UnrealPak instead of the built-in packer
                --mappings <file.usmap>           optional mappings for unversioned assets
                --out <workspaceDir>              workspace root (default artifacts/phase4/weapon_mods)
                --container classic|iostore       classic V8B .pak (default) or retoc IoStore container
                --build-folder <path>             optional build folder to check container type and warn on mismatch
                --paks <PaksFolder>               deploy the new *_P files into this folder (never overwrites)

            UAssetGUI workflow (main path when you edit assets in UAssetGUI):
              1. Export the original WID_*.uasset and the linked DataTable (for example AthenaRangedWeapons.uasset).
              2. Open and edit them in UAssetGUI, save as separate .uasset (+ .uexp) files; do not overwrite the originals.
              3. Run: weapons build <originalExportFolder> --weapon <weaponId> --edited-wid <editedWid.uasset>
                      [--edited-table <editedTable.uasset>] --name MyMod --out <workspace> [--paks <PaksFolder>]
              OFMT validates the files, prints the diff, backs up, renames exports if needed, roundtrip-verifies, and builds/deploys the package.

            Workflow: diff is printed before writing; edits are staged in a fresh workspace; originals are backed up
            and SHA-256 checked; output is verified by reading the staged assets and the built package back.
            """);
    }

    private static void CleanupTempImportDirectory(string? directory)
    {
        if (directory is null || !Directory.Exists(directory))
        {
            return;
        }

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Temp JSON import cleanup is best effort.
        }
    }

    private static bool IsHelp(string value) => value is "-h" or "--help" or "/?" or "help";
}
