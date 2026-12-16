using OnyxStudio.Core.Models;
using OnyxStudio.Mesh;

namespace OnyxStudio.Tests;

public sealed class AssimpFbxImportTests
{
    [Fact]
    public async Task BlenderCubeFbx_IsReadableByAssimp()
    {
        var fbx = FindFbx("cube_textured");
        Assert.NotNull(fbx);

        var mesh = await new AssimpMeshImporter().ImportAsync(fbx, CancellationToken.None);

        Assert.Equal(MeshFormat.Fbx, mesh.Format);
        Assert.Equal(12, mesh.TriangleCount);
        // Assimp keeps normal/UV seams split (36), while Blender's own
        // re-import reports 24. Both triangle counts are identical.
        Assert.Equal(36, mesh.VertexCount);
        Assert.True(mesh.MaterialSlotCount >= 1);
        // The FBX declares centimeter units. The importer normalizes the
        // metadata to the canonical meter system, so the 2m cube stays 2m.
        Assert.Equal(0.01, mesh.MetersPerUnit, precision: 8);
        Assert.True(mesh.Bounds.ApproximatelyEquals(new BoundingBox(
            new System.Numerics.Vector3(-1, -1, -1),
            new System.Numerics.Vector3(1, 1, 1)), 0.01f), mesh.Bounds.ToDetailedString());
    }

    [Fact]
    public async Task BlenderAlphaPanelFbx_KeepsYUpBounds()
    {
        var fbx = FindFbx("alpha_panel");
        Assert.NotNull(fbx);

        var mesh = await new AssimpMeshImporter().ImportAsync(fbx, CancellationToken.None);

        Assert.Equal(MeshFormat.Fbx, mesh.Format);
        Assert.Equal(2, mesh.TriangleCount);
        Assert.Equal(0.01, mesh.MetersPerUnit, precision: 8);
        // The source panel is 2m wide and 2m high in Y-up. A Z-up import
        // would incorrectly produce 2 x 0 x 2.
        Assert.Equal(2f, mesh.Bounds.Size.X, precision: 3);
        Assert.Equal(2f, mesh.Bounds.Size.Y, precision: 3);
        Assert.Equal(0f, mesh.Bounds.Size.Z, precision: 3);
    }

    private static string? FindFbx(string model)
    {
        var directory = Path.Combine(TestPaths.Root, "artifacts", "phase2", "runs", model, "mesh");
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.fbx").FirstOrDefault()
            : null;
    }
}
