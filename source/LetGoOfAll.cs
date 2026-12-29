using System;
using System.Collections.Generic;

namespace GrabbySlappy;

/// <summary>Everything let go of at once: the let go key, /slappy stop, STOP ALL, turned off, logged out. Whoever has something of yours going on is
/// put on the list as the plugin's built (Plugin.cs), and lets go in that order, each on its own: one that fails doesn't keep the rest.</summary>
internal sealed class LetGoOfAll(Keys keys) {
    private const double NotWalkingFor = 2;

    private readonly List<(string Name, Action Do)> owners = new();
    private DateTime notWalkingUntil;

    /// <summary>(Sent) how many times: at a new one pairs' hands on you let go, and their hold hands key, if it's on, goes off.</summary>
    internal int Count { get; private set; }

    /// <summary>Only just: not walking with anyone meanwhile.</summary>
    internal bool JustNow => DateTime.UtcNow < notWalkingUntil;

    internal void Add(string name, Action letGo) => owners.Add((name, letGo));

    /// <summary>(Fork) asks first - the setting on: the bar shows and the key again, or OK, lets go.</summary>
    internal Func<bool> ConfirmFirst { get; set; } = () => false;
    internal bool Asking { get; private set; }
    internal Action? OnAsk { get; set; }

    internal void UpdateKey() {
        if(!keys.Pressed(KeyList.LetGo)) return;
        if(Asking) { Confirm(); return; }
        if(ConfirmFirst()) { Asking = true; OnAsk?.Invoke(); return; }
        Now("let go key");
    }

    internal void Confirm() { Asking = false; Now("let go key (confirmed)"); }
    internal void Cancel() { Asking = false; Log.Event("let go", "cancelled at the confirm - nothing let go"); }

    internal void Now(string why) {
        foreach(var (name, letGo) in owners)
            try { letGo(); } catch(Exception ex) { Log.Warning(ex, $"[let go] '{new OurText(name)}' failed"); }
        Count++;
        notWalkingUntil = DateTime.UtcNow.AddSeconds(NotWalkingFor);
        Log.Event("let go", $"let go of everything ({new OurText(why)})");
    }
}
