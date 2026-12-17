namespace Ofmt.Weapons.Services;

/// <summary>
/// Parsed asset/object reference from an item asset or FModel JSON,
/// for example /Game/Weapons/FORT_Shotguns/Mesh/SK_Shotgun_Combat.SK_Shotgun_Combat.
/// </summary>
public sealed record RawAssetReference(
    string ObjectPath,
    string PackagePath,
    string AssetName,
    string PropertyName)
{
    public bool IsMesh =>
        Mentions("mesh", "skeletalmesh", "staticmesh") ||
        ObjectPath.Contains("/Meshes/", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("SK_", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("SM_", StringComparison.OrdinalIgnoreCase);

    public bool IsSound =>
        Mentions("sound", "audio", "cue") ||
        ObjectPath.Contains("/Audio/", StringComparison.OrdinalIgnoreCase) ||
        ObjectPath.Contains("/Sounds/", StringComparison.OrdinalIgnoreCase) ||
        ObjectPath.Contains("/Sound/", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("SL_", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("A_", StringComparison.OrdinalIgnoreCase) && ObjectPath.Contains("/Audio/", StringComparison.OrdinalIgnoreCase);

    public bool IsTexture =>
        Mentions("texture", "icon", "image", "brush", "material") ||
        ObjectPath.Contains("/Textures/", StringComparison.OrdinalIgnoreCase) ||
        ObjectPath.Contains("/Icons/", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("T_", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("T-", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("MI_", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("M_", StringComparison.OrdinalIgnoreCase);

    public bool IsIcon =>
        Mentions("icon", "image", "brush") ||
        ObjectPath.Contains("/Icons/", StringComparison.OrdinalIgnoreCase) ||
        AssetName.StartsWith("T-Icon", StringComparison.OrdinalIgnoreCase);

    public bool NeedsCook => IsMesh || IsSound || IsTexture;

    public static RawAssetReference? Parse(string? raw, string propertyName = "")
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim().Trim('"');
        if (value.StartsWith("DataTable=", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("DataTableRowHandle", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // ObjectName'(Path)' or plain /Game/.../Asset.Asset
        if (value.Contains('\''))
        {
            var start = value.IndexOf('\'');
            var end = value.LastIndexOf('\'');
            if (end > start)
            {
                value = value[(start + 1)..end];
            }
        }

        if (!value.StartsWith('/'))
        {
            return null;
        }

        // Struct-like display values: take the first path token.
        if (value.Contains(' '))
        {
            value = value.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        }

        var slash = value.LastIndexOf('/');
        if (slash < 0)
        {
            return null;
        }

        var pathPart = value[..(slash + 1)];
        var leaf = value[(slash + 1)..];
        var dot = leaf.IndexOf('.');
        if (dot >= 0)
        {
            leaf = leaf[..dot];
        }

        if (leaf.Length == 0)
        {
            return null;
        }

        var packagePath = pathPart.TrimEnd('/') + "/" + leaf;
        return new RawAssetReference(value, packagePath, leaf, propertyName);
    }

    private bool Mentions(params string[] tokens)
    {
        foreach (var token in tokens)
        {
            if (PropertyName.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
