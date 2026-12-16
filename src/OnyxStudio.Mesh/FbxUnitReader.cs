using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Mesh;

public sealed record FbxUnitReading(
    double UnitScaleFactor,
    double MetersPerUnit,
    bool Found,
    string? Warning);

/// <summary>
/// Assimp exposes FBX vertices in file units. The FBX UnitScaleFactor is
/// stored in the file as centimeters per unit. This reader makes that
/// boundary explicit before the mesh metadata reaches the pipeline.
/// </summary>
public static partial class FbxUnitReader
{
    private const int SearchLimit = 2 * 1024 * 1024;

    public static FbxUnitReading Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var searchBytes = bytes.Length > SearchLimit ? bytes[..SearchLimit] : bytes;
        var text = Encoding.ASCII.GetString(searchBytes);
        var keyIndex = FindUnitScaleKey(text);
        if (keyIndex < 0)
        {
            return Missing();
        }

        var isAscii = text.TrimStart('\uFEFF', '\r', '\n', ' ')
            .StartsWith("; FBX", StringComparison.OrdinalIgnoreCase);
        var unitScale = isAscii
            ? ReadAscii(text, keyIndex)
            : ReadBinary(searchBytes, keyIndex);

        if (unitScale is null || unitScale <= 0 || !double.IsFinite(unitScale.Value))
        {
            return Missing();
        }

        return new FbxUnitReading(
            unitScale.Value,
            UnitConversion.FbxMetersPerUnit(unitScale.Value),
            true,
            null);
    }

    private static int FindUnitScaleKey(string text)
    {
        var searchFrom = 0;
        while (searchFrom < text.Length)
        {
            var index = text.IndexOf("UnitScaleFactor", searchFrom, StringComparison.Ordinal);
            if (index < 0)
            {
                return -1;
            }

            // "OriginalUnitScaleFactor" contains the same suffix. It is a
            // separate metadata field and must not be used as the file unit.
            var prefixStart = Math.Max(0, index - "Original".Length);
            var prefix = text.Substring(prefixStart, index - prefixStart);
            if (!prefix.EndsWith("Original", StringComparison.Ordinal))
            {
                return index;
            }

            searchFrom = index + "UnitScaleFactor".Length;
        }

        return -1;
    }

    private static double? ReadAscii(string text, int keyIndex)
    {
        var windowLength = Math.Min(220, text.Length - keyIndex);
        var window = text.Substring(keyIndex, windowLength);
        var match = UnitScaleNumberRegex().Match(window);
        return match.Success && double.TryParse(
            match.Groups[1].Value,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var value)
            ? value
            : null;
    }

    private static double? ReadBinary(byte[] bytes, int keyIndex)
    {
        var start = keyIndex + "UnitScaleFactor".Length;
        var end = Math.Min(bytes.Length - sizeof(double) - 1, start + 160);
        for (var index = start; index < end; index++)
        {
            if (bytes[index] != 0x44) // FBX property type 'D' (double)
            {
                continue;
            }

            var value = BinaryPrimitives.ReadDoubleLittleEndian(bytes.AsSpan(index + 1, sizeof(double)));
            if (double.IsFinite(value) && value is > 0 and <= 1_000_000)
            {
                return value;
            }
        }

        return null;
    }

    private static FbxUnitReading Missing() => new(
        1.0,
        UnitConversion.MetersPerUnit,
        false,
        "FBX unit metadata was not found; coordinates are treated as meters.");

    [GeneratedRegex(@"UnitScaleFactor[\s\S]{0,180}?([-+]?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?)")]
    private static partial Regex UnitScaleNumberRegex();
}
