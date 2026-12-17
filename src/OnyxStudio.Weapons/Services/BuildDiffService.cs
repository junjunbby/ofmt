using System.Security.Cryptography;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Compares two builds (folders) file by file with size and SHA-256, or two single assets with
/// the existing property-level <see cref="UAssetDiffService"/>.
/// </summary>
public static class BuildDiffService
{
    public static BuildDiffResult CompareBuilds(string leftRoot, string rightRoot, string? extensionFilter = null)
    {
        var left = RequireDirectory(leftRoot, "left");
        var right = RequireDirectory(rightRoot, "right");
        var filter = NormalizeFilter(extensionFilter);
        var leftFiles = EnumerateFiles(left, filter);
        var rightFiles = EnumerateFiles(right, filter);
        var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var allPaths = leftFiles.Keys.Union(rightFiles.Keys, pathComparer)
            .OrderBy(path => path, pathComparer)
            .ToList();
        var entries = new List<BuildDiffEntry>();
        foreach (var relative in allPaths)
        {
            var hasLeft = leftFiles.TryGetValue(relative, out var leftPath);
            var hasRight = rightFiles.TryGetValue(relative, out var rightPath);
            if (hasLeft && !hasRight)
            {
                entries.Add(new BuildDiffEntry(relative, "Removed", new FileInfo(leftPath!).Length, 0, Hash(leftPath!), string.Empty));
            }
            else if (!hasLeft && hasRight)
            {
                entries.Add(new BuildDiffEntry(relative, "Added", 0, new FileInfo(rightPath!).Length, string.Empty, Hash(rightPath!)));
            }
            else
            {
                var leftInfo = new FileInfo(leftPath!);
                var rightInfo = new FileInfo(rightPath!);
                var leftHash = Hash(leftPath!);
                var rightHash = Hash(rightPath!);
                if (leftInfo.Length != rightInfo.Length || !leftHash.Equals(rightHash, StringComparison.OrdinalIgnoreCase))
                {
                    entries.Add(new BuildDiffEntry(relative, "Changed", leftInfo.Length, rightInfo.Length, leftHash, rightHash));
                }
            }
        }

        return new BuildDiffResult(left, right, entries);
    }

    public static UAssetDiffResult CompareAssets(
        string leftAsset,
        string rightAsset,
        string? mappingsPath = null,
        bool changedOnly = false,
        string? filter = null)
    {
        return UAssetDiffService.CompareFiles(leftAsset, rightAsset, mappingsPath: mappingsPath, changedOnly: changedOnly, filter: filter);
    }

    private static string RequireDirectory(string path, string side)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException($"Choose the {side} build folder.", nameof(path));
        }

        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException($"The {side} build folder was not found: {full}");
        }

        return full;
    }

    private static string? NormalizeFilter(string? filter)
    {
        var text = (filter ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return text.StartsWith('.') ? text : "." + text;
    }

    private static Dictionary<string, string> EnumerateFiles(string root, string? extensionFilter)
    {
        var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var result = new Dictionary<string, string>(pathComparer);
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (extensionFilter is not null && !Path.GetExtension(file).Equals(extensionFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            result[relative] = file;
        }

        return result;
    }

    private static string Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
