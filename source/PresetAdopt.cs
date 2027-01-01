using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GrabbySlappy;

/// <summary>Brings the presets over from the settings file of the old internal name (GrabbySlappy.json) when the current one
/// (SlappyGrabby.json) has none - so a rename doesn't make them look gone. Only those lists; nothing else is touched.</summary>
internal static class PresetAdopt {
    private static readonly string[] Keys = { "HolePresets", "DpsPresets", "HolePresetLastByActor", "DpsPresetLastByActor", "SyncPairs", "AutoPairPrefs", "PairAudio" };

    // (the new file has no pairs yet, or only ones the old file had - so an earlier copy of the pairs doesn't stop the key coming back)
    private static bool PairsAreTheOldOnes(JsonObject current, JsonObject old) {
        if (current["SyncPairs"] is not JsonArray now || now.Count == 0) return true;
        var theirs = old["SyncPairs"] as JsonArray;
        if (theirs == null) return false;
        var oldUids = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var one in theirs) oldUids.Add(one?["Uid"]?.GetValue<string>() ?? string.Empty);
        foreach (var one in now) if (!oldUids.Contains(one?["Uid"]?.GetValue<string>() ?? string.Empty)) return false;
        return true;
    }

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
            // (your sync key, the same character's: the code you gave out before. Brought over with your pairs, when the new file has none)
            if (old["SyncKey"] is JsonValue oldKey && oldKey.GetValue<string>() is { Length: > 0 } syncKey &&
                (current["SyncOwner"]?.ToJsonString() ?? "0") is var owner && owner == (old["SyncOwner"]?.ToJsonString() ?? "0") &&
                current["SyncKey"]?.GetValue<string>() != syncKey && PairsAreTheOldOnes(current, old))
            {
                current["SyncKey"] = syncKey;
                changed = true;
            }
            foreach (var key in Keys) {
                if (old[key] is not { } from) continue;
                // (a list the current file has nothing in: the old file's whole list - your pairs, as they were)
                if (from is JsonArray whole && (current[key] is null || current[key] is JsonArray { Count: 0 })) {
                    current[key] = JsonNode.Parse(whole.ToJsonString());
                    changed = true;
                    continue;
                }
                if (from is JsonObject wholeMap && (current[key] is null || current[key] is JsonObject { Count: 0 })) {
                    current[key] = JsonNode.Parse(wholeMap.ToJsonString());
                    changed = true;
                    continue;
                }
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
