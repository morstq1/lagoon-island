namespace Lagoon.Services;

/// <summary>
/// The curtain gesture, pure maths (no WPF): grab the pill — or the open island by its
/// header or side edge — and swipe it out through the chosen side edge of the screen.
/// The island leaves; a translucent glass card stays at that edge. A short or slow
/// throw springs back to where the grab started; an ordinary drag (grabbed by the
/// body, or mostly vertical) is never a curtain throw and keeps its old meaning.
/// All distances in DIPs, velocities in DIPs per second, +x to the right.
/// </summary>
public static class CurtainGesture
{
    public enum Release { None, SpringBack, Hide }
    public enum CardRelease { None, SpringBack, Return }

    /// <summary>How far toward the edge a grab-zone drag must travel before it counts as a curtain attempt.</summary>
    public const double AttemptDistance = 40;
    /// <summary>A deliberate push this far hides even slowly and even mid-screen: nobody
    /// repositions the island by dragging it this far sideways in one throw.</summary>
    public const double PushDistance = 170;
    /// <summary>A natural swipe: this much travel at this speed hides, wherever it ends.
    /// 3.0.0 also demanded reaching the screen edge itself — from the top-centre pill
    /// that meant dragging ~half the screen, so a normal swipe only sprang back.</summary>
    public const double SwipeDistance = 56;
    public const double FlickVelocity = 520;
    /// <summary>Ending this close to the screen edge hides with a shorter push.</summary>
    public const double EdgeReach = 28;
    public const double EdgePushDistance = 64;
    /// <summary>A failed flick (fast, but short) springs home; a slow short drag is
    /// ordinary repositioning and lands where it was let go.</summary>
    public const double SpringBackVelocity = 260;
    /// <summary>Horizontal must dominate vertical by this factor, or it is an ordinary drag.</summary>
    public const double HorizontalDominance = 1.2;
    /// <summary>Pulling the card this far inward (or flicking it) brings the island back.</summary>
    public const double ReturnDistance = 48;
    public const double ReturnFlickVelocity = 700;
    public const double ReturnFlickDistance = 20;

    /// <summary>+1 for the right edge, -1 for the left. Anything but "left" is right (the default).</summary>
    public static int EdgeSign(string? edge) => edge == "left" ? -1 : 1;

    /// <summary>
    /// Is this press a curtain grab? Anywhere on the island. The pill expands on
    /// hover within ~100 ms, so by the time a hand presses, the island is usually
    /// already open — restricting the open island to its header/edge strip (3.0.0)
    /// meant most natural grabs landed outside the zone and the swipe did nothing.
    /// Buttons, sliders and text fields are filtered out by the caller, so dragging
    /// controls stays ordinary. Coordinates are inside the island body.
    /// </summary>
    public static bool IsGrabZone(bool expanded, double x, double y, double width, double height, string? edge)
    {
        if (width <= 0 || height <= 0 || x < 0 || y < 0 || x > width || y > height) return false;
        return true;
    }

    /// <summary>
    /// Decide a release. <paramref name="dx"/>/<paramref name="dy"/>: cursor travel from
    /// the grab; <paramref name="vx"/>: cursor velocity at release;
    /// <paramref name="edgeGap"/>: distance from the island's curtain-side edge to the
    /// screen edge (negative once past it). Hide only when the swipe really reaches
    /// out through the edge with enough travel or speed; an attempt that falls short
    /// springs back; anything else is not ours.
    /// </summary>
    public static Release DecideRelease(bool grabZone, string? edge, double dx, double dy, double vx, double edgeGap)
    {
        if (!grabZone) return Release.None;
        int sign = EdgeSign(edge);
        double toward = dx * sign, speed = vx * sign;
        if (toward < AttemptDistance) return Release.None;              // a click or a nudge
        if (Math.Abs(dx) < Math.Abs(dy) * HorizontalDominance) return Release.None; // mostly vertical: ordinary
        bool atEdge = edgeGap <= EdgeReach;
        if (toward >= PushDistance) return Release.Hide;                       // deliberate long push
        if (toward >= SwipeDistance && speed >= FlickVelocity) return Release.Hide; // natural swipe
        if (atEdge && toward >= EdgePushDistance) return Release.Hide;         // pushed out through the edge
        if (speed >= SpringBackVelocity || atEdge) return Release.SpringBack;  // failed flick: springs home
        return Release.None;   // slow and short: ordinary repositioning, lands where let go
    }

    /// <summary>
    /// Decide letting go of the card. <paramref name="dx"/> is the card's travel from
    /// its rest place; a plain click (barely moved) also brings the island back.
    /// </summary>
    public static CardRelease DecideCardRelease(string? edge, double dx, double dy, double vx, bool clicked)
    {
        if (clicked && Math.Abs(dx) < 6 && Math.Abs(dy) < 6) return CardRelease.Return;
        double inward = -dx * EdgeSign(edge), speed = -vx * EdgeSign(edge);
        if (Math.Abs(dx) < Math.Abs(dy) * HorizontalDominance) return CardRelease.SpringBack;
        if (inward >= ReturnDistance) return CardRelease.Return;
        if (inward >= ReturnFlickDistance && speed >= ReturnFlickVelocity) return CardRelease.Return;
        return CardRelease.SpringBack;
    }

    /// <summary>One semi-implicit spring step toward <paramref name="target"/> (the spring-back motion, testable).</summary>
    public static (double Value, double Velocity) SpringStep(
        double value, double velocity, double target, double dtSeconds,
        double stiffness = 320, double damping = 30)
    {
        if (dtSeconds <= 0) return (value, velocity);
        double dt = Math.Min(dtSeconds, 1.0 / 30);   // a hitched frame must not explode the spring
        double accel = (target - value) * stiffness - velocity * damping;
        velocity += accel * dt;
        value += velocity * dt;
        if (Math.Abs(target - value) < 0.05 && Math.Abs(velocity) < 2) return (target, 0);
        return (value, velocity);
    }

    /// <summary>
    /// How far the card visually follows the hand: 1:1 inward, rubber-band resistance
    /// outward past its edge (it hugs the screen edge and will not leave it).
    /// </summary>
    public static double CardShift(string? edge, double dx)
    {
        double outward = dx * EdgeSign(edge);
        if (outward <= 0) return dx;
        double resisted = 14 * (1 - Math.Exp(-outward / 14));
        return resisted * EdgeSign(edge);
    }

    /// <summary>Card geometry from the settings percents: width/height in DIPs and opacity 0..1, clamped.</summary>
    public static (double Width, double Height, double Opacity) CardGeometry(int sizePercent, int opacityPercent)
    {
        double k = Math.Clamp(sizePercent, 70, 140) / 100.0;
        return (56 * k, 124 * k, Math.Clamp(opacityPercent, 25, 100) / 100.0);
    }

    /// <summary>
    /// Where the card rests on its monitor (DIPs): hugging the chosen edge with a small
    /// inset, vertically centred on <paramref name="centerY"/> and kept inside the work area.
    /// </summary>
    public static (double Left, double Top) CardPlace(
        string? edge, double boundsLeft, double boundsRight, double workTop, double workBottom,
        double centerY, double cardWidth, double cardHeight)
    {
        const double inset = 6;
        double left = EdgeSign(edge) > 0 ? boundsRight - inset - cardWidth : boundsLeft + inset;
        double top = Math.Clamp(centerY - cardHeight / 2, workTop + inset,
            Math.Max(workTop + inset, workBottom - inset - cardHeight));
        return (left, top);
    }
}
