using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GrabbySlappy;

/// <summary>Brings the presets over from the settings file of the old internal name (GrabbySlappy.json) when the current one
/// (SlappyGrabby.json) has none - so a rename doesn't make them look gone. Only those lists; nothing else is touched.</summary>
internal static class PresetAdopt {
    private static readonly string[] Keys = { "HolePresets", "DpsPresets", "HolePresetLastByActor", "DpsPresetLastByActor" };

    internal static void FromOldName(string currentPath) {
        try {
            var folder = Path.GetDirectoryName(currentPath);
            if (folder == null) return;
            var oldPath = Path.Combine(folder, "GrabbySlappy.json");
            if (!File.Exists(oldPath) || Path.GetFullPath(oldPath) == Path.GetFullPath(currentPath)) return;
            if (JsonNode.Parse(File.ReadAllText(oldPath)) is not JsonObject old) return;
            var current = File.Exists(currentPath) ? JsonNode.Parse(File.ReadAllText(currentPath)) as JsonObject : new JsonObject();
            if (current == null) return;
            var changed = false;
            foreach (var key in Keys) {
                if (old[key] is not { } from) continue;
                if (from is JsonArray theirs && current[key] is JsonArray ours) {
                    // (the presets by name: any the current file doesn't have yet are added - nothing of its own is replaced)
                    var names = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var one in ours) names.Add(one?["Name"]?.GetValue<string>() ?? string.Empty);
                    foreach (var one in theirs) {
                        var name = one?["Name"]?.GetValue<string>() ?? string.Empty;
                        if (name.Length == 0 || !names.Add(name)) continue;
                        ours.Add(JsonNode.Parse(one!.ToJsonString()));
                        changed = true;
                    }
                } else if (from is JsonObject theirMap && current[key] is JsonObject ourMap) {
                    foreach (var kv in theirMap) {
                        if (ourMap.ContainsKey(kv.Key)) continue;
                        ourMap[kv.Key] = JsonNode.Parse(kv.Value?.ToJsonString() ?? "null");
                        changed = true;
                    }
                } else if (current[key] == null) {
                    current[key] = JsonNode.Parse(from.ToJsonString());
                    changed = true;
                }
            }
            if (changed) File.WriteAllText(currentPath, current.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        } catch (Exception) {
            // (never breaks the settings: the plugin reads what's there)
        }
    }
}
