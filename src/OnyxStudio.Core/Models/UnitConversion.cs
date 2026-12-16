using System.Numerics;

namespace OnyxStudio.Core.Models;

/// <summary>
/// Canonical Onyx Studio coordinates are right-handed, Y-up and measured in meters.
/// Blender/FBX use Z-up internally; that conversion stays at the boundary.
/// </summary>
public static class UnitConversion
{
    public const double MetersPerUnit = 1.0;

    public const double FbxCentimetersPerMeter = 100.0;

    public static double FbxMetersPerUnit(double unitScaleFactor)
    {
        if (!double.IsFinite(unitScaleFactor) || unitScaleFactor <= 0)
        {
            return MetersPerUnit;
        }

        // FBX UnitScaleFactor is expressed in centimeters per file unit.
        // A factor of 1 means centimeters; 100 means meters.
        return unitScaleFactor / FbxCentimetersPerMeter;
    }

    public static Vector3 Scale(Vector3 value, double metersPerUnit)
    {
        var factor = Validate(metersPerUnit);
        return new Vector3(
            (float)(value.X * factor),
            (float)(value.Y * factor),
            (float)(value.Z * factor));
    }

    public static BoundingBox Scale(BoundingBox bounds, double metersPerUnit)
    {
        var factor = Validate(metersPerUnit);
        return new BoundingBox(
            Scale(bounds.Min, factor),
            Scale(bounds.Max, factor));
    }

    private static double Validate(double metersPerUnit)
    {
        if (!double.IsFinite(metersPerUnit) || metersPerUnit <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(metersPerUnit),
                "Meters per unit must be finite and greater than zero.");
        }

        return metersPerUnit;
    }
}
