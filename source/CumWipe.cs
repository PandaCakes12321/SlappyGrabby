using System;
using System.Numerics;

namespace GrabbySlappy;

// Wiped off by hand (Cum settings: Wipe off with your hand): a grab on your own body - or a pair's on theirs, as it's posed
// on this screen - takes the cum off wherever the palm passes: what's kept and what's still settling. A strand touched
// anywhere goes whole. An eye it covered opens again. Each screen does it for the hands it sees - nothing sent.
public sealed partial class Plugin {
    private const float WipeReach = 0.07f;   // (m round the palm's middle - a palm's width, at the body's size)
    private int wipedLogged;

    /// <summary>(The bone update, with the kept cum) every hand holding its owner's own body wipes where its palm is.</summary>
    private void WipeByHands(nint me) {
        if(!config.CumWipeByHand) return;
        WipeWith(me, hands);
        try {
            foreach(var remote in remotes.Values)
                if(remote.Owner != 0) WipeWith(remote.Owner, remote.Hands);
        } catch(InvalidOperationException) { }   // (the pairs changed while looked through: next frame)
    }

    private void WipeWith(nint owner, HandHold?[] set) {
        foreach(var hold in set) {
            if(hold is not { Releasing: false, Away: false, Leash: false, Slap: false } || hold.Actor != owner) continue;
            if(hold.TargetFrame < 0 || renderFrame - hold.TargetFrame > 2) continue;   // (not posed just now: where it was isn't where it is)
            var palm = hold.IntendedPalm;
            if(palm == Vector3.Zero || !float.IsFinite(palm.X + palm.Y + palm.Z)) continue;
            WipeAt(owner, palm);
        }
    }

    /// <summary>The cum on a body within a palm's reach of this spot (world) taken off.</summary>
    private void WipeAt(nint body, Vector3 palm) {
        var size = Root(body, out _, out _, out var scale) ? Math.Clamp(scale.Y, 0.3f, 3f) : 1f;
        var reach = WipeReach * size;
        var reach2 = reach * reach;
        var wiped = 0;
        // kept: blobs on that skin, and strands with a point on it near
        var key = $"b{KeptOwnerOf(body)}";
        if(keptGroups.TryGetValue(key, out var group)) {
            for(var i = group.Blobs.Count - 1; i >= 0; i--) {
                var b = group.Blobs[i];
                if(!b.OnSkin || b.Vertex < 0 || !SkinSpotNow(body, b.Vertex, b.Around, out var at, out _, out _)) continue;
                if(Vector3.DistanceSquared(at, palm) > reach2) continue;
                group.Blobs.RemoveAt(i);
                keptOrder.RemoveAll(e => ReferenceEquals(e.Item, b));
                wiped++;
            }
            for(var i = group.Strands.Count - 1; i >= 0; i--) {
                var s = group.Strands[i];
                var touched = false;
                foreach(var p in s.P) {
                    if(p.State != 2 || p.Vertex < 0 || !SkinSpotNow(body, p.Vertex, p.Around, out var at, out _, out _)) continue;
                    if(Vector3.DistanceSquared(at, palm) <= reach2) { touched = true; break; }
                }
                if(!touched) continue;
                group.Strands.RemoveAt(i);
                keptOrder.RemoveAll(e => ReferenceEquals(e.Item, s));
                wiped++;
            }
            if(group.Blobs.Count == 0 && group.Strands.Count == 0) keptGroups.Remove(key);
        }
        // still settling on that skin
        foreach(var p in shotPieces) {
            if(p.OnActor != body || p.Stage is not (4 or 5 or 6)) continue;
            var at = p.OnVertex >= 0 && SkinSpotNow(body, p.OnVertex, p.OnAround, out var spot, out _, out _) ? spot : p.At;
            if(Vector3.DistanceSquared(at, palm) > reach2) continue;
            p.Stage = 0; p.OnActor = 0; p.OnVertex = -1; p.Next = -1;
            wiped++;
        }
        foreach(var s in cumStrands) {
            if(!s.On) continue;
            foreach(var q in s.P)
                if(q.State == 2 && q.Actor == body && Vector3.DistanceSquared(q.At, palm) <= reach2) { s.On = false; wiped++; break; }
        }
        // an eye it covered: open again
        if(eyeCovers.TryGetValue(body, out var cover) && Root(body, out var rootAt, out var rootTurn, out var rootSize))
            for(var side = 0; side < 2; side++)
                if(cover.Want[side] > 0f && EyeAt(body, side, rootAt, rootTurn, rootSize, false, out var eye) && Vector3.DistanceSquared(eye, palm) <= reach2 * 1.5f) {
                    cover.Want[side] = 0f;
                    wiped++;
                }
        if(wiped > 0 && LoggingOn && wipedLogged++ % 20 == 0) Log.Warning($"[wipe] {wiped} wiped off by hand ({(body == (SelfActor()?.Address ?? 0) ? "you" : "a pair")})");
    }
}
