using OnyxStudio.Weapons.Models;
using UAssetAPI;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Engine-independent helpers around .usmap mappings: compare two mapping files and check
/// whether a mapping file's engine versions match an asset header. No asset data is modified.
/// </summary>
public static class UsmapTools
{
    private const uint UAssetMagic = 0x9E2A83C1;

    public static UsmapComparisonResult Compare(string leftPath, string rightPath)
    {
        var leftFull = SafeFullPath(leftPath, "left mappings");
        var rightFull = SafeFullPath(rightPath, "right mappings");
        var left = ReadMappings(leftFull, "left");
        var right = ReadMappings(rightFull, "right");

        var versionDifferences = new List<string>();
        if (left.Version != right.Version)
        {
            versionDifferences.Add($"format version: left v{(int)left.Version}, right v{(int)right.Version}");
        }

        if (left.FileVersionUE4 != right.FileVersionUE4)
        {
            versionDifferences.Add($"UE4 object version: left {(int)left.FileVersionUE4}, right {(int)right.FileVersionUE4}");
        }

        if (left.FileVersionUE5 != right.FileVersionUE5)
        {
            versionDifferences.Add($"UE5 object version: left {(int)left.FileVersionUE5}, right {(int)right.FileVersionUE5}");
        }

        if (left.NetCL != right.NetCL)
        {
            versionDifferences.Add($"network CL: left {left.NetCL}, right {right.NetCL}");
        }

        var leftCustom = FormatCustomVersions(left);
        var rightCustom = FormatCustomVersions(right);
        if (!string.Equals(leftCustom, rightCustom, StringComparison.Ordinal))
        {
            versionDifferences.Add("custom version container differs");
        }

        var nameChanges = CompareNames(left, right);
        var enumChanges = CompareEnums(left, right);
        var schemaChanges = CompareSchemas(left, right);
        var added = nameChanges.Concat(enumChanges).Concat(schemaChanges).Count(entry => entry.Change == "Added");
        var removed = nameChanges.Concat(enumChanges).Concat(schemaChanges).Count(entry => entry.Change == "Removed");
        var changed = nameChanges.Concat(enumChanges).Concat(schemaChanges).Count(entry => entry.Change == "Changed");
        var versionsMatch = versionDifferences.Count == 0;
        var contentMatches = added + removed + changed == 0;

        var summary = (versionsMatch, contentMatches) switch
        {
            (true, true) => $"Compared {Path.GetFileName(leftFull)} and {Path.GetFileName(rightFull)}: identical versions and entries (0 differences).",
            (true, false) => $"Compared {Path.GetFileName(leftFull)} and {Path.GetFileName(rightFull)}: versions match; entries +{added} added, -{removed} removed, ~{changed} changed.",
            (false, true) => $"Compared {Path.GetFileName(leftFull)} and {Path.GetFileName(rightFull)}: versions differ ({string.Join("; ", versionDifferences)}); entries are identical.",
            _ => $"Compared {Path.GetFileName(leftFull)} and {Path.GetFileName(rightFull)}: versions differ ({string.Join("; ", versionDifferences)}); entries +{added} added, -{removed} removed, ~{changed} changed.",
        };

        return new UsmapComparisonResult(
            leftFull,
            rightFull,
            VersionLabel(left),
            VersionLabel(right),
            versionsMatch,
            versionDifferences,
            nameChanges,
            enumChanges,
            schemaChanges,
            added,
            removed,
            changed,
            summary);
    }

    /// <summary>
    /// Checks the version numbers in a .usmap file against the package header of an asset.
    /// Versioned assets are compared header-to-mapping. Unversioned assets have no UE4 version
    /// in their header; for them the mappings must carry a concrete UE4 version (patched .usmap).
    /// </summary>
    public static UsmapAssetCheckResult CheckAsset(
        string mappingsPath,
        string assetPath,
        EngineVersion engineVersion = EngineVersion.UNKNOWN)
    {
        var mappingsFull = SafeFullPath(mappingsPath, "mappings");
        var mappings = ReadMappings(mappingsFull, "mappings");
        var assetFull = ResolveAssetFile(assetPath);
        var header = ReadAssetHeader(assetFull);

        var mappingUe4 = (int)mappings.FileVersionUE4;
        var mappingUe5 = (int)mappings.FileVersionUE5;
        var issues = new List<string>();

        if (mappingUe4 <= 0)
        {
            issues.Add("The mappings contain no UE4 object version (unpatched format v0).");
        }

        var (expectedUe4, expectedUe5) = ExpectedVersions(engineVersion);
        if (engineVersion != EngineVersion.UNKNOWN)
        {
            if (expectedUe4 is not null && mappingUe4 > 0 && mappingUe4 != expectedUe4.Value)
            {
                issues.Add(
                    $"The mappings target UE4 object version {mappingUe4}, but engine {UAssetEngineVersions.Label(engineVersion)} needs UE4 object version {expectedUe4.Value}.");
            }

            if (expectedUe5 is not null && mappingUe5 != expectedUe5.Value)
            {
                issues.Add(
                    $"The mappings target UE5 object version {mappingUe5}, but engine {UAssetEngineVersions.Label(engineVersion)} needs UE5 object version {expectedUe5.Value}.");
            }
        }

        if (!header.IsUnversioned)
        {
            if (mappingUe4 > 0 && mappingUe4 != header.ObjectVersionUE4)
            {
                issues.Add(
                    $"The mappings target UE4 object version {mappingUe4}, but the asset header says {header.ObjectVersionUE4}.");
            }

            if (mappingUe5 != header.ObjectVersionUE5)
            {
                if (header.ObjectVersionUE5 == 0)
                {
                    issues.Add(
                        $"The mappings carry UE5 object version {mappingUe5}, but the asset is a UE4 package (UE5 object version 0).");
                }
                else if (mappingUe5 == 0)
                {
                    issues.Add(
                        $"The mappings carry no UE5 object version, but the asset header says {header.ObjectVersionUE5}.");
                }
                else
                {
                    issues.Add(
                        $"The mappings target UE5 object version {mappingUe5}, but the asset header says {header.ObjectVersionUE5}.");
                }
            }
        }
        else if (header.ObjectVersionUE5 > 0 && mappingUe5 != header.ObjectVersionUE5)
        {
            issues.Add(
                $"The unversioned asset header carries UE5 object version {header.ObjectVersionUE5}, but the mappings say {mappingUe5}.");
        }

        var compatible = issues.Count == 0;
        var mappingLabel = VersionLabel(mappings);
        var assetLabel = AssetVersionLabel(header, engineVersion);
        var summary = compatible
            ? $"Mappings fit '{Path.GetFileName(assetFull)}': {mappingLabel}{(header.IsUnversioned ? " (unversioned asset: the mappings supply the engine version)" : string.Empty)}. No version mismatch found."
            : $"Mappings do NOT fit '{Path.GetFileName(assetFull)}': {string.Join(" ", issues)} Fix: patch the mappings to the asset's engine version (asset patch-usmap <mappings> --engine <version>) or choose the matching .usmap.";

        return new UsmapAssetCheckResult(
            mappingsFull,
            assetFull,
            compatible,
            header.IsUnversioned,
            mappingUe4,
            mappingUe5,
            header.ObjectVersionUE4,
            header.ObjectVersionUE5,
            mappingLabel,
            assetLabel,
            issues,
            summary);
    }

    public static string DescribeMappings(string path)
    {
        var full = SafeFullPath(path, "mappings");
        var mappings = ReadMappings(full, "mappings");
        return $"Mappings {Path.GetFileName(full)}: {VersionLabel(mappings)}, {mappings.NameMap?.Count ?? 0} name(s), {mappings.EnumMap?.Count ?? 0} enum(s), {mappings.Schemas?.Count ?? 0} schema(s).";
    }

    private static Usmap ReadMappings(string fullPath, string what)
    {
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Mappings file not found: {fullPath}", fullPath);
        }

        if (!fullPath.EndsWith(".usmap", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(fullPath)}' is not a .usmap file. Choose an UAssetAPI .usmap mappings file; other formats must be exported or converted first.");
        }

        try
        {
            return new Usmap(fullPath);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(fullPath)}' could not be read as a {what} .usmap file: {exception.Message} Check that the file is a complete, uncompressed UAssetAPI mappings file.",
                exception);
        }
    }

    private static List<UsmapEntryChange> CompareNames(Usmap left, Usmap right)
    {
        var changes = new List<UsmapEntryChange>();
        var leftNames = new HashSet<string>(left.NameMap ?? [], StringComparer.Ordinal);
        var rightNames = new HashSet<string>(right.NameMap ?? [], StringComparer.Ordinal);
        foreach (var name in leftNames.Except(rightNames).OrderBy(value => value, StringComparer.Ordinal))
        {
            changes.Add(new UsmapEntryChange("Name", name, "Removed", "present", "missing"));
        }

        foreach (var name in rightNames.Except(leftNames).OrderBy(value => value, StringComparer.Ordinal))
        {
            changes.Add(new UsmapEntryChange("Name", name, "Added", "missing", "present"));
        }

        return changes;
    }

    private static List<UsmapEntryChange> CompareEnums(Usmap left, Usmap right)
    {
        var changes = new List<UsmapEntryChange>();
        var leftEnums = left.EnumMap ?? new Dictionary<string, UsmapEnum>();
        var rightEnums = right.EnumMap ?? new Dictionary<string, UsmapEnum>();
        foreach (var name in leftEnums.Keys.Union(rightEnums.Keys, StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
        {
            leftEnums.TryGetValue(name, out var leftEnum);
            rightEnums.TryGetValue(name, out var rightEnum);
            if (leftEnum is null)
            {
                changes.Add(new UsmapEntryChange("Enum", name, "Added", string.Empty, FormatEnum(rightEnum!)));
                continue;
            }

            if (rightEnum is null)
            {
                changes.Add(new UsmapEntryChange("Enum", name, "Removed", FormatEnum(leftEnum), string.Empty));
                continue;
            }

            var leftText = FormatEnum(leftEnum);
            var rightText = FormatEnum(rightEnum);
            if (!string.Equals(leftText, rightText, StringComparison.Ordinal))
            {
                changes.Add(new UsmapEntryChange("Enum", name, "Changed", leftText, rightText));
            }
        }

        return changes;
    }

    private static List<UsmapEntryChange> CompareSchemas(Usmap left, Usmap right)
    {
        var changes = new List<UsmapEntryChange>();
        var leftSchemas = left.Schemas ?? new Dictionary<string, UsmapSchema>();
        var rightSchemas = right.Schemas ?? new Dictionary<string, UsmapSchema>();
        foreach (var name in leftSchemas.Keys.Union(rightSchemas.Keys, StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
        {
            leftSchemas.TryGetValue(name, out var leftSchema);
            rightSchemas.TryGetValue(name, out var rightSchema);
            if (leftSchema is null)
            {
                changes.Add(new UsmapEntryChange("Schema", name, "Added", string.Empty, FormatSchema(rightSchema!)));
                continue;
            }

            if (rightSchema is null)
            {
                changes.Add(new UsmapEntryChange("Schema", name, "Removed", FormatSchema(leftSchema), string.Empty));
                continue;
            }

            var leftText = FormatSchema(leftSchema);
            var rightText = FormatSchema(rightSchema);
            if (!string.Equals(leftText, rightText, StringComparison.Ordinal))
            {
                changes.Add(new UsmapEntryChange("Schema", name, "Changed", leftText, rightText));
            }
        }

        return changes;
    }

    private static string FormatEnum(UsmapEnum value)
    {
        var entries = (value.Values ?? new System.Collections.Concurrent.ConcurrentDictionary<long, string>())
            .OrderBy(pair => pair.Key)
            .Select(pair => $"{pair.Key}={pair.Value}");
        return $"values=[{string.Join(", ", entries)}], module={value.ModulePath ?? string.Empty}, flags={value.EnumFlags}";
    }

    private static string FormatSchema(UsmapSchema schema)
    {
        var properties = (schema.Properties ?? new Dictionary<int, UsmapProperty>())
            .OrderBy(pair => pair.Key)
            .Select(pair =>
            {
                var property = pair.Value;
                var arrayText = property.ArraySize > 1 ? $" array={property.ArraySize}" : string.Empty;
                return $"{property.Name}:{property.PropertyData}{arrayText}";
            });
        return $"super={schema.SuperType ?? "(none)"}, kind={schema.StructKind}, flags={schema.StructOrClassFlags}, props=[{string.Join(", ", properties)}]";
    }

    private static string FormatCustomVersions(Usmap mappings)
    {
        if (mappings.CustomVersionContainer is null || mappings.CustomVersionContainer.Count == 0)
        {
            return string.Empty;
        }

        return string.Join(";", mappings.CustomVersionContainer
            .Select(entry => $"{entry.Key}:{entry.Version}")
            .OrderBy(value => value, StringComparer.Ordinal));
    }

    private static string VersionLabel(Usmap mappings) =>
        $"format v{(int)mappings.Version}, UE4 object version {(int)mappings.FileVersionUE4}, UE5 object version {(int)mappings.FileVersionUE5}";

    private static string AssetVersionLabel(AssetHeader header, EngineVersion engineVersion)
    {
        var parts = new List<string>
        {
            header.IsUnversioned ? "unversioned asset (no UE4 object version in header)" : $"UE4 object version {header.ObjectVersionUE4}",
        };
        if (header.ObjectVersionUE5 > 0)
        {
            parts.Add($"UE5 object version {header.ObjectVersionUE5}");
        }

        if (engineVersion != EngineVersion.UNKNOWN)
        {
            parts.Add($"requested engine {UAssetEngineVersions.Label(engineVersion)}");
        }

        return string.Join(", ", parts);
    }

    private static (int? Ue4, int? Ue5) ExpectedVersions(EngineVersion engineVersion)
    {
        if (engineVersion == EngineVersion.UNKNOWN)
        {
            return (null, null);
        }

        int? ue4 = null;
        int? ue5 = null;
        var name = Enum.GetName(typeof(EngineVersion), engineVersion);
        if (name is not null && Enum.TryParse<UE4VersionToObjectVersion>(name, ignoreCase: false, out var bridge4))
        {
            ue4 = (int)bridge4;
        }

        if (name is not null && Enum.TryParse<UE5VersionToObjectVersion>(name, ignoreCase: false, out var bridge5))
        {
            ue5 = (int)bridge5;
        }

        return (ue4, ue5);
    }

    private static string SafeFullPath(string path, string what)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidOperationException($"Choose a .usmap file for the {what}.");
        }

        try
        {
            return Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidOperationException(
                $"The {what} path '{path}' is not a valid file path: {exception.Message} Choose a shorter local path without invalid characters.",
                exception);
        }
    }

    private static string ResolveAssetFile(string assetPath)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            throw new InvalidOperationException("Choose a .uasset file to check against the mappings.");
        }

        var full = SafeFullPath(assetPath, "asset");
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Asset file not found: {full}", full);
        }

        if (full.EndsWith(".umap", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(full)}' is a .umap level file. Onyx Studio checks .uasset/.uexp assets only; export the asset as .uasset first.");
        }

        if (full.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            var companion = Path.ChangeExtension(full, ".uasset");
            if (!File.Exists(companion))
            {
                throw new InvalidOperationException(
                    $"'{Path.GetFileName(full)}' has no matching '{Path.GetFileName(companion)}' in the same folder. Copy both files together and check the .uasset.");
            }

            full = companion;
        }
        else if (!full.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{Path.GetFileName(full)}' is not a .uasset file. Choose an exported .uasset (with its .uexp companion when split).");
        }

        if (new FileInfo(full).Length == 0)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(full)}' is empty (0 bytes), so its package header cannot be checked. Export the asset again.");
        }

        return full;
    }

    private static AssetHeader ReadAssetHeader(string assetFull)
    {
        try
        {
            using var stream = new FileStream(assetFull, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream);
            if (stream.Length < 16)
            {
                throw new InvalidDataException(
                    $"The file is only {stream.Length} bytes long; a UAsset package header needs at least 16 bytes. Export the asset again.");
            }

            var magic = reader.ReadUInt32();
            if (magic != UAssetMagic)
            {
                throw new InvalidDataException(
                    "The file does not start with the UAsset package signature. It is not a valid .uasset file or it is corrupted; export the asset again.");
            }

            var legacyFileVersion = reader.ReadInt32();
            if (legacyFileVersion != -4)
            {
                if (stream.Length < 20)
                {
                    throw new InvalidDataException(
                        $"The file is only {stream.Length} bytes long; the UAsset package header is truncated. Export the asset again.");
                }

                reader.ReadInt32(); // LegacyUE3Version
            }

            if (stream.Position + 4 > stream.Length)
            {
                throw new InvalidDataException("The UAsset package header is truncated before the UE4 object version. Export the asset again.");
            }

            var objectVersionUe4 = reader.ReadInt32();
            var objectVersionUe5 = 0;
            if (legacyFileVersion <= -8)
            {
                if (stream.Position + 4 > stream.Length)
                {
                    throw new InvalidDataException("The UAsset package header is truncated before the UE5 object version. Export the asset again.");
                }

                objectVersionUe5 = reader.ReadInt32();
            }

            return new AssetHeader(legacyFileVersion, objectVersionUe4, objectVersionUe5, objectVersionUe4 <= 0);
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException(
                $"The asset header of '{Path.GetFileName(assetFull)}' could not be read: {exception.Message} Check that the file exists and is not locked by another program.",
                exception);
        }
    }

    private sealed record AssetHeader(int LegacyFileVersion, int ObjectVersionUE4, int ObjectVersionUE5, bool IsUnversioned);
}
