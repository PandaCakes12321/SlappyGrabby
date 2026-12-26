using System;

namespace GrabbySlappy.Tests;

// What Slappy tells a plugin that plays the animation: how far ahead it is by the DPS speed and the climax (source/AnimPace.cs). No game needed.
internal static class Program {
    private static int failed;

    private static void Near(string what, double expected, double saw) {
        var ok = Math.Abs(expected - saw) < 1e-4;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}: {saw:0.####}{(ok ? "" : $", not {expected:0.####}")}");
        if(!ok) failed++;
    }

    private static int Main() {
        var pace = new AnimPace();
        for(var t = 0.0; t < 100; t += 0.017) pace.Set(1f, t);
        Near("100%: never ahead", 0, pace.At(100).Ahead);
        pace.Set(2f, 100);
        Near("200% for 3 s: 3 s ahead", 3, pace.At(103).Ahead);
        Near("...asked again at once: the same", 3, pace.At(103).Ahead);
        pace.Set(0.5f, 103);
        Near("then 50% for 4 s: 2 s of it lost again", 1, pace.At(107).Ahead);
        Near("the speed told", 0.5, pace.At(107).Rate);
        // (held: the other plugin's time and this together stand still - but for the push)
        pace.Hold(0, 107);
        double now = 107, stood = now + pace.At(now).Ahead, pushed = 0;
        for(var i = 1; i <= 300; i++) {
            now += 0.016;
            var push = 0.1 * Math.Sin(i * 0.1);
            pace.Hold(push - pushed, now);
            pushed = push;
            if(i % 100 == 0) Near($"held, frame {i}: only the push", stood + push, now + pace.At(now).Ahead);
        }
        pace.Set(float.NaN, now);
        Near("a speed that's none: 100%", 1, pace.At(now).Rate);
        var before = pace.At(now).Ahead;
        Near("time going back: nothing lost", before, pace.At(now - 5).Ahead);
        Console.WriteLine(failed == 0 ? "all right" : $"{failed} FAILED");
        return failed == 0 ? 0 : 1;
    }
}
