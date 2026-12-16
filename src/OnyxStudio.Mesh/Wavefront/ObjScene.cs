using System.Numerics;

namespace OnyxStudio.Mesh.Wavefront;

public sealed class ObjScene
{
    public List<Vector3> Positions { get; } = new();

    public List<Vector2> TextureCoordinates { get; } = new();

    public List<Vector3> Normals { get; } = new();

    public List<ObjTriangle> Triangles { get; } = new();

    public List<string> MaterialLibraries { get; } = new();

    public List<string> ObjectNames { get; } = new();

    public Dictionary<string, ObjMaterial> Materials { get; } = new(StringComparer.Ordinal);

    public List<string> Warnings { get; } = new();

    public IEnumerable<int> ReferencedPositionIndices =>
        Triangles.SelectMany(triangle => new[] { triangle.A, triangle.B, triangle.C }).Distinct();
}

public sealed record ObjTriangle(
    int A,
    int B,
    int C,
    int? TextureA,
    int? TextureB,
    int? TextureC,
    int? NormalA,
    int? NormalB,
    int? NormalC,
    string MaterialName);

public sealed class ObjMaterial
{
    public ObjMaterial(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public Vector3 DiffuseColor { get; set; } = Vector3.One;

    public Dictionary<string, string> Maps { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["diffuse"] = string.Empty,
        ["normal"] = string.Empty,
        ["specular"] = string.Empty,
        ["opacity"] = string.Empty,
    };

    public string GetMap(string slot) => Maps.TryGetValue(slot, out var value) ? value : string.Empty;

    public void SetMap(string slot, string path) => Maps[slot] = path;
}
