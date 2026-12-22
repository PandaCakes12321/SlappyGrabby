using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;

namespace GrabbySlappy;

// (fork) Brio's pose edits, and putting them on or taking them off a set of bones. Nothing here touches the game, so it can
// be tested on its own. BrioOnTop.cs is what uses it.

/// <summary>A bone in the character's space.</summary>
internal record struct BrioJoint(Vector3 At, Quaternion Turn, Vector3 Size);

/// <summary>One of Brio's edits of a bone. Carry: which of its parts take the bones under it along (1 place, 2 turn, 4 size).
/// Reach: made with Brio's IK.</summary>
internal readonly record struct BrioEdit(string Bone, int Partial, int Carry, bool Reach, Vector3 Move, Quaternion Turn, Vector3 Grow);

internal static class BrioLayer {
    internal readonly record struct Step(int Bone, BrioEdit Edit);

    private static Vector3 Divide(Vector3 a, Vector3 by) => new(
        MathF.Abs(by.X) > 1e-5f ? a.X / by.X : a.X, MathF.Abs(by.Y) > 1e-5f ? a.Y / by.Y : a.Y, MathF.Abs(by.Z) > 1e-5f ? a.Z / by.Z : a.Z);

    /// <summary>A bone as it is against another.</summary>
    internal static BrioJoint Against(in BrioJoint parent, in BrioJoint child) {
        var back = Quaternion.Conjugate(parent.Turn);
        return new(Divide(Vector3.Transform(child.At - parent.At, back), parent.Size), Quaternion.Normalize(back * child.Turn), Divide(child.Size, parent.Size));
    }

    private static BrioJoint On(in BrioJoint parent, in BrioJoint local) => new(
        parent.At + Vector3.Transform(local.At * parent.Size, parent.Turn), Quaternion.Normalize(parent.Turn * local.Turn), parent.Size * local.Size);

    private static void Set(BrioJoint[] bones, short[] parents, int bone, BrioJoint next, bool carry) {
        var was = bones[bone];
        bones[bone] = next;
        if(!carry) return;
        var under = new bool[bones.Length];
        under[bone] = true;
        for(var i = bone + 1; i < bones.Length; i++) {
            var p = parents[i];
            if(p < 0 || p >= i || !under[p]) continue;
            under[i] = true;
            bones[i] = On(next, Against(was, bones[i]));
        }
    }

    /// <summary>The edits put on, in Brio's order. frame: turns the moves (the face's: with the head). arm: the upper arm,
    /// forearm and hand for an edit made with IK. reach: how much of an IK edit's move goes on.</summary>
    internal static void Put(BrioJoint[] bones, short[] parents, List<Step> steps, Quaternion frame, (int Upper, int Fore, int Hand) arm, float reach) {
        foreach(var (bone, edit) in steps) {
            var move = Vector3.Transform(edit.Move, frame);
            if(edit.Reach && bone == arm.Hand && arm.Upper >= 0 && arm.Fore >= 0) Reach(bones, parents, arm, bones[bone].At + move * reach);
            else Set(bones, parents, bone, bones[bone] with { At = bones[bone].At + (edit.Reach ? move * reach : move) }, (edit.Carry & 1) != 0);
            Set(bones, parents, bone, bones[bone] with { Turn = Quaternion.Normalize(bones[bone].Turn * edit.Turn) }, (edit.Carry & 2) != 0);
            Set(bones, parents, bone, bones[bone] with { Size = bones[bone].Size + edit.Grow }, (edit.Carry & 4) != 0);
        }
    }

    /// <summary>The same edits taken off again (last first). An IK edit's move can't be: it stays.</summary>
    internal static void Lift(BrioJoint[] bones, short[] parents, List<Step> steps, Quaternion frame) {
        for(var i = steps.Count - 1; i >= 0; i--) {
            var (bone, edit) = steps[i];
            Set(bones, parents, bone, bones[bone] with { Size = bones[bone].Size - edit.Grow }, (edit.Carry & 4) != 0);
            Set(bones, parents, bone, bones[bone] with { Turn = Quaternion.Normalize(bones[bone].Turn * Quaternion.Conjugate(edit.Turn)) }, (edit.Carry & 2) != 0);
            if(!edit.Reach) Set(bones, parents, bone, bones[bone] with { At = bones[bone].At - Vector3.Transform(edit.Move, frame) }, (edit.Carry & 1) != 0);
        }
    }

    /// <summary>The arm bent at the elbow, in the plane it's in, so the hand is on the spot. The hand keeps its turn.</summary>
    private static void Reach(BrioJoint[] bones, short[] parents, (int Upper, int Fore, int Hand) arm, Vector3 to) {
        var handTurn = bones[arm.Hand].Turn;
        Vector3 a = bones[arm.Upper].At, b = bones[arm.Fore].At, c = bones[arm.Hand].At;
        float upper = Vector3.Distance(a, b), fore = Vector3.Distance(b, c);
        if(upper < 1e-4f || fore < 1e-4f || Vector3.DistanceSquared(a, to) < 1e-8f) return;
        var length = Math.Clamp(Vector3.Distance(a, to), MathF.Abs(upper - fore) + 1e-3f, upper + fore - 1e-3f);
        var side = Vector3.Cross(b - a, c - b);
        if(side.LengthSquared() > 1e-10f) {
            // (side: turning the forearm round it bends the elbow more)
            side = Vector3.Normalize(side);
            var now = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a - b), Vector3.Normalize(c - b)), -1, 1));
            var wanted = MathF.Acos(Math.Clamp((upper * upper + fore * fore - length * length) / (2 * upper * fore), -1, 1));
            Turn(arm.Fore, Quaternion.CreateFromAxisAngle(side, now - wanted));
        }
        var from = Vector3.Normalize(bones[arm.Hand].At - a);
        var toward = Vector3.Normalize(to - a);
        var axis = Vector3.Cross(from, toward);
        if(axis.LengthSquared() > 1e-14f) Turn(arm.Upper, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Atan2(axis.Length(), Vector3.Dot(from, toward))));
        Set(bones, parents, arm.Hand, bones[arm.Hand] with { Turn = handTurn }, true);
        void Turn(int bone, Quaternion by) => Set(bones, parents, bone, bones[bone] with { Turn = Quaternion.Normalize(by * bones[bone].Turn) }, true);
    }
}

/// <summary>Brio's own list of edits, read out of the running Brio (it has no IPC for them). Only ever read. Anything not as
/// expected throws, and BrioOnTop.cs stops using it.</summary>
internal sealed class BrioReader {
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly object entities;
    private readonly MethodInfo getEntity;
    private readonly ConstructorInfo makeId;
    private readonly PropertyInfo capabilities;
    private readonly Type posing;
    private readonly PropertyInfo poseInfo;
    private readonly Poses poses;

    private BrioReader(Assembly brio, object entities) {
        this.entities = entities;
        var id = Need(brio.GetType("Brio.Entities.Core.EntityId"), "EntityId");
        makeId = Need(id.GetConstructor(new[] { typeof(string) }), "EntityId(string)");
        getEntity = Need(Array.Find(entities.GetType().GetMethods(Any), m => m.Name == "GetEntity" && !m.IsGenericMethod && m.GetParameters().Length == 1), "GetEntity");
        capabilities = Need(Need(brio.GetType("Brio.Entities.Core.Entity"), "Entity").GetProperty("Capabilities", Any), "Capabilities");
        posing = Need(brio.GetType("Brio.Capabilities.Posing.SkeletonPosingCapability"), "SkeletonPosingCapability");
        poseInfo = Need(posing.GetProperty("PoseInfo", Any), "PoseInfo");
        poses = new Poses(brio);
    }

    private static T Need<T>(T? found, string what) where T : class => found ?? throw new MissingMemberException("Brio", what);

    /// <summary>The Brio that's running (null: none is, or it's still starting). The one we had, if it's still that one.</summary>
    internal static BrioReader? Find(BrioReader? had = null) {
        foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()) {
            if(assembly.GetName().Name != "Brio") continue;
            // (one that was unloaded can still be listed: its services are gone)
            object? found;
            try {
                if(assembly.GetType("Brio.Brio")?.GetField("_services", Any)?.GetValue(null) is not IServiceProvider services) continue;
                found = services.GetService(Need(assembly.GetType("Brio.Entities.EntityManager"), "EntityManager"));
            } catch(ObjectDisposedException) { continue; }
            if(found != null) return had != null && ReferenceEquals(had.entities, found) ? had : new BrioReader(assembly, found);
        }
        return null;
    }

    /// <summary>An actor's pose in Brio (null: Brio doesn't have the actor).</summary>
    internal object? PoseOf(nint actor) {
        var entity = getEntity.Invoke(entities, new[] { makeId.Invoke(new object[] { $"actor_{actor}" }) });
        if(entity == null || capabilities.GetValue(entity) is not IEnumerable all) return null;
        foreach(var one in all) if(posing.IsInstanceOfType(one)) return poseInfo.GetValue(one);
        return null;
    }

    internal bool Edited(object pose) => poses.Edited(pose);
    internal List<BrioEdit> Edits(object pose) => poses.Edits(pose);

    /// <summary>The pose's own shape: PoseInfo, its bones, their stacks.</summary>
    internal sealed class Poses {
        private readonly FieldInfo bones;
        private readonly Func<object, ICollection> stacks;
        private readonly Func<object, (string Bone, int Partial, int Slot)> id;
        private readonly Func<object, (int Carry, bool Reach, Vector3 Move, Quaternion Turn, Vector3 Grow)> stack;

        internal Poses(Assembly brio) {
            bones = Need(Need(brio.GetType("Brio.Game.Posing.PoseInfo"), "PoseInfo").GetField("_poses", Any), "_poses");
            var bone = Need(brio.GetType("Brio.Game.Posing.BonePoseInfo"), "BonePoseInfo");
            var one = Need(brio.GetType("Brio.Game.Posing.BonePoseTransformInfo"), "BonePoseTransformInfo");
            var o = Expression.Parameter(typeof(object));
            stacks = Expression.Lambda<Func<object, ICollection>>(
                Expression.Convert(Expression.PropertyOrField(Expression.Convert(o, bone), "Stacks"), typeof(ICollection)), o).Compile();
            var its = Expression.PropertyOrField(Expression.Convert(o, bone), "Id");
            id = Expression.Lambda<Func<object, (string, int, int)>>(Expression.New(
                typeof((string, int, int)).GetConstructor(new[] { typeof(string), typeof(int), typeof(int) })!,
                Expression.PropertyOrField(its, "BoneName"), Expression.PropertyOrField(its, "Partial"),
                Expression.Convert(Expression.PropertyOrField(its, "Slot"), typeof(int))), o).Compile();
            var s = Expression.Convert(o, one);
            var t = Expression.PropertyOrField(s, "Transform");
            stack = Expression.Lambda<Func<object, (int, bool, Vector3, Quaternion, Vector3)>>(Expression.New(
                typeof((int, bool, Vector3, Quaternion, Vector3)).GetConstructor(new[] { typeof(int), typeof(bool), typeof(Vector3), typeof(Quaternion), typeof(Vector3) })!,
                Expression.Convert(Expression.PropertyOrField(s, "PropagateComponents"), typeof(int)),
                Expression.PropertyOrField(Expression.PropertyOrField(s, "IKInfo"), "Enabled"),
                Expression.PropertyOrField(t, "Position"), Expression.PropertyOrField(t, "Rotation"), Expression.PropertyOrField(t, "Scale")), o).Compile();
        }

        internal bool Edited(object pose) {
            foreach(var bone in ((IDictionary)bones.GetValue(pose)!).Values) if(stacks(bone!).Count > 0) return true;
            return false;
        }

        /// <summary>The body's edits (slot 0 - not a weapon's), each bone's in the order Brio adds them.</summary>
        internal List<BrioEdit> Edits(object pose) {
            var all = new List<BrioEdit>();
            foreach(var bone in ((IDictionary)bones.GetValue(pose)!).Values) {
                var its = stacks(bone!);
                if(its.Count == 0) continue;
                var (name, partial, slot) = id(bone!);
                if(slot != 0) continue;
                foreach(var one in its) {
                    var (carry, reach, move, turn, grow) = stack(one!);
                    if(!float.IsFinite(move.X + move.Y + move.Z + turn.X + turn.Y + turn.Z + turn.W + grow.X + grow.Y + grow.Z) || turn.LengthSquared() < 1e-6f) continue;
                    all.Add(new BrioEdit(name, partial, carry, reach, move, Quaternion.Normalize(turn), grow));
                }
            }
            return all;
        }
    }
}
