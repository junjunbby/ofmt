using System.Text.RegularExpressions;

namespace OnyxStudio.Core.Text;

/// <summary>One segment of text, marked when it is a standalone number token.</summary>
public sealed record NumberRun(string Text, bool IsNumber);

/// <summary>
/// Central number detection for every surface that shows values (property grid, diff, JSON,
/// item card, dialogs). Numbers inside identifiers, hashes, dates and paths are not matched:
/// a token must stand between non-word boundaries and must not touch letters or underscores.
/// </summary>
public static class NumberHighlighter
{
    private static readonly Regex NumberPattern = new(
        @"(?<![\p{L}\p{N}_.])[+-]?(?:(?:\d{1,3}(?:,\d{3})+)|\d+)(?:[.,]\d+)?(?:[eE][+-]?\d+)?%?(?![\p{L}\p{N}_])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool ContainsNumber(string? text) => !string.IsNullOrEmpty(text) && NumberPattern.IsMatch(text);

    public static IReadOnlyList<string> ExtractNumbers(string? text) =>
        string.IsNullOrEmpty(text) ? [] : NumberPattern.Matches(text).Select(match => match.Value).ToList();

    /// <summary>Splits text into alternating plain and numeric runs; joining all runs returns the input.</summary>
    public static IReadOnlyList<NumberRun> Split(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var runs = new List<NumberRun>();
        var position = 0;
        foreach (Match match in NumberPattern.Matches(text))
        {
            if (match.Index > position)
            {
                runs.Add(new NumberRun(text[position..match.Index], false));
            }

            runs.Add(new NumberRun(match.Value, true));
            position = match.Index + match.Length;
        }

        if (position < text.Length)
        {
            runs.Add(new NumberRun(text[position..], false));
        }

        return runs;
    }
}
