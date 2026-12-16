using System.Text.RegularExpressions;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.AppLogic;

/// <summary>Result of resolving a clipboard paste target before the backend is called.</summary>
public sealed record UAssetClipboardTargetResult(int ExportIndex, string? TargetPath, string? Error)
{
    public bool IsValid => string.IsNullOrEmpty(Error);
}

/// <summary>
/// Pure selection and clipboard-target rules for the UAsset workbench. Keeps path parsing out of
/// the WinUI view model so the rules can be unit-tested directly.
/// </summary>
public static class UAssetSelectionLogic
{
    /// <summary>Extracts the operation path that the backend appends after " at " in mutation messages.</summary>
    public static string? ExtractPathFromMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        var marker = message.LastIndexOf(" at ", StringComparison.Ordinal);
        if (marker < 0)
        {
            return null;
        }

        var path = message[(marker + 4)..].Trim();
        return path.Length > 0 ? path : null;
    }

    /// <summary>Uses the path from the mutation message when present, otherwise the previously selected path.</summary>
    public static string? ResolveNextSelectionPath(string? message, string? previousPath)
    {
        var fromMessage = ExtractPathFromMessage(message);
        return !string.IsNullOrWhiteSpace(fromMessage) ? fromMessage : previousPath;
    }

    /// <summary>Finds a row by export index and exact path. Returns null when no row matches.</summary>
    public static T? FindRow<T>(
        IEnumerable<T> rows,
        int exportIndex,
        string? path,
        Func<T, int> exportSelector,
        Func<T, string?> pathSelector)
        where T : class
    {
        if (rows is null || string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var row in rows)
        {
            if (exportSelector(row) == exportIndex && string.Equals(pathSelector(row), path, StringComparison.Ordinal))
            {
                return row;
            }
        }

        return null;
    }

    public static UAssetTreeNode? FindNode(IEnumerable<UAssetTreeNode> nodes, int exportIndex, string? path)
    {
        if (nodes is null || string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var node in UAssetTreeFilter.Flatten(nodes))
        {
            if (node.ExportIndex == exportIndex && string.Equals(node.Path, path, StringComparison.Ordinal))
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>
    /// Maps the current tree selection to the container path that should receive a pasted entry.
    /// Mirrors the former view-model rules: map entries land in their map, container selections stay
    /// on the container and normal fields use their parent.
    /// </summary>
    public static string? ResolveTargetPath(string? selectedPath, string? selectedValueKind)
    {
        if (string.IsNullOrWhiteSpace(selectedPath))
        {
            return null;
        }

        var path = selectedPath.Trim();
        if (selectedValueKind is UAssetValueKinds.Map or UAssetValueKinds.MapEntry)
        {
            var entry = Regex.Match(path, @"^(.*)/Entries\[\d+\]$");
            return entry.Success ? entry.Groups[1].Value : path;
        }

        if (selectedValueKind is UAssetValueKinds.Struct or UAssetValueKinds.Row or UAssetValueKinds.Array or UAssetValueKinds.Set)
        {
            return path;
        }

        var keyOrValue = Regex.Match(path, @"^(.*/Entries\[\d+\])/(Key|Value)$");
        if (keyOrValue.Success)
        {
            return keyOrValue.Groups[1].Value;
        }

        var slash = path.LastIndexOf('/');
        return slash > 0 ? path[..slash] : null;
    }

    /// <summary>
    /// Resolves the target for a paste and returns a clear, actionable error when the clipboard kind
    /// and the selection cannot work together. The backend still performs its own type checks.
    /// </summary>
    public static UAssetClipboardTargetResult ResolveClipboardTarget(
        int selectedExportIndex,
        string? selectedPath,
        string? selectedValueKind,
        UAssetClipboardPayload? payload,
        bool hasAsset)
    {
        if (!hasAsset)
        {
            return new UAssetClipboardTargetResult(selectedExportIndex, null,
                "Open an asset before pasting. Nothing was pasted.");
        }

        if (payload is null)
        {
            return new UAssetClipboardTargetResult(selectedExportIndex, null,
                "The clipboard is empty or does not contain a valid Onyx entry. Select a property, DataTable row, element or map entry and press COPY ENTRY first.");
        }

        var target = ResolveTargetPath(selectedPath, selectedValueKind);
        var inMapSelection = selectedValueKind is UAssetValueKinds.Map or UAssetValueKinds.MapEntry
                             || Regex.IsMatch(selectedPath ?? string.Empty, @"(^|.*/)Entries\[\d+\](/Key|/Value)?$");
        var payloadIsMapEntry = string.Equals(payload.Kind, UAssetClipboardKinds.MapEntry, StringComparison.OrdinalIgnoreCase);

        if (payloadIsMapEntry && !inMapSelection)
        {
            return new UAssetClipboardTargetResult(selectedExportIndex, target,
                "The clipboard holds a map entry, but the selected row is not a map or map entry. Select the target map (or one of its entries) and paste again. Nothing was changed.");
        }

        if (!payloadIsMapEntry && string.Equals(payload.Kind, UAssetClipboardKinds.Property, StringComparison.OrdinalIgnoreCase) && inMapSelection)
        {
            return new UAssetClipboardTargetResult(selectedExportIndex, target,
                "The clipboard holds a normal property, but the selected row is a map or map entry. Paste it into a row, struct, array or field, or copy a map entry and paste it into the map. Nothing was changed.");
        }

        return new UAssetClipboardTargetResult(selectedExportIndex, target, null);
    }
}
