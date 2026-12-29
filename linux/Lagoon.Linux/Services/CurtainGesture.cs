namespace Lagoon.Services;

/// <summary>
/// The edge-curtain gesture, pure logic (unit-tested), at parity with Windows 3.0.1:
/// grab the island anywhere (buttons/sliders/fields are filtered by the caller) and
/// swipe it sideways with a natural fast motion — it tucks away behind the edge card
/// wherever the hand lets go. A failed flick springs back; a slow short drag is
/// ordinary repositioning and lands where it was let go. (Before 3.0.2 the island
/// had to be dragged to the very screen edge from the top-centre pill, so a normal
/// swipe only sprang back.) All distances in DIPs, velocities in DIPs per second,
/// <c>edge</c> is +1 for the right edge of the monitor, -1 for the left one.
/// </summary>
public static class CurtainGesture
{
    /// <summary>How far toward the edge a drag must travel before it counts as a curtain attempt.</summary>
    public const double AttemptDistance = 40;
    /// <summary>A deliberate push this far tucks even slowly and even mid-screen.</summary>
    public const double PushDistance = 170;
    /// <summary>A natural swipe: this much travel at this speed tucks, wherever it ends.</summary>
    public const double SwipeDistance = 56;
    public const double FlickVelocity = 520;
    /// <summary>Ending this close to the screen edge tucks with a shorter push.</summary>
    public const double EdgeReach = 28;
    public const double EdgePushDistance = 64;
    /// <summary>A failed flick (fast, but short) springs home; a slow short drag is
    /// ordinary repositioning and lands where it was let go.</summary>
    public const double SpringBackVelocity = 260;
    /// <summary>Horizontal must dominate vertical by this factor, or it is an ordinary drag.</summary>
    public const double Dominance = 1.2;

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
    /// Is this press a curtain grab? Anywhere on the island, pill or expanded: the
    /// pill expands on hover within ~100 ms, so by the time a hand presses, the
    /// island is usually already open. Buttons, sliders and text fields are
    /// filtered out by the caller, so dragging controls stays ordinary.
    /// Coordinates are inside the island body.
    /// </summary>
    public static bool IsGrabZone(bool expanded, double x, double y, double width, double height, int edge)
    {
        if (width <= 0 || height <= 0 || x < 0 || y < 0 || x > width || y > height) return false;
        return true;
    }

    /// <summary>
    /// Decide a finished drag. <paramref name="dx"/>/<paramref name="dy"/>: how far the cursor
    /// travelled from the press; <paramref name="velocityX"/>: cursor speed at release (DIP/s,
    /// signed); <paramref name="edgeGap"/>: distance from the island's curtain-side edge to the
    /// screen edge (negative once past it); <paramref name="edge"/>: +1 right, -1 left.
    /// </summary>
    public static Outcome Decide(double dx, double dy, double velocityX, double edgeGap, int edge)
    {
        double towards = dx * edge;               // travel towards the curtain edge
        double speed = velocityX * edge;          // speed towards the curtain edge
        if (towards < AttemptDistance) return Outcome.Move;              // a click or a nudge
        if (Math.Abs(dx) < Math.Abs(dy) * Dominance) return Outcome.Move; // mostly vertical: ordinary
        bool atEdge = edgeGap <= EdgeReach;
        if (towards >= PushDistance) return Outcome.Tuck;                       // deliberate long push
        if (towards >= SwipeDistance && speed >= FlickVelocity) return Outcome.Tuck; // natural swipe
        if (atEdge && towards >= EdgePushDistance) return Outcome.Tuck;         // pushed out through the edge
        if (speed >= SpringBackVelocity || atEdge) return Outcome.SpringBack;  // failed flick: springs home
        return Outcome.Move;   // slow and short: ordinary repositioning, lands where let go
    }

    /// <summary>
    /// The edge card being pulled back: let go after pulling it this far (DIP) away from
    /// its edge, or flick it that fast, and the island comes back; otherwise the card
    /// springs back to the edge. A plain click (no real travel) also brings it back —
    /// that is decided by the caller, which knows a click from a drag.
    /// </summary>
    public const double CardPullTravel = 48;
    public const double CardFlickVelocity = 700;

    public static bool CardPullCommits(double dx, double velocityX, int edge)
    {
        double away = -dx * edge;                 // travel away from the edge, into the screen
        double speed = -velocityX * edge;
        return away >= CardPullTravel || (away >= 20 && speed >= CardFlickVelocity);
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
