using System;
using System.IO;

namespace GrabbySlappy;

/// <summary>Grabs' own log file (grab_log.txt beside the settings): each reason a grab misses and each grab that starts, with the time.
/// The same line isn't written twice in a row.</summary>
internal static class GrabLogFile {
    private static string last = string.Empty;
    private static readonly object gate = new();

    /// <summary>The config folder: set once when the plugin starts (the same place as the settings).</summary>
    internal static string? Folder;

    internal static void Note(string text) {
        if (Folder is not { Length: > 0 } folder || text.Length == 0) return;
        lock (gate) {
            if (text == last) return;
            last = text;
            try {
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, "grab_log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {text}{Environment.NewLine}");
            } catch (Exception) {
                // (the log is only a log: it never stops a grab)
            }
        }
    }
}
