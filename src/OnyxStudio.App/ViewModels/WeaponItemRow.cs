using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.App.ViewModels;

public sealed class WeaponItemRow
{
    public WeaponItemRow(WeaponRecord record)
    {
        Record = record;
        IconSource = LoadIcon(record.IconPath);
    }

    public WeaponRecord Record { get; }

    public ImageSource? IconSource { get; }

    public string Id => Record.Id;

    public string DisplayName => Record.DisplayName;

    public string Title => string.Equals(Record.DisplayName, Record.Id, StringComparison.OrdinalIgnoreCase)
        ? Record.Id
        : Record.DisplayName;

    public string IdLine => string.Equals(Record.DisplayName, Record.Id, StringComparison.OrdinalIgnoreCase)
        ? Record.FileName
        : $"{Record.Id}  ·  {Record.FileName}";

    public string RarityText => Record.RarityText;

    public string KindLabel => Record.ItemKindLabel;

    public string KindBadge => Record.ItemKindLabel.ToUpperInvariant();

    public bool Supported => Record.Supported;

    public string SupportBadge => Record.Supported ? "READY" : "READ-ONLY";

    public Visibility IconVisibility => IconSource is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility IconPlaceholderVisibility => IconSource is null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility SupportBadgeVisibility => Record.IsWeapon && Record.Supported ? Visibility.Collapsed : Visibility.Visible;

    public string SummaryLine => Record.IsWeapon
        ? $"DMG {Record.DamageText}  ·  ROF {Record.FireRateText}  ·  MAG {Record.MagazineText}  ·  {Record.AmmoText}"
        : $"{Record.ItemKindLabel}  ·  {Record.RarityText}  ·  {ModelBadge}";

    public string ModelBadge => !string.IsNullOrWhiteSpace(Record.ModelPath)
        ? $"3D {(string.IsNullOrWhiteSpace(Record.ModelFormat) ? string.Empty : Record.ModelFormat!.ToUpperInvariant())}".Trim()
        : "no 3D model";

    public string RowLine => !Record.Supported
        ? (string.IsNullOrWhiteSpace(Record.SupportNote) ? "Read-only item" : Record.SupportNote!)
        : Record.HasLinkedStats
            ? $"{Record.StatTableName}  ·  {Record.StatRowName}"
            : Record.IsWeapon
                ? (string.IsNullOrWhiteSpace(Record.StatRowName) ? "No WeaponStatHandle" : $"{Record.StatTableName}  ·  {Record.StatRowName}  ·  table not loaded")
                : (string.IsNullOrWhiteSpace(Record.StatRowName) ? "No DataTableRowHandle" : $"{Record.StatTableName}  ·  {Record.StatRowName}  ·  table not loaded");

    public string FileLine => Record.RelativePath;

    public string ComboLine => $"{Title}  ({Id})  ·  {Record.ItemKindLabel}  ·  {RarityText}";

    public override string ToString() => DisplayName;

    private static ImageSource? LoadIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return new BitmapImage
            {
                DecodePixelWidth = 96,
                UriSource = new Uri(Path.GetFullPath(path)),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or UriFormatException)
        {
            return null;
        }
    }
}
