using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// One-click path: load a weapon, apply a preset and/or explicit edits, build the mod package
/// (with automatic _P name and optional pakchunk load order) and install it with signature copy,
/// backup and conflict report.
/// </summary>
public sealed class OneClickModWorkflow
{
    public OneClickModResult Run(OneClickModRequest request)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.WeaponPath))
        {
            throw new InvalidOperationException("Choose a weapon .uasset to load.");
        }

        if (string.IsNullOrWhiteSpace(request.WorkspaceRoot))
        {
            throw new InvalidOperationException("Choose a workspace folder for the build.");
        }

        var weaponPath = Path.GetFullPath(request.WeaponPath.Trim().Trim('"'));
        var mappings = string.IsNullOrWhiteSpace(request.MappingsPath) ? null : Path.GetFullPath(request.MappingsPath.Trim().Trim('"'));
        var target = WeaponAssetReader.ReadSingleForValidation(weaponPath, mappings);

        var edits = new List<WeaponPropertyEdit>();
        var presetSummary = string.Empty;
        if (!string.IsNullOrWhiteSpace(request.PresetId))
        {
            var preset = ModPresetLibrary.Apply(target, request.PresetId!, request.PresetParameter);
            presetSummary = preset.Summary;
            edits.AddRange(preset.Changes.Select(change => new WeaponPropertyEdit(change.AssetRole, change.PropertyName, change.NewRaw)));
        }

        if (request.Edits is not null)
        {
            edits.AddRange(request.Edits);
        }

        if (edits.Count == 0)
        {
            throw new InvalidOperationException("Nothing to change: choose a preset or add at least one property edit.");
        }

        // Explicit edits win over preset edits for the same role/property.
        var deduped = new Dictionary<string, WeaponPropertyEdit>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var edit in edits)
        {
            var key = $"{edit.AssetRole}|{edit.PropertyName}";
            if (!deduped.ContainsKey(key))
            {
                order.Add(key);
            }

            deduped[key] = edit;
        }

        var changes = new List<WeaponChange>();
        foreach (var key in order)
        {
            changes.Add(WeaponModPlanner.PrepareChange(target, deduped[key]));
        }

        var build = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = target,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = changes,
            ModName = request.ModName,
            PakLoadOrder = request.PakLoadOrder,
            WorkspaceRoot = Path.GetFullPath(request.WorkspaceRoot.Trim().Trim('"')),
            ContainerOutput = request.ContainerOutput,
            BuildFolderPath = string.IsNullOrWhiteSpace(request.BuildFolderPath) ? null : Path.GetFullPath(request.BuildFolderPath.Trim().Trim('"')),
            RepakPath = request.RepakPath,
            MappingsPath = mappings,
            UnrealPakPath = request.UnrealPakPath,
            RetocPath = request.RetocPath,
            UseSeparateExportFiles = request.UseSeparateExportFiles,
        });

        if (!request.Install)
        {
            return new OneClickModResult(target, changes, build, null, null, presetSummary,
                $"Built {build.PakBaseName} ({build.Changes.Count} change(s)); install skipped.");
        }

        if (string.IsNullOrWhiteSpace(request.PaksFolder))
        {
            throw new InvalidOperationException(
                $"Built {build.PakBaseName}, but the Paks folder is empty. Choose the Paks folder of your local 14.60 build to install.");
        }

        var installer = new ModInstallerService();
        var conflictReport = installer.CheckConflicts(build, request.PaksFolder, request.SignatureSourcePath, request.BackupRoot);
        if (!conflictReport.CanProceed)
        {
            throw new InvalidOperationException(
                $"Package {build.PakBaseName} was built, but install pre-check failed: {conflictReport.Summary}");
        }

        var install = installer.Install(
            build,
            request.PaksFolder,
            allowOverwrite: request.AllowOverwriteExisting,
            signatureSourcePath: request.SignatureSourcePath,
            backupRoot: request.BackupRoot);
        return new OneClickModResult(target, changes, build, conflictReport, install, presetSummary,
            $"One-click finished: {build.PakBaseName}, {changes.Count} change(s), installed {install.InstalledFiles.Count} file(s) incl. .sig.");
    }
}

/// <summary>Swaps one asset reference (Mesh/Material/Texture/Sound) in a copy with verified read-back.</summary>
public static class ReferenceSwapService
{
    public static ReferenceSwapResult Swap(
        string assetPath,
        int exportIndex,
        string propertyPath,
        string newReferencePath,
        string outputAssetPath,
        string? mappingsPath = null,
        bool splitExports = true,
        bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            throw new ArgumentException("Choose a .uasset file.", nameof(assetPath));
        }

        if (string.IsNullOrWhiteSpace(propertyPath))
        {
            throw new ArgumentException("Choose a reference property in the asset.", nameof(propertyPath));
        }

        if (string.IsNullOrWhiteSpace(newReferencePath))
        {
            throw new ArgumentException("Choose a new reference path.", nameof(newReferencePath));
        }

        var fullAsset = Path.GetFullPath(assetPath.Trim().Trim('"'));
        var fullOutput = Path.GetFullPath(outputAssetPath.Trim().Trim('"'));
        if (string.Equals(fullAsset, fullOutput, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The source asset is never overwritten. Choose a new output path.");
        }

        var cleanMappings = string.IsNullOrWhiteSpace(mappingsPath) ? null : Path.GetFullPath(mappingsPath.Trim().Trim('"'));
        var workbench = UAssetWorkbench.Open(fullAsset, UAssetAPI.UnrealTypes.EngineVersion.UNKNOWN, cleanMappings);
        if (exportIndex < 0 || exportIndex >= workbench.ExportCount)
        {
            throw new InvalidOperationException($"Export index {exportIndex} does not exist in '{Path.GetFileName(fullAsset)}' (exports: {workbench.ExportCount}).");
        }

        var node = Flatten(workbench.BuildExportTree(exportIndex)).FirstOrDefault(candidate =>
            string.Equals(candidate.Path, propertyPath, StringComparison.Ordinal));
        if (node is null)
        {
            throw new InvalidOperationException(
                $"Property path '{propertyPath}' was not found in '{Path.GetFileName(fullAsset)}'. Select a soft object/reference property in the UAsset tree first.");
        }

        if (!node.Editable)
        {
            throw new NotSupportedException(
                $"Asset '{Path.GetFileName(fullAsset)}', property '{node.Name}' ({propertyPath}) is read-only and cannot be swapped. {node.Hint}");
        }

        var isReferenceType =
            node.Type.Contains("SoftObject", StringComparison.OrdinalIgnoreCase) ||
            node.Type.Contains("SoftClass", StringComparison.OrdinalIgnoreCase) ||
            node.Type.Contains("AssetObject", StringComparison.OrdinalIgnoreCase) ||
            node.ValueKind is UAssetValueKinds.SoftObject or UAssetValueKinds.SoftObjectPath or UAssetValueKinds.AssetObject or UAssetValueKinds.String or UAssetValueKinds.Name;
        if (!isReferenceType)
        {
            throw new InvalidOperationException(
                $"Asset '{Path.GetFileName(fullAsset)}', property '{node.Name}' is type '{node.Type}', not a soft object/reference. Choose a Mesh, Material, Texture or Sound reference property.");
        }

        var before = node.Value;
        workbench.SetValue(exportIndex, node.Path, newReferencePath.Trim());
        var afterInternal = Flatten(workbench.BuildExportTree(exportIndex)).FirstOrDefault(candidate =>
            string.Equals(candidate.Path, propertyPath, StringComparison.Ordinal));
        if (afterInternal is null)
        {
            throw new InvalidDataException($"Read-back failed: property '{node.Name}' disappeared after swapping the reference.");
        }

        var saved = workbench.SaveBinary(fullOutput, splitExports, overwrite);
        var reopened = UAssetWorkbench.Open(saved.OutputAssetPath, UAssetAPI.UnrealTypes.EngineVersion.UNKNOWN, cleanMappings);
        var readBack = Flatten(reopened.BuildExportTree(exportIndex)).FirstOrDefault(candidate =>
            string.Equals(candidate.Path, propertyPath, StringComparison.Ordinal))
            ?? throw new InvalidDataException($"Read-back failed: property '{node.Name}' is missing in '{Path.GetFileName(saved.OutputAssetPath)}'.");
        if (!string.Equals(readBack.Value, afterInternal.Value, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Read-back failed for asset '{Path.GetFileName(saved.OutputAssetPath)}', property '{node.Name}': wrote '{afterInternal.Value}', read '{readBack.Value}'.");
        }

        return new ReferenceSwapResult(
            fullAsset,
            saved.OutputAssetPath,
            node.Name,
            node.Path,
            before,
            readBack.Value,
            saved.Sha256,
            $"Swapped {node.Name}: {before} → {readBack.Value} in '{Path.GetFileName(saved.OutputAssetPath)}'. Read back verified; original untouched.");
    }

    private static IEnumerable<UAssetTreeNode> Flatten(IEnumerable<UAssetTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }
}

/// <summary>
/// Mass edit: applies one preset to several weapon assets, builds one package per asset
/// (unique mod name = prefix + weapon id, automatic _P and load order) and installs them when a Paks folder is given.
/// </summary>
public sealed class BatchModWorkflow
{
    public BatchBuildResult Run(BatchBuildRequest request)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        var paths = request.WeaponPaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path.Trim().Trim('"')))
            .ToList();
        if (paths.Count == 0)
        {
            throw new InvalidOperationException("Choose at least one weapon asset for batch editing.");
        }

        if (ModPresetLibrary.Find(request.PresetId) is null)
        {
            throw new InvalidOperationException($"Unknown preset '{request.PresetId}'.");
        }

        if (string.IsNullOrWhiteSpace(request.WorkspaceRoot))
        {
            throw new InvalidOperationException("Choose a workspace folder for the batch build.");
        }

        if (request.Install && string.IsNullOrWhiteSpace(request.PaksFolder))
        {
            throw new InvalidOperationException("Batch install needs a Paks folder. Choose the 14.60 Paks folder or clear Install.");
        }

        var prefix = string.IsNullOrWhiteSpace(request.ModNamePrefix) ? "BatchMod" : request.ModNamePrefix.Trim();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<BatchBuildItemResult>();
        foreach (var path in paths)
        {
            var weaponId = Path.GetFileNameWithoutExtension(path);
            try
            {
                var mappings = string.IsNullOrWhiteSpace(request.MappingsPath) ? null : Path.GetFullPath(request.MappingsPath.Trim().Trim('"'));
                var target = WeaponAssetReader.ReadSingleForValidation(path, mappings);
                weaponId = target.Id;
                var baseName = $"{prefix}_{weaponId}";
                var modName = baseName;
                var suffix = 2;
                while (!usedNames.Add(modName))
                {
                    modName = $"{baseName}_{suffix++}";
                }

                var result = new OneClickModWorkflow().Run(new OneClickModRequest
                {
                    WeaponPath = path,
                    ModName = modName,
                    PakLoadOrder = request.PakLoadOrder,
                    PresetId = request.PresetId,
                    PresetParameter = request.PresetParameter,
                    WorkspaceRoot = request.WorkspaceRoot,
                    PaksFolder = request.PaksFolder,
                    Install = request.Install,
                    AllowOverwriteExisting = request.AllowOverwriteExisting,
                    MappingsPath = request.MappingsPath,
                    SignatureSourcePath = request.SignatureSourcePath,
                    BackupRoot = request.BackupRoot,
                    BuildFolderPath = request.BuildFolderPath,
                    ContainerOutput = request.ContainerOutput,
                    RepakPath = request.RepakPath,
                    UnrealPakPath = request.UnrealPakPath,
                    RetocPath = request.RetocPath,
                    UseSeparateExportFiles = request.UseSeparateExportFiles,
                });
                var package = result.Build.PakBaseName;
                var installText = result.Install is null
                    ? "built only"
                    : $"installed {result.Install.InstalledFiles.Count} file(s) incl. .sig";
                var skipped = result.PresetSummary.Contains(" skipped", StringComparison.OrdinalIgnoreCase) ? " " + result.PresetSummary : string.Empty;
                items.Add(new BatchBuildItemResult(
                    path,
                    weaponId,
                    true,
                    modName,
                    result,
                    $"{weaponId}: {package} {installText}.{skipped}"));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
            {
                items.Add(new BatchBuildItemResult(path, weaponId, false, string.Empty, null, $"{weaponId}: {exception.Message}"));
            }
        }

        return new BatchBuildResult(items);
    }
}
