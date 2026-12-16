using OnyxStudio.Mesh.Wavefront;

namespace OnyxStudio.Tests;

public sealed class ObjMeshImporterTests
{
    private readonly ObjMeshImporter _importer = new();

    [Fact]
    public async Task Cube_ImportsMaterialsTexturesAndBounds()
    {
        var mesh = await _importer.ImportAsync(
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            CancellationToken.None);

        Assert.Equal(24, mesh.VertexCount);
        Assert.Equal(12, mesh.TriangleCount);
        Assert.Equal(1, mesh.UvChannelCount);
        Assert.Equal(24, mesh.NormalCount);
        Assert.Equal(1, mesh.MaterialSlotCount);
        Assert.Equal(2, mesh.TextureBindingCount);
        Assert.Equal(-1f, mesh.Bounds.Min.X);
        Assert.Equal(1f, mesh.Bounds.Max.Y);
        Assert.Equal("2 x 2 x 2", mesh.Bounds.ToDisplayString());
    }

    [Fact]
    public async Task MultiMaterial_KeepsBothMaterialSlots()
    {
        var mesh = await _importer.ImportAsync(
            TestPaths.Asset("multi_material", "multi_material.obj"),
            CancellationToken.None);

        Assert.Equal(48, mesh.VertexCount);
        Assert.Equal(24, mesh.TriangleCount);
        Assert.Equal(2, mesh.MaterialSlotCount);
        Assert.Equal(2, mesh.TextureBindingCount);
        Assert.Contains(mesh.Materials, material => material.Name == "M_Red");
        Assert.Contains(mesh.Materials, material => material.Name == "M_Blue");
    }

    [Fact]
    public async Task MissingTexture_IsReportedAsWarningNotSilentFailure()
    {
        var directory = TestPaths.NewOutput("obj-missing-texture");
        var obj = Path.Combine(directory, "missing_texture.obj");
        var mtl = Path.Combine(directory, "missing_texture.mtl");
        await File.WriteAllTextAsync(obj, "mtllib missing_texture.mtl\nv 0 0 0\nv 1 0 0\nv 0 1 0\nusemtl M\nf 1 2 3\n", CancellationToken.None);
        await File.WriteAllTextAsync(mtl, "newmtl M\nmap_Kd absent.png\n", CancellationToken.None);

        var mesh = await _importer.ImportAsync(obj, CancellationToken.None);

        Assert.Equal(0, mesh.TextureBindingCount);
        Assert.Contains(mesh.Warnings, warning => warning.Contains("absent.png", StringComparison.OrdinalIgnoreCase));

        Directory.Delete(directory, recursive: true);
    }
}
