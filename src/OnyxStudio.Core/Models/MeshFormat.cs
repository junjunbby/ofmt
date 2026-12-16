namespace OnyxStudio.Core.Models;

public enum MeshFormat
{
    Unknown = 0,
    Obj = 1,
    Fbx = 2,
    Glb = 3,
    Gltf = 4,
}

public static class MeshFormatExtensions
{
    public static MeshFormat FromPath(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".obj" => MeshFormat.Obj,
            ".fbx" => MeshFormat.Fbx,
            ".glb" => MeshFormat.Glb,
            ".gltf" => MeshFormat.Gltf,
            _ => MeshFormat.Unknown,
        };
    }

    public static bool IsSupported(string path) => FromPath(path) != MeshFormat.Unknown;

    public static bool CanPreviewInPrototypeViewport(this MeshFormat format) =>
        format is MeshFormat.Obj or MeshFormat.Fbx or MeshFormat.Glb or MeshFormat.Gltf;

    public static string ToShortLabel(this MeshFormat format) => format switch
    {
        MeshFormat.Obj => "OBJ",
        MeshFormat.Fbx => "FBX",
        MeshFormat.Glb => "GLB",
        MeshFormat.Gltf => "glTF",
        _ => "unknown",
    };
}
