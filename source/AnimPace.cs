using System;

namespace GrabbySlappy;

/// <summary>How far ahead of its usual time an animation is that another plugin plays (Anim.Hold), by the DPS speed and the climax sequence: seconds,
/// less than nothing when slower. At 100% it doesn't change. That plugin adds it to its own time. No game in here (tests/AnimPace).</summary>
internal sealed class AnimPace {
    private double ahead, settledAt;
    private float rate = 1f;

    private void Settle(double now) {
        if(now > settledAt) ahead += (rate - 1.0) * (now - settledAt);
        settledAt = now;
    }

    /// <summary>Goes at that speed from now on (1: as usual).</summary>
    internal void Set(float speed, double now) {
        Settle(now);
        rate = float.IsFinite(speed) ? Math.Clamp(speed, 0f, 5f) : 1f;
    }

    /// <summary>Held where it is, but for this much (seconds, back too): said every frame while it's held.</summary>
    internal void Hold(double moved, double now) {
        Set(0f, now);
        if(double.IsFinite(moved)) ahead += moved;
    }

    internal (double Ahead, float Rate) At(double now) { Settle(now); return (ahead, rate); }
}
