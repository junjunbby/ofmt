using System.Text.Json.Serialization;

namespace Ofmt.Weapons.Models;

/// <summary>
/// Supported custom-item asset roles. Prefixes and typical classes follow Fortnite 14.60 (UE 4.26)
/// conventions: CID = Character Item Definition, EID = Emote/Dance Item Definition,
/// HID = Hero Type/Definition, HS = Hero Specialization, CP = Character Part.
/// </summary>
public enum CustomItemRole
{
    Character = 0,
    Emote = 1,
    Hero = 2,
    HeroSpecialization = 3,
    CharacterPart = 4,
    AnimationMontage = 5,
    SoundCue = 6,
}

public static class CustomItemRoles
{
    public const string ManifestFormat = "ofmt.custom-items/1";

    public static CustomItemRole? TryParse(string? value)
    {
        var cleaned = (value ?? string.Empty).Trim().Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        return cleaned switch
        {
            "cid" or "character" or "characteritemdefinition" or "outfit" or "skin" => CustomItemRole.Character,
            "eid" or "emote" or "emoteitemdefinition" or "dance" or "danceitemdefinition" => CustomItemRole.Emote,
            "hid" or "hero" or "herotype" or "herodefinition" or "heroitemdefinition" => CustomItemRole.Hero,
            "hs" or "herospecialization" or "specialization" => CustomItemRole.HeroSpecialization,
            "cp" or "characterpart" or "customcharacterpart" or "part" => CustomItemRole.CharacterPart,
            "montage" or "animationmontage" or "animmontage" or "anim" => CustomItemRole.AnimationMontage,
            "soundcue" or "sound" or "cue" or "sc" => CustomItemRole.SoundCue,
            _ => null,
        };
    }

    public static CustomItemRole Parse(string? value) =>
        TryParse(value) ?? throw new InvalidDataException(
            $"Unknown custom item role '{value}'. Supported roles: CID, EID, HID, HS, CP, Montage, SoundCue.");

    public static string Code(this CustomItemRole role) => role switch
    {
        CustomItemRole.Character => "CID",
        CustomItemRole.Emote => "EID",
        CustomItemRole.Hero => "HID",
        CustomItemRole.HeroSpecialization => "HS",
        CustomItemRole.CharacterPart => "CP",
        CustomItemRole.AnimationMontage => "Montage",
        CustomItemRole.SoundCue => "SoundCue",
        _ => role.ToString(),
    };

    public static string Label(this CustomItemRole role) => role switch
    {
        CustomItemRole.Character => "Character Item Definition (Outfit)",
        CustomItemRole.Emote => "Emote Item Definition",
        CustomItemRole.Hero => "Hero Definition / Hero Type",
        CustomItemRole.HeroSpecialization => "Hero Specialization",
        CustomItemRole.CharacterPart => "Character Part",
        CustomItemRole.AnimationMontage => "Animation Montage",
        CustomItemRole.SoundCue => "Sound Cue",
        _ => role.ToString(),
    };

    public static string? RequiredPrefix(this CustomItemRole role) => role switch
    {
        CustomItemRole.Character => "CID_",
        CustomItemRole.Emote => "EID_",
        CustomItemRole.Hero => "HID_",
        CustomItemRole.HeroSpecialization => "HS_",
        CustomItemRole.CharacterPart => "CP_",
        _ => null,
    };

    /// <summary>Typical UAsset export class written to AssetRegistry.bin when the template's class cannot be read.</summary>
    public static string DefaultAssetClass(this CustomItemRole role) => role switch
    {
        CustomItemRole.Character => "AthenaCharacterItemDefinition",
        CustomItemRole.Emote => "AthenaDanceItemDefinition",
        CustomItemRole.Hero => "FortHeroType",
        CustomItemRole.HeroSpecialization => "FortHeroSpecialization",
        CustomItemRole.CharacterPart => "CustomCharacterPart",
        CustomItemRole.AnimationMontage => "AnimMontage",
        CustomItemRole.SoundCue => "SoundCue",
        _ => "Unknown",
    };

    /// <summary>Class-name fragments accepted for a role. A template is rejected only when readable
    /// class names are present and none of them matches the role.</summary>
    public static IReadOnlyList<string> AcceptedClassTokens(this CustomItemRole role) => role switch
    {
        CustomItemRole.Character => ["athenacharacteritemdefinition", "characteritemdefinition", "athenacharacter"],
        CustomItemRole.Emote => ["athenadanceitemdefinition", "danceitemdefinition", "athenadance"],
        CustomItemRole.Hero => ["fortherotype", "herotype", "herodefinition"],
        CustomItemRole.HeroSpecialization => ["fortherospecialization", "herospecialization", "specialization"],
        CustomItemRole.CharacterPart => ["customcharacterpart", "fortcharacterpart", "characterpart"],
        CustomItemRole.AnimationMontage => ["animmontage", "animationmontage", "montage"],
        CustomItemRole.SoundCue => ["soundcue"],
        _ => [],
    };

    public static bool ClassMatches(CustomItemRole role, IEnumerable<string> classNames)
    {
        var tokens = role.AcceptedClassTokens();
        var names = classNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim().ToLowerInvariant())
            .ToList();
        return tokens.Any(token => names.Any(name => name.Contains(token, StringComparison.Ordinal)));
    }

    public static bool IsCharacterGroupRole(CustomItemRole role) => role is
        CustomItemRole.Character or CustomItemRole.Hero or CustomItemRole.HeroSpecialization or CustomItemRole.CharacterPart;

    public static bool IsEmoteOnlyRole(CustomItemRole role) => role is CustomItemRole.Emote;
}

/// <summary>JSON manifest (format ofmt.custom-items/1) describing templates that are staged as a custom item pack.</summary>
public sealed class CustomItemManifest
{
    public string? Format { get; init; }
    public string Codename { get; init; } = string.Empty;
    public string? DisplayName { get; init; }
    public List<CustomItemManifestEntry> Items { get; init; } = [];
}

public sealed class CustomItemManifestEntry
{
    public string Role { get; init; } = string.Empty;
    public string Template { get; init; } = string.Empty;
    public string? Id { get; init; }
    public string? Part { get; init; }
    public string? ContentPath { get; init; }
    public string? TemplatePackagePath { get; init; }
    public Dictionary<string, string>? Replacements { get; init; }
    public List<string>? DependsOn { get; init; }
    public Dictionary<string, string>? Tags { get; init; }
}

public sealed record CustomItemStagedAsset(
    string Role,
    string RoleLabel,
    string Codename,
    string AssetName,
    string PackagePath,
    string PackageName,
    string ObjectPath,
    string ClassName,
    string TemplatePath,
    string TemplateSha256,
    bool ReferencesPatched,
    IReadOnlyList<string> OutputFiles,
    IReadOnlyList<string> DependsOn,
    IReadOnlyList<string> Warnings);

public sealed record CustomItemPackResult(
    string OutputDirectory,
    string ContentDirectory,
    string ManifestPath,
    string? RegistryPath,
    int RegistryEntryCount,
    int RegistryAddedCount,
    int RegistryUpdatedCount,
    IReadOnlyList<CustomItemStagedAsset> Assets,
    IReadOnlyList<string> Verification,
    IReadOnlyList<string> Warnings)
{
    public int ContentFileCount => Assets.Sum(asset => asset.OutputFiles.Count);
}

/// <summary>One FAssetData entry of an Unreal AssetRegistry.bin (UE 4.26 registry format version 6).</summary>
public sealed record RegistryAssetRecord(
    string ObjectPath,
    string PackageFolderPath,
    string AssetClass,
    string PackageName,
    string AssetName,
    IReadOnlyList<KeyValuePair<string, string>> Tags,
    IReadOnlyList<uint> ChunkIds,
    uint PackageTags);

public sealed record RegistryWriteResult(
    string OutputPath,
    string HeaderVariant,
    int TotalEntries,
    int AddedEntries,
    int UpdatedEntries,
    bool CreatedNew,
    IReadOnlyList<string> Verification);

public sealed record CustomRegistryScanResult(
    string ContentRoot,
    string OutputPath,
    int ScannedAssetCount,
    int AddedEntries,
    int UpdatedEntries,
    int TotalEntries,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Verification);

public static class CustomItemManifestJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
