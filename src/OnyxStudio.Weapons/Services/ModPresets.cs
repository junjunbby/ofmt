using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

/// <summary>Common weapon mod presets ("OP weapon", "infinite ammo", "rarity").</summary>
public static class ModPresetLibrary
{
    public const string OpWeaponId = "op_weapon";
    public const string InfiniteAmmoId = "infinite_ammo";
    public const string RarityId = "rarity";

    public static IReadOnlyList<ModPreset> All { get; } =
    [
        new ModPreset(
            OpWeaponId,
            "OP weapon",
            "Very high damage, fire rate and magazine; minimal reload and spread.",
            null,
            [],
            null,
            [
                new(WeaponRoles.Stats, "DmgPB", "999"),
                new(WeaponRoles.Stats, "DmgMid", "999"),
                new(WeaponRoles.Stats, "DmgLong", "999"),
                new(WeaponRoles.Stats, "DmgMaxRange", "999"),
                new(WeaponRoles.Stats, "FiringRate", "20"),
                new(WeaponRoles.Stats, "ClipSize", "999"),
                new(WeaponRoles.Stats, "ReloadTime", "0.1"),
                new(WeaponRoles.Stats, "Spread", "0"),
                new(WeaponRoles.Stats, "SpreadDownsights", "0"),
                new(WeaponRoles.Stats, "MaxSpareAmmo", "9999"),
            ]),
        new ModPreset(
            InfiniteAmmoId,
            "Infinite ammo",
            "Large magazine and reserve ammo with a very fast reload.",
            null,
            [],
            null,
            [
                new(WeaponRoles.Stats, "ClipSize", "999"),
                new(WeaponRoles.Stats, "MaxSpareAmmo", "999999"),
                new(WeaponRoles.Stats, "ReloadTime", "0.1"),
            ]),
        new ModPreset(
            RarityId,
            "Change rarity",
            "Sets the weapon rarity enum on the item definition.",
            "Rarity",
            ["Common", "Uncommon", "Rare", "Epic", "Legendary", "Mythic", "Transcendent"],
            "Legendary",
            [
                new(WeaponRoles.Weapon, "Rarity", "{Rarity}"),
            ]),
    ];

    public static ModPreset? Find(string? id) =>
        All.FirstOrDefault(preset => preset.Id.Equals((id ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));

    public static ModPresetApplyResult Apply(WeaponRecord target, string presetId, string? parameter = null)
    {
        if (target is null)
        {
            throw new ArgumentNullException(nameof(target));
        }

        var preset = Find(presetId)
            ?? throw new InvalidOperationException($"Unknown preset '{presetId}'. Available: {string.Join(", ", All.Select(item => item.Id))}.");

        var edits = ResolveEdits(preset, parameter);
        return ApplyEdits(target, preset, edits);
    }

    public static IReadOnlyList<ModPresetEdit> ResolveEdits(ModPreset preset, string? parameter)
    {
        if (string.IsNullOrWhiteSpace(preset.ParameterName))
        {
            return preset.Edits;
        }

        var value = (parameter ?? preset.DefaultParameter ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            throw new InvalidOperationException($"Preset '{preset.Name}' needs a value for '{preset.ParameterName}'.");
        }

        var shortValue = value.Contains("::", StringComparison.Ordinal) ? value[(value.LastIndexOf("::", StringComparison.Ordinal) + 2)..] : value;
        var option = preset.ParameterOptions.FirstOrDefault(candidate => candidate.Equals(shortValue, StringComparison.OrdinalIgnoreCase));
        if (option is null)
        {
            throw new InvalidOperationException(
                $"'{value}' is not valid for '{preset.ParameterName}'. Choose one of: {string.Join(", ", preset.ParameterOptions)}.");
        }

        return preset.Edits
            .Select(edit => edit.Value == "{Rarity}" ? edit with { Value = option } : edit)
            .ToList();
    }

    public static ModPresetApplyResult ApplyEdits(WeaponRecord target, ModPreset preset, IReadOnlyList<ModPresetEdit> edits)
    {
        var changes = new List<WeaponChange>();
        var skipped = new List<string>();
        foreach (var edit in edits)
        {
            var property = target.Properties.FirstOrDefault(candidate =>
                candidate.AssetRole.Equals(edit.AssetRole, StringComparison.OrdinalIgnoreCase) &&
                candidate.RawName.Equals(edit.PropertyName, StringComparison.Ordinal));
            if (property is null)
            {
                skipped.Add($"{edit.PropertyName}: was not found on this asset");
                continue;
            }

            try
            {
                changes.Add(WeaponModPlanner.PrepareChange(target, new WeaponPropertyEdit(edit.AssetRole, edit.PropertyName, edit.Value)));
            }
            catch (InvalidOperationException exception) when (exception.Message.Contains("already has the value", StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add($"{edit.PropertyName}: already {property.DisplayValue}");
            }
            catch (InvalidOperationException exception)
            {
                throw new InvalidOperationException($"Preset '{preset.Name}' on '{target.Id}': {exception.Message}", exception);
            }
        }

        var summary = changes.Count == 0
            ? $"Preset '{preset.Name}': no changes for {target.Id}." +
              (skipped.Count == 0 ? string.Empty : $" Skipped: {string.Join("; ", skipped)}.")
            : $"Preset '{preset.Name}': {changes.Count} change(s) for {target.Id}" +
              (skipped.Count == 0 ? "." : $" ({skipped.Count} skipped).");
        return new ModPresetApplyResult(preset.Id, preset.Name, changes, skipped, summary);
    }
}

/// <summary>Applies presets or explicit edit lists to several weapon assets, reporting per-asset errors.</summary>
public sealed class BatchEditService
{
    public BatchEditResult ApplyPreset(
        IEnumerable<string> weaponPaths,
        string presetId,
        string? parameter = null,
        string? mappingsPath = null)
    {
        if (weaponPaths is null)
        {
            throw new ArgumentNullException(nameof(weaponPaths));
        }

        var paths = weaponPaths.Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => path.Trim().Trim('"')).ToList();
        if (paths.Count == 0)
        {
            throw new InvalidOperationException("Choose at least one weapon asset for batch editing.");
        }

        var preset = ModPresetLibrary.Find(presetId)
            ?? throw new InvalidOperationException($"Unknown preset '{presetId}'.");
        var edits = ModPresetLibrary.ResolveEdits(preset, parameter);
        return Apply(paths, preset, edits, mappingsPath);
    }

    public BatchEditResult ApplyEdits(IEnumerable<BatchEditRequest> requests, string? mappingsPath = null)
    {
        if (requests is null)
        {
            throw new ArgumentNullException(nameof(requests));
        }

        var list = requests.Where(request => request is not null).ToList();
        if (list.Count == 0)
        {
            throw new InvalidOperationException("Choose at least one weapon asset for batch editing.");
        }

        var results = new List<BatchEditItemResult>();
        var syntheticPreset = new ModPreset("custom", "Custom edit", "Custom property edits", null, [], null, []);
        foreach (var request in list)
        {
            results.Add(PrepareSingle(request.WeaponPath, syntheticPreset, request.Edits, mappingsPath));
        }

        return new BatchEditResult(results);
    }

    private static BatchEditResult Apply(
        IReadOnlyList<string> paths,
        ModPreset preset,
        IReadOnlyList<ModPresetEdit> edits,
        string? mappingsPath)
    {
        var results = new List<BatchEditItemResult>();
        foreach (var path in paths)
        {
            results.Add(PrepareSingle(path, preset, edits, mappingsPath));
        }

        return new BatchEditResult(results);
    }

    private static BatchEditItemResult PrepareSingle(
        string weaponPath,
        ModPreset preset,
        IReadOnlyList<ModPresetEdit> edits,
        string? mappingsPath)
    {
        try
        {
            var full = Path.GetFullPath(weaponPath);
            var record = WeaponAssetReader.ReadSingleForValidation(full, string.IsNullOrWhiteSpace(mappingsPath) ? null : Path.GetFullPath(mappingsPath.Trim().Trim('"')));
            var result = ModPresetLibrary.ApplyEdits(record, preset, edits);
            if (result.Changes.Count == 0)
            {
                return new BatchEditItemResult(full, record.Id, false, result.Changes,
                    $"No changes applied to {record.Id}. {string.Join("; ", result.Skipped)}");
            }

            var skipped = result.Skipped.Count == 0 ? string.Empty : $" Skipped: {string.Join("; ", result.Skipped)}.";
            return new BatchEditItemResult(full, record.Id, true, result.Changes,
                $"{record.Id}: {result.Changes.Count} change(s) prepared.{skipped}");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            return new BatchEditItemResult(weaponPath, Path.GetFileNameWithoutExtension(weaponPath), false, [], exception.Message);
        }
    }
}
