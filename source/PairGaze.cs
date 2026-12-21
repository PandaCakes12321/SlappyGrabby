using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// (fork, testing) Lively eyes for pairs: the LivelyEyes plugin tells this one (IPC "GrabbySlappy.Gaze.Set") who your
// eyes are on and how far your head is turned; that goes to your pairs with your state ("gz"), and their Slappy turns
// your head that much and aims your eyes at the same person (players have the same id on every screen). Between
// people, your eyes make small idle jumps on their screen (made up there - random either way). Nothing is sent when
// LivelyEyes isn't running; a Slappy without this just ignores "gz".
public sealed partial class Plugin {
    private uint myGazeTarget;
    private Vector2 myGazeHead;
    private DateTime myGazeAt;

    /// <summary>(IPC, from LivelyEyes) who your eyes are on (their entity id, 0: nobody) and your head's turn (side, up - degrees).</summary>
    private void SetGaze(uint target, float side, float up) {
        if(!float.IsFinite(side) || !float.IsFinite(up)) return;
        myGazeTarget = target;
        myGazeHead = new Vector2(Math.Clamp(side, -60f, 60f), Math.Clamp(up, -30f, 30f));
        myGazeAt = DateTime.UtcNow;
    }

    private string GazeState() {
        if(!config.ShareGaze || (DateTime.UtcNow - myGazeAt).TotalSeconds > 2) return string.Empty;
        // (whole degrees: a pair doesn't need every wobble, and an unchanged state isn't sent again)
        return FormattableString.Invariant($",\"gz\":[{myGazeTarget},{MathF.Round(myGazeHead.X)},{MathF.Round(myGazeHead.Y)}]");
    }

    private static void ReceiveGaze(RemotePlayer remote, System.Text.Json.JsonElement d) {
        remote.Gaze = null;
        if(!d.TryGetProperty("gz", out var a) || a.ValueKind != System.Text.Json.JsonValueKind.Array || a.GetArrayLength() != 3) return;
        if(!a[0].TryGetUInt32(out var target) || !a[1].TryGetSingle(out var side) || !a[2].TryGetSingle(out var up)) return;
        if(!float.IsFinite(side) || !float.IsFinite(up)) return;
        remote.Gaze = (target, new Vector2(Math.Clamp(side, -60f, 60f), Math.Clamp(up, -30f, 30f)));
    }

    private sealed class PairGazeShown {
        public readonly Body Body;
        public Vector2 Head;            // the head's turn shown now (degrees), eased toward theirs
        public float Eyes;              // 0..1: the eyes aimed by us (eased in and out)
        public Vector2 Idle, IdleFrom, IdleTo;
        public float IdleJump = 1, IdleJumpTakes = 0.03f, NextJump;
        public readonly Random Random;
        public PairGazeShown(nint actor) { Body = new Body { Actor = actor }; Random = new Random(actor.GetHashCode()); }
    }
    private readonly Dictionary<nint, PairGazeShown> pairGazes = new();

    /// <summary>(The bone update) each pair who sends a gaze: their head turned as theirs is, their eyes on who they watch.</summary>
    private unsafe void ApplyPairGazes() {
        var wanted = new Dictionary<nint, (uint Target, Vector2 Head)>();
        if(config.ShowPairGaze)
            foreach(var remote in remotes.Values)
                if(remote.Owner != 0 && remote.Gaze is { } g && !remote.PhoneUp && ObjectAlive(remote.Owner)) wanted[remote.Owner] = g;
        // (being kissed or kissing: the kiss has the head)
        foreach(var k in kissNow) { wanted.Remove(k.Kisser); wanted.Remove(k.Target); }
        foreach(var who in wanted.Keys) if(!pairGazes.ContainsKey(who)) pairGazes[who] = new PairGazeShown(who);
        if(pairGazes.Count == 0) return;
        var dt = Math.Clamp(lastDt, 0, 0.1f);
        List<nint>? done = null;
        foreach(var (who, shown) in pairGazes) {
            var on = wanted.TryGetValue(who, out var gaze);
            if(!ObjectAlive(who)) { (done ??= new()).Add(who); continue; }
            shown.Head += ((on ? gaze.Head : Vector2.Zero) - shown.Head) * (1 - MathF.Exp(-dt * 3f));
            shown.Eyes = Math.Clamp(shown.Eyes + (on ? dt * 4 : -dt * 4), 0, 1);
            if(!on && shown.Eyes <= 0 && shown.Head.LengthSquared() < 0.01f) { (done ??= new()).Add(who); continue; }
            if(!Root(who, out var rootAt, out var rootTurn, out var rootScale)) continue;
            if(shown.Head.LengthSquared() > 0.0004f) TurnHeadBy(who, shown.Body, shown.Head);
            if(shown.Eyes <= 0) continue;
            // where their eyes go: the one they watch (their head) - or a spot ahead, with small idle jumps
            var pose = Pose(who, out _);
            var headIndex = pose == null ? -1 : BoneIndex(shown.Body, pose, "j_kao");
            if(pose == null || !Read(pose, headIndex, out var headModel, out var skull)) continue;
            Vector3 at;
            if(on && gaze.Target != 0 && HeadOfEntity(gaze.Target, who) is { } watched) {
                at = Vector3.Transform(watched - rootAt, Quaternion.Inverse(rootTurn)) / rootScale;
            } else {
                IdleEyes(shown, dt);
                var angles = (shown.Head + shown.Idle) * (MathF.PI / 180);
                var dir = new Vector3(MathF.Sin(angles.X) * MathF.Cos(angles.Y), MathF.Sin(angles.Y), MathF.Cos(angles.X) * MathF.Cos(angles.Y));
                at = headModel + dir * 3f;
            }
            LookEyesAtMost(who, at, shown.Eyes, 28f, skull, RestTurn(pose, headIndex));
        }
        if(done != null) foreach(var who in done) pairGazes.Remove(who);
    }

    /// <summary>Small idle jumps of the eyes (degrees from where the head faces): held a moment, then a quick jump.</summary>
    private static void IdleEyes(PairGazeShown s, float dt) {
        if(s.IdleJump < 1) {
            s.IdleJump = Math.Min(1, s.IdleJump + dt / s.IdleJumpTakes);
            var e = 1 - (1 - s.IdleJump) * (1 - s.IdleJump) * (1 - s.IdleJump);
            s.Idle = Vector2.Lerp(s.IdleFrom, s.IdleTo, e);
            return;
        }
        s.NextJump -= dt;
        if(s.NextJump > 0) return;
        float Gauss() { var u1 = 1.0 - s.Random.NextDouble(); var u2 = s.Random.NextDouble(); return (float)(Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2)); }
        var to = s.Random.NextDouble() < 0.5 ? s.Idle * 0.85f + new Vector2(Gauss() * 2.2f, Gauss() * 1.4f) : new Vector2(Gauss() * 5f, Gauss() * 2.6f);
        to = Vector2.Clamp(to, new Vector2(-22, -12), new Vector2(22, 12));
        s.IdleFrom = s.Idle;
        s.IdleTo = to;
        s.IdleJump = 0;
        s.IdleJumpTakes = 0.02f + 0.0025f * Vector2.Distance(s.Idle, to);
        s.NextJump = Math.Clamp(MathF.Exp(MathF.Log(0.9f) + Gauss() * 0.55f), 0.15f, 6f);
    }

    /// <summary>Where someone's head is (world), found by their entity id - not the looker themselves.</summary>
    private unsafe Vector3? HeadOfEntity(uint entity, nint looker) {
        foreach(var obj in Objects) {
            if(obj.EntityId != entity || obj.Address == looker) continue;
            var pose = Pose(obj.Address, out var skeleton);
            if(pose != null && skeleton != null && Root(obj.Address, out var at, out var turn, out var scale)) {
                var bones = pose->Skeleton->Bones;
                for(var i = 0; i < bones.Length; i++)
                    if(bones[i].Name.String == "j_kao" && PeekModel(pose, i, out var head))
                        return at + Vector3.Transform(ToVector(head.Translation) * scale, turn);
            }
            return obj.Position + new Vector3(0, 1.5f, 0);
        }
        return null;
    }

    /// <summary>Neck and head turned by <paramref name="angles"/> (side, up - degrees, from the body's forward), on top of
    /// what the animation did: the neck a share, the head the rest; the face's skeleton with it.</summary>
    private unsafe void TurnHeadBy(nint actor, Body body, Vector2 angles) {
        var pose = Pose(actor, out _);
        if(pose == null || pose->ModelInSync == 0) return;
        var neck = BoneIndex(body, pose, "j_kubi");
        var head = BoneIndex(body, pose, "j_kao");
        if(neck < 0 || head < 0) return;
        var tree = Subtree(body, pose, neck);
        var starts = new Dictionary<int, hkQsTransformf>(tree.Length);
        foreach(var index in tree) {
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) return;
            starts[index] = StartOf(body, index, *bone);
        }
        var qYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angles.X * MathF.PI / 180);
        var forward = Vector3.Transform(Vector3.UnitZ, qYaw);
        var side = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        var full = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(side, angles.Y * MathF.PI / 180) * qYaw);
        var qNeck = Quaternion.Slerp(Quaternion.Identity, full, 0.4f);
        var qRest = Quaternion.Normalize(full * Quaternion.Inverse(qNeck));
        var result = new Dictionary<int, hkQsTransformf>(starts);
        var neckPivot = ToVector(starts[neck].Translation);
        foreach(var index in tree) result[index] = Moved(result[index], neckPivot, neckPivot, qNeck, 1);
        var headPivot = ToVector(result[head].Translation);
        foreach(var index in Subtree(body, pose, head)) result[index] = Moved(result[index], headPivot, headPivot, qRest, 1);
        foreach(var index in tree) {
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            *bone = result[index];
            body.Last[index] = new Written { Valid = true, Base = starts[index], Result = result[index] };
        }
        TurnOtherHeads(actor, neckPivot, qNeck, headPivot, qRest);
    }
}
