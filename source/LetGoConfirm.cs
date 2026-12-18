using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace GrabbySlappy;

// (fork) The let go of all key asks first: a thin bar at the top middle of the screen - OK lets go of everything,
// Cancel (or Esc) keeps it all. The key pressed again counts as OK. /slappy stop and the STOP ALL button don't ask.
public sealed partial class Plugin {
    private bool letGoAsking;
    private int letGoAskedFrame;

    private void DrawLetGoConfirm() {
        if(!letGoAsking) return;
        if(!config.Enabled || !config.ConfirmLetGo) { letGoAsking = false; return; }
        var s = ImGuiHelpers.GlobalScale;
        var view = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(new Vector2(view.Pos.X + view.Size.X / 2, view.Pos.Y + view.Size.Y * 0.18f), ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowBgAlpha(0.92f);
        if(ImGui.GetFrameCount() == letGoAskedFrame + 1) ImGui.SetNextWindowFocus();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10 * s, 6 * s));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 6 * s);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoCollapse;
        if(ImGui.Begin("##slappyletgoconfirm", flags)) {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Let go of everything?");
            ImGui.SameLine(0, 12 * s);
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.25f, 0.25f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.9f, 0.32f, 0.32f, 1f));
            var ok = ImGui.Button("OK##letgook", new Vector2(56 * s, 0));
            ImGui.PopStyleColor(2);
            ImGui.SameLine(0, 6 * s);
            var cancel = ImGui.Button("Cancel##letgocancel", new Vector2(64 * s, 0)) || (ImGui.GetFrameCount() > letGoAskedFrame + 1 && ImGui.IsKeyPressed(ImGuiKey.Escape));
            if(ok) { letGoAsking = false; LetGoOfEverything("let go key (confirmed)"); }
            else if(cancel) letGoAsking = false;
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}
