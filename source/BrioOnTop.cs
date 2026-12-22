using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace GrabbySlappy;

// (fork) Brio on top, in GPose. Brio adds its edits to the pose before us, and a grab or a face then put those bones where it
// wanted them: the edits were gone. Now the edits of an arm or a face we pose are taken off first, we pose it as if they
// weren't there, and they go back on after. Only the arms and faces we pose: everything else is left as Brio has it, so a
// hand still goes to where Brio put the body.
public sealed partial class Plugin {
    /// <summary>An arm or a face of an actor Brio has edits on.</summary>
    private sealed class BrioPart {
        public int Seen = -1;                     // (the last frame it was looked at)
        public int Ours = -100;                   // (the last frame we posed it)
        public nint Skeleton;
        public BrioJoint[] Before = Array.Empty<BrioJoint>();   // (the bones as we were given them, the edits off)
        public int[] Bones = Array.Empty<int>();
        public List<BrioLayer.Step>? Steps;       // (the edits taken off this frame - null: left on)
        public Quaternion HeadWas;                // (the face: the head's turn before Brio's edits)
    }

    private const int BrioFace = 2;               // (parts: 0 and 1 the arms, 2 the face)
    private readonly Dictionary<(nint Actor, int Part), BrioPart> brioParts = new();
    private BrioReader? brioReader;
    private double brioReaderAt = -10;
    private int brioFailed;                       // (three times: off until the plugin's loaded again)

    private static unsafe BrioJoint[]? BrioJoints(hkaPose* pose) {
        if(pose == null || pose->Skeleton == null || pose->ModelInSync == 0) return null;
        var count = pose->ModelPose.Length;
        if(count <= 0 || count > 4096 || pose->Skeleton->ParentIndices.Length < count || pose->Skeleton->Bones.Length < count) return null;
        var bones = new BrioJoint[count];
        for(var i = 0; i < count; i++) {
            var b = pose->ModelPose[i];
            bones[i] = new(V(b.Translation), Q(b.Rotation), V(b.Scale));
        }
        return bones;
    }

    private static unsafe short[] BrioParents(hkaPose* pose, int count) {
        var parents = new short[count];
        for(var i = 0; i < count; i++) parents[i] = pose->Skeleton->ParentIndices[i];
        return parents;
    }

    private static unsafe void BrioWrite(hkaPose* pose, int[] which, BrioJoint[] bones, bool face) {
        foreach(var i in which) {
            var b = bones[i];
            if(!float.IsFinite(b.At.X + b.At.Y + b.At.Z + b.Turn.X + b.Turn.Y + b.Turn.Z + b.Turn.W + b.Size.X + b.Size.Y + b.Size.Z)) return;
        }
        foreach(var i in which) {
            // (the face's straight in, as WearFace has them; the arms' as the hands have them)
            var bone = face ? i < pose->ModelPose.Length ? pose->ModelPose.Data + i : null : BoneAt(pose, i, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            var b = bones[i];
            bone->Translation.X = b.At.X; bone->Translation.Y = b.At.Y; bone->Translation.Z = b.At.Z;
            bone->Rotation.X = b.Turn.X; bone->Rotation.Y = b.Turn.Y; bone->Rotation.Z = b.Turn.Z; bone->Rotation.W = b.Turn.W;
            bone->Scale.X = b.Size.X; bone->Scale.Y = b.Size.Y; bone->Scale.Z = b.Size.Z;
        }
    }

    /// <summary>The part's pose, its bones, and the arm's three joints.</summary>
    private unsafe hkaPose* BrioPartPose(nint actor, int part, out int partial, out int[] which, out (int Upper, int Fore, int Hand) arm) {
        partial = 0; which = Array.Empty<int>(); arm = (-1, -1, -1);
        if(part != BrioFace) {
            var pose = Pose(actor, out _);
            if(pose == null) return null;
            var body = HandBody(actor);
            var side = SideName[part];
            arm = (BoneIndex(body, pose, $"j_ude_a_{side}"), BoneIndex(body, pose, $"j_ude_b_{side}"), BoneIndex(body, pose, $"j_te_{side}"));
            if(arm.Upper < 0 || arm.Fore < 0 || arm.Hand < 0) return null;
            which = Subtree(body, pose, ArmTop(body, pose, part, arm.Upper));
            return pose;
        }
        var face = FacePose(actor, alternateJaw: true);
        if(face == null) return null;
        var skeleton = ((CharacterBase*)((GameCharacter*)actor)->GameObject.DrawObject)->Skeleton;
        for(var p = 1; p < skeleton->PartialSkeletonCount; p++) if(skeleton->PartialSkeletons[p].GetHavokPose(0) == face) partial = p;
        if(partial == 0) return null;
        var list = new List<int>();   // (not its root: that's the head)
        for(var i = 0; i < face->ModelPose.Length && i < face->Skeleton->ParentIndices.Length; i++) if(face->Skeleton->ParentIndices[i] >= 0) list.Add(i);
        which = list.ToArray();
        return face;
    }

    private static unsafe List<BrioLayer.Step> BrioSteps(hkaPose* pose, int partial, List<BrioEdit> edits, int[]? which) {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        if(which == null) for(var i = 0; i < pose->Skeleton->Bones.Length; i++) { if(pose->Skeleton->Bones[i].Name.String is { } n) names.TryAdd(n, i); }
        else foreach(var i in which) if(pose->Skeleton->Bones[i].Name.String is { } n) names.TryAdd(n, i);
        var steps = new List<BrioLayer.Step>();
        foreach(var e in edits) if(e.Partial == partial && names.TryGetValue(e.Bone, out var bone)) steps.Add(new(bone, e));
        // (Brio goes bone by bone; each one's edits stay in their order)
        var order = new Dictionary<int, List<BrioLayer.Step>>();
        foreach(var s in steps) { if(!order.TryGetValue(s.Bone, out var l)) order[s.Bone] = l = new(); l.Add(s); }
        var keys = new List<int>(order.Keys);
        keys.Sort();
        steps.Clear();
        foreach(var k in keys) steps.AddRange(order[k]);
        return steps;
    }

    private bool BrioOnTopNow() {
        if(!mainConfig.BrioOnTop || brioFailed >= 3 || !Client.IsGPosing || !BrioHere()) {
            // (nothing of Brio's kept: held on to, it couldn't be unloaded)
            brioReader = null;
            brioReaderAt = -10;
            if(brioParts.Count > 0) brioParts.Clear();
            return false;
        }
        var now = clock.Elapsed.TotalSeconds;
        if(now - brioReaderAt > 3) { brioReaderAt = now; brioReader = BrioReader.Find(brioReader); }   // (again now and then: Brio may have been reloaded)
        return brioReader != null;
    }

    private void BrioProblem(Exception ex) {
        brioFailed++;
        brioReader = null;
        brioParts.Clear();
        Log.Warning(ex, $"[brio] couldn't keep Brio's edits on top{(brioFailed >= 3 ? " - off until the plugin's loaded again" : "")}.");
    }

    /// <summary>(The bone update, first) Brio's edits taken off the arms and faces we've been posing.</summary>
    private unsafe void BrioLift() {
        foreach(var part in brioParts.Values) part.Steps = null;
        try {
            if(!BrioOnTopNow()) return;
            foreach(var o in Objects) {
                if(o is not Dalamud.Game.ClientState.Objects.Types.ICharacter || o.Address == 0) continue;
                var actor = o.Address;
                if(Pose(actor, out _) == null || brioReader!.PoseOf(actor) is not { } brio || !brioReader.Edited(brio)) continue;
                List<BrioEdit>? edits = null;
                for(var p = 0; p <= BrioFace; p++) {
                    var pose = BrioPartPose(actor, p, out var partial, out var which, out _);
                    if(BrioJoints(pose) is not { } bones) continue;
                    if(!brioParts.TryGetValue((actor, p), out var part)) brioParts[(actor, p)] = part = new();
                    if(part.Skeleton != (nint)pose->Skeleton) { part.Skeleton = (nint)pose->Skeleton; part.Ours = -100; }
                    part.Seen = renderFrame;
                    part.Bones = which;
                    part.Before = bones;
                    // (not one we pose: left as Brio has it)
                    if(renderFrame - part.Ours > 10) continue;
                    edits ??= brioReader.Edits(brio);
                    var steps = BrioSteps(pose, partial, edits, which);
                    if(steps.Count == 0) continue;
                    var frame = Quaternion.Identity;
                    if(p == BrioFace) {
                        // (the face's moves were made before Brio turned the head, and turned with it)
                        part.HeadWas = bones[0].Turn;
                        var main = Pose(actor, out _);
                        if(BrioJoints(main) is { } all && BoneIndex(HandBody(actor), main, "j_kao") is var head and >= 0 && head < all.Length) {
                            var turned = all[head].Turn;
                            BrioLayer.Lift(all, BrioParents(main, all.Length), BrioSteps(main, 0, edits, null), Quaternion.Identity);
                            frame = Quaternion.Normalize(turned * Quaternion.Conjugate(all[head].Turn));
                            part.HeadWas = Quaternion.Normalize(Quaternion.Conjugate(frame) * bones[0].Turn);
                        }
                    }
                    BrioLayer.Lift(bones, BrioParents(pose, bones.Length), steps, frame);
                    BrioWrite(pose, which, bones, p == BrioFace);
                    part.Steps = steps;
                }
            }
        } catch(Exception ex) { BrioProblem(ex); }
    }

    /// <summary>(Once the arms and faces are posed) the edits back on - and which ones we posed, for the next frame.</summary>
    private unsafe void BrioPut() {
        if(brioParts.Count == 0) return;
        List<(nint, int)>? gone = null;
        try {
            foreach(var (key, part) in brioParts) {
                if(part.Seen != renderFrame || !ObjectAlive(key.Actor)) { if(renderFrame - part.Seen > 60 || part.Seen > renderFrame) (gone ??= new()).Add(key); continue; }
                var pose = BrioPartPose(key.Actor, key.Part, out _, out _, out var arm);
                if(BrioJoints(pose) is not { } bones || (nint)pose->Skeleton != part.Skeleton || bones.Length != part.Before.Length) continue;
                var parents = BrioParents(pose, bones.Length);
                // (each bone against the one it hangs on: the body leaning, the arm with it, isn't the arm posed)
                foreach(var i in part.Bones) {
                    int p = parents[i];
                    if(p < 0 || p >= i) continue;
                    var was = BrioLayer.Against(part.Before[p], part.Before[i]);
                    var now = BrioLayer.Against(bones[p], bones[i]);
                    if(Vector3.DistanceSquared(was.At, now.At) < 1e-8f && MathF.Abs(Quaternion.Dot(was.Turn, now.Turn)) > 1 - 1e-6f) continue;
                    part.Ours = renderFrame;
                    break;
                }
                if(part.Steps is not { } steps) continue;
                part.Steps = null;
                var face = key.Part == BrioFace;
                var frame = face ? Quaternion.Normalize(bones[0].Turn * Quaternion.Conjugate(part.HeadWas)) : Quaternion.Identity;
                var hold = face ? null : BrioHoldOf(key.Actor, key.Part);
                var hand = face ? default : bones[arm.Hand];
                BrioLayer.Put(bones, parents, steps, frame, arm, hold == null ? 1f : Math.Clamp(hold.Weight, 0f, 1f));
                BrioWrite(pose, part.Bones, bones, face);
                if(face) continue;
                // (Customize+ is measured as what's changed after us, and a hand is put right by it: Brio's part isn't
                // Customize+'s - what we noted goes along, or the next frame's grab would pull the hand back)
                var record = BodyFor(key.Actor);
                if(record.Pre is { } pre && pre.Length == bones.Length && record.PreSkeleton == (nint)pose->Skeleton)
                    foreach(var i in part.Bones) pre[i] = ToMatrix(bones[i].At, bones[i].Turn, bones[i].Size);
                if(hold is { HasWantedHand: true })
                    hold.WantedHand *= Matrix4x4.CreateTranslation(-hand.At) *
                        Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(bones[arm.Hand].Turn * Quaternion.Conjugate(hand.Turn))) *
                        Matrix4x4.CreateTranslation(bones[arm.Hand].At);
            }
        } catch(Exception ex) { BrioProblem(ex); return; }
        if(gone != null) foreach(var key in gone) brioParts.Remove(key);
    }

    /// <summary>The grab that has this arm, if one does.</summary>
    private HandHold? BrioHoldOf(nint actor, int side) {
        if(gposeHands.TryGetValue(actor, out var posed) && posed[side] is { } kept) return kept;
        if(SelfActor()?.Address == actor && hands[side] is { } mine) return mine;
        foreach(var remote in remotes.Values) if(remote.Owner == actor && remote.Hands[side] is { } theirs) return theirs;
        return partners.TryGetValue(actor, out var set) ? set[side] : null;
    }
}
