namespace Lagoon.Services;

/// <summary>
/// The edge-curtain gesture, pure logic (unit-tested): drag the island sideways;
/// let go past the screen edge — or flick it hard towards the edge — and it tucks
/// away behind the edge card. A weak drag springs back to where it started.
/// All coordinates are DIPs in screen space; <c>edge</c> is +1 for the right edge
/// of the monitor, -1 for the left one.
/// </summary>
public static class CurtainGesture
{
    /// <summary>How far (DIP) a sideways drag must travel before it counts as a curtain gesture at all.</summary>
    public const double MinTravel = 90;
    /// <summary>Flick speed (DIP/s towards the edge) that tucks the island away even before the edge.</summary>
    public const double FlickVelocity = 900;
    /// <summary>How close to the monitor edge (DIP) the cursor must be let go for a plain drag to tuck away.</summary>
    public const double EdgeReach = 6;
    /// <summary>Sideways must dominate the drag by this factor, or it is an ordinary move.</summary>
    public const double Dominance = 1.6;

    public enum Outcome
    {
        /// <summary>Not a curtain gesture: the island just lands where it was dragged.</summary>
        Move,
        /// <summary>A curtain gesture, but too weak: spring back to the starting place.</summary>
        SpringBack,
        /// <summary>Tuck away behind the edge card.</summary>
        Tuck,
    }

    /// <summary>
    /// Decide a finished drag. <paramref name="dx"/>/<paramref name="dy"/>: how far the cursor
    /// travelled from the press; <paramref name="velocityX"/>: cursor speed at release (DIP/s,
    /// signed); <paramref name="cursorX"/>: where the cursor was let go; <paramref name="edgeX"/>:
    /// the monitor edge the curtain lives on (its X for the right edge, its X for the left edge —
    /// the caller passes the matching one); <paramref name="edge"/>: +1 right, -1 left.
    /// </summary>
    public static Outcome Decide(double dx, double dy, double velocityX, double cursorX, double edgeX, int edge)
    {
        double towards = dx * edge;               // travel towards the curtain edge
        double speed = velocityX * edge;          // speed towards the curtain edge
        if (towards < MinTravel || Math.Abs(dx) < Math.Abs(dy) * Dominance)
            return Outcome.Move;
        bool atEdge = edge > 0 ? cursorX >= edgeX - EdgeReach : cursorX <= edgeX + EdgeReach;
        if (atEdge || speed >= FlickVelocity)
            return Outcome.Tuck;
        return Outcome.SpringBack;
    }

    /// <summary>
    /// The edge card being pulled back: let go after pulling it this far (DIP) away from
    /// its edge, or flick it that fast, and the island comes back; otherwise the card
    /// springs back to the edge. A plain click (no real travel) also brings it back —
    /// that is decided by the caller, which knows a click from a drag.
    /// </summary>
    public const double CardPullTravel = 56;
    public const double CardFlickVelocity = 650;

    public static bool CardPullCommits(double dx, double velocityX, int edge)
    {
        double away = -dx * edge;                 // travel away from the edge, into the screen
        double speed = -velocityX * edge;
        return away >= CardPullTravel || (away >= 18 && speed >= CardFlickVelocity);
    }

    /// <summary>Where the edge card sits on a monitor: flush with the edge, vertically centred
    /// on the island's usual height band (a third down), all in DIPs.</summary>
    public static (double X, double Y) CardPlace(double monitorX, double monitorY, double monitorW, double monitorH,
        double cardW, double cardH, int edge)
    {
        double x = edge > 0 ? monitorX + monitorW - cardW : monitorX;
        double y = monitorY + Math.Clamp(monitorH / 3 - cardH / 2, 8, Math.Max(8, monitorH - cardH - 8));
        return (x, y);
    }
}
