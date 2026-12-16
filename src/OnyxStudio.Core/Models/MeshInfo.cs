namespace OnyxStudio.Core.Models;

public sealed record TextureBinding(string Slot, string? Path, bool Exists)
{
    public string FileName => string.IsNullOrWhiteSpace(Path) ? "(none)" : System.IO.Path.GetFileName(Path);
}

public sealed record MaterialInfo(string Name, IReadOnlyList<TextureBinding> Textures)
{
    public int ExistingTextureCount => Textures.Count(texture => texture.Exists);
}

public sealed record MeshInfo(
    string SourcePath,
    string FileName,
    MeshFormat Format,
    long SizeBytes,
    string Sha256,
    int VertexCount,
    int TriangleCount,
    int UvChannelCount,
    int NormalCount,
    int MaterialSlotCount,
    BoundingBox Bounds,
    IReadOnlyList<MaterialInfo> Materials,
    IReadOnlyList<string> Warnings,
    double MetersPerUnit = 1.0)
{
    public bool HasUvs => UvChannelCount > 0;

    public bool HasNormals => NormalCount > 0;

    public int TextureBindingCount =>
        Materials.Sum(material => material.Textures.Count(texture => texture.Exists));
}
