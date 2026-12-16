using System.Globalization;
using System.Numerics;

namespace OnyxStudio.Core.Models;

public readonly record struct BoundingBox(Vector3 Min, Vector3 Max)
{
    public bool IsValid =>
        !float.IsNaN(Min.X) && !float.IsNaN(Min.Y) && !float.IsNaN(Min.Z) &&
        !float.IsNaN(Max.X) && !float.IsNaN(Max.Y) && !float.IsNaN(Max.Z) &&
        Max.X >= Min.X && Max.Y >= Min.Y && Max.Z >= Min.Z;

    public Vector3 Size => Max - Min;

    public Vector3 Center => (Min + Max) * 0.5f;

    public static BoundingBox FromPoints(IEnumerable<Vector3> points)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        var any = false;

        foreach (var point in points)
        {
            if (!IsFinite(point))
            {
                continue;
            }

            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
            any = true;
        }

        return any ? new BoundingBox(min, max) : new BoundingBox(Vector3.Zero, Vector3.Zero);
    }

    public BoundingBox ConvertYUpToZUp()
    {
        // OBJ and Three.js use Y-up. Blender and the FBX inspection use
        // Z-up. The axis conversion is a -90 degree rotation around X:
        // (x, y, z) -> (x, -z, y).
        var corners = new[]
        {
            new Vector3(Min.X, Min.Y, Min.Z),
            new Vector3(Min.X, Min.Y, Max.Z),
            new Vector3(Min.X, Max.Y, Min.Z),
            new Vector3(Min.X, Max.Y, Max.Z),
            new Vector3(Max.X, Min.Y, Min.Z),
            new Vector3(Max.X, Min.Y, Max.Z),
            new Vector3(Max.X, Max.Y, Min.Z),
            new Vector3(Max.X, Max.Y, Max.Z),
        };

        return FromPoints(corners.Select(point => new Vector3(point.X, -point.Z, point.Y)));
    }

    public bool ApproximatelyEquals(BoundingBox other, float tolerance = 0.001f)
    {
        var size = Size;
        var otherSize = other.Size;
        var scale = MathF.Max(1f, MathF.Max(size.Length(), otherSize.Length()));
        return Vector3.Distance(Min, other.Min) <= tolerance * scale &&
               Vector3.Distance(Max, other.Max) <= tolerance * scale;
    }

    public string ToDisplayString()
    {
        var size = Size;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{size.X:0.###} x {size.Y:0.###} x {size.Z:0.###}");
    }

    public string ToDetailedString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"min ({Min.X:0.###}, {Min.Y:0.###}, {Min.Z:0.###})  max ({Max.X:0.###}, {Max.Y:0.###}, {Max.Z:0.###})");
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
