using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace GrabbySlappy;

// (Fork) The phantom shaft: a giver with no shaft bones still gives - an unseen shaft where one would hang (off the hips,
// forward and a little down), its usual length. Nothing of it is drawn: the partner's side plays as with a real one - lined
// up, the hole opening, the head bobbing on it, the breasts round it. Off: as before, no shaft bones, no DPS.
public sealed partial class Plugin {
    // (model units off j_kosi in the body's own space: +Z forward, +Y up)
    private static readonly Vector3 PhantomBaseOffset = new(0f, -0.075f, 0.085f);
    private static readonly Vector3 PhantomWay = Vector3.Normalize(new Vector3(0f, -0.12f, 1f));
    private const float PhantomLength = 0.16f;   // (model units)

    /// <summary>Gives with a phantom shaft: the setting on and no shaft bones of its own.</summary>
    private bool PhantomFor(nint actor) => config.PhantomShaft && actor != 0 && !DpsChain(actor, out _);

    /// <summary>A shaft can be given by this one - its own bones, or a phantom.</summary>
    internal bool CanGiveShaft(nint actor) => DpsChain(actor, out _) || PhantomFor(actor);

    /// <summary>The shaft's base, in the body's own (model) space: its first bone as the game has it - or the phantom's.</summary>
    private unsafe bool ShaftBaseModel(nint from, hkaPose* pose, out Vector3 model) {
        model = default;
        if(pose == null) return false;
        if(DpsChain(from, out var chain) && chain.Length > 0 && PeekModel(pose, chain[0], out var bone)) {
            model = ToVector(ShaftStart(HandBody(from), chain[0], bone).Translation);
            return true;
        }
        if(!config.PhantomShaft) return false;
        var hips = BoneIndex(HandBody(from), pose, "j_kosi");
        if(hips < 0 || !PeekModel(pose, hips, out var kosi)) return false;
        model = ToVector(kosi.Translation) + PhantomBaseOffset;
        return float.IsFinite(model.X + model.Y + model.Z);
    }

    /// <summary>(The bend, for a phantom) what a real shaft's bend tells the rest - how long it is, how far in, the thrust and
    /// the jiggle, the hole or mouth round it - with nothing to bend.</summary>
    private unsafe void PhantomBend(nint from, nint on, int which, DpsHole hole) {
        var pose = Pose(from, out _);
        if(pose == null || pose->ModelInSync == 0 || !Root(from, out var rootAt, out var rootTurn, out var rootScale)) return;
        if(!ShaftBaseModel(from, pose, out var baseAt) || !DpsHoleWorld(on, which, hole, out var holeAt, out _, out var holeMid, out var holeInside)) return;
        var size = MathF.Max(rootScale.Y, 0.01f);
        var undo = Quaternion.Inverse(rootTurn);
        var entry = Vector3.Transform(holeAt - rootAt, undo) / size;
        var between = Vector3.Transform(holeMid - rootAt, undo) / size;
        var deepest = Vector3.Transform(holeInside - rootAt, undo) / size;
        var length = PhantomLength;
        if(dpsShaftMetres.Count > 64) dpsShaftMetres.Clear();
        dpsShaftMetres[from] = length * size;
        var toEntry = entry - baseAt;
        var far = toEntry.Length();
        if(!float.IsFinite(far) || far < 1e-4f) return;
        var reach = Math.Clamp((2.2f * length - far) / (0.95f * length), 0f, 1f);
        dpsWeight.TryGetValue(from, out var eased);
        eased = Math.Clamp(eased + (reach > 0 ? 1 : -1) * Math.Clamp(lastDt, 0f, 0.1f) / 0.35f, 0f, 1f);
        dpsWeight[from] = eased;
        var weight = SmoothStep(reach) * SmoothStep(eased);
        DemoThrustNote(from, on, which, far * size, length * size, weight, holeAt);
        if(which != DpsTits) JiggleNote(from, on, which, far * size, length * size, weight, Vector3.Transform(toEntry, rootTurn), holeAt, (Vector3.Distance(entry, between) + Vector3.Distance(between, deepest)) * size);
        if(which == 2) MouthNote(on, (length - far) * size, weight, MouthThinUsual);
        else if(which != DpsTits) HoleNote(on, which, (length - far) * size, weight, 1f);
    }

    /// <summary>(Lining up) where a phantom shaft's point is, in the world: its middle - or, for the mouth, its tip.</summary>
    private static unsafe bool PhantomCenter(nint actor, int which, out Vector3 center, out float yaw) {
        center = default;
        if(!BonesCenter(actor, new[] { "j_kosi" }, out var kosi, out yaw)) return false;
        var draw = ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)actor)->GameObject.DrawObject;
        if(draw == null) return false;
        var transform = ((CharacterBase*)draw)->Skeleton->Transform;
        Quaternion rotation = transform.Rotation;
        var scale = (Vector3)transform.Scale;
        var along = which == 2 ? PhantomLength : PhantomLength * 0.55f;
        center = kosi + Vector3.Transform((PhantomBaseOffset + PhantomWay * along) * scale, rotation);
        return float.IsFinite(center.X + center.Y + center.Z);
    }
}
