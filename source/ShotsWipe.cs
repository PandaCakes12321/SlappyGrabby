using System;
using System.Numerics;

namespace GrabbySlappy;

// (fork) The hand wipe's part for what's still settling on a body: shots on its skin, and strands on it.
internal sealed partial class Shots {
    /// <summary>What's settling on that body within the palm's reach taken off. Returns how many went.</summary>
    internal int WipeSettling(nint body, Vector3 palm, float reach2, Func<int, int[], (bool On, Vector3 At)> spot) {
        var wiped = 0;
        foreach(var p in shotPieces) {
            if(p.OnActor != body || p.Stage is not (4 or 5)) continue;
            var at = p.OnVertex >= 0 && spot(p.OnVertex, p.OnAround) is { On: true } here ? here.At : p.At;
            if(Vector3.DistanceSquared(at, palm) > reach2) continue;
            p.Stage = 0; p.OnActor = 0; p.OnVertex = -1; p.OnAround = Array.Empty<int>(); p.OnOwn = null;
            wiped++;
        }
        foreach(var s in cumStrands) {
            if(!s.On) continue;
            foreach(var q in s.P)
                if(q.State == 2 && q.Actor == body && Vector3.DistanceSquared(q.At, palm) <= reach2) { s.On = false; wiped++; break; }
        }
        return wiped;
    }
}
