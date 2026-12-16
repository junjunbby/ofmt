using OnyxStudio.Core.Models;

namespace OnyxStudio.Assets;

public static class AssetPathGuard
{
    private static readonly HashSet<string> MeshExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".fbx",
        ".obj",
        ".gltf",
        ".glb",
    };

    private static readonly HashSet<string> TextureExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".tga",
        ".jpg",
        ".jpeg",
    };

    private static readonly HashSet<string> ItemExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".uasset",
    };

    // Only the installed game itself is protected. Project folders and exported item folders may
    // legitimately live under a FortniteGame/Content tree, so the bare "fortnitegame" marker is
    // not used here.
    private static readonly string[] ProtectedMarkers =
    [
        "fortnite/content/paks",
        "fortnitegame/content/paks",
        "fortnite/binaries",
        "fortnitegame/binaries",
        "epic games/fortnite",
    ];

    public static bool IsSupported(string path) =>
        MeshExtensions.Contains(Path.GetExtension(path)) ||
        TextureExtensions.Contains(Path.GetExtension(path)) ||
        ItemExtensions.Contains(Path.GetExtension(path));

    public static AssetKind KindFor(string path)
    {
        var extension = Path.GetExtension(path);
        if (MeshExtensions.Contains(extension))
        {
            return AssetKind.Mesh;
        }

        if (TextureExtensions.Contains(extension))
        {
            return AssetKind.Texture;
        }

        return ItemExtensions.Contains(extension) ? AssetKind.Item : AssetKind.Unknown;
    }

    public static bool IsProtected(string path)
    {
        string normalized;
        try
        {
            normalized = Path.GetFullPath(path).Replace('\\', '/').ToLowerInvariant();
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }

        return ProtectedMarkers.Any(marker => normalized.Contains(marker, StringComparison.Ordinal));
    }

    public static string Normalize(string path) => Path.GetFullPath(path);
}
