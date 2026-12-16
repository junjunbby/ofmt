namespace OnyxStudio.Core.Text;

public enum NumberDiffSide
{
    None,
    Old,
    New,
}

public sealed record NumberDiffRun(string Text, bool IsNumber, NumberDiffSide Side);

/// <summary>
/// Splits a diff line ("Label: old → new" or "raw old → new") into runs so old numbers can be
/// marked as removed and new numbers as changed. Label numbers before the colon stay plain text.
/// Joining all runs always returns the original line.
/// </summary>
public static class NumberDiff
{
    public static IReadOnlyList<NumberDiffRun> Split(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var arrow = text.IndexOf('→');
        var arrowEnd = arrow >= 0 ? arrow + 1 : text.Length;
        var colon = arrow >= 0 ? text[..arrow].LastIndexOf(':') : -1;
        var runs = new List<NumberDiffRun>();
        var position = 0;
        foreach (var run in NumberHighlighter.Split(text))
        {
            var start = position;
            position += run.Text.Length;
            var side = NumberDiffSide.None;
            if (run.IsNumber && arrow >= 0)
            {
                if (start >= arrowEnd)
                {
                    side = NumberDiffSide.New;
                }
                else if (start < arrow && (colon < 0 || start > colon))
                {
                    side = NumberDiffSide.Old;
                }
            }

            runs.Add(new NumberDiffRun(run.Text, run.IsNumber, side));
        }

        return runs;
    }
}
