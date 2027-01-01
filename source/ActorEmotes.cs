using System;
using System.Collections.Generic;

namespace GrabbySlappy;

// (fork) The emotes and expressions a spawned actor can be put in, each with its icon: an emote's body animation, an expression's
// facial one. Read from the game's emote sheet the first time it's asked for, then kept.
internal sealed class ActorEmotes(Func<IEnumerable<Lumina.Excel.Sheets.Emote>> sheet) {
    internal readonly record struct Pick(string Name, ushort Timeline, uint Icon);

    private List<Pick>? emotes, expressions;

    /// <summary>The emotes, A to Z: their body animation.</summary>
    internal IReadOnlyList<Pick> Emotes => emotes ??= Read(expression: false);

    /// <summary>The expressions, A to Z: their facial animation.</summary>
    internal IReadOnlyList<Pick> Expressions => expressions ??= Read(expression: true);

    private List<Pick> Read(bool expression) {
        var list = new List<Pick>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var emote in sheet()) {
            var name = emote.Name.ExtractText();
            if(name.Length == 0 || seen.Contains(name) || (emote.EmoteCategory.RowId == 3) != expression) continue;
            foreach(var t in emote.ActionTimeline) {
                if(t.RowId == 0 || t.RowId > ushort.MaxValue || t.ValueNullable is not { } row) continue;
                var facial = row.Key.ExtractText().StartsWith("facial/", StringComparison.Ordinal);
                if(facial != expression) continue;
                seen.Add(name);
                list.Add(new Pick(name, (ushort)t.RowId, (uint)emote.Icon));
                break;
            }
        }
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return list;
    }
}
