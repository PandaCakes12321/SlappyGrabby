using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

// (fork) Wiped off by hand (Grab settings: Wipe off with your hand): a grab on your own body - or a pair's on theirs, as it's posed
// on this screen - takes the cum off wherever the palm passes: what's kept and what's still settling. A strand touched
// anywhere goes whole. An eye it covered opens again. Each screen does it for the hands it sees - nothing sent.
// Also the test splat (DPS > Cum): a little put straight onto your own skin, kept like any that landed there.
public sealed partial class Plugin {
    private const float WipeReach = 0.07f;   // (m round the palm's middle - a palm's width, at the body's size)
    private int wipedLogged;
    private const float SplatSpread = 0.05f; // (m at rest round the spot picked)
    private const double SplatWaits = 3;     // (s: your skin not read yet - asked for, and waited for this long)
    private volatile bool splatAsked;
    private double splatAskedAt;
    private readonly Random splatRandom = new();

    /// <summary>(Each frame) every hand holding its owner's body wipes where its palm is - yours and your pairs'.</summary>
    private void WipeByHands() {
        if(!config.CumWipeByHand || !config.CumOn) return;
        if(Objects.LocalPlayer is not { } me) return;
        WipeWith(me.Address, holds.ActingNow.Hands);
        foreach(var remote in pairs.All)
            if(remote.Owner != 0) WipeWith(remote.Owner, remote.Hands);
    }

    private void WipeWith(nint owner, HandSlots set) {
        foreach(var hold in set) {
            if(hold is not { Releasing: false, Away: false, Leash: false, Slap: false } || hold.Actor != owner) continue;
            var palm = hold.Arm.IntendedPalm;
            if(palm == Vector3.Zero || !float.IsFinite(palm.X + palm.Y + palm.Z)) continue;
            WipeAt(owner, palm);
        }
    }

    /// <summary>The cum on a body within a palm's reach of this spot (world) taken off.</summary>
    private void WipeAt(nint body, Vector3 palm) {
        var size = Root(body, out _, out _, out var scale) ? Math.Clamp(scale.Y, 0.3f, 3f) : 1f;
        var reach = WipeReach * size;
        var reach2 = reach * reach;
        Func<int, int[], (bool On, Vector3 At)> spot = (vertex, around) =>
            shotHits.SkinSpotNow(body, vertex, around, out var at, out _, out _) ? (true, at) : (false, default);
        var wiped = keptFluid.WipeKeptOn(keptOwners.KeptOwnerOf(body), spot, palm, reach2);
        wiped += shots.WipeSettling(body, palm, reach2, spot);
        if(cumEyes.WipeEye(body, palm, reach2)) wiped++;
        if(wiped > 0 && LoggingOn && wipedLogged++ % 20 == 0) Log.Warning($"[wipe] {wiped} wiped off by hand ({(body == (Objects.LocalPlayer?.Address ?? 0) ? "you" : "a pair")})");
    }

    /// <summary>(DPS > Cum) a test splat asked for: your skin asked to be read, the next frames put it on.</summary>
    internal void TestSplat() {
        if(Objects.LocalPlayer is not { } me || !config.CumOn) return;
        RequestSkin(me.Address);
        splatAskedAt = clock.Elapsed.TotalSeconds;
        splatAsked = true;
    }

    /// <summary>(Each frame) the test splat put on, once your skin's read.</summary>
    private void ApplyTestSplat() {
        if(!splatAsked || Objects.LocalPlayer is not { } self) return;
        var now = clock.Elapsed.TotalSeconds;
        var me = self.Address;
        var cloud = SkinLibrary.Skin(me);
        if(cloud == null || !cloud.Done || cloud.Vertices.Count == 0) {
            if(now - splatAskedAt > SplatWaits) { splatAsked = false; if(LoggingOn) Log.Warning("[splat] your skin wasn't read in time - nothing put on"); }
            return;
        }
        splatAsked = false;
        // (the spot: a point of your own skin it sticks to, at random)
        var choices = new List<int>();
        for(var i = 0; i < cloud.Vertices.Count; i++) {
            var v = cloud.Vertices[i];
            if(v.OwnSkin && KeptAnchors.CumSticksTo(cloud, v) && v.RestNormal != Vector3.Zero) choices.Add(i);
        }
        if(choices.Count == 0) { if(LoggingOn) Log.Warning("[splat] no skin of yours to put it on"); return; }
        var centre = cloud.Vertices[choices[splatRandom.Next(choices.Count)]];
        // (round it: the points of skin within a few centimetres, facing about the same way)
        var near = new List<int>();
        foreach(var i in cloud.RestGrid != null ? SkinLibrary.RestNear(cloud, centre.Rest) : choices) {
            var v = cloud.Vertices[i];
            if(!v.OwnSkin || !KeptAnchors.CumSticksTo(cloud, v) || Vector3.Distance(v.Rest, centre.Rest) > SplatSpread) continue;
            if(Vector3.Dot(SafeNormal(v.RestNormal, centre.RestNormal), SafeNormal(centre.RestNormal, Vector3.UnitY)) < 0.4f) continue;
            near.Add(i);
        }
        if(near.Count == 0) near.Add(centre.Index);
        var thick = Math.Clamp(config.CumThickness, 0.4f, 2.5f);
        var count = 5 + splatRandom.Next(5);
        var put = 0;
        // (all lying about the same way - a splash goes one way - each a little off it)
        var normal = SafeNormal(centre.RestNormal, Vector3.UnitY);
        var side = SafeNormal(Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX), Vector3.UnitX);
        var angle = (float)(splatRandom.NextDouble() * Math.PI * 2);
        for(var n = 0; n < count; n++) {
            var vertex = near[splatRandom.Next(near.Count)];
            var a = angle + (float)(splatRandom.NextDouble() - 0.5) * 0.8f;
            var lay = Vector3.Transform(side, Quaternion.CreateFromAxisAngle(normal, a));
            var around = KeptAnchors.SkinAround(cloud, vertex);
            var at = shotHits.SkinSpotNow(me, vertex, around, out var spot, out _, out _) ? spot : Vector3.Zero;
            var piece = new ShotPiece {
                Stage = 4, From = me, OnActor = me, OnVertex = vertex, OnRead = cloud.Read, OnAround = around,
                OnAnchor = KeptAnchors.KeptAnchorOf(cloud, vertex), OnLay = lay, At = at,
                Size = (n == 0 ? 1.3f : 0.6f + 0.6f * (float)splatRandom.NextDouble()) * thick,
                Streak = 1.1f + 0.6f * (float)splatRandom.NextDouble(),
            };
            if(!keptFluid.KeepSkinBlob(piece)) continue;
            put++;
            if(at != Vector3.Zero) cumEyes.CumEyeHit(me, at, false);   // (the test splat: the face as drawn, not measured)
        }
        if(LoggingOn) Log.Warning($"[splat] {put} put on your skin ({centre.PartBone})");
    }

    private static Vector3 SafeNormal(Vector3 v, Vector3 fallback) => v.LengthSquared() > 1e-8f ? Vector3.Normalize(v) : fallback;
}
