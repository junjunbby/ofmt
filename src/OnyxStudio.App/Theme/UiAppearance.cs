using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Controls;
using OnyxStudio.Infrastructure.Settings;
using Windows.UI;

namespace OnyxStudio.App.Theme;

/// <summary>
/// Applies the UI-only settings to the live window: accent colour, number options, type scale
/// and spacing scale. Shared brushes in App.xaml are mutated in place, so every element that
/// references them updates immediately. Base values are cached per element, which makes repeated
/// application safe; MainWindow re-runs ApplyScales on LayoutUpdated while a non-default scale is
/// active so later data-template items pick up the current type and density scale.
/// </summary>
public static class UiAppearance
{
    private static readonly Dictionary<DependencyObject, double> BaseFonts = [];
    private static readonly Dictionary<FrameworkElement, Thickness> BaseMargins = [];
    private static readonly Dictionary<Control, Thickness> BaseControlPaddings = [];
    private static readonly Dictionary<Border, Thickness> BaseBorderPaddings = [];
    private static readonly Dictionary<StackPanel, double> BaseStackSpacing = [];
    private static readonly Dictionary<Grid, (double Row, double Column)> BaseGridSpacing = [];
    private static readonly Dictionary<FrameworkElement, double> BaseWidths = [];
    private static readonly Dictionary<FrameworkElement, double> BaseHeights = [];
    private static readonly Dictionary<FrameworkElement, double> BaseMinWidths = [];
    private static readonly Dictionary<FrameworkElement, double> BaseMaxWidths = [];
    private static readonly Dictionary<FrameworkElement, double> BaseMinHeights = [];
    private static readonly Dictionary<FrameworkElement, double> BaseMaxHeights = [];
    private static readonly Dictionary<ColumnDefinition, double> BaseColumnWidths = [];
    private static readonly Dictionary<RowDefinition, double> BaseRowHeights = [];
    private static readonly HashSet<ColumnDefinition> ExcludedColumns = [];

    /// <summary>Marks a grid column that must keep its fixed width (for example the browser sidebar).</summary>
    public static void ExcludeColumn(ColumnDefinition column) => ExcludedColumns.Add(column);

    public static double FontScale { get; private set; } = 1.0;

    public static double DensityScale { get; private set; } = 1.0;

    /// <summary>Fixed sizes follow the larger of type and density scale so text never clips.</summary>
    public static double SizeScale => Math.Max(FontScale, DensityScale);

    public static double ScaleFixedSize(double baseValue, double fontScale, double densityScale) =>
        baseValue * Math.Max(fontScale, densityScale);

    public static string AccentHex(string? accent) => accent switch
    {
        "Ice" => "#8AC7E8",
        "Gold" => "#F2C879",
        "Mint" => "#86C99A",
        "Rose" => "#E58A8A",
        _ => "#F5F5F7",
    };

    public static string NumberColorHex(string? color) => color switch
    {
        "Gold" => "#F2C879",
        "Mint" => "#86C99A",
        "Rose" => "#E58A8A",
        "White" => "#F5F5F7",
        _ => "#8AC7E8",
    };

    public static Color ParseColor(string hex)
    {
        var value = (hex ?? string.Empty).Trim().TrimStart('#');
        if (value.Length == 8)
        {
            value = value[2..];
        }

        if (value.Length != 6)
        {
            return Color.FromArgb(255, 0xF5, 0xF5, 0xF7);
        }

        return Color.FromArgb(
            255,
            byte.Parse(value[..2], System.Globalization.NumberStyles.HexNumber),
            byte.Parse(value.Substring(2, 2), System.Globalization.NumberStyles.HexNumber),
            byte.Parse(value.Substring(4, 2), System.Globalization.NumberStyles.HexNumber));
    }

    public static Color AccentColor(string? accent) => ParseColor(AccentHex(accent));

    public static Color NumberColor(string? color) => ParseColor(NumberColorHex(color));

    public static void ApplyAccent(string? accent)
    {
        var baseColor = AccentColor(accent);
        var hover = Blend(baseColor, Color.FromArgb(255, 255, 255, 255), 0.18);
        var pressed = Blend(baseColor, Color.FromArgb(255, 0, 0, 0), 0.14);
        SetBrush("AccentBrush", baseColor);
        SetBrush("AccentHoverBrush", hover);
        SetBrush("AccentPressedBrush", pressed);
        SetBrush("OnAccentBrush", Color.FromArgb(255, 0x0A, 0x0A, 0x0B));
        SetBrush("SystemControlForegroundAccentBrush", baseColor);
        SetBrush("SystemControlBackgroundAccentBrush", baseColor);
        SetBrush("SystemControlHighlightAccentBrush", baseColor);
        SetBrush("SystemControlHighlightAltAccentBrush", baseColor);
        SetBrush("AccentFillColorDefaultBrush", baseColor);
        SetBrush("AccentFillColorSecondaryBrush", hover);
        SetBrush("AccentFillColorTertiaryBrush", pressed);
        SetBrush("AccentTextFillColorPrimaryBrush", baseColor);
        SetResource("SystemAccentColor", baseColor);
        SetResource("SystemAccentColorLight1", hover);
        SetResource("SystemAccentColorLight2", hover);
        SetResource("SystemAccentColorLight3", hover);
        SetResource("SystemAccentColorDark1", pressed);
        SetResource("SystemAccentColorDark2", pressed);
        SetResource("SystemAccentColorDark3", pressed);
    }

    public static void Apply(DependencyObject root, UiSettings settings)
    {
        settings.Normalize();
        ApplyAccent(settings.AccentColor);
        NumberText.ApplyDisplayOptions(settings.NumberHighlight, settings.FontScale, NumberColor(settings.NumberColor));
        ApplyNumberBrushes();
        FontScale = settings.FontScale;
        DensityScale = settings.DensityScale;
        ApplyScales(root);
    }

    public static void ApplyNumberBrushes()
    {
        SetBrush("NumberAccentBrush", StudioPalette.ActiveNumberAccent);
        SetBrush("NumberAccentSoftBrush", StudioPalette.ActiveNumberAccentSoft);
        SetBrush("NumberAccentLineBrush", StudioPalette.ActiveNumberAccentLine);
    }

    public static void ApplyScales(DependencyObject root)
    {
        ApplyOwn(root);
        if (root is NumberText)
        {
            return;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            ApplyScales(VisualTreeHelper.GetChild(root, i));
        }
    }

    private static void ApplyOwn(DependencyObject element)
    {
        if (element is not NumberText)
        {
            if (element is TextBlock textBlock && textBlock.FontSize > 0)
            {
                if (!BaseFonts.ContainsKey(element))
                {
                    BaseFonts[element] = textBlock.FontSize;
                }

                var target = BaseFonts[element] * FontScale;
                if (Math.Abs(textBlock.FontSize - target) > 0.001)
                {
                    textBlock.FontSize = target;
                }
            }
            else if (element is RichTextBlock richText && richText.FontSize > 0)
            {
                if (!BaseFonts.ContainsKey(element))
                {
                    BaseFonts[element] = richText.FontSize;
                }

                var target = BaseFonts[element] * FontScale;
                if (Math.Abs(richText.FontSize - target) > 0.001)
                {
                    richText.FontSize = target;
                }
            }
            else if (element is Control control && control.FontSize > 0)
            {
                if (!BaseFonts.ContainsKey(element))
                {
                    BaseFonts[element] = control.FontSize;
                }

                var target = BaseFonts[element] * FontScale;
                if (Math.Abs(control.FontSize - target) > 0.001)
                {
                    control.FontSize = target;
                }
            }
        }

        if (element is FrameworkElement framework)
        {
            if (!BaseMargins.ContainsKey(framework))
            {
                BaseMargins[framework] = framework.Margin;
            }

            var target = ScaleThickness(BaseMargins[framework]);
            if (target != framework.Margin)
            {
                framework.Margin = target;
            }

            ApplyFixedSize(BaseWidths, framework, framework.Width, value => framework.Width = value);
            ApplyFixedSize(BaseHeights, framework, framework.Height, value => framework.Height = value);
            ApplyFixedSize(BaseMinWidths, framework, framework.MinWidth, value => framework.MinWidth = value);
            ApplyFixedSize(BaseMaxWidths, framework, framework.MaxWidth, value => framework.MaxWidth = value);
            ApplyFixedSize(BaseMinHeights, framework, framework.MinHeight, value => framework.MinHeight = value);
            ApplyFixedSize(BaseMaxHeights, framework, framework.MaxHeight, value => framework.MaxHeight = value);
        }

        if (element is Control paddingControl)
        {
            if (!BaseControlPaddings.ContainsKey(paddingControl))
            {
                BaseControlPaddings[paddingControl] = paddingControl.Padding;
            }

            var target = ScaleThickness(BaseControlPaddings[paddingControl]);
            if (target != paddingControl.Padding)
            {
                paddingControl.Padding = target;
            }
        }
        else if (element is Border border)
        {
            if (!BaseBorderPaddings.ContainsKey(border))
            {
                BaseBorderPaddings[border] = border.Padding;
            }

            var target = ScaleThickness(BaseBorderPaddings[border]);
            if (target != border.Padding)
            {
                border.Padding = target;
            }
        }

        if (element is StackPanel stack)
        {
            if (!BaseStackSpacing.ContainsKey(stack))
            {
                BaseStackSpacing[stack] = stack.Spacing;
            }

            var target = BaseStackSpacing[stack] * DensityScale;
            if (Math.Abs(stack.Spacing - target) > 0.001)
            {
                stack.Spacing = target;
            }
        }
        else if (element is Grid grid)
        {
            if (!BaseGridSpacing.ContainsKey(grid))
            {
                BaseGridSpacing[grid] = (grid.RowSpacing, grid.ColumnSpacing);
            }

            var spacing = BaseGridSpacing[grid];
            var rowTarget = spacing.Row * DensityScale;
            var columnTarget = spacing.Column * DensityScale;
            if (Math.Abs(grid.RowSpacing - rowTarget) > 0.001)
            {
                grid.RowSpacing = rowTarget;
            }

            if (Math.Abs(grid.ColumnSpacing - columnTarget) > 0.001)
            {
                grid.ColumnSpacing = columnTarget;
            }

            foreach (var column in grid.ColumnDefinitions)
            {
                if (column.Width.IsAbsolute && column.Width.Value > 0 && !ExcludedColumns.Contains(column))
                {
                    if (!BaseColumnWidths.TryGetValue(column, out var baseWidth))
                    {
                        baseWidth = column.Width.Value;
                        BaseColumnWidths[column] = baseWidth;
                    }

                    var widthTarget = baseWidth * SizeScale;
                    if (Math.Abs(column.Width.Value - widthTarget) > 0.001)
                    {
                        column.Width = new GridLength(widthTarget, GridUnitType.Pixel);
                    }
                }
            }

            foreach (var row in grid.RowDefinitions)
            {
                if (row.Height.IsAbsolute && row.Height.Value > 0)
                {
                    if (!BaseRowHeights.TryGetValue(row, out var baseHeight))
                    {
                        baseHeight = row.Height.Value;
                        BaseRowHeights[row] = baseHeight;
                    }

                    var heightTarget = baseHeight * SizeScale;
                    if (Math.Abs(row.Height.Value - heightTarget) > 0.001)
                    {
                        row.Height = new GridLength(heightTarget, GridUnitType.Pixel);
                    }
                }
            }
        }
    }

    private static void ApplyFixedSize(
        Dictionary<FrameworkElement, double> cache,
        FrameworkElement element,
        double current,
        Action<double> setter)
    {
        if (double.IsNaN(current) || double.IsInfinity(current) || current <= 0)
        {
            return;
        }

        if (!cache.TryGetValue(element, out var baseValue))
        {
            baseValue = current;
            cache[element] = baseValue;
        }

        var target = baseValue * SizeScale;
        if (Math.Abs(current - target) > 0.001)
        {
            setter(target);
        }
    }

    private static Thickness ScaleThickness(Thickness value) =>
        new(value.Left * DensityScale, value.Top * DensityScale, value.Right * DensityScale, value.Bottom * DensityScale);

    private static Color Blend(Color from, Color to, double amount)
    {
        static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromArgb(255, Mix(from.R, to.R, amount), Mix(from.G, to.G, amount), Mix(from.B, to.B, amount));
    }

    private static void SetBrush(string key, Color color)
    {
        if (Application.Current?.Resources.TryGetValue(key, out var value) == true && value is SolidColorBrush brush)
        {
            brush.Color = color;
        }
    }

    private static void SetResource(string key, object value)
    {
        if (Application.Current?.Resources is { } resources)
        {
            resources[key] = value;
        }
    }
}
