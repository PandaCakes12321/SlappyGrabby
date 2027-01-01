using System;

namespace GrabbySlappy;

/// <summary>(fork) Which part of the shaft a stroking hand covers: from a start to an end, 0 the base, 1 the tip. Asked for
/// by Fei. No start set (below 0): as before, by the amount alone, always up to the tip.</summary>
internal static class StrokeRange {
    internal const float Tip = 1.08f;        // (past the last joint: over the tip)
    internal const float Shortest = 0.05f;   // (the start and the end no closer than this)
    private const float UsualLowest = 0.36f; // (how low a hand gets on a shaft of the usual length)

    internal static bool IsSet(float low) => float.IsFinite(low) && low >= 0f;

    /// <summary>The start and end in order, in range, and apart.</summary>
    internal static (float Low, float High) Tidy(float low, float high) {
        low = float.IsFinite(low) ? Math.Clamp(low, 0f, 1f - Shortest) : 0f;
        high = float.IsFinite(high) ? Math.Clamp(high, 0f, 1f) : 1f;
        return (low, MathF.Max(high, low + Shortest));
    }

    /// <summary>Where the strokes turn, along the shaft. lowest: as far down as the hand goes; handWidth: how far two hands on
    /// the one shaft keep apart - the left above, the right below.</summary>
    internal static (float Bottom, float Top) Span(float low, float high, float amount, float lowest, float handWidth, bool two, int side) {
        if(!IsSet(low)) {
            var reach = Math.Clamp(amount, 0.1f, 1f) * 0.98f;
            if(two && side == 1) return (MathF.Max(lowest, MathF.Max(lowest + handWidth, Tip - reach) - handWidth), MathF.Max(lowest, Tip - handWidth));
            return (MathF.Max(two ? MathF.Min(lowest + handWidth, 0.9f) : lowest, Tip - reach), Tip);
        }
        (low, high) = Tidy(low, high);
        var from = two && side == 0 ? MathF.Min(lowest + handWidth, 0.9f) : lowest;
        var to = two && side == 1 ? MathF.Max(lowest + 0.05f, Tip - handWidth) : Tip;
        return (from + (to - from) * low, from + (to - from) * high);
    }

    /// <summary>Where the hand is, that far into its stroke (radians: 0 at the start).</summary>
    internal static float At(double phase, float bottom, float top) => bottom + (top - bottom) * (0.5f - 0.5f * MathF.Cos((float)phase));

    /// <summary>The start the amount comes to on a usual shaft (shown until one's set).</summary>
    internal static float LowOf(float amount) => Math.Clamp((Tip - Math.Clamp(amount, 0.1f, 1f) * 0.98f - UsualLowest) / (Tip - UsualLowest), 0f, 1f - Shortest);

    /// <summary>The amount for a range, strokes as long: how hard they count, and what a pair without ranges sees (up to the tip).</summary>
    internal static float AmountOf(float low, float high, float amount) {
        if(!IsSet(low)) return Math.Clamp(amount, 0.1f, 1f);
        (low, high) = Tidy(low, high);
        return Math.Clamp((high - low) * (Tip - UsualLowest) / 0.98f, 0.1f, 1f);
    }

    /// <summary>How much of a usual stroke's length these are: what's told by how far the hand moves goes by it, so short
    /// strokes are noticed too.</summary>
    internal static float Share(float span) => float.IsFinite(span) && span > 0f ? Math.Clamp(span / 0.5f, 0.03f, 1f) : 1f;
}
