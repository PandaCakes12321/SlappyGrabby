using System;
using System.Collections.Generic;
using System.Numerics;

namespace GrabbySlappy;

// Test splat (Cum settings): a little of it put straight onto your own skin, somewhere at random - a small cluster of
// blobs, kept like any that landed there (it stays, it's wiped off by hand, Clean up takes it). Your screen only.
public sealed partial class Plugin {
    private const float SplatSpread = 0.05f;   // (m at rest round the spot picked)
    private const double SplatWaits = 3;       // (s: your skin not read yet - it's asked for, and waited for this long)
    private volatile bool splatAsked;
    private double splatAskedAt;
    private readonly Random splatRandom = new();

    /// <summary>(UI) a test splat asked for: your skin asked to be read, the bone update puts it on.</summary>
    internal void TestSplat() {
        if(SelfActor() is not { } self || !CumOn) return;
        RequestSkin(self.Address);
        splatAskedAt = clock.Elapsed.TotalSeconds;
        splatAsked = true;
    }

    /// <summary>(The bone update, with the kept cum) the test splat put on, once your skin's read.</summary>
    private void ApplyTestSplat(nint me, double now) {
        if(!splatAsked) return;
        if(!skins.TryGetValue(me, out var cloud) || !cloud.Done || cloud.Vertices.Count == 0) {
            if(now - splatAskedAt > SplatWaits) { splatAsked = false; if(LoggingOn) Log.Warning("[splat] your skin wasn't read in time - nothing put on"); }
            return;
        }
        splatAsked = false;
        // (the spot: a point of your own skin it sticks to, at random)
        var choices = new List<int>();
        for(var i = 0; i < cloud.Vertices.Count; i++) {
            var v = cloud.Vertices[i];
            if(v.OwnSkin && CumSticksTo(cloud, v) && v.RestNormal != Vector3.Zero) choices.Add(i);
        }
        if(choices.Count == 0) { if(LoggingOn) Log.Warning("[splat] no skin of yours to put it on"); return; }
        var centre = cloud.Vertices[choices[splatRandom.Next(choices.Count)]];
        // (round it: the points of skin within a few centimetres, facing about the same way)
        var near = new List<int>();
        foreach(var i in cloud.RestGrid != null ? RestNear(cloud, centre.Rest) : choices) {
            var v = cloud.Vertices[i];
            if(!v.OwnSkin || !CumSticksTo(cloud, v) || Vector3.Distance(v.Rest, centre.Rest) > SplatSpread) continue;
            if(Vector3.Dot(SafeNormal(v.RestNormal, centre.RestNormal), SafeNormal(centre.RestNormal, Vector3.UnitY)) < 0.4f) continue;
            near.Add(i);
        }
        if(near.Count == 0) near.Add(centre.Index);
        var thick = Math.Clamp(CumStyleOf(me).Thickness, 0.4f, 2.5f);
        var count = 5 + splatRandom.Next(5);
        var put = 0;
        // (all lying about the same way - a splash goes one way - each a little off it)
        var normal = SafeNormal(centre.RestNormal, Vector3.UnitY);
        var side = SafeNormal(Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX), Vector3.UnitX);
        var angle = (float)(splatRandom.NextDouble() * Math.PI * 2);
        for(var n = 0; n < count; n++) {
            var vertex = near[splatRandom.Next(near.Count)];
            var v = cloud.Vertices[vertex];
            var a = angle + (float)(splatRandom.NextDouble() - 0.5) * 0.8f;
            var lay = Vector3.Transform(side, Quaternion.CreateFromAxisAngle(normal, a));
            var around = SkinAround(cloud, vertex);
            var at = SkinSpotNow(me, vertex, around, out var spot, out _, out _) ? spot : Vector3.Zero;
            var piece = new ShotPiece {
                Stage = 4, From = me, OnActor = me, OnVertex = vertex, OnRead = cloud.Read, OnAround = around,
                OnAnchor = KeptAnchorOf(cloud, vertex), OnLay = lay, At = at,
                Size = (n == 0 ? 1.3f : 0.6f + 0.6f * (float)splatRandom.NextDouble()) * thick,
                Streak = 1.1f + 0.6f * (float)splatRandom.NextDouble(),
            };
            if(!KeepSkinBlob(piece, null)) continue;
            put++;
            if(at != Vector3.Zero) CumEyeHit(me, at, false);   // (the test splat: the face as drawn, not measured)
        }
        if(LoggingOn) Log.Warning($"[splat] {put} put on your skin ({centre.PartBone})");
    }
}
