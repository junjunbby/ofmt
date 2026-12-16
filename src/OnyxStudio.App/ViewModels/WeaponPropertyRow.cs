using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Controls;
using OnyxStudio.App.Theme;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.App.ViewModels;

public sealed class WeaponPropertyRow
{
    public WeaponPropertyRow(WeaponProperty property)
    {
        Property = property;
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

    public override string ToString() => $"{RawName}: {RawValue} → {DisplayValue}";
}
