namespace Tuinet.Widgets;

/// <summary>Lines drawn across a <see cref="Block"/>, with the tees that join them to its borders.</summary>
internal static class BorderLines
{
    /// <summary>
    /// A line across a block of <paramref name="type"/>: a horizontal one (a menu separator) with its left and right
    /// tees, or a vertical one (a split divider) with its top and bottom tees. The line itself is always thin.
    /// </summary>
    public static (char Line, char Start, char End) Across(BorderType type, bool vertical) => (type, vertical) switch
    {
        (BorderType.Double, false) => ('─', '╟', '╢'),
        (BorderType.Thick, false) => ('─', '┠', '┨'),
        (BorderType.Dashed, false) => ('┄', '├', '┤'),
        (_, false) => ('─', '├', '┤'),
        (BorderType.Double, true) => ('│', '╤', '╧'),
        (BorderType.Thick, true) => ('│', '┯', '┷'),
        (BorderType.Dashed, true) => ('┆', '┬', '┴'),
        (_, true) => ('│', '┬', '┴'),
    };
}
