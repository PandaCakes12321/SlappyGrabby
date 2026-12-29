using System.Numerics;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace GrabbySlappy;

/// <summary>Your own nudge of where your character is drawn (left, up, forward, in cm): written onto you every frame, in any state, over
/// whatever Simple Heels put there. Zero: left alone, so Simple Heels has you again.</summary>
internal sealed class SelfOffset {
    private Vector3 nudge;          // (metres)
    private bool wrote;             // (the last frame had a nudge on: cleared when it goes back to none)

    /// <summary>Your nudge, in cm.</summary>
    internal Vector3 NudgeCm => nudge * 100f;

    internal void Put(Vector3 cm) => nudge = Vector3.Clamp(cm / 100f, new Vector3(-2f), new Vector3(2f));

    /// <summary>(Every frame, late - after Simple Heels has put its offset on.) The nudge goes onto your drawing.</summary>
    internal unsafe void Apply() {
        if (Objects.LocalPlayer is not { } self) { wrote = false; return; }
        var obj = (GameObjectStruct*)self.Address;
        if (nudge != Vector3.Zero) {
            obj->SetDrawOffset(nudge.X, nudge.Y, nudge.Z);
            wrote = true;
        } else if (wrote) {
            // Taken back to none: cleared, so the old nudge doesn't stay drawn.
            obj->SetDrawOffset(0, 0, 0);
            wrote = false;
        }
    }
}
