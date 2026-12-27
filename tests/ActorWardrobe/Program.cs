using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GrabbySlappy;

var failed = 0;
void Same(string expected, string got, string what) { if(expected == got) return; failed++; Console.WriteLine($"{what}: expected {expected}, got {got}"); }

var root = Path.Combine(Path.GetTempPath(), $"wardrobe_{Guid.NewGuid():N}");
void Mod(string folder, string json) { Directory.CreateDirectory(Path.Combine(root, folder)); File.WriteAllText(Path.Combine(root, folder, "meta.json"), json); }
try {
    const string top = "chara/equipment/e0001/model/c0201e0001_top.mdl", hat = "chara/equipment/e0001/model/c0201e0001_met.mdl";
    Mod("dress", $$"""
        { "FileVersion": 4, "Name": "Dress",
          "DefaultData": { "Files": { "{{top}}": "always/top.mdl", "{{hat}}": "always/hat.mdl", "chara/human/c0801/animation/a0001/bt_common/emote/hug.pap": "hug.pap", "ui/icon/1.tex": "1.tex" } },
          "Groups": [
            { "Name": "Kind", "Type": "Single", "DefaultSettings": 1, "Options": [ { "Name": "Long", "Files": { "{{top}}": "long/top.mdl" } }, { "Name": "Short", "Files": { "{{top}}": "short/top.mdl" } } ] },
            { "Name": "Bits", "Type": "Multi", "DefaultSettings": 0, "Options": [ { "Name": "Low", "Priority": 0, "Files": { "chara/a.tex": "low.tex" } }, { "Name": "High", "Priority": 1, "Files": { "chara/a.tex": "high.tex" } } ] },
            { "Name": "Both", "Type": "Combining", "DefaultSettings": 0, "Options": [ { "Name": "A" }, { "Name": "B" } ], "Containers": [ {}, { "Files": { "chara/c.tex": "a.tex" } }, {}, { "Files": { "chara/c.tex": "ab.tex" } } ] } ] }
        """);
    Mod("other", $$"""{ "FileVersion": 4, "DefaultData": { "Files": { "{{top}}": "top.mdl", "Chara\\B.tex": "b.tex" } } }""");
    Mod("old", $$"""{ "FileVersion": 3, "DefaultData": { "Files": { "chara/old.tex": "old.tex" } } }""");
    Mod("broken", "{ nonsense");
    string Of(params (string, int, Dictionary<string, List<string>>)[] on) => string.Join(" ", ActorWardrobe.Files(root, on).OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => Path.GetFileName(f.Key) + "=" + Path.GetRelativePath(root, f.Value).Replace('\\', '/')));
    var none = new Dictionary<string, List<string>>();
    Same("c0201e0001_met.mdl=dress/always/hat.mdl c0201e0001_top.mdl=dress/short/top.mdl", Of(("dress", 0, none)), "the author's picks, over what's always on - no animations, no icons");
    Same("a.tex=dress/high.tex c.tex=dress/ab.tex c0201e0001_met.mdl=dress/always/hat.mdl c0201e0001_top.mdl=dress/long/top.mdl",
        Of(("dress", 0, new() { ["Kind"] = ["Long"], ["Bits"] = ["Low", "High"], ["Both"] = ["A", "B"] })), "the picked ones");
    Same("b.tex=other/b.tex c0201e0001_met.mdl=dress/always/hat.mdl c0201e0001_top.mdl=other/top.mdl", Of(("dress", 1, none), ("other", 2, none)), "the higher priority wins");
    Same("c0201e0001_top.mdl=dress/short/top.mdl", string.Join(" ", Of(("other", 1, none), ("dress", 2, none)).Split(' ').Where(f => f.Contains("top"))), "whichever is named first");
    Same("", Of(("old", 0, none), ("broken", 0, none), ("gone", 0, none)), "what can't be read is left out");
} finally { Directory.Delete(root, true); }
Console.WriteLine(failed == 0 ? "all right" : $"{failed} failed");
return failed;
