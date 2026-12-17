using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

public sealed record EditedDataTableSource(string TablePath, IReadOnlyList<WeaponProperty> RowProperties);

public sealed record PreparedEditedAssets(
    string? WeaponPath,
    WeaponRecord? Weapon,
    string? TablePath,
    IReadOnlyList<WeaponProperty>? TableRowProperties,
    IReadOnlyList<WeaponChange> Changes);

/// <summary>
/// Single place for validating UAssetGUI-edited files and building their diff preview.
/// Used by the builder, the CLI preview and the app so all three apply the same rules.
/// </summary>
public static class WeaponEditedAssetInspector
{
    /// <summary>Single gate for unsupported/read-only items in every edit, replace and JSON path.</summary>
    public static void RequireSupported(WeaponRecord item, string role)
    {
        if (item.Supported)
        {
            return;
        }

        throw new InvalidOperationException(
            $"Item '{item.Id}' ({item.ClassName}) is marked as not supported ({role}): {item.SupportNote ?? "unknown item kind"} Nothing was written.");
    }

    public static PreparedEditedAssets Prepare(WeaponRecord target, string? editedWeaponPath, string? editedTablePath, string? mappingsPath = null)
    {
        RequireSupported(target, "target");
        var weaponPath = NormalizeOptional(editedWeaponPath);
        var tablePath = NormalizeOptional(editedTablePath);
        if (weaponPath is null && tablePath is null)
        {
            throw new InvalidOperationException(
                "Select at least one UAssetGUI-edited file: the weapon WID and/or the linked stat DataTable. Nothing was written.");
        }

        if (weaponPath is not null && tablePath is not null && PathsEqual(weaponPath, tablePath))
        {
            throw new InvalidOperationException(
                "Choose different files for the edited weapon and the edited DataTable. Nothing was written.");
        }

        var weapon = weaponPath is null ? null : ValidateEditedWeapon(target, weaponPath, mappingsPath);
        var table = tablePath is null ? null : ValidateEditedDataTable(target, tablePath, mappingsPath);
        var changes = WeaponModPlanner.PlanEditedAssetChanges(target, weapon, table?.RowProperties, table?.TablePath, mappingsPath);
        return new PreparedEditedAssets(weaponPath, weapon, tablePath, table?.RowProperties, changes);
    }

    public static WeaponRecord ValidateEditedWeapon(WeaponRecord target, string path, string? mappingsPath = null)
    {
        var fullPath = NormalizeRequired(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Edited weapon file not found: {fullPath}", fullPath);
        }

        if (!fullPath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Edited weapon must be a .uasset file. Nothing was written.");
        }

        var noun = target.ItemKind == ItemKind.Weapon ? "weapon" : "item";
        if (PathsEqual(fullPath, target.FilePath))
        {
            throw new InvalidOperationException(
                $"The edited {noun} file is the original target file itself. Save the UAssetGUI output to a separate file; " +
                "OFMT never uses the target as its own edit source. Nothing was written.");
        }
        WeaponRecord edited;
        try
        {
            edited = WeaponAssetReader.ReadSingleForValidation(fullPath, mappingsPath);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Edited {noun} file '{Path.GetFileName(fullPath)}' is not a usable {noun} asset: {exception.Message} Nothing was written.",
                exception);
        }

        RequireSupported(edited, "edited source");

        if (edited.Sha256.Equals(target.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The edited {noun} file has identical content to the original target {noun}, so there is nothing to replace. Nothing was written.");
        }

        return edited;
    }

    public static EditedDataTableSource ValidateEditedDataTable(WeaponRecord target, string path, string? mappingsPath = null)
    {
        var fullPath = NormalizeRequired(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Edited DataTable file not found: {fullPath}", fullPath);
        }

        if (!fullPath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Edited DataTable must be a .uasset file. Nothing was written.");
        }

        RequireSupported(target, "target");
        if (!target.HasLinkedStats || string.IsNullOrWhiteSpace(target.StatTablePath) ||
            !File.Exists(target.StatTablePath) || string.IsNullOrWhiteSpace(target.StatRowName))
        {
            throw new InvalidOperationException(
                "A UAssetGUI-edited DataTable can only be used when the original linked stat table and row are loaded. " +
                "Scan a folder that contains the matching DataTable (for example AthenaRangedWeapons.uasset) next to the WIDs first. Nothing was written.");
        }

        if (PathsEqual(fullPath, target.StatTablePath))
        {
            throw new InvalidOperationException(
                "The edited DataTable file is the original linked stat table file itself. Save the UAssetGUI output to a separate file. Nothing was written.");
        }

        if (WeaponAssetReader.ComputeSha256(fullPath)
            .Equals(WeaponAssetReader.ComputeSha256(target.StatTablePath), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The edited DataTable has identical content to the original linked stat table, so there is nothing to replace. Nothing was written.");
        }

        IReadOnlyList<WeaponProperty> properties;
        try
        {
            properties = WeaponAssetReader.ReadDataTableRowProperties(fullPath, target.StatRowName!, mappingsPath);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Edited DataTable '{Path.GetFileName(fullPath)}' cannot be used for row '{target.StatRowName}': {exception.Message} Nothing was written.",
                exception);
        }

        return new EditedDataTableSource(fullPath, properties);
    }

    public static IReadOnlyList<string> CollectWarnings(WeaponRecord target, WeaponRecord? editedWeapon, bool tableAlsoEdited)
    {
        var warnings = new List<string>();
        if (editedWeapon is null)
        {
            return warnings;
        }

        if (!editedWeapon.ClassName.Equals(target.ClassName, StringComparison.Ordinal))
        {
            var noun = target.ItemKind == ItemKind.Weapon ? "weapon" : "item";
            warnings.Add(
                $"Edited {noun} class '{editedWeapon.ClassName}' differs from target class '{target.ClassName}'. " +
                $"The package is valid, but in-game behavior with a different {noun} class is unverified.");
        }

        var tableChanged = editedWeapon.StatTableName is not null && target.StatTableName is not null &&
            !editedWeapon.StatTableName.Equals(target.StatTableName, StringComparison.OrdinalIgnoreCase);
        var rowChanged = editedWeapon.StatRowName is not null && target.StatRowName is not null &&
            !editedWeapon.StatRowName.Equals(target.StatRowName, StringComparison.Ordinal);
        if (tableChanged || rowChanged)
        {
            warnings.Add(
                $"The edited WID points to WeaponStatHandle '{editedWeapon.StatTableName ?? "?"} / {editedWeapon.StatRowName ?? "?"}' " +
                $"instead of the target handle '{target.StatTableName ?? "?"} / {target.StatRowName ?? "?"}'. " +
                "The edited WID keeps its own handle; verify that this table and row exist in the target build and match what you edited.");
            if (rowChanged && tableAlsoEdited)
            {
                warnings.Add(
                    $"The edited DataTable was validated, diffed and checked for the original target row '{target.StatRowName}', " +
                    $"not for the row '{editedWeapon.StatRowName}' now referenced by the edited WID.");
            }
        }

        return warnings;
    }

    private static string? NormalizeOptional(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path.Trim());

    private static string NormalizeRequired(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A file path is required.", nameof(path));
        }

        return Path.GetFullPath(path.Trim());
    }

    private static bool PathsEqual(string left, string right) =>
        Path.GetFullPath(left).Equals(Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}
