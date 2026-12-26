using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GrabbySlappy;

/// <summary>What's to be written, each by a name, off the game's thread and one after another. Asked for again before its turn's come: only the newest is
/// written. Nothing asked for is left out - Settle waits for all of it (unloading). No game in here (tests/LatestWrites).</summary>
internal sealed class LatestWrites(Action<string, Exception> failed) {
    private readonly object gate = new();
    private readonly List<(string Name, Action Work)> waiting = new();
    private Task running = Task.CompletedTask;
    private bool busy;

    internal void Put(string name, Action work) {
        lock(gate) {
            var at = waiting.FindIndex(w => w.Name == name);
            if(at >= 0) waiting[at] = (name, work);
            else waiting.Add((name, work));
            if(busy) return;
            busy = true;
            running = Task.Run(Run);
        }
    }

    private void Run() {
        while(true) {
            (string Name, Action Work) next;
            lock(gate) {
                if(waiting.Count == 0) { busy = false; return; }
                next = waiting[0];
                waiting.RemoveAt(0);
            }
            try { next.Work(); } catch(Exception ex) { try { failed(next.Name, ex); } catch(Exception) { } }
        }
    }

    /// <summary>Till all that's been asked for is written. False: it still isn't.</summary>
    internal bool Settle(TimeSpan wait) {
        Task now;
        lock(gate) now = running;
        return now.Wait(wait);
    }
}
