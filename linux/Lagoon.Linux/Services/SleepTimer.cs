namespace Lagoon.Services;

/// <summary>
/// The sleep timer in the Music tab: one button cycles the choices, and when the time is up the island
/// pauses the music and folds back into the pill. Pure choices here; the island owns the clock.
/// </summary>
public static class SleepTimer
{
    /// <summary>Minutes the button cycles through; 0 = off.</summary>
    public static readonly int[] Choices = [0, 15, 30, 45, 60, 90];

    /// <summary>The next choice after this one (wraps back to off).</summary>
    public static int Next(int minutes)
    {
        int at = Array.IndexOf(Choices, minutes);
        return Choices[(at + 1) % Choices.Length];
    }

    /// <summary>Time left, rounded up to whole minutes for the button's tooltip.</summary>
    public static int MinutesLeft(DateTime until, DateTime now) =>
        Math.Max(0, (int)Math.Ceiling((until - now).TotalMinutes));
}
