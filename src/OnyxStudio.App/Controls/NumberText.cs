using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Theme;
using OnyxStudio.Core.Text;
using Windows.UI;

namespace OnyxStudio.App.Controls;

public enum NumberTextTone
{
    Plain,
    Editable,
    ReadOnly,
    Diff,
    Json,
    Error,
}

/// <summary>
/// Shared text component for every value surface. Numbers are detected centrally by
/// <see cref="NumberHighlighter"/> and rendered bold/monospaced in the number accent colour;
/// read-only values stay quiet grey, diff lines colour old numbers red and new numbers gold.
/// </summary>
public sealed class NumberText : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(NumberText), new PropertyMetadata(string.Empty, OnVisualChanged));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(NumberTextTone), typeof(NumberText), new PropertyMetadata(NumberTextTone.Editable, OnVisualChanged));

    public static readonly DependencyProperty TextSizeProperty = DependencyProperty.Register(
        nameof(TextSize), typeof(double), typeof(NumberText), new PropertyMetadata(12d, OnVisualChanged));

    public static readonly DependencyProperty TextAlignmentProperty = DependencyProperty.Register(
        nameof(TextAlignment), typeof(TextAlignment), typeof(NumberText), new PropertyMetadata(TextAlignment.Left, OnVisualChanged));

    public static readonly DependencyProperty MaxLinesProperty = DependencyProperty.Register(
        nameof(MaxLines), typeof(int), typeof(NumberText), new PropertyMetadata(0, OnVisualChanged));

    public static readonly DependencyProperty BaseMonoProperty = DependencyProperty.Register(
        nameof(BaseMono), typeof(bool), typeof(NumberText), new PropertyMetadata(false, OnVisualChanged));

    public static readonly DependencyProperty MutedBaseProperty = DependencyProperty.Register(
        nameof(MutedBase), typeof(bool), typeof(NumberText), new PropertyMetadata(false, OnVisualChanged));

    private static readonly List<WeakReference<NumberText>> Instances = [];
    private static bool _highlightNumbers = true;
    private static double _fontScale = 1.0;

    private readonly RichTextBlock _block = new();

    public NumberText()
    {
        IsTabStop = false;
        UseSystemFocusVisuals = false;
        Content = _block;
        Instances.Add(new WeakReference<NumberText>(this));
    }

    /// <summary>Applies the UI settings for number highlighting, type scale and number accent.</summary>
    public static void ApplyDisplayOptions(bool highlightNumbers, double fontScale, Color numberColor)
    {
        _highlightNumbers = highlightNumbers;
        _fontScale = Math.Clamp(fontScale, 0.75, 1.4);
        StudioPalette.SetNumberAccentColor(numberColor);
        for (var i = Instances.Count - 1; i >= 0; i--)
        {
            if (!Instances[i].TryGetTarget(out var control))
            {
                Instances.RemoveAt(i);
                continue;
            }

            control.Refresh();
        }
    }

    public static bool HighlightNumbersEnabled => _highlightNumbers;

    public static double FontScale => _fontScale;

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public NumberTextTone Tone
    {
        get => (NumberTextTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public double TextSize
    {
        get => (double)GetValue(TextSizeProperty);
        set => SetValue(TextSizeProperty, value);
    }

    public TextAlignment TextAlignment
    {
        get => (TextAlignment)GetValue(TextAlignmentProperty);
        set => SetValue(TextAlignmentProperty, value);
    }

    public int MaxLines
    {
        get => (int)GetValue(MaxLinesProperty);
        set => SetValue(MaxLinesProperty, value);
    }

    public bool BaseMono
    {
        get => (bool)GetValue(BaseMonoProperty);
        set => SetValue(BaseMonoProperty, value);
    }

    public bool MutedBase
    {
        get => (bool)GetValue(MutedBaseProperty);
        set => SetValue(MutedBaseProperty, value);
    }

    private static void OnVisualChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args) =>
        ((NumberText)dependencyObject).Refresh();

    private void Refresh()
    {
        _block.FontSize = Math.Max(8.0, TextSize * _fontScale);
        _block.FontFamily = new FontFamily(BaseMono ? StudioPalette.MonoFontFamilyName : StudioPalette.TextFontFamilyName);
        _block.TextAlignment = TextAlignment;
        _block.TextWrapping = TextWrapping.Wrap;
        _block.MaxLines = MaxLines > 0 ? MaxLines : 0;
        _block.TextTrimming = MaxLines > 0 ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        _block.Blocks.Clear();

        var paragraph = new Paragraph();
        NumberTextRenderer.Append(paragraph.Inlines, Text, Tone, MutedBase);
        _block.Blocks.Add(paragraph);
    }
}

/// <summary>Builds the styled runs for <see cref="NumberText"/> from the central number tokens.</summary>
public static class NumberTextRenderer
{
    public static void Append(InlineCollection inlines, string? text, NumberTextTone tone, bool mutedBase = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (tone == NumberTextTone.Diff)
        {
            foreach (var run in NumberDiff.Split(text))
            {
                inlines.Add(CreateRun(run.Text, run.IsNumber, tone, run.Side, mutedBase, emphasize: NumberText.HighlightNumbersEnabled));
            }

            return;
        }

        if (!NumberText.HighlightNumbersEnabled)
        {
            inlines.Add(CreateRun(text, false, tone, NumberDiffSide.None, mutedBase));
            return;
        }

        foreach (var run in NumberHighlighter.Split(text))
        {
            inlines.Add(CreateRun(run.Text, run.IsNumber, tone, NumberDiffSide.None, mutedBase));
        }
    }

    private static Run CreateRun(string text, bool isNumber, NumberTextTone tone, NumberDiffSide side, bool mutedBase, bool emphasize = true)
    {
        var run = new Run { Text = text };
        var baseBrush = BaseBrush(tone, mutedBase);
        if (!isNumber)
        {
            run.Foreground = baseBrush;
            return run;
        }

        if (tone == NumberTextTone.Diff && side == NumberDiffSide.None)
        {
            run.Foreground = baseBrush;
            return run;
        }

        if (emphasize)
        {
            run.FontFamily = new FontFamily(StudioPalette.MonoFontFamilyName);
        }

        switch (tone)
        {
            case NumberTextTone.Diff when side == NumberDiffSide.Old:
                run.Foreground = StudioPalette.NumberChangedOldBrush();
                if (emphasize)
                {
                    run.FontWeight = new Windows.UI.Text.FontWeight { Weight = 600 };
                }

                break;
            case NumberTextTone.Diff when side == NumberDiffSide.New:
                run.Foreground = StudioPalette.NumberChangedBrush();
                if (emphasize)
                {
                    run.FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 };
                }

                break;
            case NumberTextTone.ReadOnly:
                run.Foreground = StudioPalette.NumberReadOnlyBrush();
                run.FontWeight = new Windows.UI.Text.FontWeight { Weight = 600 };
                break;
            case NumberTextTone.Plain:
                run.Foreground = baseBrush;
                break;
            case NumberTextTone.Error:
                run.Foreground = StudioPalette.DangerBrush();
                run.FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 };
                break;
            default:
                run.Foreground = StudioPalette.NumberAccentBrush();
                run.FontWeight = new Windows.UI.Text.FontWeight { Weight = 700 };
                break;
        }

        return run;
    }

    private static Brush BaseBrush(NumberTextTone tone, bool mutedBase) => tone switch
    {
        NumberTextTone.ReadOnly => StudioPalette.TertiaryBrush(),
        NumberTextTone.Error => StudioPalette.DangerBrush(),
        NumberTextTone.Diff when mutedBase => StudioPalette.SecondaryBrush(),
        NumberTextTone.Plain when mutedBase => StudioPalette.SecondaryBrush(),
        NumberTextTone.Json when mutedBase => StudioPalette.SecondaryBrush(),
        _ => StudioPalette.PrimaryBrush(),
    };
}
