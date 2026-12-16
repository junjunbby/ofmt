using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace OnyxStudio.App.Theme;

/// <summary>
/// Code-side mirror of the central theme values in App.xaml. Dynamic status brushes in
/// view models use this palette so code never introduces a separate visual language.
/// </summary>
public static class StudioPalette
{
    public static readonly Color TextPrimary = Color.FromArgb(255, 0xF5, 0xF5, 0xF7);
    public static readonly Color TextSecondary = Color.FromArgb(255, 0xA6, 0xA6, 0xAC);
    public static readonly Color TextTertiary = Color.FromArgb(255, 0x8E, 0x8E, 0x94);
    public static readonly Color TextDisabled = Color.FromArgb(255, 0x47, 0x47, 0x4D);
    public static readonly Color Accent = Color.FromArgb(255, 0xF5, 0xF5, 0xF7);
    public static readonly Color SurfaceHover = Color.FromArgb(255, 0x1C, 0x1C, 0x1F);
    public static readonly Color SurfacePressed = Color.FromArgb(255, 0x25, 0x25, 0x29);
    public static readonly Color Success = Color.FromArgb(255, 0x86, 0xC9, 0x9A);
    public static readonly Color Warning = Color.FromArgb(255, 0xD9, 0xB3, 0x6C);
    public static readonly Color Danger = Color.FromArgb(255, 0xE5, 0x8A, 0x8A);
    public static readonly Color NumberAccent = Color.FromArgb(255, 0x8A, 0xC7, 0xE8);
    public static readonly Color NumberAccentSoft = Color.FromArgb(255, 0x0D, 0x16, 0x1C);
    public static readonly Color NumberAccentLine = Color.FromArgb(255, 0x3A, 0x6B, 0x85);
    public static readonly Color NumberChanged = Color.FromArgb(255, 0xF2, 0xC8, 0x79);
    public static readonly Color NumberChangedOld = Color.FromArgb(255, 0xE5, 0x8A, 0x8A);
    public static readonly Color NumberReadOnly = Color.FromArgb(255, 0x8E, 0x8E, 0x94);

    private static Color _activeNumberAccent = NumberAccent;
    private static Color _activeNumberAccentSoft = NumberAccentSoft;
    private static Color _activeNumberAccentLine = NumberAccentLine;

    public static Color ActiveNumberAccent => _activeNumberAccent;

    public static Color ActiveNumberAccentSoft => _activeNumberAccentSoft;

    public static Color ActiveNumberAccentLine => _activeNumberAccentLine;

    public static void SetNumberAccentColor(Color color)
    {
        _activeNumberAccent = color;
        if (color.Equals(NumberAccent))
        {
            _activeNumberAccentSoft = NumberAccentSoft;
            _activeNumberAccentLine = NumberAccentLine;
            return;
        }

        _activeNumberAccentSoft = Blend(Color.FromArgb(255, 0x05, 0x05, 0x06), color, 0.12);
        _activeNumberAccentLine = Blend(Color.FromArgb(255, 0x05, 0x05, 0x06), color, 0.48);
    }

    private static Color Blend(Color from, Color to, double amount)
    {
        static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromArgb(255, Mix(from.R, to.R, amount), Mix(from.G, to.G, amount), Mix(from.B, to.B, amount));
    }

    public const string TextFontFamilyName = "Segoe UI Variable Text";

    public const string MonoFontFamilyName = "Cascadia Mono";

    public static Brush Brush(Color color) => new SolidColorBrush(color);

    public static Brush PrimaryBrush() => Brush(TextPrimary);

    public static Brush SecondaryBrush() => Brush(TextSecondary);

    public static Brush TertiaryBrush() => Brush(TextTertiary);

    public static Brush SuccessBrush() => Brush(Success);

    public static Brush WarningBrush() => Brush(Warning);

    public static Brush DangerBrush() => Brush(Danger);

    public static Brush NumberAccentBrush() => Brush(_activeNumberAccent);

    public static Brush NumberAccentSoftBrush() => Brush(_activeNumberAccentSoft);

    public static Brush NumberAccentLineBrush() => Brush(_activeNumberAccentLine);

    public static Brush NumberChangedBrush() => Brush(NumberChanged);

    public static Brush NumberChangedOldBrush() => Brush(NumberChangedOld);

    public static Brush NumberReadOnlyBrush() => Brush(NumberReadOnly);
}
