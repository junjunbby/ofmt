namespace OnyxStudio.AppLogic;

/// <summary>Shared editor option lists and small display helpers used by the raw asset editor UI.</summary>
public static class RawAssetUi
{
    public static readonly IReadOnlyList<string> TextureFormatOptions = ["PNG", "TGA", "JPG", "DDS"];

    public static readonly IReadOnlyList<string> TextureCompressionOptions =
    [
        "TC_DEFAULT", "TC_NORMALMAP", "TC_MASKS", "TC_GRAYSCALE", "TC_BC7", "TC_BC5", "TC_EDITOR_ICON",
    ];

    public static readonly IReadOnlyList<string> TextureFilterOptions =
    [
        "TF_DEFAULT", "TF_NEAREST", "TF_BILINEAR", "TF_TRILINEAR", "TF_ANISOTROPIC",
    ];

    public static readonly IReadOnlyList<string> TextureMipGenOptions =
    [
        "TMGS_FROM_TEXTURE_GROUP", "TMGS_SIMPLE_AVERAGE", "TMGS_SHARPEN0", "TMGS_SHARPEN1", "TMGS_SHARPEN2",
        "TMGS_SHARPEN3", "TMGS_SHARPEN4", "TMGS_SHARPEN5", "TMGS_NO_MIPMAPS",
    ];

    public static readonly IReadOnlyList<string> TextureGroupOptions =
    [
        "TEXTUREGROUP_WORLD", "TEXTUREGROUP_CHARACTER", "TEXTUREGROUP_WEAPON", "TEXTUREGROUP_UI",
        "TEXTUREGROUP_EFFECTS", "TEXTUREGROUP_SKYBOX",
    ];

    public static readonly IReadOnlyList<string> SoundLoadingOptions =
    [
        "INHERITED", "RETAIN_ON_LOAD", "PRIME_ON_LOAD", "LOAD_ON_DEMAND", "FORCE_INLINE",
    ];

    public static readonly IReadOnlyList<string> MeshCollisionOptions =
    [
        "Default", "SimpleAndComplex", "UseSimpleAsComplex", "UseComplexAsSimple",
    ];

    private const string Blocks = " ▁▂▃▄▅▆▇█";

    /// <summary>Renders normalized audio peaks as a compact Unicode waveform line for edit boxes/logs.</summary>
    public static string ToWaveformText(IReadOnlyList<float> peaks, int width = 64)
    {
        if (peaks.Count == 0 || width <= 0)
        {
            return new string('·', Math.Max(1, width));
        }

        var builder = new System.Text.StringBuilder(width);
        for (var column = 0; column < width; column++)
        {
            var start = column * peaks.Count / width;
            var end = Math.Max(start + 1, (column + 1) * peaks.Count / width);
            var peak = 0f;
            for (var index = start; index < end && index < peaks.Count; index++)
            {
                peak = Math.Max(peak, Math.Abs(peaks[index]));
            }

            var level = (int)Math.Round(Math.Clamp(peak, 0f, 1f) * (Blocks.Length - 1));
            builder.Append(Blocks[level]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Resolves the retoc output path: for to-zen it must end in .utoc; a folder or empty value
    /// gets the pak base name appended. For unpack/to-legacy a plain folder is returned.
    /// </summary>
    public static string ResolveRetocOutputPath(string? output, string stagingRoot, string pakBaseName, bool forZen)
    {
        var cleaned = (output ?? string.Empty).Trim().Trim('"');
        var baseName = string.IsNullOrWhiteSpace(pakBaseName) ? "OnyxRaw" : pakBaseName.Trim();
        if (baseName.EndsWith("_P", StringComparison.OrdinalIgnoreCase))
        {
            baseName = baseName[..^2];
        }

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            var fallback = Path.Combine(stagingRoot, forZen ? "RetocOut" : "RetocOut");
            return forZen ? Path.Combine(fallback, baseName + ".utoc") : fallback;
        }

        if (!forZen)
        {
            return cleaned;
        }

        if (cleaned.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(cleaned))
        {
            return cleaned;
        }

        var looksLikeFile = cleaned.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) ||
                            (Path.HasExtension(cleaned) && !Directory.Exists(cleaned) && !cleaned.EndsWith(Path.DirectorySeparatorChar) && !cleaned.EndsWith(Path.AltDirectorySeparatorChar));
        if (looksLikeFile && !Directory.Exists(cleaned))
        {
            return Path.HasExtension(cleaned) ? cleaned : Path.Combine(cleaned, baseName + ".utoc");
        }

        return Path.Combine(cleaned, baseName + ".utoc");
    }

    public static string FormatDuration(double seconds) =>
        seconds >= 60 ? $"{(int)(seconds / 60)}:{seconds % 60:00.0}" : $"{seconds:0.000} s";
}
