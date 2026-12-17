using OnyxStudio.Weapons.Models;

namespace OnyxStudio.AppLogic;

/// <summary>Tree flattening, text filtering, path lookup and changed-only filtering helpers.</summary>
public static class UAssetTreeFilter
{
    /// <summary>Depth-first walk over all nodes including the roots themselves.</summary>
    public static IEnumerable<UAssetTreeNode> Flatten(IEnumerable<UAssetTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    public static IEnumerable<(UAssetTreeNode Node, int Depth)> FlattenWithDepth(IEnumerable<UAssetTreeNode> nodes, int depth = 0)
    {
        foreach (var node in nodes)
        {
            yield return (node, depth);
            foreach (var child in FlattenWithDepth(node.Children, depth + 1))
            {
                yield return child;
            }
        }
    }

    /// <summary>Case-insensitive text match against name, type, value, raw value and path.</summary>
    public static bool Matches(UAssetTreeNode node, string? filter)
    {
        var text = (filter ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return true;
        }

        return Contains(node.Name, text)
               || Contains(node.Type, text)
               || Contains(node.Value, text)
               || Contains(node.RawValue, text)
               || Contains(node.Label, text)
               || Contains(node.Unit, text)
               || Contains(node.Path, text);
    }

    /// <summary>
    /// Filters a tree by text and keeps every ancestor of a matching node so the branch can be
    /// expanded. An empty filter returns the same nodes with their original children.
    /// </summary>
    public static IReadOnlyList<UAssetTreeNode> Filter(IEnumerable<UAssetTreeNode> nodes, string? filter)
    {
        var text = (filter ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return nodes.ToList();
        }

        var result = new List<UAssetTreeNode>();
        foreach (var node in nodes)
        {
            var filtered = FilterNode(node, text);
            if (filtered is not null)
            {
                result.Add(filtered);
            }
        }

        return result;
    }

    private static UAssetTreeNode? FilterNode(UAssetTreeNode node, string filter)
    {
        var matchingChildren = new List<UAssetTreeNode>();
        foreach (var child in node.Children)
        {
            var filteredChild = FilterNode(child, filter);
            if (filteredChild is not null)
            {
                matchingChildren.Add(filteredChild);
            }
        }

        if (matchingChildren.Count == 0 && !Matches(node, filter))
        {
            return null;
        }

        return node with { Children = matchingChildren };
    }

    /// <summary>Finds the first node with the exact path (optionally restricted to one export).</summary>
    public static UAssetTreeNode? FindByPath(IEnumerable<UAssetTreeNode> nodes, string? path, int? exportIndex = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var wanted = path.Trim();
        foreach (var node in Flatten(nodes))
        {
            if ((exportIndex is null || node.ExportIndex == exportIndex.Value) &&
                string.Equals(node.Path, wanted, StringComparison.Ordinal))
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Returns all nodes at or below a path, useful for "changed subtree" checks.</summary>
    public static IReadOnlyList<UAssetTreeNode> FindSubtree(IEnumerable<UAssetTreeNode> nodes, string? path)
    {
        var node = FindByPath(nodes, path);
        return node is null ? [] : Flatten([node]).ToList();
    }

    /// <summary>
    /// Applies a "changed only" switch to a diff or list sequence without knowing its concrete type.
    /// When <paramref name="changedOnly"/> is false all entries are returned.
    /// </summary>
    public static IReadOnlyList<T> FilterChanged<T>(IEnumerable<T> entries, Func<T, bool> isChanged, bool changedOnly)
    {
        if (!changedOnly)
        {
            return entries.ToList();
        }

        return entries.Where(isChanged).ToList();
    }

    /// <summary>Filters entries by a text predicate and optionally keeps only changed entries.</summary>
    public static IReadOnlyList<T> FilterEntries<T>(
        IEnumerable<T> entries,
        string? filter,
        Func<T, string?> searchText,
        Func<T, bool>? isChanged = null,
        bool changedOnly = false)
    {
        var text = (filter ?? string.Empty).Trim();
        IEnumerable<T> query = entries;
        if (changedOnly && isChanged is not null)
        {
            query = query.Where(isChanged);
        }

        if (text.Length > 0)
        {
            query = query.Where(entry => (searchText(entry) ?? string.Empty).Contains(text, StringComparison.OrdinalIgnoreCase));
        }

        return query.ToList();
    }

    private static bool Contains(string? value, string filter) =>
        value is not null && value.Contains(filter, StringComparison.OrdinalIgnoreCase);
}
