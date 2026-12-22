using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace GrabbySlappy;

public sealed partial class Plugin {
    // (fork) what's in the DPS settings window: the original's fold-out bars, each lit while in use, with its own Reset
    private sealed partial class OptionsWindow {
        private int openSection = -1;      // (a section asked for from elsewhere: unfolded and scrolled to as it's next drawn)

        private bool BarMatches(string id, bool changed) {
            if(modifiedDps && !changed) return false;
            if(string.IsNullOrWhiteSpace(dpsQuery)) return true;
            var words = dpsQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach(var o in Catalog) if(o.Page == Page.DPS && o.Id == id && Matches(o.Index, words)) return true;
            return false;
        }

        private void DrawDpsView() {
            var c = plugin.config;
            if(plugin.CapturingKey != 0 || plugin.CaptureMouseGuard > 0) plugin.settingsWindow.UpdateKeyCapture(c);
            var changed = false;
            var width = ImGui.GetContentRegionAvail().X;
            var gap = ImGui.GetStyle().ItemSpacing.X;

            // whose settings, then the presets - the test toy at their right
            plugin.FollowGposeTarget();
            plugin.DrawGposeProfilePicker(Scale);
            var rowAt = ImGui.GetCursorScreenPos();
            const string toy = "Test Toy";
            var toySize = new Vector2(ImGui.CalcTextSize(toy).X + 36 * Scale, ImGui.GetFrameHeight());
            changed |= plugin.DpsPresetsBar(Scale, MathF.Max(40 * Scale, width - toySize.X - PresetSaveWidth - gap * 3) / Scale, false);
            var under = ImGui.GetCursorScreenPos();
            ImGui.SetCursorScreenPos(new Vector2(rowAt.X + width - toySize.X, rowAt.Y));
            var toyOn = plugin.dpsPropOn;
            if(SettingsWindow.ToyButton("dpssettingstoy", toy, toySize, toyOn)) plugin.dpsPropOn = !toyOn;
            if(ImGui.IsItemHovered()) PluginTip.Text(toyOn ? "Put the test toy away" : "A toy only you see, to check your positions. Its settings show below while it's out.");
            ImGui.SetCursorScreenPos(new Vector2(rowAt.X, MathF.Max(under.Y, rowAt.Y + toySize.Y + ImGui.GetStyle().ItemSpacing.Y)));
            DpsSearchBox(width);
            ImGui.Spacing();

            if(ImGui.BeginChild("##dpssections", Vector2.Zero, false)) {
                SettingsWindow.DpsHeaderStyle(true);
                ImGui.PushItemWidth(MathF.Min(200 * Scale, MathF.Max(60 * Scale, width - 120 * Scale)));
                try {
                    changed |= BehaviorBar(c);
                    if(BarMatches("Holes", false) && ImGui.CollapsingHeader("Hole positions###dpsholesbar")) {
                        ImGui.Indent();
                        changed |= HolesEditor();
                        ImGui.Unindent();
                    }
                    changed |= DpsResults(c);
                } finally {
                    ImGui.PopItemWidth();
                    SettingsWindow.DpsHeaderStyle(false);
                }
            }
            ImGui.EndChild();
            if(changed) savePending = true;
            // Sliders update live. Persist the final value once when the drag ends.
            if(!ImGui.IsMouseDown(ImGuiMouseButton.Left)) FlushChanges();
        }

        /// <summary>The on / off ones: when the window opens, aligning, limbs on NPCs - always yours, never an actor's.</summary>
        private bool BehaviorBar(Settings c) {
            var any = false;
            foreach(var o in Catalog) if(o.Page == Page.DPS && o.Kind == Control.Toggle && BarMatches(o.Id, IsModified(o, c))) { any = true; break; }
            if(!any || !ImGui.CollapsingHeader("Behavior###dpsbehaviorbar", ImGuiTreeNodeFlags.DefaultOpen)) return false;
            var changed = false;
            ImGui.Indent();
            if(plugin.EditingAnActor) ImGui.TextDisabled("Always your own, not the actor's.");
            foreach(var o in Catalog) {
                if(o.Page != Page.DPS || o.Kind != Control.Toggle || !BarMatches(o.Id, IsModified(o, c))) continue;
                var on = o.Read!(c) != 0;
                if(UiToggle($"{o.Title}##bar{o.Id}", ref on)) { o.Write!(c, on ? 1 : 0); changed = true; }
                if(ImGui.IsItemHovered()) PluginTip.Text(o.Tip.Length > 0 ? o.Description + "\n" + o.Tip : o.Description);
            }
            ImGui.Unindent();
            return changed;
        }
    }
}
