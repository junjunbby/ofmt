using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofmt.Weapons.Models;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

/// <summary>
/// Builds a staged custom-item pack from user-provided template assets. OFMT does not bundle
/// Fortnite game assets: the manifest points to templates exported by the user. The service
/// validates every template, renames template object/name references where a readable (versioned
/// or mapped) asset allows it, stages .uasset/.uexp pairs under FortniteGame/Content, writes a
/// machine-readable report and creates or updates an AssetRegistry.bin.
/// </summary>
public static class CustomItemPackService
{
    public const string DefaultCharacterRoot = "/Game/Athena/Items/Cosmetics/Characters";
    public const string DefaultEmoteRoot = "/Game/Athena/Items/Cosmetics/Dances";

    private static readonly string[] CompanionExtensions = [".uasset", ".uexp", ".ubulk", ".uptnl"];

    private sealed class PlannedAsset
    {
        public required CustomItemManifestEntry Source { get; init; }
        public required CustomItemRole Role { get; init; }
        public required string AssetName { get; init; }
        public required string ContentPath { get; init; }
        public required string PackageName { get; init; }
        public required string ObjectPath { get; init; }
        public required string TemplatePath { get; init; }
        public required bool TemplateHasUexp { get; init; }
        public required IReadOnlyList<string> TemplateSidecars { get; init; }
        public required string TemplateSha256 { get; init; }
        public string? TemplatePackagePath { get; init; }
        public required IReadOnlyList<KeyValuePair<string, string>> Tags { get; init; }
        public required Dictionary<string, string> Replacements { get; init; }
        public required List<string> DependsOnRequested { get; init; }
        public List<string> ResolvedDependsOn { get; } = [];
        public List<string> Warnings { get; } = [];
        public string ClassName { get; set; } = "Unknown";
        public string? PrimaryExportName { get; set; }
        public bool RawMode { get; set; }
        public bool RoleValidated { get; set; }
        public bool ReferencesPatched { get; set; }
        public List<string> OutputFiles { get; } = [];
    }

    public static CustomItemManifest LoadManifest(string manifestPath)
    {
        if (string.IsNullOrWhiteSpace(manifestPath))
        {
            throw new ArgumentException("Choose a custom item manifest .json file.", nameof(manifestPath));
        }

        var full = Path.GetFullPath(manifestPath.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Custom item manifest not found: {full}", full);
        }

        CustomItemManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<CustomItemManifest>(
                File.ReadAllText(full),
                CustomItemManifestJson.Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Custom item manifest '{Path.GetFileName(full)}' is not valid JSON: {exception.Message}", exception);
        }

        if (manifest is null)
        {
            throw new InvalidDataException($"Custom item manifest '{Path.GetFileName(full)}' is empty.");
        }

        ValidateManifestShape(manifest, full);
        return manifest;
    }

    private static void ValidateManifestShape(CustomItemManifest manifest, string manifestPath)
    {
        if (!string.IsNullOrWhiteSpace(manifest.Format) &&
            !manifest.Format.Trim().Equals(CustomItemRoles.ManifestFormat, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Unsupported custom item manifest format '{manifest.Format}'. Expected '{CustomItemRoles.ManifestFormat}'.");
        }

        ValidateIdentifier(manifest.Codename, "codename", maxLength: 64);
        if (manifest.Items is null || manifest.Items.Count == 0)
        {
            throw new InvalidDataException($"Manifest '{Path.GetFileName(manifestPath)}' contains no items. Add at least one entry with role and template.");
        }

        if (manifest.Items.Count > 256)
        {
            throw new InvalidDataException("A custom item manifest supports at most 256 assets.");
        }
    }

    public static CustomItemPackResult Build(
        string manifestPath,
        string outputDirectory,
        string? baseRegistryPath = null,
        bool overwrite = false,
        bool writeRegistry = true,
        string? mappingsPath = null)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ArgumentException("Choose an output directory for the custom item pack.", nameof(outputDirectory));
        }

        var fullManifest = Path.GetFullPath(manifestPath.Trim().Trim('"'));
        var manifest = LoadManifest(fullManifest);
        var manifestDir = Path.GetDirectoryName(fullManifest)!;
        var fullOutput = Path.GetFullPath(outputDirectory.Trim().Trim('"'));
        var cleanMappings = CleanPath(mappingsPath);

        var parsed = new List<(CustomItemManifestEntry Entry, CustomItemRole Role)>();
        foreach (var entry in manifest.Items)
        {
            if (entry is null)
            {
                throw new InvalidDataException("Manifest items must not be null.");
            }

            var role = CustomItemRoles.TryParse(entry.Role)
                ?? throw new InvalidDataException(
                    $"Unknown custom item role '{entry.Role}'. Supported roles: CID, EID, HID, HS, CP, Montage, SoundCue.");
            parsed.Add((entry, role));
        }

        var emoteOnly = parsed.Any(pair => pair.Role == CustomItemRole.Emote) &&
                        !parsed.Any(pair => CustomItemRoles.IsCharacterGroupRole(pair.Role));
        var planned = new List<PlannedAsset>();
        var warnings = new List<string>();

        foreach (var (entry, role) in parsed)
        {
            planned.Add(PlanAsset(manifest, entry, role, emoteOnly, manifestDir, cleanMappings));
        }

        var duplicateNames = planned
            .GroupBy(asset => asset.PackageName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateNames is not null)
        {
            throw new InvalidDataException(
                $"Asset target '{duplicateNames.Key}' is defined more than once in the manifest. Give each entry a unique id/part or contentPath.");
        }

        foreach (var asset in planned)
        {
            foreach (var dependency in asset.DependsOnRequested)
            {
                var target = planned.FirstOrDefault(candidate =>
                    string.Equals(candidate.AssetName, dependency, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.ObjectPath, dependency, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.PackageName, dependency, StringComparison.OrdinalIgnoreCase));
                if (target is null)
                {
                    throw new InvalidDataException(
                        $"Manifest entry '{asset.AssetName}' depends on '{dependency}', but no asset with that id/name/object path exists in this manifest.");
                }

                if (string.Equals(target.AssetName, asset.AssetName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Asset '{asset.AssetName}' cannot depend on itself.");
                }

                if (!asset.ResolvedDependsOn.Contains(target.ObjectPath, StringComparer.OrdinalIgnoreCase))
                {
                    asset.ResolvedDependsOn.Add(target.ObjectPath);
                }
            }
        }

        var outputManifestPath = Path.Combine(fullOutput, "custom-items.manifest.json");
        var registryPath = writeRegistry ? Path.Combine(fullOutput, "AssetRegistry.bin") : null;
        var baseFull = string.IsNullOrWhiteSpace(baseRegistryPath)
            ? null
            : Path.GetFullPath(baseRegistryPath.Trim().Trim('"'));

        if (writeRegistry && baseFull is not null && !File.Exists(baseFull))
        {
            throw new FileNotFoundException($"Base AssetRegistry.bin not found: {baseFull}", baseFull);
        }

        var collisions = new List<string>();
        foreach (var asset in planned)
        {
            var targetAsset = OutputAssetPath(fullOutput, asset);
            if (string.Equals(targetAsset, asset.TemplatePath, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Template '{asset.TemplatePath}' is already the output target '{targetAsset}'. Choose a separate output folder so templates are never overwritten.");
            }

            foreach (var relative in PlannedRelativeOutputFiles(asset))
            {
                asset.OutputFiles.Add(relative);
                var full = Path.Combine(fullOutput, relative.Replace('/', Path.DirectorySeparatorChar));
                EnsureWithinRoot(fullOutput, full);
                if (File.Exists(full))
                {
                    collisions.Add(relative);
                }
            }
        }

        if (File.Exists(outputManifestPath))
        {
            collisions.Add(Path.GetFileName(outputManifestPath));
        }

        if (registryPath is not null && File.Exists(registryPath))
        {
            collisions.Add(Path.GetFileName(registryPath));
        }

        if (collisions.Count > 0 && !overwrite)
        {
            throw new InvalidOperationException(
                $"Output already contains {collisions.Count} file(s) from a previous pack ({string.Join(", ", collisions.Distinct(StringComparer.OrdinalIgnoreCase).Take(5))}{(collisions.Count > 5 ? ", …" : string.Empty)}). Choose a new output folder or enable overwrite. Nothing was written.");
        }

        var stageRoot = Path.Combine(Path.GetTempPath(), "ofmt-custom-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stageRoot);
        try
        {
            foreach (var asset in planned)
            {
                StageAsset(asset, planned, stageRoot, cleanMappings);
            }

            var registryEntries = planned
                .Select(asset => AssetRegistryBinaryService.CreateAssetRecord(
                    asset.ContentPath,
                    asset.AssetName,
                    asset.ClassName,
                    asset.Tags,
                    chunkIds: [0],
                    packageTags: 0))
                .ToList();

            RegistryWriteResult? registryResult = null;
            if (writeRegistry)
            {
                var stagedRegistry = Path.Combine(stageRoot, "AssetRegistry.bin");
                registryResult = AssetRegistryBinaryService.Update(
                    stagedRegistry,
                    baseFull,
                    registryEntries,
                    overwrite: true);
            }

            var contentDirectory = Path.Combine(fullOutput, "FortniteGame", "Content");
            var stagedAssets = planned.Select(asset => BuildStagedRecord(asset, manifest.Codename.Trim())).ToList();
            var verification = new List<string>
            {
                $"{planned.Count} asset(s) validated and staged under FortniteGame/Content ({planned.Count(asset => asset.RoleValidated)} class check(s) passed, {planned.Count(asset => asset.RawMode)} raw-mode template(s)).",
                $"{planned.Count(asset => asset.ReferencesPatched)} template(s) had name references patched; {planned.Count(asset => !asset.ReferencesPatched)} copied unchanged.",
            };
            if (registryResult is not null)
            {
                verification.AddRange(registryResult.Verification);
            }
            else
            {
                verification.Add("AssetRegistry.bin was skipped (--no-registry).");
            }

            var generatedManifest = new
            {
                format = CustomItemRoles.ManifestFormat,
                codename = manifest.Codename.Trim(),
                displayName = manifest.DisplayName,
                generatedUtc = DateTimeOffset.UtcNow.ToString("O"),
                contentRoot = "FortniteGame/Content",
                registry = new
                {
                    included = registryResult is not null,
                    path = registryPath is null ? null : "AssetRegistry.bin",
                    baseRegistryPath = baseFull,
                    headerVariant = registryResult?.HeaderVariant,
                    totalEntries = registryResult?.TotalEntries ?? 0,
                    addedEntries = registryResult?.AddedEntries ?? 0,
                    updatedEntries = registryResult?.UpdatedEntries ?? 0,
                },
                references = stagedAssets
                    .GroupBy(asset => asset.Role)
                    .ToDictionary(group => group.Key, group => group.Select(asset => asset.ObjectPath).ToList()),
                assets = stagedAssets.Select(asset => new
                {
                    role = asset.Role,
                    roleLabel = asset.RoleLabel,
                    codename = asset.Codename,
                    assetName = asset.AssetName,
                    className = asset.ClassName,
                    packagePath = asset.PackagePath,
                    packageName = asset.PackageName,
                    objectPath = asset.ObjectPath,
                    templatePath = asset.TemplatePath,
                    templateSha256 = asset.TemplateSha256,
                    referencesPatched = asset.ReferencesPatched,
                    outputFiles = asset.OutputFiles,
                    dependsOn = asset.DependsOn,
                    warnings = asset.Warnings,
                }),
                warnings,
                verification,
            };
            var stagedManifest = Path.Combine(stageRoot, "custom-items.manifest.json");
            File.WriteAllText(
                stagedManifest,
                JsonSerializer.Serialize(generatedManifest, CustomItemManifestJson.Options),
                new UTF8Encoding(false));

            Directory.CreateDirectory(fullOutput);
            foreach (var stagedFile in Directory.EnumerateFiles(stageRoot, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(stageRoot, stagedFile);
                var destination = Path.Combine(fullOutput, relative);
                EnsureWithinRoot(fullOutput, destination);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(stagedFile, destination, overwrite: true);
            }

            verification.Add($"Manifest written: {outputManifestPath}");

            return new CustomItemPackResult(
                fullOutput,
                contentDirectory,
                outputManifestPath,
                registryPath,
                registryResult?.TotalEntries ?? 0,
                registryResult?.AddedEntries ?? 0,
                registryResult?.UpdatedEntries ?? 0,
                stagedAssets,
                verification,
                warnings.Concat(stagedAssets.SelectMany(asset => asset.Warnings)).Distinct(StringComparer.Ordinal).ToList());
        }
        finally
        {
            try
            {
                if (Directory.Exists(stageRoot))
                {
                    Directory.Delete(stageRoot, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// Scans a content root (a folder containing FortniteGame/Content, the Content folder itself
    /// or a plain folder of .uasset files) and writes/updates an AssetRegistry.bin for all packages.
    /// </summary>
    public static CustomRegistryScanResult BuildRegistryFromFolder(
        string folderOrContentRoot,
        string outputRegistryPath,
        string? baseRegistryPath = null,
        bool overwrite = false,
        string? mappingsPath = null)
    {
        if (string.IsNullOrWhiteSpace(folderOrContentRoot))
        {
            throw new ArgumentException("Choose a content folder with .uasset files.", nameof(folderOrContentRoot));
        }

        var fullInput = Path.GetFullPath(folderOrContentRoot.Trim().Trim('"'));
        if (!Directory.Exists(fullInput))
        {
            throw new DirectoryNotFoundException($"Content folder not found: {fullInput}");
        }

        var contentRoot = ResolveContentRoot(fullInput);
        var files = Directory.EnumerateFiles(contentRoot, "*.uasset", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0)
        {
            throw new InvalidOperationException($"No .uasset files found under '{contentRoot}'.");
        }

        var warnings = new List<string>();
        var records = new List<RegistryAssetRecord>();
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(contentRoot, file).Replace('\\', '/');
            var stem = Path.GetFileNameWithoutExtension(relative);
            var folderRelative = Path.GetDirectoryName(relative)?.Replace('\\', '/') ?? string.Empty;
            var packagePath = "/Game/" + (folderRelative.Length == 0 ? stem : folderRelative + "/" + stem);
            var packageFolder = packagePath[..packagePath.LastIndexOf('/')];
            ValidateContentPath(packageFolder, "content path");

            var className = ReadAssetClass(file, mappingsPath, out var rawMode);
            if (rawMode)
            {
                warnings.Add(
                    $"'{relative}': template opened in raw mode; registry class falls back to the role/name heuristic. Add a matching .usmap with --mappings for an exact class.");
                className = InferRoleClass(stem) ?? "Unknown";
            }

            var tags = DefaultTags(stem).ToList();
            records.Add(AssetRegistryBinaryService.CreateAssetRecord(
                packageFolder,
                Path.GetFileNameWithoutExtension(file),
                className,
                tags,
                chunkIds: [0],
                packageTags: 0));
        }

        var write = AssetRegistryBinaryService.Update(outputRegistryPath, baseRegistryPath, records, overwrite);
        var verification = new List<string>(write.Verification)
        {
            $"Scanned {records.Count} .uasset file(s) under '{contentRoot}'.",
        };
        return new CustomRegistryScanResult(
            contentRoot,
            write.OutputPath,
            records.Count,
            write.AddedEntries,
            write.UpdatedEntries,
            write.TotalEntries,
            warnings,
            verification);
    }

    private static PlannedAsset PlanAsset(
        CustomItemManifest manifest,
        CustomItemManifestEntry entry,
        CustomItemRole role,
        bool emoteOnly,
        string manifestDir,
        string? mappingsPath)
    {
        if (string.IsNullOrWhiteSpace(entry.Template))
        {
            throw new InvalidDataException($"Manifest entry for role {role.Code()} has no template path.");
        }

        var templateRaw = entry.Template.Trim().Trim('"');
        var templatePath = Path.GetFullPath(Path.IsPathRooted(templateRaw) ? templateRaw : Path.Combine(manifestDir, templateRaw));
        if (!File.Exists(templatePath))
        {
            throw new FileNotFoundException(
                $"Template for role {role.Code()} not found: {templatePath}", templatePath);
        }

        if (!templatePath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Template '{Path.GetFileName(templatePath)}' must be a cooked .uasset file (with optional .uexp).");
        }

        var codename = manifest.Codename.Trim();
        ValidateIdentifier(codename, "codename", maxLength: 64);
        var assetName = ResolveAssetName(entry, role, codename);
        var contentPath = string.IsNullOrWhiteSpace(entry.ContentPath)
            ? DefaultContentPath(role, codename, emoteOnly)
            : ValidateContentPath(entry.ContentPath, "contentPath");
        var packageName = contentPath + "/" + assetName;
        var objectPath = packageName + "." + assetName;

        var templatePackagePath = string.IsNullOrWhiteSpace(entry.TemplatePackagePath)
            ? null
            : NormalizeTemplatePackagePath(entry.TemplatePackagePath, templatePath);

        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        if (entry.Replacements is not null)
        {
            foreach (var pair in entry.Replacements)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    throw new InvalidDataException($"Manifest entry '{assetName}' has a replacement with an empty search text.");
                }

                if (pair.Value is null)
                {
                    throw new InvalidDataException($"Manifest entry '{assetName}' has a replacement for '{pair.Key}' without a value.");
                }

                if (pair.Key.Length > 1024 || pair.Value.Length > 1024)
                {
                    throw new InvalidDataException($"Manifest entry '{assetName}' has a replacement string longer than 1024 characters.");
                }

                replacements[pair.Key] = pair.Value;
            }
        }

        var tags = new List<KeyValuePair<string, string>>(DefaultTags(assetName));
        if (entry.Tags is not null)
        {
            foreach (var pair in entry.Tags)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 128)
                {
                    throw new InvalidDataException($"Manifest entry '{assetName}' has an invalid tag name.");
                }

                if (pair.Value is null || pair.Value.Length > 4096)
                {
                    throw new InvalidDataException($"Manifest entry '{assetName}' has an invalid value for tag '{pair.Key}'.");
                }

                tags.RemoveAll(existing => string.Equals(existing.Key, pair.Key, StringComparison.OrdinalIgnoreCase));
                tags.Add(new KeyValuePair<string, string>(pair.Key, pair.Value));
            }
        }

        var rawMode = false;
        var classNames = new List<string>();
        string? primaryExportName = null;
        string? primaryClassName = null;
        var templateStem = Path.GetFileNameWithoutExtension(templatePath);
        try
        {
            var workbench = UAssetWorkbench.Open(templatePath, EngineVersion.UNKNOWN, mappingsPath);
            rawMode = workbench.IsRawMode;
            var exportInfos = workbench.ReadExports();
            primaryExportName = exportInfos
                .FirstOrDefault(info => string.Equals(info.ObjectName, templateStem, StringComparison.OrdinalIgnoreCase) && IsRealClass(info.ClassName))?.ObjectName
                ?? exportInfos.FirstOrDefault(info => IsRealClass(info.ClassName))?.ObjectName;
            primaryClassName = exportInfos
                .FirstOrDefault(info => string.Equals(info.ObjectName, primaryExportName, StringComparison.OrdinalIgnoreCase) && IsRealClass(info.ClassName))?.ClassName
                ?? exportInfos.FirstOrDefault(info => IsRealClass(info.ClassName))?.ClassName;
            classNames = exportInfos
                .Select(info => info.ClassName)
                .Where(IsRealClass)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            throw new InvalidDataException(
                $"Template '{Path.GetFileName(templatePath)}' for role {role.Code()} could not be read: {exception.Message}",
                exception);
        }

        var roleValidated = false;
        if (!rawMode && classNames.Count > 0)
        {
            if (!CustomItemRoles.ClassMatches(role, classNames))
            {
                throw new InvalidDataException(
                    $"Template '{Path.GetFileName(templatePath)}' has export class '{string.Join(", ", classNames)}', which does not match role {role.Code()} ({role.Label()}). Expected a class containing one of: {string.Join(", ", CustomItemRoles.AcceptedClassTokens(role))}.");
            }

            roleValidated = true;
        }

        var className = !string.IsNullOrWhiteSpace(primaryClassName)
            ? primaryClassName!
            : role.DefaultAssetClass();

        var hasUexp = File.Exists(Path.ChangeExtension(templatePath, ".uexp"));
        var sidecars = new List<string>();
        foreach (var extension in new[] { ".ubulk", ".uptnl" })
        {
            var sidecar = Path.ChangeExtension(templatePath, extension);
            if (File.Exists(sidecar))
            {
                sidecars.Add(sidecar);
            }
        }

        return new PlannedAsset
        {
            Source = entry,
            Role = role,
            AssetName = assetName,
            ContentPath = contentPath,
            PackageName = packageName,
            ObjectPath = objectPath,
            TemplatePath = templatePath,
            TemplateHasUexp = hasUexp,
            TemplateSidecars = sidecars,
            TemplateSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(templatePath))).ToLowerInvariant(),
            TemplatePackagePath = templatePackagePath,
            Tags = tags,
            Replacements = replacements,
            DependsOnRequested = (entry.DependsOn ?? [])
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            ClassName = className,
            PrimaryExportName = primaryExportName,
            RawMode = rawMode,
            RoleValidated = roleValidated,
        };
    }

    private static bool IsRealClass(string? className) =>
        !string.IsNullOrWhiteSpace(className) &&
        !className.Equals("RawExport", StringComparison.OrdinalIgnoreCase) &&
        !className.Equals("?", StringComparison.Ordinal) &&
        !className.Equals("None", StringComparison.OrdinalIgnoreCase);

    private static string ResolveAssetName(CustomItemManifestEntry entry, CustomItemRole role, string codename)
    {
        var explicitId = string.IsNullOrWhiteSpace(entry.Id) ? null : entry.Id.Trim();
        var part = string.IsNullOrWhiteSpace(entry.Part) ? null : entry.Part.Trim();
        if (part is not null)
        {
            ValidateIdentifier(part, "part", maxLength: 48);
        }

        var requiredPrefix = role.RequiredPrefix();
        string name;
        if (explicitId is not null)
        {
            ValidateIdentifier(explicitId, "id", maxLength: 128);
            if (requiredPrefix is not null && !explicitId.StartsWith(requiredPrefix, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"Asset id '{explicitId}' for role {role.Code()} must start with '{requiredPrefix}'.");
            }

            name = explicitId;
        }
        else
        {
            name = role switch
            {
                CustomItemRole.Character => $"CID_{codename}",
                CustomItemRole.Emote => $"EID_{codename}",
                CustomItemRole.Hero => $"HID_{codename}",
                CustomItemRole.HeroSpecialization => $"HS_{codename}",
                CustomItemRole.CharacterPart when part is not null => $"CP_{part}_{codename}",
                CustomItemRole.CharacterPart =>
                    throw new InvalidDataException(
                        "Character part (CP) entries need a 'part' (for example Body, Head, Hat) or an explicit 'id' such as CP_Body_MySkin."),
                CustomItemRole.AnimationMontage => $"{codename}_Montage",
                CustomItemRole.SoundCue => $"{codename}_SoundCue",
                _ => codename,
            };
        }

        ValidateIdentifier(name, "asset name", maxLength: 128);
        if (role == CustomItemRole.CharacterPart && !name.StartsWith("CP_", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Character part name '{name}' must start with 'CP_'.");
        }

        return name;
    }

    private static string DefaultContentPath(CustomItemRole role, string codename, bool emoteOnly)
    {
        var characterBase = $"{DefaultCharacterRoot}/{codename}";
        var emoteBase = $"{DefaultEmoteRoot}/{codename}";
        return role switch
        {
            CustomItemRole.Character => DefaultCharacterRoot,
            CustomItemRole.Emote => DefaultEmoteRoot,
            CustomItemRole.Hero or CustomItemRole.HeroSpecialization => characterBase,
            CustomItemRole.CharacterPart => $"{characterBase}/CharacterParts",
            CustomItemRole.AnimationMontage => emoteOnly ? $"{emoteBase}/Animations" : $"{characterBase}/Animations",
            CustomItemRole.SoundCue => emoteOnly ? $"{emoteBase}/Sounds" : $"{characterBase}/Sounds",
            _ => characterBase,
        };
    }

    private static List<KeyValuePair<string, string>> DefaultTags(string assetName)
    {
        if (assetName.StartsWith("CID_", StringComparison.Ordinal))
        {
            return
            [
                new("PrimaryAssetType", "AthenaCharacter"),
                new("PrimaryAssetName", assetName),
                new("ItemType", "AthenaCharacter"),
            ];
        }

        if (assetName.StartsWith("EID_", StringComparison.Ordinal))
        {
            return
            [
                new("PrimaryAssetType", "AthenaDance"),
                new("PrimaryAssetName", assetName),
                new("ItemType", "AthenaDance"),
            ];
        }

        return [];
    }

    private static string? InferRoleClass(string assetName)
    {
        if (assetName.StartsWith("CID_", StringComparison.OrdinalIgnoreCase)) return CustomItemRole.Character.DefaultAssetClass();
        if (assetName.StartsWith("EID_", StringComparison.OrdinalIgnoreCase)) return CustomItemRole.Emote.DefaultAssetClass();
        if (assetName.StartsWith("HID_", StringComparison.OrdinalIgnoreCase)) return CustomItemRole.Hero.DefaultAssetClass();
        if (assetName.StartsWith("HS_", StringComparison.OrdinalIgnoreCase)) return CustomItemRole.HeroSpecialization.DefaultAssetClass();
        if (assetName.StartsWith("CP_", StringComparison.OrdinalIgnoreCase)) return CustomItemRole.CharacterPart.DefaultAssetClass();
        return null;
    }

    private static string ReadAssetClass(string uassetPath, string? mappingsPath, out bool rawMode)
    {
        try
        {
            var workbench = UAssetWorkbench.Open(uassetPath, EngineVersion.UNKNOWN, mappingsPath);
            rawMode = workbench.IsRawMode;
            var exports = workbench.ReadExports();
            var stem = Path.GetFileNameWithoutExtension(uassetPath);
            var className = exports
                .FirstOrDefault(info => string.Equals(info.ObjectName, stem, StringComparison.OrdinalIgnoreCase) && IsRealClass(info.ClassName))?.ClassName
                ?? exports.FirstOrDefault(info => IsRealClass(info.ClassName))?.ClassName;
            return className ?? InferRoleClass(stem) ?? "Unknown";
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            throw new InvalidDataException(
                $"Asset '{Path.GetFileName(uassetPath)}' could not be read for the AssetRegistry: {exception.Message}",
                exception);
        }
    }

    private static void StageAsset(PlannedAsset asset, IReadOnlyList<PlannedAsset> allAssets, string stageRoot, string? mappingsPath)
    {
        var targetAsset = OutputAssetPath(stageRoot, asset);
        Directory.CreateDirectory(Path.GetDirectoryName(targetAsset)!);
        var oldStem = Path.GetFileNameWithoutExtension(asset.TemplatePath);

        if (asset.RawMode)
        {
            asset.Warnings.Add(
                $"Template '{Path.GetFileName(asset.TemplatePath)}' opened in raw mode; package/object references were not patched. Copying it under the new name only. Provide a versioned template, a matching .usmap (--mappings), or rename the template in UAssetGUI first.");
            CopyTemplateFiles(asset, targetAsset);
            asset.ReferencesPatched = false;
            VerifyStagedFiles(asset, stageRoot);
            return;
        }

        UAssetWorkbench workbench;
        try
        {
            workbench = UAssetWorkbench.Open(asset.TemplatePath, EngineVersion.UNKNOWN, mappingsPath);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            throw new InvalidDataException($"Template '{Path.GetFileName(asset.TemplatePath)}' could not be reopened: {exception.Message}", exception);
        }

        var plannedReplacements = new List<(string From, string To, bool Automatic)>();

        void AddAutomatic(string from, string to)
        {
            if (string.IsNullOrWhiteSpace(from) || string.Equals(from, to, StringComparison.Ordinal))
            {
                return;
            }

            if (!plannedReplacements.Any(existing => string.Equals(existing.From, from, StringComparison.Ordinal)))
            {
                plannedReplacements.Add((from, to, true));
            }
        }

        AddAutomatic(oldStem, asset.AssetName);
        if (!string.IsNullOrWhiteSpace(asset.PrimaryExportName) &&
            !string.Equals(asset.PrimaryExportName, oldStem, StringComparison.Ordinal))
        {
            AddAutomatic(asset.PrimaryExportName!, asset.AssetName);
        }

        if (!string.IsNullOrWhiteSpace(asset.TemplatePackagePath))
        {
            var oldPackage = asset.TemplatePackagePath!;
            AddAutomatic(oldPackage, asset.PackageName);
            AddAutomatic(oldPackage + "." + oldStem, asset.ObjectPath);
        }

        // Map package/object path names in this template that use the template file's own name.
        try
        {
            foreach (var name in workbench.ReadNameMap().Select(entry => entry.Value))
            {
                if (string.IsNullOrWhiteSpace(name) ||
                    !name.StartsWith("/Game/", StringComparison.Ordinal))
                {
                    continue;
                }

                var lastSlash = name.LastIndexOf('/');
                var dot = name.IndexOf('.', lastSlash + 1);
                if (dot < 0 && name.EndsWith("/" + oldStem, StringComparison.Ordinal))
                {
                    AddAutomatic(name, asset.PackageName);
                }
                else if (dot > lastSlash && name.EndsWith("." + oldStem, StringComparison.Ordinal))
                {
                    AddAutomatic(name, asset.ObjectPath);
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException)
        {
            asset.Warnings.Add($"Name map of '{Path.GetFileName(asset.TemplatePath)}' could not be scanned for path references: {exception.Message}");
        }

        // Cross-references between templates of this pack (for example HID -> HS or CP):
        // rewrite known template package/object paths and unique template object names.
        foreach (var other in allAssets)
        {
            if (ReferenceEquals(other, asset))
            {
                continue;
            }

            var otherOldStem = Path.GetFileNameWithoutExtension(other.TemplatePath);
            if (!string.IsNullOrWhiteSpace(other.TemplatePackagePath))
            {
                AddAutomatic(other.TemplatePackagePath!, other.PackageName);
                AddAutomatic(other.TemplatePackagePath + "." + otherOldStem, other.ObjectPath);
            }

            var sameStemCount = allAssets.Count(candidate =>
                string.Equals(Path.GetFileNameWithoutExtension(candidate.TemplatePath), otherOldStem, StringComparison.Ordinal));
            if (sameStemCount == 1 && !string.Equals(otherOldStem, other.AssetName, StringComparison.Ordinal))
            {
                AddAutomatic(otherOldStem, other.AssetName);
            }
        }

        foreach (var pair in asset.Replacements)
        {
            if (string.Equals(pair.Key, pair.Value, StringComparison.Ordinal))
            {
                asset.Warnings.Add($"Replacement '{pair.Key}' → '{pair.Value}' is identical and was skipped.");
                continue;
            }

            plannedReplacements.RemoveAll(existing => string.Equals(existing.From, pair.Key, StringComparison.Ordinal));
            plannedReplacements.Add((pair.Key, pair.Value, false));
        }

        var appliedAny = false;
        foreach (var (from, to, automatic) in plannedReplacements)
        {
            var result = workbench.ReplaceAllReferences(from, to);
            if (result.ReplacedCount > 0)
            {
                appliedAny = true;
            }
            else if (!automatic)
            {
                asset.Warnings.Add($"Replacement '{from}' → '{to}' found no matching name reference in '{Path.GetFileName(asset.TemplatePath)}'.");
            }
        }

        if (!appliedAny && !string.Equals(oldStem, asset.AssetName, StringComparison.Ordinal))
        {
            asset.Warnings.Add(
                $"Template '{Path.GetFileName(asset.TemplatePath)}' contains no name reference matching '{oldStem}'; the asset was copied unchanged under '{asset.AssetName}'. Check the object name and references in UAssetGUI.");
        }

        if (appliedAny)
        {
            try
            {
                workbench.SaveBinary(targetAsset, splitExports: asset.TemplateHasUexp, overwrite: true);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
            {
                throw new InvalidDataException(
                    $"Template '{Path.GetFileName(asset.TemplatePath)}' could not be saved after patching references: {exception.Message}",
                    exception);
            }

            UAssetWorkbench reopened;
            try
            {
                reopened = UAssetWorkbench.Open(targetAsset, EngineVersion.UNKNOWN, mappingsPath);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
            {
                throw new InvalidDataException(
                    $"Staged asset '{asset.AssetName}' could not be read back after patching: {exception.Message}",
                    exception);
            }

            if (reopened.IsRawMode || reopened.ReadExports().Count == 0)
            {
                throw new InvalidDataException(
                    $"Staged asset '{asset.AssetName}' failed read-back verification (raw mode or no exports). The template was not modified; nothing was committed.");
            }

            asset.ReferencesPatched = true;
        }
        else
        {
            CopyTemplateFiles(asset, targetAsset);
        }

        if (asset.TemplateHasUexp && !File.Exists(Path.ChangeExtension(targetAsset, ".uexp")))
        {
            throw new InvalidDataException(
                $"Staged asset '{asset.AssetName}' is missing its .uexp companion file.");
        }

        CopySidecars(asset, targetAsset);
        VerifyStagedFiles(asset, stageRoot);
    }

    private static void VerifyStagedFiles(PlannedAsset asset, string stageRoot)
    {
        foreach (var relative in PlannedRelativeOutputFiles(asset))
        {
            var full = Path.Combine(stageRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full))
            {
                throw new InvalidDataException($"Staging verification failed: expected '{relative}' for '{asset.AssetName}' was not created.");
            }
        }
    }

    private static void CopyTemplateFiles(PlannedAsset asset, string targetAsset)
    {
        File.Copy(asset.TemplatePath, targetAsset, overwrite: false);
        var sourceUexp = Path.ChangeExtension(asset.TemplatePath, ".uexp");
        if (asset.TemplateHasUexp && File.Exists(sourceUexp))
        {
            File.Copy(sourceUexp, Path.ChangeExtension(targetAsset, ".uexp"), overwrite: false);
        }
    }

    private static void CopySidecars(PlannedAsset asset, string targetAsset)
    {
        foreach (var sidecar in asset.TemplateSidecars)
        {
            var extension = Path.GetExtension(sidecar);
            File.Copy(sidecar, Path.ChangeExtension(targetAsset, extension), overwrite: true);
        }
    }

    private static CustomItemStagedAsset BuildStagedRecord(PlannedAsset asset, string codename) =>
        new(
            asset.Role.Code(),
            asset.Role.Label(),
            codename,
            asset.AssetName,
            asset.ContentPath,
            asset.PackageName,
            asset.ObjectPath,
            asset.ClassName,
            asset.TemplatePath,
            asset.TemplateSha256,
            asset.ReferencesPatched,
            asset.OutputFiles.ToList(),
            asset.ResolvedDependsOn.ToList(),
            asset.Warnings.ToList());

    private static string OutputAssetPath(string outputRoot, PlannedAsset asset)
    {
        var relativeFolder = asset.ContentPath.StartsWith("/Game/", StringComparison.Ordinal)
            ? asset.ContentPath["/Game/".Length..]
            : throw new InvalidDataException($"Content path '{asset.ContentPath}' must start with '/Game/'.");
        var relative = Path.Combine(
            "FortniteGame",
            "Content",
            relativeFolder.Replace('/', Path.DirectorySeparatorChar),
            asset.AssetName + ".uasset");
        var full = Path.GetFullPath(Path.Combine(outputRoot, relative));
        EnsureWithinRoot(outputRoot, full);
        return full;
    }

    private static IEnumerable<string> PlannedRelativeOutputFiles(PlannedAsset asset)
    {
        var relativeFolder = asset.ContentPath["/Game/".Length..].Trim('/');
        string Rel(string extension) => $"FortniteGame/Content/{relativeFolder}/{asset.AssetName}{extension}";
        yield return Rel(".uasset");
        if (asset.TemplateHasUexp)
        {
            yield return Rel(".uexp");
        }

        foreach (var sidecar in asset.TemplateSidecars)
        {
            yield return Rel(Path.GetExtension(sidecar));
        }
    }

    private static void EnsureWithinRoot(string root, string fullPath)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                             + Path.DirectorySeparatorChar;
        var normalized = Path.GetFullPath(fullPath);
        if (!normalized.StartsWith(normalizedRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Resolved path '{fullPath}' escapes the output folder '{root}'.");
        }
    }

    private static void ValidateIdentifier(string value, string label, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0 || text.Length > maxLength ||
            !text.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            throw new InvalidDataException(
                $"Invalid {label} '{value}'. Use only letters, digits and underscores (1-{maxLength} characters); path separators or '..' are not allowed.");
        }
    }

    private static string ValidateContentPath(string? value, string label)
    {
        var path = (value ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');
        if (!path.StartsWith("/Game/", StringComparison.Ordinal) || path.Length <= "/Game/".Length)
        {
            throw new InvalidDataException(
                $"Invalid {label} '{value}': it must start with '/Game/' and name a folder, for example '{DefaultCharacterRoot}'.");
        }

        var segments = path["/Game/".Length..].Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment is "." or ".." ||
                !segment.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
            {
                throw new InvalidDataException(
                    $"Invalid {label} '{value}': segment '{segment}' contains forbidden characters or path traversal.");
            }
        }

        return path;
    }

    private static string NormalizeTemplatePackagePath(string value, string templatePath)
    {
        var text = value.Trim().Replace('\\', '/').TrimEnd('/');
        var lastSlash = text.LastIndexOf('/');
        var dot = text.IndexOf('.', lastSlash + 1);
        if (dot > lastSlash)
        {
            text = text[..dot];
        }

        ValidateContentPath(text, "templatePackagePath");
        var oldStem = Path.GetFileNameWithoutExtension(templatePath);
        var parent = text[..text.LastIndexOf('/')];
        if (!string.Equals(Path.GetFileName(text), oldStem, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"templatePackagePath '{value}' must end with the template asset name '{oldStem}' (for example '/Game/Athena/Templates/{oldStem}' → ...).");
        }

        if (parent.Length == 0)
        {
            throw new InvalidDataException($"Invalid templatePackagePath '{value}'.");
        }

        return text;
    }

    private static string ResolveContentRoot(string input)
    {
        var candidate = Path.Combine(input, "FortniteGame", "Content");
        if (Directory.Exists(candidate))
        {
            return candidate;
        }

        if (Path.GetFileName(input).Equals("FortniteGame", StringComparison.OrdinalIgnoreCase))
        {
            candidate = Path.Combine(input, "Content");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return input;
    }

    private static string? CleanPath(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path.Trim().Trim('"'));
}
