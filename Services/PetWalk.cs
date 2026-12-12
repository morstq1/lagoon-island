namespace Lagoon.Services;

/// <summary>What the weather is doing to the pet right now.</summary>
public enum PetWeather { None, Cold, Rain, Snow, Heat }

/// <summary>What the pet is up to on the folded pill.</summary>
public enum PetState { Rest, Walk, Dance, Shiver }

/// <summary>
/// The pet's stroll along the folded pill (pure state machine, unit-tested): it rests at home most of
/// the time, now and then walks to the other end of the pill and back, dances in place while music
/// plays and shivers in the frost. Position is a fraction of the walkable span (0 = home, 1 = far end),
/// so the machine does not care how wide the pill is today. Between strolls it costs nothing: the
/// caller only ticks it while the pill is on screen, and Rest asks for no redraws of its own.
/// </summary>
public sealed class PetWalk
{
    private readonly Random _rng;
    private double _restLeft;
    private double _walkLeft;
    private double _phase;

    public PetState State { get; private set; } = PetState.Rest;
    /// <summary>0 = home (left), 1 = the far end of the pill.</summary>
    public double Position { get; private set; }
    /// <summary>+1 walking right, -1 walking left (for flipping the drawing).</summary>
    public int Direction { get; private set; } = 1;
    /// <summary>Vertical bob in pixels, added by the caller to the pet's offset.</summary>
    public double Bob { get; private set; }

    /// <param name="rng">Injectable for tests; the island passes a real one.</param>
    /// <param name="firstRestSeconds">How soon the first stroll may start.</param>
    public PetWalk(Random? rng = null, double firstRestSeconds = 25)
    {
        _rng = rng ?? new Random();
        _restLeft = firstRestSeconds;
    }

    /// <summary>Back home at once (the island opened, hid, or the feature was switched off).</summary>
    public void Reset()
    {
        State = PetState.Rest;
        Position = 0;
        Direction = 1;
        Bob = 0;
        _restLeft = 20 + _rng.NextDouble() * 40;
    }

    /// <summary>
    /// One step. <paramref name="music"/> = music is playing (dance instead of strolling),
    /// <paramref name="beat"/> = loudness 0..1 for the dance bounce,
    /// <paramref name="weather"/> = frost makes it shiver at home instead of walking.
    /// </summary>
    public void Step(double dt, bool music, double beat, PetWeather weather)
    {
        if (dt <= 0) return;
        _phase += dt;

        if (music)
        {
            State = PetState.Dance;
            // bounce in place, a little side-to-side sway; drift slowly home while dancing
            Bob = -Math.Abs(Math.Sin(_phase * 7)) * (1.0 + Math.Clamp(beat, 0, 1) * 2.6);
            Position = Math.Max(0, Position - dt * 0.05);
            Direction = Math.Sin(_phase * 3.5) >= 0 ? 1 : -1;
            return;
        }

        if (weather is PetWeather.Cold or PetWeather.Snow)
        {
            State = PetState.Shiver;
            Bob = 0;
            Position = Math.Max(0, Position - dt * 0.25);   // hurry home, then tremble there
            Direction = Position > 0.01 ? -1 : 1;
            return;
        }

        Bob = 0;
        switch (State)
        {
            case PetState.Dance:
            case PetState.Shiver:
                State = PetState.Rest;
                _restLeft = 15 + _rng.NextDouble() * 35;
                break;
            case PetState.Rest:
                Position = Math.Max(0, Position - dt * 0.2);
                _restLeft -= dt;
                if (_restLeft <= 0)
                {
                    State = PetState.Walk;
                    Direction = 1;
                    _walkLeft = 6 + _rng.NextDouble() * 6;   // a stroll lasts a few seconds each way
                }
                break;
            case PetState.Walk:
                _walkLeft -= dt;
                Position += Direction * dt * 0.16;           // ~6 s to cross the pill
                Bob = -Math.Abs(Math.Sin(_phase * 9)) * 1.1; // little steps
                if (Position >= 1) { Position = 1; Direction = -1; }
                if (Position <= 0 && Direction < 0)
                {
                    Position = 0;
                    State = PetState.Rest;
                    Direction = 1;
                    Bob = 0;
                    _restLeft = 35 + _rng.NextDouble() * 70; // long quiet pauses: no CPU, no fuss
                }
                else if (_walkLeft <= 0 && Direction > 0)
                {
                    Direction = -1;                          // turned around early, head home
                }
                break;
        }
    }

    /// <summary>Shiver offset in pixels (only meaningful in the Shiver state).</summary>
    public double Tremble => State == PetState.Shiver ? Math.Sin(_phase * 42) * 0.7 : 0;

    /// <summary>Which weather the pet feels, from the forecast code and temperature (pure, tested).</summary>
    public static PetWeather WeatherOf(int code, double tempC)
    {
        if (code is (>= 51 and <= 67) or (>= 80 and <= 82) or (>= 95 and <= 99)) return PetWeather.Rain;
        if (code is (>= 71 and <= 77) or 85 or 86) return PetWeather.Snow;
        if (tempC <= -5) return PetWeather.Cold;
        if (tempC >= 30) return PetWeather.Heat;
        return PetWeather.None;
    }
}
