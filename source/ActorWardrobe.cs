using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GrabbySlappy;

/// <summary>What the mods that are on in a collection change about how characters look - so an actor with a collection of its
/// own can be dressed in any of it, not only in what it was made with. Reads each mod's meta.json (Penumbra's file version 4),
/// writes nothing. No game: the offline tests compile this file.</summary>
internal static class ActorWardrobe {
    private static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>Game path - file, for the mods on: folder, priority, the options picked by group. The higher priority wins, then
    /// the group's, then the options over what's always on. A mod that can't be read: left out.</summary>
    public static Dictionary<string, string> Files(string root, IEnumerable<(string Folder, int Priority, Dictionary<string, List<string>> Picked)> on) {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach(var (folder, _, picked) in on.OrderByDescending(m => m.Priority)) {
            var place = Path.Combine(root, folder);
            try {
                using var stream = File.OpenRead(Path.Combine(place, "meta.json"));
                using var meta = JsonDocument.Parse(stream, Lenient);
                foreach(var (path, local) in Of(meta.RootElement, picked)) files.TryAdd(path, Path.GetFullPath(Path.Combine(place, local.Replace('/', '\\'))));
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException or NotSupportedException) {
                // (gone, broken, or another layout)
            }
        }
        return files;
    }

    /// <summary>One mod's, the strongest first.</summary>
    internal static List<(string Path, string Local)> Of(JsonElement meta, Dictionary<string, List<string>> picked) {
        var found = new List<(string, string)>();
        if(Number(meta, "FileVersion") != 4) return found;
        foreach(var (group, _) in List(meta, "Groups").Select((g, i) => (g, i)).OrderByDescending(x => Number(x.g, "Priority")).ThenByDescending(x => x.i)) {
            var kind = Text(group, "Type");
            var options = List(group, "Options");
            var first = Whole(group, "DefaultSettings");
            var names = picked.TryGetValue(Text(group, "Name"), out var chosen) ? chosen
                : kind is "Single" or "" ? options.Skip((int)Math.Min(first, (ulong)Math.Max(options.Count - 1, 0))).Take(1).Select(o => Text(o, "Name")).ToList()
                : options.Where((_, i) => i < 64 && (first >> i & 1) != 0).Select(o => Text(o, "Name")).ToList();
            if(kind is "Single" or "") foreach(var option in options.Where(o => names.Contains(Text(o, "Name"))).Take(1)) Add(option);
            else if(kind == "Multi") foreach(var option in options.Where(o => names.Contains(Text(o, "Name"))).OrderByDescending(o => Number(o, "Priority"))) Add(option);
            else if(kind == "Combining") {
                // (every combination of its options has files of its own: by their bits)
                var bits = 0;
                for(var i = 0; i < options.Count && i < 30; i++) if(names.Contains(Text(options[i], "Name"))) bits |= 1 << i;
                var sets = List(group, "Containers");
                if(bits < sets.Count) Add(sets[bits]);
            }
        }
        if(meta.TryGetProperty("DefaultData", out var always)) Add(always);
        return found;

        void Add(JsonElement option) {
            if(option.ValueKind != JsonValueKind.Object || !option.TryGetProperty("Files", out var list) || list.ValueKind != JsonValueKind.Object) return;
            foreach(var file in list.EnumerateObject()) {
                var path = file.Name.Replace('\\', '/').Trim().TrimStart('/').ToLowerInvariant();
                if(IsLook(path) && file.Value.ValueKind == JsonValueKind.String && file.Value.GetString() is { Length: > 0 } local) found.Add((path, local));
            }
        }
    }

    // (bodies, faces, hair, gear, their skeletons - animations are lent apart)
    private static bool IsLook(string path) => path.StartsWith("chara/", StringComparison.Ordinal) && !path.Contains("/animation/", StringComparison.Ordinal);

    private static List<JsonElement> List(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().ToList() : new();
    private static string Text(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
    private static int Number(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : 0;
    private static ulong Whole(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out var n) ? n : 0;
}
