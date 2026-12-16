using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using OnyxStudio.App.Theme;
using OnyxStudio.Core.Models;

namespace OnyxStudio.App.ViewModels;

public sealed class AssetTile
{
    public AssetTile(AssetRecord record)
    {
        Record = record;
        Metadata = AssetMetadataJson.Deserialize(record.MetadataJson);
        Thumbnail = LoadThumbnail(record.ThumbnailPath);
    }

    public AssetRecord Record { get; }

    public AssetMetadata? Metadata { get; }

    public string Id => Record.Id;

    public string Name => Record.FileName;

    public string Path => Record.OriginalPath;

    public string FormatLabel => Record.Format.ToUpperInvariant();

    public string KindLabel => Record.Kind switch
    {
        AssetKind.Mesh => "MESH",
        AssetKind.Texture => "TEXTURE",
        AssetKind.Item => "ITEM",
        _ => "FILE",
    };

    public string KindGlyph => Record.Kind switch
    {
        AssetKind.Mesh => "\uE7C3",
        AssetKind.Texture => "\uEB9F",
        AssetKind.Item => "\uE7B8",
        _ => "\uE7C3",
    };

    public string SizeText => FormatBytes(Record.SizeBytes);

    public string ImportedText => Record.ImportedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public bool IsSourceMissing => !File.Exists(Record.OriginalPath);

    public string StatusLabel => IsSourceMissing
        ? "MISSING"
        : Record.Status switch
        {
            AssetStatus.Ready => "READY",
            AssetStatus.Missing => "MISSING",
            AssetStatus.Invalid => "INVALID",
            AssetStatus.Importing => "IMPORTING",
            AssetStatus.Canceled => "CANCELED",
            _ => "UNKNOWN",
        };

    public Brush StatusBrush => IsSourceMissing
        ? StudioPalette.WarningBrush()
        : Record.Status switch
        {
            AssetStatus.Ready => StudioPalette.SuccessBrush(),
            AssetStatus.Missing => StudioPalette.WarningBrush(),
            AssetStatus.Invalid => StudioPalette.DangerBrush(),
            AssetStatus.Importing => StudioPalette.PrimaryBrush(),
            AssetStatus.Canceled => StudioPalette.WarningBrush(),
            _ => StudioPalette.SecondaryBrush(),
        };

    public ImageSource? Thumbnail { get; }

    public Visibility ThumbnailVisibility => Thumbnail is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility PlaceholderVisibility => Thumbnail is null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FavoriteVisibility => Record.Favorite ? Visibility.Visible : Visibility.Collapsed;

    public Visibility MeshVisibility => Metadata?.IsMesh == true ? Visibility.Visible : Visibility.Collapsed;

    public Visibility TextureVisibility => Metadata?.IsTexture == true ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ItemVisibility => Metadata?.IsItem == true ? Visibility.Visible : Visibility.Collapsed;

    public string ItemKindText => string.IsNullOrWhiteSpace(Metadata?.ItemKind) ? "—" : Metadata!.ItemKind!;

    public string ItemClassText => string.IsNullOrWhiteSpace(Metadata?.ClassName) ? "—" : Metadata!.ClassName!;

    public string ItemRarityText => string.IsNullOrWhiteSpace(Metadata?.Rarity) ? "—" : Metadata!.Rarity!;

    public string ItemGamePathText => string.IsNullOrWhiteSpace(Metadata?.GamePath) ? "—" : Metadata!.GamePath!;

    public string ItemDataTableText => string.IsNullOrWhiteSpace(Metadata?.DataTable)
        ? "—"
        : $"{Metadata!.DataTable}  ·  {Metadata.DataTableRow ?? "—"}";

    public string ItemSupportText => Metadata?.ItemSupported switch
    {
        true => "Supported for editing, replacing and building",
        false => "Unsupported / read-only",
        _ => "—",
    };

    public string ItemModelText => string.IsNullOrWhiteSpace(Metadata?.ModelPath) ? "No 3D model resolved" : Metadata!.ModelPath!;

    public string ItemIconText => string.IsNullOrWhiteSpace(Metadata?.IconPath) ? "No icon resolved" : Metadata!.IconPath!;

    public Visibility ErrorVisibility => string.IsNullOrWhiteSpace(Record.Error) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility WarningVisibility => Metadata?.Warnings is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    public string ErrorText => Record.Error ?? string.Empty;

    public string WarningsText => Metadata?.Warnings is { Length: > 0 } warnings
        ? string.Join(Environment.NewLine, warnings)
        : string.Empty;

    public string VertexText => FormatNumber(Metadata?.VertexCount);

    public string TriangleText => FormatNumber(Metadata?.TriangleCount);

    public string UvText => Metadata?.UvChannelCount is { } channels ? $"{channels} channel(s)" : "—";

    public string NormalText => FormatNumber(Metadata?.NormalCount);

    public string BoundsText => string.IsNullOrWhiteSpace(Metadata?.Bounds) ? "—" : $"{Metadata.Bounds} m";

    public string MaterialText => FormatNumber(Metadata?.MaterialCount);

    public string TextureCountText => FormatNumber(Metadata?.TextureCount);

    public string WidthText => Metadata?.Width is { } width ? $"{width:N0} px" : "—";

    public string HeightText => Metadata?.Height is { } height ? $"{height:N0} px" : "—";

    public string AlphaText => Metadata?.HasAlpha switch
    {
        true => "Yes",
        false => "No",
        _ => "—",
    };

    public string TransparentText => Metadata?.HasTransparentPixels switch
    {
        true => "Yes",
        false => "No",
        _ => "—",
    };

    public string MaterialsText => Metadata?.Materials is { Length: > 0 } materials
        ? string.Join(", ", materials)
        : "—";

    public string TexturesText => Metadata?.Textures is { Length: > 0 } textures
        ? string.Join(Environment.NewLine, textures)
        : "—";

    public string LicenseText => string.IsNullOrWhiteSpace(Record.License) ? "Not specified" : Record.License;

    public string SourceText => string.IsNullOrWhiteSpace(Record.Source) ? "Local import" : Record.Source;

    public string HashShort => Record.Sha256.Length > 16 ? $"{Record.Sha256[..16]}…" : Record.Sha256;

    public string DetailLine => $"{KindLabel}  ·  {FormatLabel}  ·  {SizeText}";

    public override string ToString() => Name;

    private static ImageSource? LoadThumbnail(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return new BitmapImage
            {
                DecodePixelWidth = 360,
                UriSource = new Uri(System.IO.Path.GetFullPath(path)),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or UriFormatException)
        {
            return null;
        }
    }

    private static string FormatNumber(int? value) =>
        value.HasValue ? value.Value.ToString("N0", CultureInfo.InvariantCulture) : "—";

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.0} KB");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.0} MB");
    }

}
