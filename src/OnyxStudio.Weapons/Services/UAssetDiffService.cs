using OnyxStudio.Weapons.Models;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Compares two assets and runs replace-all-references over a folder of assets.
/// Both operations work on verified copies and never modify the source assets.
/// </summary>
public static class UAssetDiffService
{
    private const string HeaderScope = "Header";
    private const string ExportScope = "Export";
    private const string PropertyScope = "Property";

    /// <summary>Opens two asset files and compares them.</summary>
    public static UAssetDiffResult CompareFiles(
        string leftPath,
        string rightPath,
        EngineVersion engineVersion = EngineVersion.UNKNOWN,
        string? mappingsPath = null,
        IReadOnlyDictionary<string, string>? mapStructTypeOverrides = null,
        bool changedOnly = false,
        string? filter = null)
    {
        if (string.IsNullOrWhiteSpace(leftPath))
        {
            throw new InvalidOperationException("Choose the left asset for the comparison.");
        }

        if (string.IsNullOrWhiteSpace(rightPath))
        {
            throw new InvalidOperationException("Choose the right asset for the comparison.");
        }

        var left = OpenForDiff(leftPath, "Left", engineVersion, mappingsPath, mapStructTypeOverrides);
        var right = OpenForDiff(rightPath, "Right", engineVersion, mappingsPath, mapStructTypeOverrides);
        return Compare(left, right, changedOnly, filter);
    }

    /// <summary>Compares two already opened workbench instances.</summary>
    public static UAssetDiffResult Compare(
        UAssetWorkbench left,
        UAssetWorkbench right,
        bool changedOnly = false,
        string? filter = null)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        var all = new List<UAssetDiffEntry>();

        // Header fields.
        var leftHeader = left.ReadHeaderFields()
            .GroupBy(field => HeaderKey(field.Group, field.Label), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var rightHeader = right.ReadHeaderFields()
            .GroupBy(field => HeaderKey(field.Group, field.Label), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        foreach (var key in leftHeader.Keys.Union(rightHeader.Keys, StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
        {
            leftHeader.TryGetValue(key, out var leftField);
            rightHeader.TryGetValue(key, out var rightField);
            var field = rightField ?? leftField!;
            var leftValue = leftField?.Value ?? string.Empty;
            var rightValue = rightField?.Value ?? string.Empty;
            var change = leftField is null
                ? UAssetDiffChangeKinds.Added
                : rightField is null
                    ? UAssetDiffChangeKinds.Removed
                    : string.Equals(leftValue, rightValue, StringComparison.Ordinal)
                        ? UAssetDiffChangeKinds.Unchanged
                        : UAssetDiffChangeKinds.Changed;
            all.Add(new UAssetDiffEntry(
                HeaderScope,
                null,
                $"Header/{field.Group}/{field.Label}",
                field.Group,
                field.Label,
                "Header",
                leftValue,
                rightValue,
                change,
                DescribeChange(change, leftValue, rightValue)));
        }

        // Export metadata (only added, removed or changed exports; unchanged exports are represented by their properties).
        var leftExports = left.ReadExports().ToDictionary(export => export.Index);
        var rightExports = right.ReadExports().ToDictionary(export => export.Index);
        foreach (var index in leftExports.Keys.Union(rightExports.Keys).OrderBy(value => value))
        {
            leftExports.TryGetValue(index, out var leftExport);
            rightExports.TryGetValue(index, out var rightExport);
            if (leftExport is not null && rightExport is not null &&
                string.Equals(leftExport.ObjectName, rightExport.ObjectName, StringComparison.Ordinal) &&
                string.Equals(leftExport.ClassName, rightExport.ClassName, StringComparison.Ordinal) &&
                string.Equals(leftExport.Kind, rightExport.Kind, StringComparison.Ordinal))
            {
                continue;
            }

            var change = leftExport is null
                ? UAssetDiffChangeKinds.Added
                : rightExport is null
                    ? UAssetDiffChangeKinds.Removed
                    : UAssetDiffChangeKinds.Changed;
            var export = rightExport ?? leftExport!;
            var leftValue = leftExport?.Summary ?? string.Empty;
            var rightValue = rightExport?.Summary ?? string.Empty;
            all.Add(new UAssetDiffEntry(
                ExportScope,
                index,
                $"Export[{index}]",
                "Exports",
                export.ObjectName,
                export.ClassName,
                leftValue,
                rightValue,
                change,
                DescribeChange(change, leftValue, rightValue)));
        }

        // Flattened property trees for every export index on either side.
        var leftNodes = FlattenExports(left);
        var rightNodes = FlattenExports(right);
        foreach (var key in leftNodes.Keys.Union(rightNodes.Keys, StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal))
        {
            leftNodes.TryGetValue(key, out var leftNode);
            rightNodes.TryGetValue(key, out var rightNode);
            var node = rightNode ?? leftNode!;
            var leftValue = leftNode?.Value ?? string.Empty;
            var rightValue = rightNode?.Value ?? string.Empty;
            var leftType = leftNode?.Type ?? string.Empty;
            var rightType = rightNode?.Type ?? string.Empty;
            var change = leftNode is null
                ? UAssetDiffChangeKinds.Added
                : rightNode is null
                    ? UAssetDiffChangeKinds.Removed
                    : string.Equals(leftValue, rightValue, StringComparison.Ordinal) &&
                      string.Equals(leftType, rightType, StringComparison.Ordinal) &&
                      string.Equals(leftNode.ValueKind, rightNode.ValueKind, StringComparison.Ordinal)
                        ? UAssetDiffChangeKinds.Unchanged
                        : UAssetDiffChangeKinds.Changed;
            all.Add(new UAssetDiffEntry(
                PropertyScope,
                node.ExportIndex,
                node.Path,
                $"Export[{node.ExportIndex}] {node.Name}",
                node.Name,
                node.Type,
                leftValue,
                rightValue,
                change,
                DescribeChange(change, leftValue, rightValue)));
        }

        var changed = all.Count(entry => entry.ChangeKind == UAssetDiffChangeKinds.Changed);
        var added = all.Count(entry => entry.ChangeKind == UAssetDiffChangeKinds.Added);
        var removed = all.Count(entry => entry.ChangeKind == UAssetDiffChangeKinds.Removed);
        var unchanged = all.Count(entry => entry.ChangeKind == UAssetDiffChangeKinds.Unchanged);

        IEnumerable<UAssetDiffEntry> filtered = all;
        if (changedOnly)
        {
            filtered = filtered.Where(entry => entry.IsChanged);
        }

        if (!string.IsNullOrWhiteSpace(filter))
        {
            var needle = filter.Trim();
            filtered = filtered.Where(entry =>
                Contains(entry.Path, needle) ||
                Contains(entry.Name, needle) ||
                Contains(entry.Type, needle) ||
                Contains(entry.Group, needle) ||
                Contains(entry.LeftValue, needle) ||
                Contains(entry.RightValue, needle) ||
                Contains(entry.ChangeKind, needle) ||
                Contains(entry.Summary, needle));
        }

        var entries = filtered.ToArray();
        var summary = $"Compared '{Path.GetFileName(left.SourceAssetPath)}' with '{Path.GetFileName(right.SourceAssetPath)}': {changed} changed, {added} added, {removed} removed, {unchanged} unchanged.";
        if (entries.Length != all.Count)
        {
            summary += $" Showing {entries.Length} of {all.Count} entries.";
        }

        return new UAssetDiffResult(
            left.SourceAssetPath,
            right.SourceAssetPath,
            entries,
            all.Count,
            changed,
            added,
            removed,
            unchanged,
            summary);
    }

    /// <summary>
    /// Replaces all FName references in every .uasset under <paramref name="sourceFolder"/> and writes
    /// changed assets as verified copies under <paramref name="outputFolder"/>, preserving relative paths.
    /// Files without a match are skipped. Per-file errors are collected and do not stop the batch.
    /// </summary>
    public static UAssetBatchReplaceResult ReplaceReferencesInFolder(
        string sourceFolder,
        string oldName,
        string newName,
        string outputFolder,
        UAssetBatchReplaceOptions? options = null)
    {
        options ??= new UAssetBatchReplaceOptions();
        if (string.IsNullOrWhiteSpace(sourceFolder))
        {
            throw new InvalidOperationException("Choose a source folder with .uasset files.");
        }

        if (string.IsNullOrWhiteSpace(outputFolder))
        {
            throw new InvalidOperationException("Choose an output folder for the changed copies. The source folder is never overwritten.");
        }

        var cleanOld = (oldName ?? string.Empty).Trim();
        var cleanNew = (newName ?? string.Empty).Trim();
        if (cleanOld.Length == 0)
        {
            throw new InvalidOperationException("Enter the existing name to replace. Open the NAME MAP tab to see all names in an asset.");
        }

        if (cleanNew.Length == 0)
        {
            throw new InvalidOperationException("Enter the new name. The name map cannot contain an empty name.");
        }

        if (string.Equals(cleanOld, cleanNew, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The new name '{cleanNew}' is identical to the old name. Enter a different name.");
        }

        if (cleanNew.Length > 1024)
        {
            throw new InvalidOperationException($"The new name is {cleanNew.Length} characters long. FName entries above 1024 characters are not supported by Unreal Engine; choose a shorter name.");
        }

        var sourceFull = NormalizeDirectory(sourceFolder, "source folder");
        if (!Directory.Exists(sourceFull))
        {
            throw new DirectoryNotFoundException($"Source folder not found: {sourceFull}. Choose an existing folder with .uasset files.");
        }

        var outputFull = NormalizeDirectory(outputFolder, "output folder");
        if (IsSameOrInside(outputFull, sourceFull))
        {
            throw new InvalidOperationException(
                $"The output folder '{outputFull}' is the source folder or inside it. Choose a separate output folder so the original assets are never overwritten.");
        }

        var files = Directory.EnumerateFiles(
                sourceFull,
                "*.uasset",
                options.Recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(path => path, StringComparer.Ordinal)
            .ToList();

        var items = new List<UAssetBatchReplaceItem>(files.Count);
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(sourceFull, file);
            string? outputPath = null;
            try
            {
                outputPath = SafeOutputPath(outputFull, relative);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                items.Add(new UAssetBatchReplaceItem(
                    file,
                    relative,
                    null,
                    0,
                    UAssetBatchItemStatuses.Failed,
                    $"Skipped '{relative}': {exception.Message}"));
                continue;
            }

            UAssetWorkbench workbench;
            try
            {
                workbench = UAssetWorkbench.Open(file, options.EngineVersion, options.MappingsPath, options.MapStructTypeOverrides);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                items.Add(new UAssetBatchReplaceItem(
                    file,
                    relative,
                    null,
                    0,
                    UAssetBatchItemStatuses.Failed,
                    $"Could not open '{relative}': {exception.Message}"));
                continue;
            }

            UAssetReplaceReferencesResult replacement;
            try
            {
                replacement = workbench.ReplaceAllReferences(cleanOld, cleanNew);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                items.Add(new UAssetBatchReplaceItem(
                    file,
                    relative,
                    null,
                    0,
                    UAssetBatchItemStatuses.Failed,
                    $"Could not replace references in '{relative}': {exception.Message}"));
                continue;
            }

            if (replacement.ReplacedCount == 0)
            {
                items.Add(new UAssetBatchReplaceItem(
                    file,
                    relative,
                    null,
                    0,
                    UAssetBatchItemStatuses.NoMatch,
                    replacement.Summary));
                continue;
            }

            try
            {
                var split = options.SplitExports ?? workbench.HasSeparateUexp;
                var save = workbench.SaveBinary(outputPath, split, options.Overwrite);
                items.Add(new UAssetBatchReplaceItem(
                    file,
                    relative,
                    save.OutputAssetPath,
                    replacement.ReplacedCount,
                    UAssetBatchItemStatuses.Saved,
                    $"{replacement.Summary} Saved copy: {save.Summary}"));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                items.Add(new UAssetBatchReplaceItem(
                    file,
                    relative,
                    outputPath,
                    replacement.ReplacedCount,
                    UAssetBatchItemStatuses.Failed,
                    $"Could not save '{relative}' to '{outputPath}': {exception.Message}"));
            }
        }

        var saved = items.Where(item => item.IsSaved).ToList();
        var noMatch = items.Count(item => item.IsNoMatch);
        var failed = items.Count(item => item.IsFailed);
        var totalReplaced = saved.Sum(item => item.ReplacedCount);
        var summary = files.Count == 0
            ? $"No .uasset files were found in '{sourceFull}' (recursive={options.Recursive}). Nothing was changed."
            : $"Batch replace in '{sourceFull}': scanned {files.Count} asset(s), saved {saved.Count} copy(ies) with {totalReplaced} replaced reference(s), {noMatch} without a match skipped, {failed} failed. Output folder: {outputFull}." +
              (failed > 0 ? " See the failed items for the exact error and next step." : string.Empty);

        return new UAssetBatchReplaceResult(
            sourceFull,
            outputFull,
            cleanOld,
            cleanNew,
            items,
            files.Count,
            saved.Count,
            noMatch,
            failed,
            totalReplaced,
            summary);
    }

    private static UAssetWorkbench OpenForDiff(
        string path,
        string role,
        EngineVersion engineVersion,
        string? mappingsPath,
        IReadOnlyDictionary<string, string>? mapStructTypeOverrides)
    {
        try
        {
            return UAssetWorkbench.Open(path, engineVersion, mappingsPath, mapStructTypeOverrides);
        }
        catch (FileNotFoundException exception)
        {
            throw new FileNotFoundException($"{role} asset for the comparison was not found: {exception.Message}", exception.FileName, exception);
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidDataException($"{role} asset for the comparison could not be read: {exception.Message}", exception);
        }
    }

    private static Dictionary<string, UAssetTreeNode> FlattenExports(UAssetWorkbench workbench)
    {
        var result = new Dictionary<string, UAssetTreeNode>(StringComparer.Ordinal);
        foreach (var export in workbench.ReadExports())
        {
            foreach (var node in Flatten(workbench.BuildExportTree(export.Index)))
            {
                result[$"{export.Index}\u001f{node.Path}"] = node;
            }
        }

        return result;
    }

    private static IEnumerable<UAssetTreeNode> Flatten(IEnumerable<UAssetTreeNode> nodes)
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

    private static string HeaderKey(string group, string label) => $"{group}\u001f{label}";

    private static string DescribeChange(string change, string leftValue, string rightValue) => change switch
    {
        UAssetDiffChangeKinds.Added => $"Added: {Shorten(rightValue)}",
        UAssetDiffChangeKinds.Removed => $"Removed: {Shorten(leftValue)}",
        UAssetDiffChangeKinds.Changed => $"{Shorten(leftValue)} -> {Shorten(rightValue)}",
        _ => Shorten(rightValue),
    };

    private static string Shorten(string value)
    {
        var singleLine = (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        return singleLine.Length <= 120 ? singleLine : singleLine[..117] + "...";
    }

    private static bool Contains(string? value, string needle) =>
        !string.IsNullOrEmpty(value) && value.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeDirectory(string path, string label)
    {
        var trimmed = path.Trim().Trim('"');
        if (trimmed.Length == 0)
        {
            throw new InvalidOperationException($"Choose a {label}.");
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
    }

    private static bool IsSameOrInside(string candidate, string root)
    {
        if (string.Equals(candidate, root, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeOutputPath(string outputRoot, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            throw new InvalidOperationException($"The relative path '{relativePath}' is not a safe output path.");
        }

        var combined = Path.GetFullPath(Path.Combine(outputRoot, relativePath));
        if (!IsSameOrInside(combined, outputRoot) || string.Equals(combined, outputRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The relative path '{relativePath}' would escape the output folder.");
        }

        return combined;
    }
}
