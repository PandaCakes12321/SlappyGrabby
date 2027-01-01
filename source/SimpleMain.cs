using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace GrabbySlappy;

// (fork) The simple main window - the one people see first. Plain ImGui widgets: the on/off switch, RIGHT NOW with STOP ALL,
// then foldable sections of buttons. Every button runs the same /slappy command it names, so what it does is what the
// command does. The classic layout (Settings > General: Classic main window) is the upstream one.
internal sealed class SimpleMain(Settings config, Action save, Action<string> run, Func<bool> handsBusy, Action drawSync, Func<int> pairsNear) {
    private static float S => ImGuiHelpers.GlobalScale;
    private bool togetherOpen = true, funOpen = true, characterOpen = true, dpsOpen = true, syncOpen = true;
    private bool dpsGive = true;   // (the DPS grid: true - you give; false - you receive)

    private static readonly string[] DpsSpots = { "pussy", "butthole", "mouth", "lhand", "rhand", "tits" };
    private static readonly string[] DpsLabels = { "Pussy", "Butthole", "Mouth", "Left hand", "Right hand", "Tits" };

    private readonly (string Label, string Command, string Tip)[] together = {
        ("Hold Hands", "hold", "Your target's hand taken (within 5 m) - their hand again: let go. Nobody targeted: let go of everything in your hands.  (/slappy hold)"),
        ("Carry", "carry", "Pick up your target (stand right by them) - a pair, who's asked first, or an NPC.  (/slappy carry)"),
        ("Kiss Target", "kiss target", "A short kiss on your target, right by you - a pair is asked first, unless they always allow it.  (/slappy kiss target)"),
        ("Hug", "hug", "Your arms round your target, from wherever you stand by them - again: let go.  (/slappy hug)"),
        ("Leash", "leash", "Pick a leash and take it in your hands.  (/slappy leash)"),
        ("Tail", "tail", "Grab your target by the tail and drag them along - use again to let go.  (/slappy tail)"),
    };
    private readonly (string Label, string Command, string Tip)[] fun = {
        ("Fight", "fight", "A fight with your target - or the fight's menu.  (/slappy fight)"),
        ("Phone", "phone", "A phone in your hand - selfies, the back camera, or watch yourself hold it.  (/slappy phone)"),
        ("Dangle", "dangle", "Which of your limbs hang loose.  (/slappy dangle)"),
        ("Toys", "toys", "Toys to hold in either hand - pick, put away, and see the toys on your target.  (/slappy toys)"),
        ("Balloon", "balloon", "Your target on a string, floating above your hand like a balloon.  (/slappy balloon)"),
    };
    private readonly (string Label, string Command, string Tip)[] character = {
        ("Face", "face", "Pick an idle face - worn out of a DPS. Pairs near you see it too.  (/slappy face)"),
        ("Signs", "signs", "Raise either hand or both and make a sign.  (/slappy signs)"),
        ("RP Props", "props", "Drinks, smokes, flowers, a microphone, a camera: hold them and use them.  (/slappy props)"),
    };

    internal void Draw() {
        var changed = false;
        ImGui.TextColored(Look.Soft, "Slappy & Grabby");
        ImGui.SameLine();
        var enabled = config.Enabled;
        if(ImGui.Checkbox("On##simpleon", ref enabled)) { config.Enabled = enabled; changed = true; }
        ImGui.SameLine();
        if(ImGui.Button("Settings##simple")) run("settings");
        ImGui.SameLine();
        if(ImGui.Button("Help##simple")) run("intro");
        ImGui.SameLine();
        if(ImGui.Button("Classic##simple")) { config.ClassicMainWindow = true; changed = true; }
        ImGui.Separator();

        ImGui.BeginDisabled(!config.Enabled);
        RightNow();
        ImGui.Spacing();
        if(Section("Together", "Together", Look.Coral, ref togetherOpen)) { Hint("Target someone first - these act on your target. Pairs are asked before anything happens, unless they always allow you."); Grid("together", together, Look.Coral); }
        if(Section("Fun", "Fun", Look.Teal, ref funOpen)) Grid("fun", fun, Look.Teal);
        if(Section("Character", "Character", Look.Violet, ref characterOpen)) Grid("character", character, Look.Violet);
        if(Section("DPS", "Dynamic Penetration System (18+)", Look.Amber, ref dpsOpen)) Dps();
        if(Section("Sync", $"Sync ({pairsNear()} near)", Look.Sky, ref syncOpen)) drawSync();
        ImGui.EndDisabled();

        if(changed) save();
    }

    private void RightNow() {
        ImGui.TextColored(Look.Coral, "RIGHT NOW");
        var busy = handsBusy();
        ImGui.SameLine(ImGui.GetContentRegionAvail().X - 130 * S);
        if(ImGui.Button("STOP ALL##simplestop", new Vector2(130 * S, 0))) run("stop");
        if(ImGui.IsItemHovered()) PluginTip.Text("Everything stops: every hand lets go, your leashes come back into your hands, you put down whoever you carry, all DPS ends, the phone goes away, your limbs stop dangling, you leave a fight.  (/slappy stop)");
        ImGui.TextColored(busy ? Look.Soft : Look.Muted, busy ? "Hands are busy - STOP ALL lets them go." : "Nothing going on. Target someone and pick something below.");
    }

    private bool Section(string id, string title, Vector4 accent, ref bool open) {
        ImGui.PushStyleColor(ImGuiCol.Header, accent * new Vector4(0.35f, 0.35f, 0.35f, 1f));
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, accent * new Vector4(0.5f, 0.5f, 0.5f, 1f));
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, accent * new Vector4(0.6f, 0.6f, 0.6f, 1f));
        ImGui.SetNextItemOpen(open, ImGuiCond.Always);
        var now = ImGui.CollapsingHeader($"{title}###section{id}");
        ImGui.PopStyleColor(3);
        open = now;
        return open;
    }

    /// <summary>Buttons in as many columns as fit, all the same width - each runs its command.</summary>
    private void Grid(string id, (string Label, string Command, string Tip)[] tiles, Vector4 accent) {
        var style = ImGui.GetStyle();
        var avail = ImGui.GetContentRegionAvail().X;
        var least = 110 * S;
        var columns = Math.Clamp((int)MathF.Floor((avail + style.ItemSpacing.X) / (least + style.ItemSpacing.X)), 1, tiles.Length);
        var width = (avail - style.ItemSpacing.X * (columns - 1)) / columns;
        var height = ImGui.GetFrameHeight() * 1.7f;
        for(var i = 0; i < tiles.Length; i++) {
            var t = tiles[i];
            if(i % columns != 0) ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, accent * new Vector4(0.45f, 0.45f, 0.45f, 1f));
            if(ImGui.Button($"{t.Label}##{id}{i}", new Vector2(width, height))) { Log.Event("simple", $"button {t.Label}: /slappy {t.Command}"); run(t.Command); }
            ImGui.PopStyleColor();
            if(ImGui.IsItemHovered()) PluginTip.Text(t.Tip);
        }
        ImGui.Spacing();
    }

    private void Dps() {
        Hint("For pairs who've agreed to it. Give: your pair's hand or part on you. Receive: your hand on your target. Click a spot again to stop.");
        if(ImGui.RadioButton("Give##dpsgive", dpsGive)) dpsGive = true;
        ImGui.SameLine();
        if(ImGui.RadioButton("Receive##dpsrecv", !dpsGive)) dpsGive = false;
        ImGui.SameLine();
        if(ImGui.Button("DPS window##dpswin")) run("dps");
        var bottom = !dpsGive;
        var grid = new (string Label, string Command, string Tip)[DpsSpots.Length];
        for(var k = 0; k < DpsSpots.Length; k++)
            // (the command's own text, without "/slappy": the command runs as typed after it)
            grid[k] = (DpsLabels[k], (bottom ? "bot " : "top ") + DpsSpots[k], bottom ? $"Your target's into your {DpsLabels[k].ToLowerInvariant()}." : $"Yours into your target's {DpsLabels[k].ToLowerInvariant()}.");
        var accent = bottom ? Look.Violet : Look.Amber;
        for(var k = 0; k < grid.Length; k++) {
            if(k % 3 != 0) ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, accent * new Vector4(0.45f, 0.45f, 0.45f, 1f));
            if(ImGui.Button($"{grid[k].Label}##dpsspot{k}", new Vector2(MathF.Max(120 * S, (ImGui.GetContentRegionAvail().X - 12 * S) / 3), 0))) run(grid[k].Command);
            ImGui.PopStyleColor();
            if(ImGui.IsItemHovered()) PluginTip.Text(grid[k].Tip + $"  (/slappy {grid[k].Command})");
        }
        ImGui.Spacing();
    }

    private static void Hint(string text) {
        ImGui.PushTextWrapPos();
        ImGui.TextColored(Look.Muted, text);
        ImGui.PopTextWrapPos();
    }
}
