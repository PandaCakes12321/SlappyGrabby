using System;

namespace GrabbySlappy;

// (fork) How far ahead of its usual time an animation is, and how fast it goes, as Slappy's DPS speed and climax have it: the
// value Plappy4ALL reads over IPC ("GrabbySlappy.Anim.Ahead") so its own timing follows ours. Seconds ahead, less than nothing
// when behind; the rate 1 as usual. Kept only while a partner animation holds the actors - reset when it lets go.
internal sealed class AnimAhead {
    private double ahead, settledAt = -1;
    private float rate = 1f;

    /// <summary>(Each frame) the rate it goes at now, paced or not: at 1 when nothing paces it.</summary>
    internal void Tick(double now, float speed, bool paced) {
        if(!paced) { ahead = 0; rate = 1f; settledAt = now; return; }
        if(settledAt >= 0 && now > settledAt) ahead += (rate - 1.0) * (now - settledAt);
        settledAt = now;
        rate = float.IsFinite(speed) ? Math.Clamp(speed, 0f, 5f) : 1f;
    }

    internal (double Ahead, float Rate) At() => (ahead, rate);
}
