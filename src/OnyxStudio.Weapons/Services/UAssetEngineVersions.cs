using UAssetAPI.UnrealTypes;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

/// <summary>Engine version choices for reading, JSON export and binary export (mirrors UAssetGUI's CLI options).</summary>
public static class UAssetEngineVersions
{
    private static readonly (EngineVersion Version, string Label)[] Supported =
    [
        (EngineVersion.UNKNOWN, "Auto"),
        (EngineVersion.VER_UE4_23, "UE 4.23"),
        (EngineVersion.VER_UE4_24, "UE 4.24"),
        (EngineVersion.VER_UE4_25, "UE 4.25"),
        (EngineVersion.VER_UE4_26, "UE 4.26"),
        (EngineVersion.VER_UE4_27, "UE 4.27"),
        (EngineVersion.VER_UE5_0, "UE 5.0"),
        (EngineVersion.VER_UE5_1, "UE 5.1"),
        (EngineVersion.VER_UE5_2, "UE 5.2"),
        (EngineVersion.VER_UE5_3, "UE 5.3"),
        (EngineVersion.VER_UE5_4, "UE 5.4"),
        (EngineVersion.VER_UE5_5, "UE 5.5"),
        (EngineVersion.VER_UE5_6, "UE 5.6"),
        (EngineVersion.VER_UE5_7, "UE 5.7"),
    ];

    public static IReadOnlyList<UAssetEngineOption> Options { get; } = Supported
        .Select(entry => new UAssetEngineOption(entry.Label, entry.Version.ToString(), entry.Version == EngineVersion.UNKNOWN))
        .ToList();

    public static string Label(EngineVersion version)
    {
        var match = Supported.FirstOrDefault(entry => entry.Version == version);
        if (!string.IsNullOrWhiteSpace(match.Label))
        {
            return match.Label;
        }

        var name = version.ToString();
        if (name.StartsWith("VER_UE4_", StringComparison.Ordinal))
        {
            return "UE 4." + name["VER_UE4_".Length..];
        }

        if (name.StartsWith("VER_UE5_", StringComparison.Ordinal))
        {
            return "UE 5." + name["VER_UE5_".Length..];
        }

        return version == EngineVersion.UNKNOWN ? "Auto" : name;
    }

    public static bool TryParse(string? text, out EngineVersion version)
    {
        version = EngineVersion.UNKNOWN;
        var raw = (text ?? string.Empty).Trim();
        if (raw.Length == 0 || raw.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("unknown", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var upper = raw.ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);
        if (upper.StartsWith("UE4.", StringComparison.Ordinal))
        {
            upper = "4." + upper["UE4.".Length..];
        }
        else if (upper.StartsWith("UE5.", StringComparison.Ordinal))
        {
            upper = "5." + upper["UE5.".Length..];
        }

        if (upper.StartsWith("UE", StringComparison.Ordinal) && upper.Length > 2 && char.IsDigit(upper[2]))
        {
            upper = upper[2..];
        }

        if (Version.TryParse(upper, out var dotted) && dotted.Major is 4 or 5)
        {
            var enumName = $"VER_UE{dotted.Major}_{dotted.Minor}";
            if (Enum.TryParse<EngineVersion>(enumName, ignoreCase: true, out var parsed) &&
                parsed != EngineVersion.UNKNOWN &&
                Supported.Any(entry => entry.Version == parsed))
            {
                version = parsed;
                return true;
            }

            return false;
        }

        if (Enum.TryParse<EngineVersion>(raw, ignoreCase: true, out var fromName) &&
            Enum.IsDefined(typeof(EngineVersion), fromName))
        {
            version = fromName;
            return true;
        }

        if (int.TryParse(raw, out var numeric) && Enum.IsDefined(typeof(EngineVersion), numeric))
        {
            version = (EngineVersion)numeric;
            return true;
        }

        return false;
    }

    public static EngineVersion Parse(string? text)
    {
        if (TryParse(text, out var version))
        {
            return version;
        }

        var allowed = string.Join(", ", Supported.Select(entry => entry.Version == EngineVersion.UNKNOWN ? "auto" : entry.Label.Replace("UE ", "")));
        throw new InvalidOperationException(
            $"Unknown engine version '{text}'. Use auto, 4.26, 5.1, VER_UE4_26 or an EngineVersion number. Allowed: {allowed}.");
    }
}
