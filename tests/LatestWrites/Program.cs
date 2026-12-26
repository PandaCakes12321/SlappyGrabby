using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace GrabbySlappy.Tests;

// The settings written off the game's thread (source/LatestWrites.cs): nobody kept waiting, the newest always the last one written. No game needed.
internal static class Program {
    private static int failed;

    private static void Check(string what, bool ok, object? saw = null) {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(saw == null ? "" : $": {saw}")}");
        if(!ok) failed++;
    }

    private static int Main() {
        var wrong = new List<string>();
        var writes = new LatestWrites((name, _) => { lock(wrong) wrong.Add(name); });
        var wait = TimeSpan.FromSeconds(10);
        Check("nothing asked for: nothing to wait for", writes.Settle(TimeSpan.Zero));
        {
            int frame = Environment.CurrentManagedThreadId, on = 0;
            var took = Stopwatch.StartNew();
            writes.Put("a", () => { on = Environment.CurrentManagedThreadId; Thread.Sleep(150); });
            Check("the frame isn't held up", took.ElapsedMilliseconds < 75, $"{took.ElapsedMilliseconds} ms of 150");
            Check("not done yet: said so", !writes.Settle(TimeSpan.Zero));
            Check("waited for, and done off the game's thread", writes.Settle(wait) && on != 0 && on != frame);
        }
        {
            var done = new List<string>();
            using var go = new ManualResetEventSlim();
            writes.Put("first", () => { go.Wait(); done.Add("first"); });
            Thread.Sleep(30);
            for(var i = 0; i < 100; i++) { var n = i; writes.Put("settings", () => done.Add($"settings {n}")); }
            writes.Put("other", () => done.Add("other"));
            go.Set();
            Check("a hundred asked for meanwhile: the newest written, once, the others too", writes.Settle(wait) && done.SequenceEqual(new[] { "first", "settings 99", "other" }), string.Join(", ", done));
        }
        {
            var there = 0;
            writes.Put("bad", () => throw new InvalidOperationException());
            writes.Put("good", () => there++);
            Check("one that fails is told of, the next is written all the same", writes.Settle(wait) && there == 1 && wrong.SequenceEqual(new[] { "bad" }));
        }
        {
            int last = -1, now = 0, most = 0;
            for(var i = 0; i < 20000; i++) {
                var n = i;
                writes.Put("settings", () => { most = Math.Max(most, Interlocked.Increment(ref now)); last = n; Interlocked.Decrement(ref now); });
                if(i % 1000 == 0 && (!writes.Settle(wait) || last != n)) { Check("settled: the newest is there", false, $"{last} of {n}"); break; }
            }
            Check("twenty thousand: the last one is what's kept, never two at once", writes.Settle(wait) && last == 19999 && most == 1, last);
        }
        Console.WriteLine(failed == 0 ? "all right" : $"{failed} FAILED");
        return failed == 0 ? 0 : 1;
    }
}
