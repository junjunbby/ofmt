using System.Security.Cryptography;
using System.Text;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Guarantees byte-identical round-trip output for unchanged assets. The baseline contains the
/// raw bytes of the asset (.uasset) and all of its companion files (.uexp/.ubulk/.uptnl). Writing
/// unchanged assets copies those bytes and verifies every file byte-for-byte; any deviation throws
/// and blocks the save.
/// </summary>
public static class UAssetRoundTripGuard
{
    private static readonly string[] SidecarExtensions = [".uasset", ".uexp", ".ubulk", ".uptnl"];

    public static IReadOnlyDictionary<string, byte[]> Capture(string assetPath)
    {
        var full = Path.GetFullPath(assetPath);
        if (full.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            full = Path.ChangeExtension(full, ".uasset");
        }

        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var extension in SidecarExtensions)
        {
            var candidate = Path.ChangeExtension(full, extension);
            if (File.Exists(candidate))
            {
                result[extension] = File.ReadAllBytes(candidate);
            }
        }

        if (!result.ContainsKey(".uasset"))
        {
            throw new FileNotFoundException($"Round-trip baseline could not find the asset file: {full}", full);
        }

        return result;
    }

    public static bool BaselineHasUexp(IReadOnlyDictionary<string, byte[]> baseline) =>
        baseline.ContainsKey(".uexp");

    public static void WriteBaseline(IReadOnlyDictionary<string, byte[]> baseline, string stagedAssetPath)
    {
        foreach (var extension in SidecarExtensions)
        {
            var target = Path.ChangeExtension(stagedAssetPath, extension);
            if (baseline.TryGetValue(extension, out var bytes))
            {
                File.WriteAllBytes(target, bytes);
            }
            else if (File.Exists(target))
            {
                File.Delete(target);
            }
        }
    }

    /// <summary>
    /// Compares the staged files with the baseline. Throws InvalidDataException with a precise
    /// round-trip block message when any file is missing, extra or differs in a single byte.
    /// </summary>
    public static string VerifyStaged(IReadOnlyDictionary<string, byte[]> baseline, string stagedAssetPath)
    {
        var differences = new List<string>();
        var totalBytes = 0;
        string? assetHash = null;
        foreach (var extension in SidecarExtensions)
        {
            var target = Path.ChangeExtension(stagedAssetPath, extension);
            var expectedExists = baseline.TryGetValue(extension, out var expected);
            var actualExists = File.Exists(target);
            if (expectedExists != actualExists)
            {
                differences.Add($"{extension}: expected {(expectedExists ? "present" : "absent")}, found {(actualExists ? "present" : "absent")}");
                continue;
            }

            if (!expectedExists)
            {
                continue;
            }

            var actual = File.ReadAllBytes(target);
            totalBytes += actual.Length;
            if (!actual.AsSpan().SequenceEqual(expected!))
            {
                var firstDiff = FirstDifference(expected!, actual);
                differences.Add(
                    $"{extension}: expected {expected!.Length} byte(s) SHA-256 {Hash(expected)}, found {actual.Length} byte(s) SHA-256 {Hash(actual)} (first difference at byte {firstDiff})");
            }
            else if (extension == ".uasset")
            {
                assetHash = Hash(actual);
            }
        }

        if (differences.Count > 0)
        {
            throw new InvalidDataException(
                $"Round-trip block for '{Path.GetFileName(stagedAssetPath)}': the unchanged asset was not reproduced byte-identically. Saving blocked. Differences: {string.Join("; ", differences)}.");
        }

        return $"Unchanged asset round-trip verified: {baseline.Count} file(s), {totalBytes} byte(s) byte-identical (SHA-256 {assetHash}). Read-back check passed.";
    }

    public static string FormatHex(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(bytes.Length * 3);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            builder.Append(bytes[i].ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    public static byte[] ParseHex(string input)
    {
        var clean = new string((input ?? string.Empty).Where(character => !char.IsWhiteSpace(character)).ToArray());
        if (clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            clean = clean[2..];
        }

        if (clean.Length == 0)
        {
            return [];
        }

        if (clean.Length % 2 != 0)
        {
            throw new FormatException($"Hex bytes need an even number of hex digits, got {clean.Length} digit(s). Use pairs such as 01 02 FF.");
        }

        try
        {
            return Convert.FromHexString(clean);
        }
        catch (FormatException exception)
        {
            throw new FormatException($"'{input}' contains characters that are not hex digits (0-9, A-F).", exception);
        }
    }

    private static int FirstDifference(byte[] expected, byte[] actual)
    {
        var limit = Math.Min(expected.Length, actual.Length);
        for (var i = 0; i < limit; i++)
        {
            if (expected[i] != actual[i])
            {
                return i;
            }
        }

        return limit;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
