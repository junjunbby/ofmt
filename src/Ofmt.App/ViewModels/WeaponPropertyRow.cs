using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Ofmt.App.Controls;
using Ofmt.App.Theme;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.App.ViewModels;

public sealed class WeaponPropertyRow : ObservableObject
{
    private bool _rawImported;
    private readonly RawAssetReference? _rawReference;

    public WeaponPropertyRow(WeaponProperty property)
    {
        Property = property;
        _rawReference = RawAssetReference.Parse(property.RawValue, property.RawName);
    }

    public WeaponProperty Property { get; }

    public string AssetRole => Property.AssetRole;

    public string RoleLabel => Property.AssetRole == WeaponRoles.Stats ? "STAT TABLE" : "WEAPON";

    public string RawName => Property.RawName;

    public string Label => Property.Label;

    public string RawValue => Property.RawValue;

    public string DisplayValue => Property.DisplayValue;

    public string RawLine => $"raw: {Property.RawValue}";

    public string AccessLabel => Property.Editable ? "EDIT" : "READ";

    public Brush AccessBrush => Property.Editable
        ? StudioPalette.PrimaryBrush()
        : StudioPalette.TertiaryBrush();

    public Brush RoleBrush => Property.AssetRole == WeaponRoles.Stats
        ? StudioPalette.SecondaryBrush()
        : StudioPalette.PrimaryBrush();

    public bool Editable => Property.Editable;

    public NumberTextTone ValueTone => Property.Editable ? NumberTextTone.Editable : NumberTextTone.ReadOnly;

    public string ValueLine => Property.DisplayValue;

    public string Description => Property.Description;

    public string TooltipText => string.IsNullOrWhiteSpace(Property.Description)
        ? $"{Property.Label} ({Property.RawName}) = {Property.DisplayValue}"
        : $"{Property.Label} ({Property.RawName}) = {Property.DisplayValue}\n{Property.Description}";

    /// <summary>True for asset references that need a cooked raw asset (mesh, texture, material, sound).</summary>
    public bool NeedsRawImport => Property.Kind == WeaponPropertyKind.Reference && _rawReference?.NeedsCook == true;

    public Visibility RawImportVisibility => NeedsRawImport ? Visibility.Visible : Visibility.Collapsed;

    public string RawImportLabel => _rawImported ? "RAW ✓" : "IMPORT RAW";

    public string RawImportTooltip => _rawReference is null
        ? "Import a local FModel export into the Raw Assets folder."
        : $"Import a local file for '{_rawReference.AssetName}' into the Raw Assets tab (target {_rawReference.PackagePath}).";

    public RawAssetReference? RawReference => _rawReference;

    public bool IsRawImported => _rawImported;

    public void MarkRawImported()
    {
        if (_rawImported)
        {
            return;
        }

        _rawImported = true;
        Raise(nameof(IsRawImported));
        Raise(nameof(RawImportLabel));
    }

    public override string ToString() => $"{RawName}: {RawValue} → {DisplayValue}";
}
