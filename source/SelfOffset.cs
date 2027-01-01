using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace GrabbySlappy;

/// <summary>Your nudge of where a character is drawn (left, up, forward, in cm), per character: written onto it every frame, in any
/// state, over whatever Simple Heels put there. Zero: left alone, so Simple Heels has it again.</summary>
internal sealed class SelfOffset {
    private readonly Dictionary<nint, Vector3> nudges = new();   // (metres, per character)
    private readonly HashSet<nint> wrote = new();                 // (last frame had a nudge on: cleared once it goes back to none)

    /// <summary>The nudge on that character, in cm (0: you).</summary>
    internal Vector3 NudgeCmFor(nint who) => nudges.TryGetValue(Who(who), out var v) ? v * 100f : Vector3.Zero;

    internal void PutFor(nint who, Vector3 cm) {
        var m = Vector3.Clamp(cm / 100f, new Vector3(-30f), new Vector3(30f));
        var key = Who(who);
        if (m == Vector3.Zero) nudges.Remove(key); else nudges[key] = m;
    }

    private static nint Who(nint who) => who != 0 ? who : (Objects.LocalPlayer?.Address ?? 0);

    /// <summary>(Every frame, late - after Simple Heels has put its offset on.) The nudges go onto the drawings of characters that still exist.</summary>
    internal unsafe void Apply() {
        var live = new HashSet<nint>();
        foreach (var o in Objects) live.Add(o.Address);
        // nudged characters that are gone: forgotten, so nothing is written to them
        foreach (var gone in nudges.Keys.Where(k => !live.Contains(k)).ToList()) { nudges.Remove(gone); wrote.Remove(gone); }
        foreach (var who in wrote.Where(k => !live.Contains(k)).ToList()) wrote.Remove(who);
        foreach (var (who, m) in nudges) {
            var obj = (GameObjectStruct*)who;
            obj->SetDrawOffset(m.X, m.Y, m.Z);
            wrote.Add(who);
        }
        foreach (var who in wrote.Where(k => !nudges.ContainsKey(k)).ToList()) {
            // taken back to none: cleared, so the old nudge doesn't stay drawn
            var obj = (GameObjectStruct*)who;
            obj->SetDrawOffset(0, 0, 0);
            wrote.Remove(who);
        }
    }
}
