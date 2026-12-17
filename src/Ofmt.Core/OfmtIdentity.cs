namespace Ofmt.Core;

/// <summary>
/// Central product identity, data-folder names and environment-variable lookup.
/// New variables use the OFMT_ prefix. The Legacy* constants and the ONYXSTUDIO_ fallback
/// are deliberate, documented legacy compatibility for existing installations; see
/// docs/LEGACY_COMPATIBILITY.md before removing them.
/// </summary>
public static class OfmtIdentity
{
    public const string ProductName = "OFMT";
    public const string ProductFullName = "Onyx Fortnite Modding Tool";
    public const string DataFolderName = "OFMT";
    // Legacy compatibility (docs/LEGACY_COMPATIBILITY.md): read-only migration sources.
    public const string LegacyDataFolderName = "OnyxStudio";
    public const string OlderLegacyDataFolderName = "S9Studio";
    public const string EnvironmentPrefix = "OFMT_";
    public const string LegacyEnvironmentPrefix = "ONYXSTUDIO_";

    public static string LocalDataRoot => GetLocalDataFolder(DataFolderName);

    public static string TempRoot => Path.Combine(Path.GetTempPath(), DataFolderName);

    public static string GetLocalDataFolder(string folderName) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        folderName);

    /// <summary>Reads OFMT_&lt;suffix&gt; first and falls back to the legacy ONYXSTUDIO_&lt;suffix&gt; variable.</summary>
    public static string? GetEnvironmentVariable(string suffix) => FindEnvironmentVariable(suffix)?.Value;

    /// <summary>Returns the resolved variable name and value so callers can report the actual source.</summary>
    public static (string Name, string Value)? FindEnvironmentVariable(string suffix)
    {
        if (string.IsNullOrWhiteSpace(suffix))
        {
            return null;
        }

        var currentName = EnvironmentPrefix + suffix;
        var current = Environment.GetEnvironmentVariable(currentName);
        if (!string.IsNullOrWhiteSpace(current))
        {
            return (currentName, current);
        }

        var legacyName = LegacyEnvironmentPrefix + suffix;
        var legacy = Environment.GetEnvironmentVariable(legacyName);
        return !string.IsNullOrWhiteSpace(legacy) ? (legacyName, legacy) : null;
    }
}
