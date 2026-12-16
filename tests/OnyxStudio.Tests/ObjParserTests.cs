using OnyxStudio.Core.Exceptions;
using OnyxStudio.Mesh.Wavefront;

namespace OnyxStudio.Tests;

public sealed class ObjParserTests
{
    private readonly ObjParser _parser = new();

    [Fact]
    public async Task Cube_HasExpectedGeometryCounts()
    {
        var scene = await _parser.ParseAsync(
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            CancellationToken.None);

        Assert.Equal(24, scene.Positions.Count);
        Assert.Equal(24, scene.TextureCoordinates.Count);
        Assert.Equal(24, scene.Normals.Count);
        Assert.Equal(12, scene.Triangles.Count);
        Assert.Contains("M_Cube", scene.Materials.Keys);
    }

    [Fact]
    public async Task QuadFace_IsTriangulated()
    {
        var directory = TestPaths.NewOutput("obj-quad");
        var path = Path.Combine(directory, "quad.obj");
        await File.WriteAllTextAsync(
            path,
            "v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nf 1 2 3 4\n",
            CancellationToken.None);

        var scene = await _parser.ParseAsync(path, CancellationToken.None);

        Assert.Equal(4, scene.Positions.Count);
        Assert.Equal(2, scene.Triangles.Count);

        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task OutOfRangeFaceIndex_ReportsLineAndCode()
    {
        var exception = await Assert.ThrowsAsync<MeshImportException>(() =>
            _parser.ParseAsync(TestPaths.Asset("broken.obj"), CancellationToken.None));

        Assert.Equal("mesh.obj_index_range", exception.Code);
        Assert.Contains("line 5", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingFile_ThrowsTypedImportError()
    {
        var exception = await Assert.ThrowsAsync<MeshImportException>(() =>
            _parser.ParseAsync(Path.Combine(TestPaths.Root, "missing.obj"), CancellationToken.None));

        Assert.Equal("mesh.file_missing", exception.Code);
    }
}
