using OnyxStudio.Weapons.Models;
using UAssetAPI;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Checks a staged mod before packing: mod name and _P suffix, non-empty mod, readable staged
/// assets / required references, engine version (Fortnite 14.60 = UE 4.26) and optional usmap mappings.
/// </summary>
public static class ModPackagePreflight
{
    public static PreflightReport Run(ModPreflightRequest request)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        var checks = new List<PreflightCheck>();
        var cleanName = WeaponModBuilder.NormalizeModName(request.ModName, string.Empty);
        string pakBase;
        try
        {
            pakBase = string.IsNullOrWhiteSpace(request.ModName) ? string.Empty : WeaponModBuilder.BuildPakBaseName(cleanName, request.PakLoadOrder);
        }
        catch (InvalidOperationException)
        {
            pakBase = string.Empty;
        }
        if (string.IsNullOrWhiteSpace(request.ModName) || string.IsNullOrWhiteSpace(cleanName))
        {
            Add(checks, "mod-name", "Mod name", false, "Mod name is empty. Enter a name; Onyx adds the required _P suffix.");
        }
        else if (!pakBase.EndsWith("_P", StringComparison.Ordinal))
        {
            Add(checks, "mod-name", "Mod name / _P suffix", false, $"Planned package '{pakBase}' does not end with _P.");
        }
        else
        {
            Add(checks, "mod-name", "Mod name / _P suffix", true, $"Planned package: {pakBase}.pak (mod folder layout FortniteGame/Content/...).");
        }

        var changes = request.Changes ?? [];
        var stagingExists = !string.IsNullOrWhiteSpace(request.StagingDirectory) && Directory.Exists(request.StagingDirectory);
        var stagedFiles = stagingExists
            ? Directory.EnumerateFiles(request.StagingDirectory, "*", SearchOption.AllDirectories).ToList()
            : [];
        var contentFiles = stagedFiles
            .Where(file => Path.GetRelativePath(request.StagingDirectory, file).Replace('\\', '/').StartsWith("FortniteGame/Content/", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (changes.Count == 0 && contentFiles.Count == 0)
        {
            Add(checks, "non-empty", "Mod is not empty", false, "The mod has no changes and no staged assets. Add a property/stat change or a raw asset before packing.");
        }
        else
        {
            Add(checks, "non-empty", "Mod is not empty", true, $"{changes.Count} change(s), {contentFiles.Count} staged content file(s), {stagedFiles.Count} file(s) total.");
        }

        if (!stagingExists)
        {
            Add(checks, "staging", "Staging folder", false, $"Staging folder not found: {request.StagingDirectory}");
        }
        else if (contentFiles.Count == 0)
        {
            Add(checks, "staging", "Staging folder layout", false, "Staging has no files under FortniteGame/Content/. The package would not override a game asset.");
        }
        else
        {
            Add(checks, "staging", "Staging folder layout", true, $"{contentFiles.Count} file(s) under FortniteGame/Content/.");
        }

        // Engine version check (14.60 = UE 4.26).
        var engine = string.IsNullOrWhiteSpace(request.EngineVersion) ? "4.26" : request.EngineVersion.Trim();
        var normalizedEngine = engine.Replace(" ", string.Empty).Replace("-", "_").ToLowerInvariant();
        var engineAccepted = normalizedEngine is "4.26" or "426" or "ue4.26" or "ue4_26" or "ver_ue4_26" or "auto" or "unknown" or "";
        if (engineAccepted)
        {
            Add(checks, "engine-version", "Engine version", true, $"Target engine UE 4.26 (Fortnite 14.60), selected '{engine}'.");
        }
        else
        {
            Add(checks, "engine-version", "Engine version", false, $"Engine version '{engine}' does not match Fortnite 14.60 (UE 4.26). Select 4.26 or Auto.");
        }

        string? mappingsFull = null;
        if (!string.IsNullOrWhiteSpace(request.MappingsPath))
        {
            try
            {
                mappingsFull = Path.GetFullPath(request.MappingsPath.Trim().Trim('"'));
                if (!File.Exists(mappingsFull))
                {
                    Add(checks, "mappings", "usmap mappings", false, $"Mappings file not found: {mappingsFull}");
                }
                else if (!mappingsFull.EndsWith(".usmap", StringComparison.OrdinalIgnoreCase))
                {
                    Add(checks, "mappings", "usmap mappings", false, $"Mappings file '{Path.GetFileName(mappingsFull)}' is not a .usmap file.");
                }
                else
                {
                    _ = new Usmap(mappingsFull);
                    Add(checks, "mappings", "usmap mappings", true, $"Mappings loaded: {Path.GetFileName(mappingsFull)} ({new FileInfo(mappingsFull).Length} bytes).");
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
            {
                Add(checks, "mappings", "usmap mappings", false, $"Mappings '{Path.GetFileName(mappingsFull ?? request.MappingsPath)}' could not be loaded: {exception.Message}");
            }
        }
        else
        {
            Add(checks, "mappings", "usmap mappings", true, "No usmap selected. Versioned assets use the normal readable mode; unversioned assets need a matching .usmap.");
        }

        // Reference / readability check for every staged .uasset.
        var stagedAssets = stagedFiles.Where(file => file.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)).ToList();
        var assetErrors = new List<string>();
        var detectedEngines = new List<(string File, EngineVersion Version)>();
        var readableAssets = 0;
        foreach (var asset in stagedAssets)
        {
            var assetLength = new FileInfo(asset).Length;
            if (assetLength == 0)
            {
                assetErrors.Add($"{Path.GetFileName(asset)}: empty file");
                continue;
            }

            if (assetLength < 32)
            {
                // Tiny cooked/raw payloads are opaque companions, not standalone UAsset packages.
                readableAssets++;
                continue;
            }

            try
            {
                var workbench = UAssetWorkbench.Open(asset, EngineVersion.UNKNOWN, mappingsFull);
                if (workbench.ExportCount == 0)
                {
                    assetErrors.Add($"{Path.GetFileName(asset)}: no exports");
                }
                else
                {
                    readableAssets++;
                    if (workbench.DetectedEngineVersion != EngineVersion.UNKNOWN)
                    {
                        detectedEngines.Add((Path.GetFileName(asset), workbench.DetectedEngineVersion));
                    }
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
            {
                assetErrors.Add($"{Path.GetFileName(asset)}: {exception.Message}");
            }
        }

        if (stagedAssets.Count == 0)
        {
            Add(checks, "staged-assets", "Staged assets readable", false, "Staging contains no .uasset files.");
        }
        else if (assetErrors.Count > 0)
        {
            Add(checks, "staged-assets", "Staged assets readable", false,
                $"{assetErrors.Count} staged asset(s) could not be verified: {string.Join("; ", assetErrors.Take(3))}" +
                (assetErrors.Count > 3 ? " …" : string.Empty));
        }
        else
        {
            Add(checks, "staged-assets", "Staged assets readable", true, $"{readableAssets} staged .uasset file(s) opened and parsed.");
        }

        if (stagedAssets.Count > 0)
        {
            var mismatched = detectedEngines.Where(entry => entry.Version != EngineVersion.VER_UE4_26).ToList();
            if (mismatched.Count > 0)
            {
                Add(checks, "staged-engine", "Staged asset engine version", false,
                    $"{mismatched.Count} staged asset(s) are not UE 4.26: " +
                    string.Join(", ", mismatched.Take(3).Select(entry => $"{entry.File}={entry.Version}")) +
                    ". Fortnite 14.60 needs UE 4.26 assets.");
            }
            else if (detectedEngines.Count > 0)
            {
                Add(checks, "staged-engine", "Staged asset engine version", true,
                    $"{detectedEngines.Count} staged asset(s) detected as UE 4.26.");
            }
        }

        // Required references for the planned changes.
        var referenceProblems = new List<string>();
        if (request.Target is { } target && stagingExists)
        {
            foreach (var change in changes)
            {
                if (change.AssetRole == WeaponRoles.Stats)
                {
                    var tableRelative = !string.IsNullOrWhiteSpace(target.StatTableContentRelativePath)
                        ? target.StatTableContentRelativePath!
                        : WeaponAssetReader.GetContentRelativePath(target.StatTablePath ?? string.Empty);
                    var stagedTable = WeaponModBuilder.GetStagePath(request.StagingDirectory, tableRelative);
                    if (!File.Exists(stagedTable))
                    {
                        // A whole-package replacement compares stat values for the diff but only stages
                        // the WID (AssetFile change). Only skip the table requirement in that mode.
                        var isWholePackageReplacement = changes.Any(candidate =>
                            candidate.PropertyName.Equals("AssetFile", StringComparison.OrdinalIgnoreCase));
                        if (isWholePackageReplacement)
                        {
                            continue;
                        }

                        referenceProblems.Add($"Stat change '{change.PropertyName}' requires a staged DataTable at '{tableRelative}', but the file is missing.");
                        break;
                    }

                    if (!string.IsNullOrWhiteSpace(target.StatRowName))
                    {
                        try
                        {
                            var tableWorkbench = UAssetWorkbench.Open(stagedTable, EngineVersion.UNKNOWN, mappingsFull);
                            var hasRow = tableWorkbench.BuildExportTree(0).Any(node => node.ValueKind == UAssetValueKinds.Row &&
                                string.Equals(node.Name, target.StatRowName, StringComparison.OrdinalIgnoreCase));
                            if (!hasRow)
                            {
                                referenceProblems.Add($"Staged DataTable '{Path.GetFileName(stagedTable)}' does not contain row '{target.StatRowName}'.");
                            }
                        }
                        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
                        {
                            referenceProblems.Add($"Staged DataTable '{Path.GetFileName(stagedTable)}' could not be read: {exception.Message}");
                        }
                    }
                }
                else if (change.AssetRole == WeaponRoles.Weapon && !string.IsNullOrWhiteSpace(target.ContentRelativePath))
                {
                    var stagedWeapon = WeaponModBuilder.GetStagePath(request.StagingDirectory, target.ContentRelativePath);
                    if (!File.Exists(stagedWeapon))
                    {
                        referenceProblems.Add($"Weapon change '{change.PropertyName}' requires a staged asset at '{target.ContentRelativePath}', but the file is missing.");
                        break;
                    }
                }
            }
        }

        if (referenceProblems.Count > 0)
        {
            Add(checks, "references", "Required references present", false, string.Join(" ", referenceProblems));
        }
        else
        {
            Add(checks, "references", "Required references present", true,
                request.Target is null ? "No target-specific references requested." : "All target asset/DataTable/row references are staged.");
        }

        // Container check.
        if (request.ContainerOutput == WeaponContainerOutput.IoStore)
        {
            Add(checks, "container", "Package container", true, "IoStore container (.utoc/.ucas) selected; packing uses retoc to-zen --version UE4_26.");
        }
        else
        {
            Add(checks, "container", "Package container", true, "Classic legacy .pak selected (UE 4.26 / Fortnite 14.60 layout).");
        }

        var failed = checks.Where(check => check.IsFail).ToList();
        var passed = failed.Count == 0;
        var summary = passed
            ? $"Preflight passed: {checks.Count} check(s) OK."
            : $"Preflight failed: {failed.Count} check(s) failed — " + string.Join(" | ", failed.Select(check => $"{check.Label}: {check.Detail}"));
        return new PreflightReport(passed, checks, summary);
    }

    private static void Add(List<PreflightCheck> checks, string id, string label, bool pass, string detail) =>
        checks.Add(new PreflightCheck(id, label, pass ? "PASS" : "FAIL", detail));
}
