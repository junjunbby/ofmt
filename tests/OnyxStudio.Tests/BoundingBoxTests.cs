using System.Numerics;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Tests;

public sealed class BoundingBoxTests
{
    [Fact]
    public void YUpToZUp_RotatesDepthIntoBlenderDepthAxis()
    {
        var source = new BoundingBox(new Vector3(-1, -2, 0), new Vector3(1, 2, 0.5f));

        var converted = source.ConvertYUpToZUp();

        Assert.Equal(2f, converted.Size.X);
        Assert.Equal(0.5f, converted.Size.Y);
        Assert.Equal(4f, converted.Size.Z);
        Assert.Equal(-2f, converted.Min.Z);
        Assert.Equal(2f, converted.Max.Z);
    }

    [Fact]
    public void FromPoints_IgnoresNonFiniteValues()
    {
        var bounds = BoundingBox.FromPoints(
        [
            new Vector3(float.NaN, 0, 0),
            new Vector3(-1, -2, -3),
            new Vector3(1, 2, 3),
        ]);

        Assert.True(bounds.IsValid);
        Assert.Equal(new Vector3(-1, -2, -3), bounds.Min);
        Assert.Equal(new Vector3(1, 2, 3), bounds.Max);
    }

    [Fact]
    public void EmptyPoints_ReturnsZeroBounds()
    {
        var bounds = BoundingBox.FromPoints([]);

        Assert.Equal(Vector3.Zero, bounds.Min);
        Assert.Equal(Vector3.Zero, bounds.Max);
        Assert.True(bounds.IsValid);
    }
}
