using System.Globalization;
using OnyxStudio.Weapons.Models;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Reads a WID's WeaponStatHandle (DataTable + RowName), resolves the linked DataTable row
/// (including unversioned assets with optional .usmap mappings) and writes changed values as a
/// verified DataTable override. Unresolvable handles or rows fail with a clear message, never silently.
/// </summary>
public sealed class WeaponStatEditor
{
    public WeaponStatDocument Load(string weaponPath, string? mappingsPath = null, string? explicitTablePath = null)
    {
        if (string.IsNullOrWhiteSpace(weaponPath))
        {
            throw new ArgumentException("Choose a weapon .uasset file.", nameof(weaponPath));
        }

        var fullWeapon = Path.GetFullPath(weaponPath.Trim().Trim('"'));
        if (!File.Exists(fullWeapon))
        {
            throw new FileNotFoundException($"Weapon asset not found: {fullWeapon}", fullWeapon);
        }

        WeaponRecord record;
        try
        {
            record = WeaponAssetReader.ReadSingleForValidation(fullWeapon, CleanPath(mappingsPath));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            throw new InvalidDataException(
                $"Weapon '{Path.GetFileName(fullWeapon)}' could not be read: {exception.Message}" +
                (string.IsNullOrWhiteSpace(mappingsPath) ? " For unversioned assets choose a matching .usmap mapping file." : string.Empty),
                exception);
        }

        var handleProperty = record.Properties.FirstOrDefault(property =>
            property.AssetRole == WeaponRoles.Weapon &&
            property.RawName.Equals("WeaponStatHandle", StringComparison.Ordinal));
        if (handleProperty is null || string.IsNullOrWhiteSpace(record.StatTableName) || string.IsNullOrWhiteSpace(record.StatRowName))
        {
            throw new InvalidDataException(
                $"Weapon '{record.Id}': WeaponStatHandle is missing or incomplete in '{record.FileName}'. " +
                "The weapon has no resolvable DataTable/row reference; no stat values can be shown or changed.");
        }

        var tablePath = CleanPath(explicitTablePath) ?? record.StatTablePath;
        if (string.IsNullOrWhiteSpace(tablePath) || !File.Exists(tablePath))
        {
            var tableName = record.StatTableName!.Trim();
            tablePath = FindTableFile(tableName, fullWeapon);
        }

        if (string.IsNullOrWhiteSpace(tablePath) || !File.Exists(tablePath))
        {
            throw new InvalidDataException(
                $"Weapon '{record.Id}': WeaponStatHandle points to DataTable '{record.StatTableName}' row '{record.StatRowName}', " +
                $"but '{record.StatTableName}.uasset' was not found next to the weapon. Export the DataTable (for example " +
                "AthenaRangedWeapons.uasset/.uexp) into the same or a nearby folder and try again. No stat values were changed.");
        }

        var tableFull = Path.GetFullPath(tablePath);
        UAssetWorkbench workbench;
        try
        {
            workbench = UAssetWorkbench.Open(tableFull, EngineVersion.UNKNOWN, CleanPath(mappingsPath));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            throw new InvalidDataException(
                $"Weapon '{record.Id}': stat DataTable '{Path.GetFileName(tableFull)}' could not be read: {exception.Message}" +
                (string.IsNullOrWhiteSpace(mappingsPath) ? " Add a matching .usmap mapping file for unversioned tables." : string.Empty),
                exception);
        }

        var rowName = record.StatRowName!.Trim();
        var tree = workbench.BuildExportTree(0);
        var rowNode = Flatten(tree).FirstOrDefault(node =>
            node.ValueKind == UAssetValueKinds.Row &&
            string.Equals(node.Name, rowName, StringComparison.Ordinal));
        rowNode ??= Flatten(tree).FirstOrDefault(node =>
            node.ValueKind == UAssetValueKinds.Row &&
            string.Equals(node.Name, rowName, StringComparison.OrdinalIgnoreCase));
        if (rowNode is null)
        {
            var available = Flatten(tree)
                .Where(node => node.ValueKind == UAssetValueKinds.Row)
                .Select(node => node.Name)
                .Take(20)
                .ToList();
            var availableText = available.Count == 0 ? "(no rows found)" : string.Join(", ", available);
            throw new InvalidDataException(
                $"Weapon '{record.Id}': row '{rowName}' was not found in DataTable '{record.StatTableName}' " +
                $"({Path.GetFileName(tableFull)}). Available rows: {availableText}. The handle cannot be resolved; nothing was changed.");
        }

        var values = new List<WeaponStatValue>();
        foreach (var field in rowNode.Children)
        {
            var rule = WeaponPropertyCatalog.RuleFor(field.Name);
            var label = !string.IsNullOrWhiteSpace(field.Label) ? field.Label : rule?.Label ?? field.Name;
            var unit = !string.IsNullOrWhiteSpace(field.Unit) ? field.Unit : rule?.Unit ?? string.Empty;
            var displayValue = FormatDisplayValue(field);
            values.Add(new WeaponStatValue(field.Name, label, unit, field.Type, displayValue, field.RawValue, field.Editable, field.Hint));
        }

        return new WeaponStatDocument(
            fullWeapon,
            record.Id,
            handleProperty.RawName,
            record.StatTableName!,
            tableFull,
            rowName,
            CleanPath(mappingsPath),
            values,
            record.Warnings);
    }

    public WeaponStatWriteResult SaveOverride(
        WeaponStatDocument document,
        string outputTablePath,
        IReadOnlyList<WeaponStatChange> changes,
        bool splitExports = true,
        bool overwrite = false)
    {
        if (document is null)
        {
            throw new ArgumentNullException(nameof(document));
        }

        if (string.IsNullOrWhiteSpace(outputTablePath))
        {
            throw new InvalidOperationException("Choose an output .uasset path for the DataTable override.");
        }

        if (changes is null || changes.Count == 0)
        {
            throw new InvalidOperationException("No stat changes were given. Change at least one value before saving the override.");
        }

        var fullOutput = Path.GetFullPath(outputTablePath.Trim().Trim('"'));
        if (fullOutput.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            fullOutput = Path.ChangeExtension(fullOutput, ".uasset");
        }

        if (!fullOutput.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            fullOutput += ".uasset";
        }

        if (string.Equals(fullOutput, document.TablePath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The original DataTable is never overwritten. Choose a new output path (the mod builder stages the override under the original content path).");
        }

        var expectedFileName = Path.GetFileName(document.TablePath);
        if (!string.Equals(Path.GetFileName(fullOutput), expectedFileName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"A DataTable override must keep the original file name '{expectedFileName}' so it replaces the right game asset. Got '{Path.GetFileName(fullOutput)}'.");
        }

        var workbench = UAssetWorkbench.Open(document.TablePath, EngineVersion.UNKNOWN, document.MappingsPath);
        var rowNode = FindRow(workbench, document.RowName);
        var expectedValues = new Dictionary<string, string>(StringComparer.Ordinal);
        var verification = new List<string>();
        foreach (var change in changes)
        {
            if (string.IsNullOrWhiteSpace(change.PropertyName))
            {
                throw new InvalidOperationException("A stat change has no property name.");
            }

            var field = rowNode.Children.FirstOrDefault(child => string.Equals(child.Name, change.PropertyName, StringComparison.Ordinal))
                ?? throw new InvalidOperationException(
                    $"Property '{change.PropertyName}' was not found in row '{document.RowName}' of '{Path.GetFileName(document.TablePath)}'. Nothing was written.");
            if (!field.Editable)
            {
                throw new NotSupportedException(
                    $"Property '{change.PropertyName}' in row '{document.RowName}' is read-only ({field.Hint}). Nothing was written.");
            }

            workbench.SetValue(0, field.Path, change.NewValue);
            var updatedRow = FindRow(workbench, document.RowName);
            var updatedField = updatedRow.Children.FirstOrDefault(child => string.Equals(child.Name, change.PropertyName, StringComparison.Ordinal))
                ?? throw new InvalidDataException($"Property '{change.PropertyName}' disappeared after editing row '{document.RowName}'.");
            expectedValues[change.PropertyName] = updatedField.Value;
            verification.Add($"{change.PropertyName}: {field.Value} → {updatedField.Value}");
        }

        var saved = workbench.SaveBinary(fullOutput, splitExports, overwrite);
        var reopened = UAssetWorkbench.Open(saved.OutputAssetPath, EngineVersion.UNKNOWN, document.MappingsPath);
        var reopenedRow = FindRow(reopened, document.RowName);
        foreach (var pair in expectedValues)
        {
            var readBack = reopenedRow.Children.FirstOrDefault(child => string.Equals(child.Name, pair.Key, StringComparison.Ordinal))
                ?? throw new InvalidDataException(
                    $"Read-back failed for DataTable '{Path.GetFileName(saved.OutputAssetPath)}' row '{document.RowName}': property '{pair.Key}' is missing after saving.");
            if (!string.Equals(readBack.Value, pair.Value, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"Read-back failed for DataTable '{Path.GetFileName(saved.OutputAssetPath)}' row '{document.RowName}', property '{pair.Key}': wrote '{pair.Value}', read '{readBack.Value}'.");
            }
        }

        verification.Add($"DataTable override '{Path.GetFileName(saved.OutputAssetPath)}' saved and read back; original '{Path.GetFileName(document.TablePath)}' untouched.");
        var changesList = changes.Select(change => new WeaponStatChange(change.PropertyName, change.NewValue)).ToList();
        return new WeaponStatWriteResult(
            saved.OutputAssetPath,
            document.TableName,
            document.RowName,
            saved.OutputFiles,
            changesList,
            verification,
            saved.Sha256,
            $"Saved {changesList.Count} stat override(s) in '{document.TableName}' row '{document.RowName}' → {Path.GetFileName(saved.OutputAssetPath)}. Read back verified.");
    }

    private static string FormatDisplayValue(UAssetTreeNode field)
    {
        if (field.ValueKind == UAssetValueKinds.Number &&
            double.TryParse(field.RawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
            !double.IsNaN(number) && !double.IsInfinity(number))
        {
            return number.ToString("0.######", CultureInfo.InvariantCulture);
        }

        return field.Value;
    }

    private static UAssetTreeNode FindRow(UAssetWorkbench workbench, string rowName)
    {
        var rows = Flatten(workbench.BuildExportTree(0)).Where(node => node.ValueKind == UAssetValueKinds.Row).ToList();
        return rows.FirstOrDefault(node => string.Equals(node.Name, rowName, StringComparison.Ordinal))
            ?? rows.FirstOrDefault(node => string.Equals(node.Name, rowName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException(
                $"Row '{rowName}' was not found in '{Path.GetFileName(workbench.SourceAssetPath)}'. Available rows: " +
                (rows.Count == 0 ? "(none)" : string.Join(", ", rows.Take(20).Select(row => row.Name))));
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

    private static string? FindTableFile(string tableName, string weaponPath)
    {
        if (string.IsNullOrWhiteSpace(tableName))
        {
            return null;
        }

        var expected = tableName + ".uasset";
        try
        {
            var directory = new DirectoryInfo(Path.GetDirectoryName(weaponPath)!);
            for (var depth = 0; depth <= 4 && directory is not null; depth++, directory = directory.Parent)
            {
                var direct = Path.Combine(directory.FullName, expected);
                if (File.Exists(direct))
                {
                    return direct;
                }

                foreach (var subfolder in new[] { "DataTables", "Tables", "Weapons", Path.Combine("Athena", "Items", "Weapons") })
                {
                    var candidate = Path.Combine(directory.FullName, subfolder, expected);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }

        return null;
    }

    private static string? CleanPath(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path.Trim().Trim('"'));
}
