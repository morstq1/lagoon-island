namespace Lagoon.Services;

/// <summary>
/// The six desktop-widget sizes, in grid cells (see <see cref="GridLayout"/>): S 2×2, M 4×2, T 2×4 (tall),
/// L 4×4, W 6×2 (wide), X 6×4. The letter is what the settings keep per widget ("WidgetSizeOf"); S, M and L
/// are the sizes that existed before, so old settings keep meaning the same card. Pure, unit-tested.
/// </summary>
public static class WidgetSizes
{
    /// <summary>Every size letter, in the order they are offered.</summary>
    public const string All = "SMTLWX";

    public static bool IsKnown(char letter) => All.Contains(letter);

    /// <summary>
    /// The next size in the cycle (Alt+click / a click in edit mode, 3.1.0): the next
    /// letter of <paramref name="sizes"/> after <paramref name="current"/>, wrapping
    /// around; the first size when the current one is not offered any more.
    /// </summary>
    public static char Next(string sizes, char current)
    {
        if (sizes.Length == 0) return 'M';
        int i = sizes.IndexOf(current);
        return sizes[(i + 1) % sizes.Length];
    }

    /// <summary>How many grid cells a size spans (an unknown letter is the medium 4×2).</summary>
    public static (int Cols, int Rows) Cells(char letter) => letter switch
    {
        'S' => (2, 2),
        'T' => (2, 4),
        'L' => (4, 4),
        'W' => (6, 2),
        'X' => (6, 4),
        _ => (4, 2),   // 'M'
    };

    /// <summary>The letter of a span in cells ('M' for anything that is not one of the six).</summary>
    public static char Letter(int cols, int rows) => (cols, rows) switch
    {
        (2, 2) => 'S',
        (2, 4) => 'T',
        (4, 4) => 'L',
        (6, 2) => 'W',
        (6, 4) => 'X',
        _ => 'M',
    };

    /// <summary>
    /// The content layout a size is built with, as a letter: narrow cards (S, T) get the small layout,
    /// wide-short ones (M, W) the medium, tall-wide ones (L, X) the large. The builders only ever see
    /// these three, so a new span stretches a layout that already fits its width instead of breaking it.
    /// </summary>
    public static char TierLetter(char letter) => letter switch
    {
        'S' or 'T' => 'S',
        'L' or 'X' => 'L',
        _ => 'M',
    };
}
