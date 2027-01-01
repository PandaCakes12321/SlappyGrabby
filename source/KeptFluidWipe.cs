using System;
using System.Numerics;

namespace GrabbySlappy;

// (fork) The hand wipe's part for what's kept on a body: the blobs whose point is in the palm's reach, and the strands with a
// point there - a strand touched anywhere goes whole.
internal sealed partial class KeptFluid {
    /// <summary>What's kept on that owner's skin within the palm's reach taken off. Returns how many went.</summary>
    internal int WipeKeptOn(uint owner, Func<int, int[], (bool On, Vector3 At)> spot, Vector3 palm, float reach2) {
        if(owner == 0 || store.On(owner) is not { } group) return 0;
        var key = KeptGroup.On(owner);
        var wiped = 0;
        foreach(var b in group.Blobs.ToArray()) {
            if(!b.OnSkin || b.Vertex < 0) continue;
            var (on, at) = spot(b.Vertex, b.Around);
            if(!on || Vector3.DistanceSquared(at, palm) > reach2) continue;
            store.Take(key, b);
            wiped++;
        }
        foreach(var s in group.Strands.ToArray()) {
            var touched = false;
            foreach(var p in s.P) {
                if(p.State != 2 || p.Vertex < 0) continue;
                var (on, at) = spot(p.Vertex, p.Around);
                if(on && Vector3.DistanceSquared(at, palm) <= reach2) { touched = true; break; }
            }
            if(!touched) continue;
            store.Take(key, s);
            wiped++;
        }
        return wiped;
    }
}
