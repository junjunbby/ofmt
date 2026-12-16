using System.Numerics;
using OnyxStudio.Core.Models;
using OnyxStudio.Mesh;

namespace OnyxStudio.Tests;

public sealed class UnitConversionTests
{
    [Theory]
    [InlineData(1.0, 0.01)]
    [InlineData(100.0, 1.0)]
    [InlineData(2.54, 0.0254)]
    public void FbxScaleFactor_IsConvertedToMeters(double factor, double expected)
    {
        Assert.Equal(expected, UnitConversion.FbxMetersPerUnit(factor), precision: 8);
    }

    [Fact]
    public void Bounds_AreScaledWithoutChangingTheCoordinateSystem()
    {
        var bounds = new BoundingBox(new Vector3(-100, -100, -100), new Vector3(100, 100, 100));

        var scaled = UnitConversion.Scale(bounds, 0.01);

        Assert.Equal(new Vector3(-1, -1, -1), scaled.Min);
        Assert.Equal(new Vector3(1, 1, 1), scaled.Max);
        Assert.Equal(2f, scaled.Size.X);
    }

    [Fact]
    public void AsciiFbx_UnitScaleIsParsedWithoutBlender()
    {
        var path = Path.Combine(Path.GetTempPath(), $"onyx-unit-{Guid.NewGuid():N}.fbx");
        try
        {
            File.WriteAllText(path, "; FBX 7.4.0 project file\nUnitScaleFactor: 100\n");
            var reading = FbxUnitReader.Read(path);

            Assert.True(reading.Found);
            Assert.Equal(100.0, reading.UnitScaleFactor, precision: 6);
            Assert.Equal(1.0, reading.MetersPerUnit, precision: 8);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OriginalUnitScaleFactor_IsNotUsedAsTheFileUnit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"onyx-unit-original-{Guid.NewGuid():N}.fbx");
        try
        {
            File.WriteAllText(path, "; FBX 7.4.0 project file\nOriginalUnitScaleFactor: 100\nUnitScaleFactor: 1\n");
            var reading = FbxUnitReader.Read(path);

            Assert.True(reading.Found);
            Assert.Equal(1.0, reading.UnitScaleFactor, precision: 6);
            Assert.Equal(0.01, reading.MetersPerUnit, precision: 8);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CubeFbx_DeclaresCentimetersAndReadsAsMetersPerUnit()
    {
        var fbx = FindCubeFbx();
        Assert.NotNull(fbx);

        var reading = FbxUnitReader.Read(fbx);

        Assert.True(reading.Found);
        Assert.Equal(1.0, reading.UnitScaleFactor, precision: 6);
        Assert.Equal(0.01, reading.MetersPerUnit, precision: 8);
    }

    private static string? FindCubeFbx()
    {
        var directory = Path.Combine(TestPaths.Root, "artifacts", "phase2", "runs", "cube_textured", "mesh");
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.fbx").FirstOrDefault()
            : null;
    }
}
