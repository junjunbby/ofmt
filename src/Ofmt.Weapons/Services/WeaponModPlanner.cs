using System.Globalization;
using Ofmt.Weapons.Models;

namespace Ofmt.Weapons.Services;

public static class WeaponModPlanner
{
    private static readonly (string Role, string Name)[] ReplacementStatProperties =
    [
        (WeaponRoles.Stats, "DmgPB"),
        (WeaponRoles.Stats, "DmgMid"),
        (WeaponRoles.Stats, "DmgLong"),
        (WeaponRoles.Stats, "DmgMaxRange"),
        (WeaponRoles.Stats, "FiringRate"),
        (WeaponRoles.Stats, "ClipSize"),
        (WeaponRoles.Stats, "ReloadTime"),
        (WeaponRoles.Stats, "MaxSpareAmmo"),
        (WeaponRoles.Stats, "BulletsPerCartridge"),
        (WeaponRoles.Stats, "CartridgePerFire"),
        (WeaponRoles.Stats, "Spread"),
    ];

    public static WeaponChange PrepareChange(WeaponRecord target, WeaponPropertyEdit edit)
    {
        var role = NormalizeRole(edit.AssetRole);
        if (role is null)
        {
            throw new InvalidOperationException($"Unknown asset role '{edit.AssetRole}' for property '{edit.PropertyName}'.");
        }

        var property = FindProperty(target, role, edit.PropertyName);
        if (property is null)
        {
            if (role == WeaponRoles.Stats && !target.HasLinkedStats)
            {
                throw new InvalidOperationException(
                    "Stat properties cannot be edited because the linked stat table/row is not loaded. " +
                    "Place the matching DataTable (for example AthenaRangedWeapons.uasset) next to the WIDs and scan again.");
            }

            throw new InvalidOperationException(
                $"Property '{edit.PropertyName}' was not found for '{target.Id}' in role '{edit.AssetRole}'.");
        }

        if (!property.Editable)
        {
            throw new InvalidOperationException(
                $"Property '{property.RawName}' ({property.Label}) is read-only in OFMT.");
        }

        var input = (edit.NewValue ?? string.Empty).Trim();
        if (input.Length == 0)
        {
            throw new InvalidOperationException($"Enter a value for '{property.RawName}'.");
        }

        var (newRaw, newDisplay) = BuildNewValue(property, input);
        if (newRaw == property.RawValue)
        {
            throw new InvalidOperationException(
                $"Property '{property.RawName}' already has the value '{property.DisplayValue}'.");
        }

        return new WeaponChange(
            property.AssetRole,
            property.RawName,
            property.Label,
            property.RawValue,
            newRaw,
            property.DisplayValue,
            newDisplay);
    }

    public static IReadOnlyList<WeaponChange> PlanReplacementChanges(
        WeaponRecord target,
        WeaponRecord source,
        WeaponReplaceMode mode)
    {
        WeaponEditedAssetInspector.RequireSupported(target, "target");
        WeaponEditedAssetInspector.RequireSupported(source, "replacement source");
        var changes = new List<WeaponChange>();
        var modeLabel = mode == WeaponReplaceMode.CustomAsset ? "custom asset" : "existing weapon asset";
        changes.Add(new WeaponChange(
            WeaponRoles.Weapon,
            "AssetFile",
            "Asset file",
            target.Sha256,
            source.Sha256,
            target.FileName,
            source.FileName,
            $"Replace package '{target.Id}' with {modeLabel} '{Path.GetFileName(source.FilePath)}'."));

        AddIfDifferent(changes, "ClassName", "Weapon class", target.ClassName, source.ClassName, target.ClassName, source.ClassName);
        AddPropertyComparison(changes, target, source, WeaponRoles.Weapon, "Rarity");
        AddPropertyComparison(changes, target, source, WeaponRoles.Weapon, "Tier");
        AddIfDifferent(
            changes,
            "WeaponStatHandle",
            "Stat table row",
            $"{target.StatTableName ?? "—"} / {target.StatRowName ?? "—"}",
            $"{source.StatTableName ?? "—"} / {source.StatRowName ?? "—"}",
            $"{target.StatTableName ?? "—"}  ·  {target.StatRowName ?? "—"}",
            $"{source.StatTableName ?? "—"}  ·  {source.StatRowName ?? "—"}");
        AddPropertyComparison(changes, target, source, WeaponRoles.Weapon, "AmmoData");
        foreach (var (role, name) in ReplacementStatProperties)
        {
            AddPropertyComparison(changes, target, source, role, name);
        }

        return changes;
    }

    /// <summary>
    /// Builds an old → new diff for externally edited files (for example saved from UAssetGUI):
    /// an edited WID, an edited stat DataTable row, or both.
    /// </summary>
    public static IReadOnlyList<WeaponChange> PlanEditedAssetChanges(
        WeaponRecord target,
        WeaponRecord? editedWeapon,
        IReadOnlyList<WeaponProperty>? editedTableProperties,
        string? editedTablePath = null,
        string? mappingsPath = null)
    {
        WeaponEditedAssetInspector.RequireSupported(target, "target");
        if (editedWeapon is null && (editedTableProperties is null || string.IsNullOrWhiteSpace(editedTablePath)))
        {
            throw new InvalidOperationException(
                "Select at least one externally edited file (weapon WID and/or DataTable) to build a diff.");
        }

        if (editedWeapon is not null)
        {
            WeaponEditedAssetInspector.RequireSupported(editedWeapon, "edited source");
        }

        var changes = new List<WeaponChange>();
        if (editedWeapon is not null)
        {
            changes.Add(new WeaponChange(
                WeaponRoles.Weapon,
                "AssetFile",
                "Weapon file (edited externally, e.g. UAssetGUI)",
                target.Sha256,
                editedWeapon.Sha256,
                target.FileName,
                editedWeapon.FileName,
                $"Replace package '{target.Id}' with the externally edited weapon file '{editedWeapon.FileName}'."));
            AddIfDifferent(
                changes,
                "ClassName",
                "Weapon class",
                target.ClassName,
                editedWeapon.ClassName,
                target.ClassName,
                editedWeapon.ClassName,
                target.ClassName.Equals(editedWeapon.ClassName, StringComparison.Ordinal)
                    ? null
                    : "Edited weapon class differs from the target class.");
            CompareAllProperties(changes, WeaponRoles.Weapon, target.Properties, editedWeapon.Properties);
        }

        if (editedTableProperties is not null && !string.IsNullOrWhiteSpace(editedTablePath))
        {
            if (!target.HasLinkedStats || string.IsNullOrWhiteSpace(target.StatTablePath) || string.IsNullOrWhiteSpace(target.StatRowName))
            {
                throw new InvalidOperationException(
                    "The edited DataTable cannot be compared because the original linked stat table/row is not loaded. " +
                    "Scan a folder that contains the matching DataTable next to the WIDs first.");
            }

            var oldPath = target.StatTablePath!;
            var oldHash = File.Exists(oldPath) ? WeaponAssetReader.ComputeSha256(oldPath) : "—";
            var newHash = File.Exists(editedTablePath) ? WeaponAssetReader.ComputeSha256(editedTablePath) : "—";
            changes.Add(new WeaponChange(
                WeaponRoles.Stats,
                "AssetFile",
                "Stat table file (edited externally, e.g. UAssetGUI)",
                oldHash,
                newHash,
                Path.GetFileName(oldPath),
                Path.GetFileName(editedTablePath),
                $"Replace linked stat table for row '{target.StatRowName}' with '{Path.GetFileName(editedTablePath)}'."));
            CompareAllProperties(changes, WeaponRoles.Stats, target.Properties, editedTableProperties);
            CompareOtherDataTableRows(changes, target, editedTablePath, mappingsPath);
        }

        return changes;
    }

    private static void CompareOtherDataTableRows(List<WeaponChange> changes, WeaponRecord target, string editedTablePath, string? mappingsPath)
    {
        // The whole DataTable is packaged, so changes outside the target row must also be visible before writing.
        var oldRows = WeaponAssetReader.ReadDataTableRows(target.StatTablePath!, mappingsPath)
            .Where(row => !row.RowName.Equals(target.StatRowName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var newRows = WeaponAssetReader.ReadDataTableRows(editedTablePath, mappingsPath)
            .Where(row => !row.RowName.Equals(target.StatRowName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var newByRow = new Dictionary<string, WeaponDataTableRow>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in newRows)
        {
            newByRow.TryAdd(row.RowName, row);
        }

        var oldRowNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var oldRow in oldRows)
        {
            oldRowNames.Add(oldRow.RowName);
            if (newByRow.TryGetValue(oldRow.RowName, out var newRow))
            {
                CompareRowProperties(changes, oldRow, newRow);
            }
            else
            {
                CompareAllProperties(changes, WeaponRoles.Stats, oldRow.Properties, [], oldRow.RowName);
                if (oldRow.Properties.Count == 0)
                {
                    changes.Add(new WeaponChange(
                        WeaponRoles.Stats,
                        $"{oldRow.RowName}.Row",
                        $"Row {oldRow.RowName}",
                        "present",
                        "removed",
                        "row present",
                        "row removed",
                        "Row was removed from the edited DataTable."));
                }
            }
        }

        foreach (var newRow in newRows)
        {
            if (oldRowNames.Contains(newRow.RowName))
            {
                continue;
            }

            CompareAllProperties(changes, WeaponRoles.Stats, [], newRow.Properties, newRow.RowName);
            if (newRow.Properties.Count == 0)
            {
                changes.Add(new WeaponChange(
                    WeaponRoles.Stats,
                    $"{newRow.RowName}.Row",
                    $"Row {newRow.RowName}",
                    "absent",
                    "present",
                    "row absent",
                    "row present",
                    "Row was added in the edited DataTable."));
            }
        }
    }

    private static void CompareRowProperties(List<WeaponChange> changes, WeaponDataTableRow oldRow, WeaponDataTableRow newRow)
    {
        CompareAllProperties(changes, WeaponRoles.Stats, oldRow.Properties, newRow.Properties, oldRow.RowName);
    }

    private static void CompareAllProperties(
        List<WeaponChange> changes,
        string role,
        IEnumerable<WeaponProperty> targetProperties,
        IEnumerable<WeaponProperty> editedProperties,
        string? rowName = null)
    {
        var oldProperties = targetProperties.Where(property => property.AssetRole == role).ToList();
        var newProperties = editedProperties.Where(property => property.AssetRole == role).ToList();
        var newByName = new Dictionary<string, WeaponProperty>(StringComparer.Ordinal);
        foreach (var property in newProperties)
        {
            newByName.TryAdd(property.RawName, property);
        }

        string ChangeName(string rawName) => rowName is null ? rawName : $"{rowName}.{rawName}";
        string ChangeLabel(string label) => rowName is null ? label : $"{rowName} · {label}";

        var oldNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var oldProperty in oldProperties)
        {
            oldNames.Add(oldProperty.RawName);
            if (!newByName.TryGetValue(oldProperty.RawName, out var newProperty))
            {
                changes.Add(new WeaponChange(
                    role,
                    ChangeName(oldProperty.RawName),
                    ChangeLabel(oldProperty.Label),
                    oldProperty.RawValue,
                    "—",
                    oldProperty.DisplayValue,
                    "—",
                    "Property is not present in the edited asset."));
                continue;
            }

            if (oldProperty.RawValue.Equals(newProperty.RawValue, StringComparison.Ordinal) &&
                oldProperty.DisplayValue.Equals(newProperty.DisplayValue, StringComparison.Ordinal))
            {
                continue;
            }

            changes.Add(new WeaponChange(
                role,
                ChangeName(oldProperty.RawName),
                ChangeLabel(oldProperty.Label),
                oldProperty.RawValue,
                newProperty.RawValue,
                oldProperty.DisplayValue,
                newProperty.DisplayValue));
        }

        foreach (var newProperty in newProperties)
        {
            if (oldNames.Contains(newProperty.RawName))
            {
                continue;
            }

            changes.Add(new WeaponChange(
                role,
                ChangeName(newProperty.RawName),
                ChangeLabel(newProperty.Label),
                "—",
                newProperty.RawValue,
                "—",
                newProperty.DisplayValue,
                "Property did not exist in the original asset."));
        }
    }

    private static void AddPropertyComparison(
        List<WeaponChange> changes,
        WeaponRecord target,
        WeaponRecord source,
        string role,
        string rawName)
    {
        var oldProperty = FindProperty(target, role, rawName);
        var newProperty = FindProperty(source, role, rawName);
        var oldRaw = oldProperty?.RawValue ?? "—";
        var newRaw = newProperty?.RawValue ?? "—";
        if (oldRaw == newRaw)
        {
            return;
        }

        var label = oldProperty?.Label ?? newProperty?.Label ?? WeaponPropertyCatalog.LabelFor(rawName);
        var oldDisplay = oldProperty?.DisplayValue ?? "—";
        var newDisplay = newProperty?.DisplayValue ?? "—";
        string? note = null;
        if (oldProperty is null || newProperty is null)
        {
            note = newProperty is null
                ? "Source value not available (linked stat table was not loaded for the source asset)."
                : "Target had no value for this property.";
        }

        changes.Add(new WeaponChange(role, rawName, label, oldRaw, newRaw, oldDisplay, newDisplay, note));
    }

    private static void AddIfDifferent(
        List<WeaponChange> changes,
        string propertyName,
        string label,
        string oldRaw,
        string newRaw,
        string oldDisplay,
        string newDisplay,
        string? note = null)
    {
        if (oldRaw == newRaw && oldDisplay == newDisplay)
        {
            return;
        }

        changes.Add(new WeaponChange(WeaponRoles.Weapon, propertyName, label, oldRaw, newRaw, oldDisplay, newDisplay, note));
    }

    private static WeaponProperty? FindProperty(WeaponRecord record, string role, string propertyName)
    {
        return record.Properties.FirstOrDefault(property =>
            property.RawName.Equals(propertyName, StringComparison.Ordinal) &&
            property.AssetRole == role);
    }

    public static string? NormalizeRole(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            return null;
        }

        if (role.Equals(WeaponRoles.Weapon, StringComparison.OrdinalIgnoreCase) ||
            role.Equals("wid", StringComparison.OrdinalIgnoreCase))
        {
            return WeaponRoles.Weapon;
        }

        if (role.Equals(WeaponRoles.Stats, StringComparison.OrdinalIgnoreCase) ||
            role.Equals("datatable", StringComparison.OrdinalIgnoreCase) ||
            role.Equals("table", StringComparison.OrdinalIgnoreCase))
        {
            return WeaponRoles.Stats;
        }

        return null;
    }

    private static (string Raw, string Display) BuildNewValue(WeaponProperty property, string input)
    {
        var rule = WeaponPropertyCatalog.RuleFor(property.RawName);
        switch (property.Kind)
        {
            case WeaponPropertyKind.Float:
            {
                var number = ParseDouble(input, property.Label);
                WeaponPropertyCatalog.ValidateNumeric(property.RawName, number);
                var asFloat = (float)number;
                if (float.IsInfinity(asFloat) || float.IsNaN(asFloat))
                {
                    throw new InvalidOperationException($"{property.Label}: value is outside the supported single-precision range.");
                }

                var raw = asFloat.ToString("0.########", CultureInfo.InvariantCulture);
                return (raw, AppendUnit(raw, rule?.Unit));
            }
            case WeaponPropertyKind.Integer:
            {
                if (!int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
                {
                    throw new InvalidOperationException($"{property.Label}: '{input}' is not a whole number.");
                }

                WeaponPropertyCatalog.ValidateNumeric(property.RawName, integer);
                var raw = integer.ToString(CultureInfo.InvariantCulture);
                return (raw, AppendUnit(raw, rule?.Unit));
            }
            case WeaponPropertyKind.Boolean:
            {
                var boolValue = ParseBoolean(input, property.Label);
                var raw = boolValue ? "true" : "false";
                return (raw, boolValue ? "Yes" : "No");
            }
            case WeaponPropertyKind.Enum:
            {
                var options = property.Options ??
                              WeaponPropertyCatalog.OptionsFor(property.RawName, null);
                if (options is null || options.Count == 0)
                {
                    throw new InvalidOperationException($"{property.Label}: no allowed values are known for this enum.");
                }

                var normalized = WeaponPropertyCatalog.NormalizeEnumValue(input, options);
                var display = normalized[(normalized.LastIndexOf("::", StringComparison.Ordinal) + 2)..];
                // Real Fortnite 14.60 Zen assets store bare enum values ("Epic"), while legacy
                // exports use the class-prefixed form ("EFortRarity::Epic"). Keep the asset's form.
                if (!property.RawValue.Contains("::", StringComparison.Ordinal) && normalized.Contains("::", StringComparison.Ordinal))
                {
                    normalized = normalized[(normalized.LastIndexOf("::", StringComparison.Ordinal) + 2)..];
                }
                return (normalized, display);
            }
            default:
                throw new InvalidOperationException($"{property.Label}: this property type cannot be edited.");
        }
    }

    private static double ParseDouble(string input, string label)
    {
        if (double.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        var normalized = input.Replace(',', '.');
        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return value;
        }

        throw new InvalidOperationException($"{label}: '{input}' is not a valid number.");
    }

    private static bool ParseBoolean(string input, string label) => input.ToLowerInvariant() switch
    {
        "true" or "1" or "yes" or "on" => true,
        "false" or "0" or "no" or "off" => false,
        _ => throw new InvalidOperationException($"{label}: use true or false (got '{input}')."),
    };

    private static string AppendUnit(string value, string? unit) =>
        string.IsNullOrWhiteSpace(unit) ? value : $"{value} {unit}";
}
