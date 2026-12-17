using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofmt.Weapons.Models;
using UAssetAPI;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

public sealed class WeaponModBuilder
{
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public WeaponModResult Build(WeaponModRequest request)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.WorkspaceRoot))
        {
            throw new ArgumentException("A workspace root is required.", nameof(request));
        }

        var target = request.Target ?? throw new ArgumentException("A target weapon is required.", nameof(request));
        if (!File.Exists(target.FilePath))
        {
            throw new FileNotFoundException($"Target weapon file not found: {target.FilePath}", target.FilePath);
        }

        if (!target.Supported)
        {
            throw new InvalidOperationException(
                $"Item '{target.Id}' ({target.ClassName}) is marked as not supported: {target.SupportNote ?? "unknown item kind"} Nothing was written.");
        }

        if (string.IsNullOrWhiteSpace(target.ContentRelativePath))
        {
            throw new InvalidOperationException("Target item has no content-relative path.");
        }

        var itemNoun = target.ItemKind == ItemKind.Weapon ? "weapon" : "item";

        if (request.ContainerOutput == WeaponContainerOutput.IoStore && request.UseSeparateExportFiles == false)
        {
            throw new InvalidOperationException("IoStore output requires split .uasset/.uexp exports.");
        }

        var cleanModName = NormalizeModName(request.ModName, $"OFMT_{target.Id}");
        var pakBaseName = BuildPakBaseName(cleanModName, request.PakLoadOrder);

        var warnings = new List<string>();
        var verification = new List<string>();
        var backups = new List<BackupRecord>();
        var originalHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var changes = new List<WeaponChange>();
        string? statTablePath = null;
        string? sourcePath = null;
        List<WeaponChange> editChanges = [];
        WeaponRecord? replacementFresh = null;
        WeaponRecord? editedWeaponFresh = null;
        IReadOnlyList<WeaponProperty>? editedTableProperties = null;
        string? editedWeaponPath = null;
        string? editedTablePath = null;

        // Validate the whole request before creating any folder or writing any byte.
        if (request.Mode == WeaponReplaceMode.EditProperties)
        {
            var validated = new List<WeaponChange>();
            var statsTableMissing = !target.HasLinkedStats || string.IsNullOrWhiteSpace(target.StatTablePath) ||
                !File.Exists(target.StatTablePath) || string.IsNullOrWhiteSpace(target.StatRowName);
            foreach (var change in request.Changes)
            {
                var role = WeaponModPlanner.NormalizeRole(change.AssetRole);
                if (role is null)
                {
                    throw new InvalidOperationException($"Unknown asset role '{change.AssetRole}' in change '{change.PropertyName}'.");
                }

                if (role == WeaponRoles.Stats && statsTableMissing)
                {
                    throw new InvalidOperationException(
                        "Stat properties cannot be edited because the linked stat table/row is not loaded. " +
                        "Place the matching DataTable (for example AthenaRangedWeapons.uasset) next to the WIDs and scan again. Nothing was written.");
                }

                validated.Add(WeaponModPlanner.PrepareChange(target, new WeaponPropertyEdit(role, change.PropertyName, change.NewRaw)));
            }

            if (validated.Count == 0)
            {
                throw new InvalidOperationException("Add at least one property change before building a mod.");
            }

            var duplicate = validated.GroupBy(change => $"{change.AssetRole}|{change.PropertyName}", StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate is not null)
            {
                throw new InvalidOperationException($"Property '{duplicate.Key}' is changed more than once.");
            }

            if (validated.Any(change => change.AssetRole == WeaponRoles.Stats))
            {
                if (!target.HasLinkedStats || string.IsNullOrWhiteSpace(target.StatTablePath) || !File.Exists(target.StatTablePath) ||
                    string.IsNullOrWhiteSpace(target.StatRowName))
                {
                    throw new InvalidOperationException(
                        "Stat properties cannot be edited because the linked stat table/row is not loaded. " +
                        "Place the matching DataTable (for example AthenaRangedWeapons.uasset) next to the WIDs and scan again.");
                }

                try
                {
                    var checkTable = UAssetSession.OpenDataTable(target.StatTablePath, request.MappingsPath);
                    if (checkTable.FindRow(target.StatRowName) is null)
                    {
                        throw new InvalidOperationException(
                            $"Row '{target.StatRowName}' was not found in '{Path.GetFileName(target.StatTablePath)}'. Nothing was written.");
                    }
                }
                catch (Exception exception) when (exception is InvalidDataException or FormatException or IOException or UnauthorizedAccessException)
                {
                    throw new InvalidOperationException(
                        $"Linked stat table '{Path.GetFileName(target.StatTablePath)}' could not be prepared: {exception.Message} Nothing was written.",
                        exception);
                }
            }

            editChanges = validated;
            changes.AddRange(validated);
        }
        else if (request.Mode == WeaponReplaceMode.ReplaceWithExisting || request.Mode == WeaponReplaceMode.CustomAsset)
        {
            WeaponRecord selectedRecord;
            if (request.Mode == WeaponReplaceMode.ReplaceWithExisting)
            {
                var selected = request.ReplacementSource
                    ?? throw new InvalidOperationException("Select another scanned weapon asset for replacement.");
                sourcePath = Path.GetFullPath(selected.FilePath);
                if (!File.Exists(sourcePath))
                {
                    throw new FileNotFoundException($"Replacement weapon file not found: {sourcePath}", sourcePath);
                }

                var fresh = WeaponAssetReader.ReadSingleForValidation(sourcePath, request.MappingsPath);
                selectedRecord = selected.Sha256.Equals(fresh.Sha256, StringComparison.OrdinalIgnoreCase) ? selected : fresh;
                replacementFresh = fresh;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(request.CustomAssetPath))
                {
                    throw new InvalidOperationException("Select a custom .uasset file to insert.");
                }

                sourcePath = Path.GetFullPath(request.CustomAssetPath);
                if (!File.Exists(sourcePath))
                {
                    throw new FileNotFoundException($"Custom asset file not found: {sourcePath}", sourcePath);
                }

                if (!sourcePath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("A custom weapon asset must be a .uasset file.");
                }

                selectedRecord = WeaponAssetReader.ReadSingleForValidation(sourcePath, request.MappingsPath);
                replacementFresh = selectedRecord;
            }

            WeaponEditedAssetInspector.RequireSupported(replacementFresh, "replacement source");

            if (PathsEqual(sourcePath!, target.FilePath))
            {
                throw new InvalidOperationException("The replacement source is the target file itself. Choose a different asset.");
            }

            if (replacementFresh.Sha256.Equals(target.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The replacement source has identical content to the target weapon.");
            }

            var diffSource = selectedRecord.Sha256.Equals(replacementFresh.Sha256, StringComparison.OrdinalIgnoreCase)
                ? selectedRecord
                : replacementFresh;
            changes.AddRange(WeaponModPlanner.PlanReplacementChanges(target, diffSource, request.Mode));
        }
        else if (request.Mode == WeaponReplaceMode.UAssetGuiEdited)
        {
            var prepared = WeaponEditedAssetInspector.Prepare(target, request.EditedWeaponPath, request.EditedDataTablePath, request.MappingsPath);
            editedWeaponPath = prepared.WeaponPath;
            editedWeaponFresh = prepared.Weapon;
            editedTablePath = prepared.TablePath;
            editedTableProperties = prepared.TableRowProperties;
            changes.AddRange(prepared.Changes);
        }
        else
        {
            throw new InvalidOperationException($"Unsupported replace mode: {request.Mode}");
        }

        var workspaceRoot = Path.GetFullPath(request.WorkspaceRoot);
        var workDirectory = CreateWorkDirectory(workspaceRoot, cleanModName);
        var stagingDirectory = Path.Combine(workDirectory, "Staging");
        var backupDirectory = Path.Combine(workDirectory, "Backup");
        var outputDirectory = Path.Combine(workDirectory, "Output");
        Directory.CreateDirectory(stagingDirectory);
        Directory.CreateDirectory(backupDirectory);
        Directory.CreateDirectory(outputDirectory);

        if (request.Mode == WeaponReplaceMode.EditProperties)
        {
            RecordOriginalHash(target.FilePath, originalHashes);
            backups.AddRange(BackupCompanions(target.FilePath, backupDirectory, target.ContentRelativePath));
            verification.Add($"Original weapon backed up: {Path.GetFileName(target.FilePath)}");

            var weaponChanges = editChanges.Where(change => change.AssetRole == WeaponRoles.Weapon).ToList();
            var statChanges = editChanges.Where(change => change.AssetRole == WeaponRoles.Stats).ToList();

            if (weaponChanges.Count > 0)
            {
                StagePropertyEdits(target, weaponChanges, stagingDirectory, verification, request.MappingsPath);
            }

            if (statChanges.Count > 0)
            {
                statTablePath = target.StatTablePath!;
                var tableRelative = !string.IsNullOrWhiteSpace(target.StatTableContentRelativePath)
                    ? target.StatTableContentRelativePath!
                    : WeaponAssetReader.GetContentRelativePath(statTablePath);
                RecordOriginalHash(statTablePath, originalHashes);
                backups.AddRange(BackupCompanions(statTablePath, backupDirectory, tableRelative));
                verification.Add($"Original stat table backed up: {Path.GetFileName(statTablePath)}");
                StagePropertyEdits(target, statChanges, stagingDirectory, verification, request.MappingsPath);
            }
        }
        else if (request.Mode is WeaponReplaceMode.ReplaceWithExisting or WeaponReplaceMode.CustomAsset)
        {
            RecordOriginalHash(target.FilePath, originalHashes);
            RecordOriginalHash(sourcePath!, originalHashes);
            backups.AddRange(BackupCompanions(target.FilePath, backupDirectory, target.ContentRelativePath));
            backups.AddRange(BackupCompanions(sourcePath!, backupDirectory, null, "Source"));

            StageReplacement(target, replacementFresh!, stagingDirectory, verification, warnings, request.MappingsPath);

            if (!replacementFresh!.ClassName.Equals(target.ClassName, StringComparison.Ordinal))
            {
                warnings.Add(
                    $"Replacement class '{replacementFresh.ClassName}' differs from target class '{target.ClassName}'. " +
                    $"The package is valid, but in-game behavior with a different {itemNoun} class is unverified.");
            }

            foreach (var companionExtension in new[] { ".ubulk", ".uptnl" })
            {
                var companion = Path.ChangeExtension(sourcePath!, companionExtension);
                if (File.Exists(companion))
                {
                    warnings.Add(
                        $"Source has companion file '{Path.GetFileName(companion)}'. Bulk-data companions are not packed; " +
                        $"item definitions usually do not need them, but verify this asset in-game.");
                }
            }
        }
        else
        {
            verification.Add(
                "Source mode: UAssetGUI-edited assets (externally edited files are validated, backed up and packaged under the original target paths).");

            if (editedWeaponFresh is not null)
            {
                RecordOriginalHash(target.FilePath, originalHashes);
                RecordOriginalHash(editedWeaponPath!, originalHashes);
                backups.AddRange(BackupCompanions(target.FilePath, backupDirectory, target.ContentRelativePath));
                backups.AddRange(BackupCompanions(editedWeaponPath!, backupDirectory, null, Path.Combine("UAssetGUI", "Weapon")));
                verification.Add($"Original weapon backed up: {Path.GetFileName(target.FilePath)}");
                verification.Add($"Edited weapon source copied to backup: {Path.GetFileName(editedWeaponPath!)}");

                StageEditedWeapon(target, editedWeaponPath!, editedWeaponFresh, stagingDirectory, verification, request.MappingsPath);
                warnings.AddRange(WeaponEditedAssetInspector.CollectWarnings(target, editedWeaponFresh, editedTableProperties is not null));
            }

            if (editedTableProperties is not null)
            {
                var tablePath = target.StatTablePath
                    ?? throw new InvalidOperationException("Target has no linked stat table file.");
                var tableRelative = !string.IsNullOrWhiteSpace(target.StatTableContentRelativePath)
                    ? target.StatTableContentRelativePath!
                    : WeaponAssetReader.GetContentRelativePath(tablePath);
                RecordOriginalHash(tablePath, originalHashes);
                RecordOriginalHash(editedTablePath!, originalHashes);
                backups.AddRange(BackupCompanions(tablePath, backupDirectory, tableRelative));
                backups.AddRange(BackupCompanions(editedTablePath!, backupDirectory, null, Path.Combine("UAssetGUI", "DataTable")));
                verification.Add($"Original stat table backed up: {Path.GetFileName(tablePath)}");
                verification.Add($"Edited stat table source copied to backup: {Path.GetFileName(editedTablePath!)}");

                StageEditedDataTable(target, editedTablePath!, tableRelative, stagingDirectory, verification, request.MappingsPath);
            }

            foreach (var editedSource in new[] { editedWeaponPath, editedTablePath }.Where(path => path is not null))
            {
                foreach (var companionExtension in new[] { ".ubulk", ".uptnl" })
                {
                    var companion = Path.ChangeExtension(editedSource!, companionExtension);
                    if (File.Exists(companion))
                    {
                        warnings.Add(
                            $"Edited source has companion file '{Path.GetFileName(companion)}'. Bulk-data companions are not packed; " +
                            "verify this asset in-game.");
                    }
                }
            }

            warnings.Add(
                "UAssetGUI-edited assets were supplied by the user. OFMT validated parsing, staged roundtrip and package integrity; " +
                "loading on a real Fortnite 14.60 build is still unverified.");
        }

        StageRawAssets(request.RawAssets, stagingDirectory, verification, warnings, changes);

        var preflight = ModPackagePreflight.Run(new ModPreflightRequest(
            cleanModName,
            stagingDirectory,
            request.ContainerOutput,
            changes,
            Target: target,
            MappingsPath: request.MappingsPath,
            PakLoadOrder: request.PakLoadOrder));
        if (!preflight.Passed)
        {
            throw new InvalidOperationException($"Preflight failed before packing: {preflight.Summary} Nothing was packed.");
        }

        verification.Add(preflight.Summary);
        string? pakPath = null;
        string? utocPath = null;
        string? ucasPath = null;
        IReadOnlyList<string> outputFiles;
        string? repakPath = null;
        string? retocPath = null;

        if (request.ContainerOutput == WeaponContainerOutput.IoStore)
        {
            var ioStore = IoStorePackService.CreateIoStoreContainer(stagingDirectory, outputDirectory, pakBaseName, request.RetocPath);
            pakPath = ioStore.PakPath;
            utocPath = ioStore.UtocPath;
            ucasPath = ioStore.UcasPath;
            outputFiles = ioStore.OutputFiles;
            retocPath = ioStore.RetocPath;
            verification.AddRange(ioStore.Verification);
            warnings.Add(
                "IoStore output was built with retoc to-zen --version UE4_26 from split exports and checked with retoc info/list. " +
                "Loading this container in a real Fortnite 14.60 build is unverified; deploy only into a local test build.");
        }
        else
        {
            var pakOutput = Path.Combine(outputDirectory, pakBaseName + ".pak");
            var classic = PakPackService.CreateClassicPak(stagingDirectory, pakOutput, request.RepakPath, request.UnrealPakPath);
            pakPath = classic.PakPath;
            outputFiles = [classic.PakPath];
            repakPath = classic.RepakPath;
            verification.AddRange(classic.Verification);
        }

        if (!string.IsNullOrWhiteSpace(request.BuildFolderPath))
        {
            AddBuildFolderWarnings(request.BuildFolderPath!, request.ContainerOutput, warnings);
        }

        VerifyOriginalsUnchanged(originalHashes, verification);

        var allStagedFiles = Directory.EnumerateFiles(stagingDirectory, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var outputRecords = outputFiles
            .Where(File.Exists)
            .Select(path => new OutputFileRecord(Path.GetFileName(path), Path.GetFullPath(path), new FileInfo(path).Length, PakPackService.ComputeSha256(path)))
            .ToList();
        var manifestPath = Path.Combine(workDirectory, "manifest.json");
        var changesPath = Path.Combine(workDirectory, "changes.diff.txt");
        object? editedWeaponManifest = editedWeaponPath is null
            ? null
            : new { path = editedWeaponPath, sha256 = WeaponAssetReader.ComputeSha256(editedWeaponPath) };
        object? editedTableManifest = editedTablePath is null
            ? null
            : new { path = editedTablePath, sha256 = WeaponAssetReader.ComputeSha256(editedTablePath) };
        var manifest = new
        {
            schema = "ofmt.weapon-mod/1",
            generatedUtc = DateTimeOffset.UtcNow,
            tool = "OFMT Phase 5 item studio",
            modName = cleanModName,
            pakBaseName,
            containerOutput = request.ContainerOutput.ToString(),
            replaceMode = request.Mode.ToString(),
            workspaceDirectory = workDirectory,
            stagingDirectory,
            backupDirectory,
            outputDirectory,
            target = new
            {
                target.Id,
                target.DisplayName,
                itemKind = target.ItemKind.ToString(),
                target.FilePath,
                target.ContentRelativePath,
                target.ClassName,
                target.Sha256,
                target.StatTableName,
                target.StatRowName,
                target.StatTablePath,
            },
            source = sourcePath is null
                ? null
                : new { path = sourcePath, sha256 = PakPackService.ComputeSha256(sourcePath) },
            editedAssets = request.Mode == WeaponReplaceMode.UAssetGuiEdited
                ? new { weapon = editedWeaponManifest, dataTable = editedTableManifest }
                : null,
            isolatedForTest = false,
            insertedRawAssets = request.RawAssets.Count == 0
                ? null
                : request.RawAssets.Select(raw => new
                {
                    raw.Id,
                    raw.AssetName,
                    raw.Kind,
                    raw.ContentPath,
                    raw.LibraryRoot,
                    files = raw.Files.Select(file => new
                    {
                        path = file,
                        sha256 = File.Exists(Path.Combine(raw.LibraryRoot, file.Replace('/', Path.DirectorySeparatorChar)))
                            ? PakPackService.ComputeSha256(Path.Combine(raw.LibraryRoot, file.Replace('/', Path.DirectorySeparatorChar)))
                            : null,
                    }).ToList(),
                }).ToList(),
            changes,
            backups,
            stagedFiles = allStagedFiles.Select(path => new
            {
                path = Path.GetRelativePath(stagingDirectory, path).Replace('\\', '/'),
                bytes = new FileInfo(path).Length,
                sha256 = PakPackService.ComputeSha256(path),
            }).ToList(),
            outputs = outputRecords,
            verification,
            warnings,
            externalTools = new
            {
                repak = repakPath,
                retoc = retocPath,
                retocRole = request.ContainerOutput == WeaponContainerOutput.IoStore ? IoStorePackService.RetocVersionArgument : null,
            },
            notes = new[]
            {
                "Original target files are never written by OFMT; all edits go to Staging/ and outputs go to Output/.",
                "Fortnite 14.60 real-build compatibility is unverified without a real 14.60 build and real weapon assets.",
                "Fixtures generated by tools/Ofmt.WeaponFixtureGenerator are synthetic UE 4.26 assets, not game content.",
                "Mode UAssetGuiEdited accepts externally edited WID/DataTable files only as separate copies; exports are renamed to the target package names when needed and verified by a split-export roundtrip before packaging.",
            },
        };
        var manifestJson = JsonSerializer.Serialize(manifest, ManifestJsonOptions);
        File.WriteAllText(manifestPath, manifestJson, new UTF8Encoding(false));

        var diffText = new StringBuilder();
        diffText.AppendLine($"OFMT weapon mod: {pakBaseName}");
        diffText.AppendLine($"Target: {target.Id} ({target.FileName})");
        diffText.AppendLine($"Mode: {request.Mode}");
        diffText.AppendLine($"Container: {request.ContainerOutput}");
        diffText.AppendLine();
        for (var index = 0; index < changes.Count; index++)
        {
            var change = changes[index];
            diffText.AppendLine($"{index + 1}. [{change.AssetRoleLabel}] {change.DisplayLine}");
            diffText.AppendLine($"   {change.DetailLine}");
        }

        File.WriteAllText(changesPath, diffText.ToString(), new UTF8Encoding(false));

        return new WeaponModResult(
            cleanModName,
            pakBaseName,
            workDirectory,
            stagingDirectory,
            backupDirectory,
            outputDirectory,
            pakPath,
            utocPath,
            ucasPath,
            outputFiles,
            manifestPath,
            changes,
            warnings,
            verification,
            request.ContainerOutput);
    }

    private static void StageRawAssets(
        IReadOnlyList<RawAssetInsertion> rawAssets,
        string stagingDirectory,
        List<string> verification,
        List<string> warnings,
        List<WeaponChange> changes)
    {
        if (rawAssets is null || rawAssets.Count == 0)
        {
            return;
        }

        var seenContent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in rawAssets)
        {
            if (string.IsNullOrWhiteSpace(raw.ContentPath) || string.IsNullOrWhiteSpace(raw.LibraryRoot) || raw.Files.Count == 0)
            {
                throw new InvalidOperationException($"Inserted raw asset '{raw.AssetName}' has no content path or cooked files. Nothing was written.");
            }

            if (!seenContent.Add(raw.ContentPath))
            {
                throw new InvalidOperationException($"Raw asset '{raw.ContentPath}' is inserted more than once.");
            }

            var libraryRoot = Path.GetFullPath(raw.LibraryRoot);
            if (!Directory.Exists(libraryRoot))
            {
                throw new DirectoryNotFoundException(
                    $"Cooked raw asset '{raw.AssetName}' is no longer in the raw library ({libraryRoot}). Re-cook it in Raw Assets / Cooking. Nothing was written.");
            }

            var staged = new List<string>();
            foreach (var relative in raw.Files)
            {
                var normalized = relative.Replace('\\', '/').TrimStart('/');
                if (normalized.Length == 0 || normalized.Contains(':') || normalized.Split('/').Any(part => part is ".." or "."))
                {
                    throw new InvalidOperationException($"Refusing unsafe raw asset file path '{relative}' for '{raw.AssetName}'.");
                }

                var source = Path.GetFullPath(Path.Combine(libraryRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));
                var rootWithSeparator = libraryRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!source.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Raw asset file escapes its library folder: '{relative}'.");
                }

                if (!File.Exists(source))
                {
                    throw new FileNotFoundException(
                        $"Cooked file for raw asset '{raw.AssetName}' is missing: {source}. Re-cook the asset. Nothing was written.", source);
                }

                var destination = GetStagePath(stagingDirectory, normalized);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source, destination, overwrite: true);
                staged.Add(normalized);
            }

            if (!staged.Any(path => path.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"Raw asset '{raw.AssetName}' has no cooked .uasset file. Nothing was written.");
            }

            verification.Add(
                $"Cooked raw asset merged: '{raw.AssetName}' ({raw.Kind}) → FortniteGame/Content/{staged[0]} ({staged.Count} cooked file(s), package '{raw.ContentPath}').");
            warnings.Add(
                $"Inserted raw asset '{raw.AssetName}' is staged under {raw.ContentPath}. It is packed into this mod package, but the item's references are not rewritten automatically — reference it in an edited item/table or custom asset.");
            changes.Add(new WeaponChange(
                "RawAsset",
                raw.AssetName,
                $"Raw asset {raw.Kind}",
                "not in mod",
                raw.ContentPath,
                "not in mod",
                $"{raw.ContentPath} ({staged.Count} file(s))",
                $"Merged from raw library: {raw.LibraryRoot}"));
        }
    }

    /// <summary>
    /// Builds the pak base name. Without a load order it keeps the classic &lt;Name&gt;_P form;
    /// with a load order OFMT prefixes pakchunk&lt;n&gt;_ and always ends with _P.
    /// </summary>
    public static string BuildPakBaseName(string? requestedModName, int? loadOrder)
    {
        var clean = NormalizeModName(requestedModName, "OFMT_WeaponMod");
        if (loadOrder is int order)
        {
            if (order is < 0 or > 9999)
            {
                throw new InvalidOperationException("Pak load order must be between 0 and 9999 (for example 99).");
            }

            var withoutPrefix = System.Text.RegularExpressions.Regex.Replace(clean, @"^pakchunk\d+_?", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            withoutPrefix = withoutPrefix.Trim('_');
            if (withoutPrefix.Length == 0)
            {
                withoutPrefix = "OFMT_WeaponMod";
            }

            return $"pakchunk{order}_{withoutPrefix}_P";
        }

        return clean + "_P";
    }

    public static string NormalizeModName(string? requested, string fallback)
    {
        var raw = string.IsNullOrWhiteSpace(requested) ? fallback : requested.Trim();
        var builder = new StringBuilder(raw.Length);
        foreach (var character in raw)
        {
            builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
        }

        var clean = builder.ToString().Trim('_');
        while (clean.EndsWith("_P", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[..^2].TrimEnd('_');
        }

        if (clean.Length == 0)
        {
            clean = "OFMT_WeaponMod";
        }

        if (clean.Length > 80)
        {
            clean = clean[..80];
        }

        return clean;
    }

    private static string CreateWorkDirectory(string workspaceRoot, string cleanModName)
    {
        Directory.CreateDirectory(workspaceRoot);
        var baseName = $"{cleanModName}_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}";
        var candidate = Path.Combine(workspaceRoot, baseName);
        var suffix = 1;
        while (Directory.Exists(candidate))
        {
            candidate = Path.Combine(workspaceRoot, $"{baseName}_{suffix++}");
        }

        Directory.CreateDirectory(candidate);
        return candidate;
    }

    private static string StagePropertyEdits(
        WeaponRecord target,
        List<WeaponChange> changes,
        string stagingDirectory,
        List<string> verification,
        string? mappingsPath = null)
    {
        var isStats = changes[0].AssetRole == WeaponRoles.Stats;
        var itemNoun = target.ItemKind == ItemKind.Weapon ? "weapon" : "item";
        if (changes.Any(change => change.AssetRole != changes[0].AssetRole))
        {
            throw new InvalidOperationException("A staging write cannot mix weapon and stat table changes.");
        }

        UAssetSession session;
        List<PropertyData> properties;
        string contentRelative;
        string sourcePath;
        if (isStats)
        {
            sourcePath = target.StatTablePath
                ?? throw new InvalidOperationException("Target has no linked stat table file.");
            session = UAssetSession.OpenDataTable(sourcePath, mappingsPath);
            var row = session.FindRow(target.StatRowName)
                ?? throw new InvalidOperationException(
                    $"Row '{target.StatRowName}' was not found in '{Path.GetFileName(sourcePath)}'.");
            properties = row.Value;
            contentRelative = !string.IsNullOrWhiteSpace(target.StatTableContentRelativePath)
                ? target.StatTableContentRelativePath!
                : WeaponAssetReader.GetContentRelativePath(sourcePath);
        }
        else
        {
            sourcePath = target.FilePath;
            session = UAssetSession.OpenItem(sourcePath, mappingsPath);
            properties = session.NormalExport.Data;
            contentRelative = target.ContentRelativePath;
        }

        foreach (var change in changes)
        {
            var property = properties.FirstOrDefault(candidate => candidate.Name.ToString().Equals(change.PropertyName, StringComparison.Ordinal))
                ?? throw new InvalidOperationException(
                    $"Property '{change.PropertyName}' was not found when staging '{Path.GetFileName(sourcePath)}'.");
            ApplyEdit(session.Asset, property, change);
        }

        var stagePath = GetStagePath(stagingDirectory, contentRelative);
        WriteSplit(session, stagePath);

        if (isStats)
        {
            var staged = UAssetSession.OpenDataTable(stagePath, mappingsPath);
            var stagedRow = staged.FindRow(target.StatRowName)
                ?? throw new InvalidDataException($"Verification failed: row '{target.StatRowName}' is missing after rewrite.");
            foreach (var change in changes)
            {
                var stagedProperty = stagedRow.Value.FirstOrDefault(candidate =>
                    candidate.Name.ToString().Equals(change.PropertyName, StringComparison.Ordinal))
                    ?? throw new InvalidDataException($"Verification failed: property '{change.PropertyName}' is missing after rewrite.");
                var raw = ReadRawValue(stagedProperty);
                if (!raw.Equals(change.NewRaw, StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        $"Verification failed for {change.PropertyName}: wrote '{change.NewRaw}', read back '{raw}'.");
                }
            }

            if (staged.PrimaryExport.ObjectName.ToString() != Path.GetFileNameWithoutExtension(sourcePath))
            {
                throw new InvalidDataException("Verification failed: DataTable export name changed unexpectedly.");
            }

            verification.Add(
                $"Roundtrip stat table '{Path.GetFileName(stagePath)}': re-read OK, export '{staged.PrimaryExport.ObjectName}', " +
                $"{changes.Count} change(s) verified ({string.Join(", ", changes.Select(change => $"{change.PropertyName}={change.NewRaw}"))}).");
        }
        else
        {
            var staged = UAssetSession.OpenItem(stagePath, mappingsPath);
            if (staged.PrimaryExport.ObjectName.ToString() != target.Id)
            {
                throw new InvalidDataException(
                    $"Verification failed: {itemNoun} export name is '{staged.PrimaryExport.ObjectName}', expected '{target.Id}'.");
            }

            foreach (var change in changes)
            {
                var stagedProperty = staged.NormalExport.Data.FirstOrDefault(candidate =>
                    candidate.Name.ToString().Equals(change.PropertyName, StringComparison.Ordinal))
                    ?? throw new InvalidDataException($"Verification failed: property '{change.PropertyName}' is missing after rewrite.");
                var raw = ReadRawValue(stagedProperty);
                if (!raw.Equals(change.NewRaw, StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        $"Verification failed for {change.PropertyName}: wrote '{change.NewRaw}', read back '{raw}'.");
                }
            }

            verification.Add(
                $"Roundtrip {itemNoun} '{Path.GetFileName(stagePath)}': re-read OK, export '{staged.PrimaryExport.ObjectName}', " +
                $"{changes.Count} change(s) verified ({string.Join(", ", changes.Select(change => $"{change.PropertyName}={change.NewRaw}"))}).");
        }

        return stagePath;
    }

    private sealed record StagedWeaponPackage(
        string OldObjectName,
        string NewObjectName,
        string ClassName,
        bool Renamed,
        int PropertyCount);

    private static StagedWeaponPackage StageWeaponPackage(
        string sourcePath,
        string expectedId,
        string expectedClass,
        string contentRelativePath,
        string stagingDirectory,
        string? mappingsPath = null)
    {
        var session = UAssetSession.OpenItem(sourcePath, mappingsPath);
        var oldObjectName = session.PrimaryExport.ObjectName.ToString();
        var renamed = !oldObjectName.Equals(expectedId, StringComparison.Ordinal);
        if (renamed)
        {
            session.Asset.AddNameReference(new FString(expectedId));
            session.PrimaryExport.ObjectName = new FName(session.Asset, expectedId);
        }

        var propertyCount = session.NormalExport.Data.Count;
        var sourceSnapshot = UAssetPropertySnapshot.CaptureList(session.NormalExport.Data);
        var stagePath = GetStagePath(stagingDirectory, contentRelativePath);
        WriteSplit(session, stagePath);

        var staged = UAssetSession.OpenItem(stagePath, mappingsPath);
        var stagedName = staged.PrimaryExport.ObjectName.ToString();
        if (!stagedName.Equals(expectedId, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Verification failed: staged export name is '{stagedName}', expected '{expectedId}'.");
        }

        if (!staged.ClassName.Equals(expectedClass, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Verification failed: staged class '{staged.ClassName}' differs from source class '{expectedClass}'.");
        }

        var stagedSnapshot = UAssetPropertySnapshot.CaptureList(staged.NormalExport.Data);
        if (!string.Equals(sourceSnapshot, stagedSnapshot, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "Verification failed: staged weapon properties (including nested structs and arrays) do not match the source asset.");
        }

        return new StagedWeaponPackage(oldObjectName, stagedName, staged.ClassName, renamed, propertyCount);
    }

    private static string StageReplacement(
        WeaponRecord target,
        WeaponRecord source,
        string stagingDirectory,
        List<string> verification,
        List<string> warnings,
        string? mappingsPath = null)
    {
        var stagePath = GetStagePath(stagingDirectory, target.ContentRelativePath);
        var staged = StageWeaponPackage(source.FilePath, target.Id, source.ClassName, target.ContentRelativePath, stagingDirectory, mappingsPath);
        verification.Add(
            $"Replacement staged: '{Path.GetFileName(source.FilePath)}' → '{Path.GetFileName(stagePath)}'; " +
            $"export name '{staged.OldObjectName}' → '{staged.NewObjectName}'; class '{staged.ClassName}' preserved; " +
            $"{staged.PropertyCount} top-level properties preserved (recursive snapshot). Source file was not modified.");
        warnings.Add(target.ItemKind == ItemKind.Weapon
            ? "Replacement swaps the whole WID package. The new asset keeps its own WeaponStatHandle, so its linked stat row must exist in the target build."
            : "Replacement swaps the whole item package. The new asset keeps its own DataTableRowHandle, so its linked DataTable/row must exist in the target build.");
        return stagePath;
    }

    private static string StageEditedWeapon(
        WeaponRecord target,
        string sourcePath,
        WeaponRecord sourceRecord,
        string stagingDirectory,
        List<string> verification,
        string? mappingsPath = null)
    {
        var itemNoun = target.ItemKind == ItemKind.Weapon ? "weapon" : "item";
        var stagePath = GetStagePath(stagingDirectory, target.ContentRelativePath);
        var staged = StageWeaponPackage(sourcePath, target.Id, sourceRecord.ClassName, target.ContentRelativePath, stagingDirectory, mappingsPath);
        verification.Add(
            $"UAssetGUI {itemNoun} staged: '{Path.GetFileName(sourcePath)}' → '{Path.GetFileName(stagePath)}'; " +
            $"export name '{staged.OldObjectName}' → '{staged.NewObjectName}'{(staged.Renamed ? " (renamed)" : string.Empty)}; class '{staged.ClassName}' preserved; " +
            $"{staged.PropertyCount} top-level properties re-read and verified (recursive snapshot); edited source file was not modified.");
        return stagePath;
    }

    private static string StageEditedDataTable(
        WeaponRecord target,
        string sourcePath,
        string tableContentRelativePath,
        string stagingDirectory,
        List<string> verification,
        string? mappingsPath = null)
    {
        var expectedTableName = !string.IsNullOrWhiteSpace(target.StatTableName)
            ? target.StatTableName!
            : Path.GetFileNameWithoutExtension(target.StatTablePath
                ?? throw new InvalidOperationException("Target has no linked stat table file."));
        var rowName = target.StatRowName
            ?? throw new InvalidOperationException("Target has no stat row name.");
        var session = UAssetSession.OpenDataTable(sourcePath, mappingsPath);
        var oldObjectName = session.PrimaryExport.ObjectName.ToString();
        var rowBefore = session.FindRow(rowName)
            ?? throw new InvalidDataException(
                $"Row '{rowName}' was not found in the edited DataTable '{Path.GetFileName(sourcePath)}'.");
        var propertyCountBefore = rowBefore.Value.Count;
        var rowCountBefore = session.DataTable.Table.Data.Count;
        var renamed = !oldObjectName.Equals(expectedTableName, StringComparison.Ordinal);
        if (renamed)
        {
            session.Asset.AddNameReference(new FString(expectedTableName));
            session.PrimaryExport.ObjectName = new FName(session.Asset, expectedTableName);
        }

        var rowsSnapshotBefore = UAssetPropertySnapshot.CaptureRows(session.DataTable.Table.Data);
        var stagePath = GetStagePath(stagingDirectory, tableContentRelativePath);
        WriteSplit(session, stagePath);

        var staged = UAssetSession.OpenDataTable(stagePath, mappingsPath);
        var stagedName = staged.PrimaryExport.ObjectName.ToString();
        if (!stagedName.Equals(expectedTableName, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Verification failed: staged edited DataTable export name is '{stagedName}', expected '{expectedTableName}'.");
        }

        var rowsSnapshotAfter = UAssetPropertySnapshot.CaptureRows(staged.DataTable.Table.Data);
        if (!string.Equals(rowsSnapshotBefore, rowsSnapshotAfter, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "Verification failed: staged edited DataTable rows (including non-target rows) do not match the source DataTable.");
        }

        if (staged.DataTable.Table.Data.Count != rowCountBefore)
        {
            throw new InvalidDataException(
                $"Verification failed: staged DataTable has {staged.DataTable.Table.Data.Count} row(s), source had {rowCountBefore}.");
        }

        var rowAfter = staged.FindRow(rowName)
            ?? throw new InvalidDataException(
                $"Verification failed: row '{rowName}' is missing from the staged edited DataTable.");
        verification.Add(
            $"UAssetGUI stat table staged: '{Path.GetFileName(sourcePath)}' → '{Path.GetFileName(stagePath)}'; " +
            $"export name '{oldObjectName}' → '{stagedName}'{(renamed ? " (renamed)" : string.Empty)}; " +
            $"row '{rowName}' present with {rowAfter.Value.Count} properties; " +
            $"{rowCountBefore} row(s) re-read and verified (all rows, recursive snapshot); edited source file was not modified.");
        return stagePath;
    }

    private static void ApplyEdit(UAsset asset, PropertyData property, WeaponChange change)
    {
        switch (property)
        {
            case FloatPropertyData floatProperty:
                floatProperty.Value = float.Parse(change.NewRaw, NumberStyles.Float, CultureInfo.InvariantCulture);
                break;
            case IntPropertyData intProperty:
                intProperty.Value = int.Parse(change.NewRaw, NumberStyles.Integer, CultureInfo.InvariantCulture);
                break;
            case BoolPropertyData boolProperty:
                boolProperty.Value = bool.Parse(change.NewRaw);
                break;
            case EnumPropertyData enumProperty:
            {
                var options = WeaponPropertyCatalog.OptionsFor(change.PropertyName, enumProperty.EnumType?.ToString());
                var normalized = WeaponPropertyCatalog.NormalizeEnumValue(change.NewRaw, options);
                var existing = enumProperty.Value?.ToString() ?? string.Empty;
                if (!existing.Contains("::", StringComparison.Ordinal) && normalized.Contains("::", StringComparison.Ordinal))
                {
                    normalized = normalized[(normalized.LastIndexOf("::", StringComparison.Ordinal) + 2)..];
                }
                asset.AddNameReference(new FString(normalized));
                enumProperty.Value = new FName(asset, normalized);
                break;
            }
            default:
                throw new InvalidOperationException(
                    $"Property '{change.PropertyName}' of type {property.GetType().Name} cannot be edited.");
        }
    }

    private static string ReadRawValue(PropertyData property) => property switch
    {
        FloatPropertyData floatProperty => floatProperty.Value.ToString("0.########", CultureInfo.InvariantCulture),
        IntPropertyData intProperty => intProperty.Value.ToString(CultureInfo.InvariantCulture),
        BoolPropertyData boolProperty => boolProperty.Value ? "true" : "false",
        EnumPropertyData enumProperty => enumProperty.Value?.ToString() ?? string.Empty,
        _ => property.RawValue?.ToString() ?? string.Empty,
    };

    private static void WriteSplit(UAssetSession session, string stagePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(stagePath)!);
        var uexpPath = Path.ChangeExtension(stagePath, "uexp");
        if (File.Exists(stagePath))
        {
            File.Delete(stagePath);
        }

        if (File.Exists(uexpPath))
        {
            File.Delete(uexpPath);
        }

        if (session.Workbench is { IsZenIoStore: true } workbench)
        {
            // Single-file Zen-IoStore assets must be rebuilt through the workbench; writing the
            // synthetic UAssetAPI package as legacy .uasset/.uexp would lose the Zen container.
            workbench.MarkModified();
            try
            {
                workbench.SaveBinary(stagePath, splitExports: false, overwrite: true);
            }
            catch (Exception exception) when (exception is not IOException and not InvalidOperationException)
            {
                throw new InvalidOperationException($"Zen-IoStore asset '{Path.GetFileName(stagePath)}' could not be written: {exception.Message}", exception);
            }

            if (!File.Exists(stagePath) || new FileInfo(stagePath).Length == 0)
            {
                throw new InvalidOperationException($"Writing '{Path.GetFileName(stagePath)}' did not produce a non-empty Zen-IoStore .uasset file.");
            }

            if (File.Exists(uexpPath))
            {
                File.Delete(uexpPath);
            }

            return;
        }

        session.Asset.UseSeparateBulkDataFiles = true;
        try
        {
            session.Asset.Write(stagePath);
        }
        catch (Exception exception) when (exception is not IOException and not InvalidOperationException)
        {
            throw new InvalidOperationException($"UAssetAPI could not write '{Path.GetFileName(stagePath)}': {exception.Message}", exception);
        }

        if (!File.Exists(stagePath) || new FileInfo(stagePath).Length == 0 ||
            !File.Exists(uexpPath) || new FileInfo(uexpPath).Length == 0)
        {
            throw new InvalidOperationException(
                $"Writing '{Path.GetFileName(stagePath)}' did not produce non-empty split .uasset and .uexp files.");
        }
    }

    public static string GetStagePath(string stagingDirectory, string contentRelativePath)
    {
        var normalized = NormalizeContentRelative(contentRelativePath);
        var stagingRoot = Path.GetFullPath(stagingDirectory);
        var full = Path.GetFullPath(Path.Combine(
            stagingRoot,
            "FortniteGame",
            "Content",
            normalized.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSeparator = stagingRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Asset path escapes the staging folder: '{contentRelativePath}'.");
        }

        return full;
    }

    private static string NormalizeContentRelative(string contentRelativePath)
    {
        if (string.IsNullOrWhiteSpace(contentRelativePath))
        {
            throw new InvalidOperationException("Empty content-relative path.");
        }

        var normalized = contentRelativePath.Replace('\\', '/').TrimStart('/');
        foreach (var prefix in new[] { "FortniteGame/Content/", "Content/" })
        {
            if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized[prefix.Length..];
                break;
            }
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(part => part is "." or ".." || part.Contains(':')))
        {
            throw new InvalidOperationException($"Invalid content-relative path: '{contentRelativePath}'.");
        }

        return string.Join('/', parts);
    }

    private static IEnumerable<BackupRecord> BackupCompanions(
        string assetPath,
        string backupDirectory,
        string? contentRelativePath,
        string? flatSubfolder = null)
    {
        var fullAsset = Path.GetFullPath(assetPath);
        string backupTargetBase;
        if (!string.IsNullOrWhiteSpace(contentRelativePath))
        {
            var normalized = NormalizeContentRelative(contentRelativePath);
            backupTargetBase = Path.Combine(
                Path.GetFullPath(backupDirectory),
                "FortniteGame",
                "Content",
                normalized.Replace('/', Path.DirectorySeparatorChar));
        }
        else
        {
            var subfolder = flatSubfolder ?? "Source";
            backupTargetBase = Path.Combine(Path.GetFullPath(backupDirectory), subfolder, Path.GetFileName(fullAsset));
        }

        var backupRoot = Path.GetFullPath(backupDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var extensions = new[] { ".uasset", ".uexp", ".ubulk", ".uptnl" };
        var records = new List<BackupRecord>();
        foreach (var extension in extensions)
        {
            var source = Path.ChangeExtension(fullAsset, extension.TrimStart('.'));
            if (!File.Exists(source))
            {
                continue;
            }

            var destination = Path.ChangeExtension(backupTargetBase, extension.TrimStart('.'));
            if (!Path.GetFullPath(destination).StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Backup path escapes the backup folder: '{destination}'.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(source, destination, overwrite: false);
            var sourceHash = PakPackService.ComputeSha256(source);
            var copyHash = PakPackService.ComputeSha256(destination);
            if (!string.Equals(sourceHash, copyHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException($"Backup verification failed for '{source}'.");
            }

            records.Add(new BackupRecord(source, destination, new FileInfo(source).Length, sourceHash));
        }

        if (records.Count == 0)
        {
            throw new FileNotFoundException($"Backup source file not found: {fullAsset}", fullAsset);
        }

        return records;
    }

    private static void RecordOriginalHash(string filePath, Dictionary<string, string> hashes)
    {
        var full = Path.GetFullPath(filePath);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Original file not found: {full}", full);
        }

        hashes[full] = WeaponAssetReader.ComputeSha256(full);
    }

    private static void VerifyOriginalsUnchanged(Dictionary<string, string> originalHashes, List<string> verification)
    {
        foreach (var (path, expected) in originalHashes)
        {
            if (!File.Exists(path))
            {
                throw new InvalidOperationException($"Original file disappeared during build: {path}");
            }

            var actual = WeaponAssetReader.ComputeSha256(path);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Original file changed during build and was not written by OFMT: {path}. Aborting.");
            }
        }

        verification.Add($"Originals unchanged after build (SHA-256): {string.Join(", ", originalHashes.Keys.Select(Path.GetFileName))}.");
    }

    private static void AddBuildFolderWarnings(string buildFolder, WeaponContainerOutput output, List<string> warnings)
    {
        try
        {
            var info = WeaponContainerInspector.Inspect(buildFolder);
            if (info.UsesIoStore && output == WeaponContainerOutput.ClassicPak)
            {
                warnings.Add(
                    $"Build folder contains IoStore containers ({info.UtocCount} .utoc, {info.UcasCount} .ucas). " +
                    "A classic *_P.pak may be ignored by an IoStore-only build. Verify the build's container type before deploying; " +
                    "IoStore output is available as a separate option.");
            }
            else if (!info.UsesIoStore && output == WeaponContainerOutput.IoStore)
            {
                warnings.Add(
                    "Build folder has no .utoc/.ucas files. IoStore output may not be loaded by this build; " +
                    "classic .pak output is available as a separate option.");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            warnings.Add($"Build folder could not be inspected: {exception.Message}");
        }
    }

    private static bool PathsEqual(string left, string right) =>
        Path.GetFullPath(left).Equals(Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);

    public sealed record BackupRecord(string OriginalPath, string BackupPath, long Bytes, string Sha256);

    public sealed record OutputFileRecord(string FileName, string FullPath, long Bytes, string Sha256);
}
