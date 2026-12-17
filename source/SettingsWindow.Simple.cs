using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

// The simple main window: plain ImGui widgets that size themselves the normal way. The window resizes like any other
// Dalamud window (with a scrollbar when needed); only Dalamud's own global UI scale changes how big things are drawn.
public sealed partial class Plugin {
    internal sealed partial class SettingsWindow {
        private static float S => ImGuiHelpers.GlobalScale;
        private bool drewClassic;   // (the classic layout drawn last frame: it sized the window itself)

        /// <summary>The Together buttons, shared by both layouts.</summary>
        private (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[] TogetherTiles() => new (string, FontAwesomeIcon, string, bool, Action, string)[] {
            ("hold", FontAwesomeIcon.HandHoldingHeart, "Hold Hands", plugin.AnyHandHeld(), plugin.HoldCommand, "Your target's hand taken (within 5 m) - their hand again: let go. Nobody targeted: let go of everyone.  (/slappy hold)"),
            ("carry", FontAwesomeIcon.PeopleCarry, "Carry", plugin.carries.Count > 0, () => plugin.CarryCommand(), "Pick up your target (stand right by them) - a pair, who's asked first, or an NPC. Up to four at once.\nOn someone you carry: puts them down. Nobody targeted: the list of who you carry.  (/slappy carry)"),
            ("kiss", FontAwesomeIcon.Kiss, "Kiss Target", plugin.kissTimedOn != 0, plugin.KissTargetCommand, "A short kiss on your target, right by you - a pair is asked first, unless they always allow you.  (/slappy kiss target)"),
            ("hug", FontAwesomeIcon.Heart, "Hug", plugin.hugOn != 0, plugin.HugCommand, "Your arms round your target, from wherever you stand by them - again: let go.  (/slappy hug)"),
            ("leash", FontAwesomeIcon.Link, "Leash", plugin.leashLines.Count > 0 || plugin.leashCarry, () => plugin.LeashCommand(null), "Pick a leash and take it in your hands, then hold Ctrl or Alt and click someone close to clip it on.  (/slappy leash)"),
        };

        /// <summary>The Fun buttons, shared by both layouts.</summary>
        private (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[] FunTiles() => new (string, FontAwesomeIcon, string, bool, Action, string)[] {
            ("fight", FontAwesomeIcon.FistRaised, "Fight", plugin.fightOn, () => plugin.FightCommand(string.Empty), "A fight with your target - or the fight's menu.  (/slappy fight)"),
            ("phone", FontAwesomeIcon.MobileAlt, "Phone", plugin.phoneUp, plugin.PhoneCommand, "A phone in your hand - selfies, the back camera, or watch yourself hold it. Very unfinished!  (/slappy phone)"),
            ("dangle", FontAwesomeIcon.Feather, "Dangle", (plugin.config.DangleParts & LooseAll) != 0, plugin.dangleWindow.Toggle, "Which of your limbs hang loose.  (/slappy dangle)"),
            ("balloon", BalloonIcon, "Balloon", plugin.leashLines.Exists(l => l.Balloon), plugin.BalloonButton, "Your target on a string, floating above your hand like a balloon - an NPC or a pair. Nobody targeted: the Balloons window.  (/slappy balloon)"),
        };

        private void SimplePreDraw() {
            Flags = ImGuiWindowFlags.None;
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(340, 260), MaximumSize = new Vector2(4000, 4000) };
            foldHoveredBefore = foldHovered;
            foldHovered = null;
        }

        private void DrawSimple() {
            var config = plugin.config;
            var changed = false;
            zoom = 1f;
            // (just switched from the classic layout, which sized the window itself: a sensible size once)
            if(drewClassic) { ImGui.SetWindowSize(new Vector2(520, 560) * S, ImGuiCond.Always); drewClassic = false; }
            if(plugin.CapturingKey != 0 && ImGui.GetFrameCount() != keysDrawnFrame) { plugin.CaptureGuardTick(); CaptureKey(config); }
            if(!string.IsNullOrEmpty(plugin.hookProblem)) {
                ImGui.PushTextWrapPos();
                ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), plugin.hookProblem);
                ImGui.PopTextWrapPos();
                ImGui.Spacing();
            }

            changed |= SimpleHeader();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.BeginDisabled(!config.Enabled);
            SimpleRightNow();
            ImGui.Spacing();

            if(ImGui.BeginTabBar("##simpletabs")) {
                if(ImGui.BeginTabItem("Together")) {
                    Hint("Target someone first - these act on your target. Pairs are asked before anything happens, unless they always allow you.");
                    ButtonGrid("together", TogetherTiles(), CoralLit);
                    ImGui.Spacing();
                    Hint("Grabbing and slapping need no button: hold your grab key (Alt by default) and click someone's body. A quick click slaps, holding grabs.");
                    ImGui.EndTabItem();
                }
                if(ImGui.BeginTabItem("Fun")) {
                    Hint("Extras for you and your target. Hover any button to see what it does.");
                    ButtonGrid("fun", FunTiles(), TealLit);
                    ImGui.EndTabItem();
                }
                if(ImGui.BeginTabItem("DPS (18+)")) {
                    changed |= SimpleDps();
                    ImGui.EndTabItem();
                }
                if(ImGui.BeginTabItem("Sync")) {
                    changed |= SimpleSync();
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
            ImGui.Spacing();
            Hint("Right-click any action button to see or set its keybind and copy its chat command.");
            ImGui.EndDisabled();

            if(changed) plugin.Save();
        }

        /// <summary>The on/off switch and the buttons to the other windows.</summary>
        private bool SimpleHeader() {
            var config = plugin.config;
            var changed = false;
            var on = config.Enabled;
            if(ImGui.Checkbox("Plugin on", ref on)) { config.Enabled = on; changed = true; }
            Tip($"Turns the whole plugin on or off.  (/slappy on | off)\nVersion {BuildVersion}");

            // (the other windows: plain buttons, right-aligned, wrapping under the switch if the window is narrow)
            var buttons = new (string Label, Action Do, string Tip)[] {
                ("Settings", plugin.optionsWindow.Toggle, "Consent, undress, sound, kissing, hand holding and everything else.  (/slappy settings)"),
                ("Keybinds", plugin.optionsWindow.ShowKeys, "Your keys, and when each one works."),
                ("Stats", plugin.statsWindow.Toggle, "Your stats."),
                ("Help", () => plugin.introWindow.IsOpen = true, "The introduction: how grabbing, slapping and the rest work.  (/slappy intro)"),
                ("Classic look", () => { config.ClassicMainWindow = true; plugin.Save(); }, "Switch this window back to the original card layout (it zooms when you resize it)."),
            };
            var style = ImGui.GetStyle();
            var width = 0f;
            foreach(var b in buttons) width += ImGui.CalcTextSize(b.Label).X + style.FramePadding.X * 2 + style.ItemSpacing.X;
            if(plugin.IsDev()) width += ImGui.CalcTextSize("Dev").X + style.FramePadding.X * 2 + style.ItemSpacing.X;
            ImGui.SameLine();
            var right = ImGui.GetContentRegionAvail().X - width + style.ItemSpacing.X;
            if(right > 0) ImGui.SameLine(ImGui.GetCursorPosX() + right);
            else ImGui.NewLine();
            if(plugin.IsDev()) {
                if(ImGui.Button("Dev")) plugin.devWindow.Toggle();
                Tip("Dev tools");
                ImGui.SameLine();
            }
            for(var i = 0; i < buttons.Length; i++) {
                if(i > 0) ImGui.SameLine();
                if(ImGui.Button(buttons[i].Label + "##hdr")) buttons[i].Do();
                Tip(buttons[i].Tip);
            }
            return changed;
        }

        /// <summary>What's going on right now (each with its own end button) and STOP ALL.</summary>
        private void SimpleRightNow() {
            var config = plugin.config;
            ImGui.TextColored(Coral, "Right now");
            plugin.layoutLeft = ImGui.GetCursorPosX() - CardInset;
            plugin.layoutWidth = ImGui.GetContentRegionAvail().X;
            nowRight = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            var anything = false;
            anything |= NowHands();
            if(plugin.KissingNow(out var kissed)) { if(NowRow(FontAwesomeIcon.Kiss, "Kiss", plugin.NameOf(kissed), null, "kissnow")) plugin.EndKissFromUi(); anything = true; }
            if(plugin.hugOn != 0) { if(NowRow(FontAwesomeIcon.Heart, "Hug", plugin.NameOf(plugin.hugOn), null, "hugnow")) plugin.HugRelease(); anything = true; }
            foreach(var c in plugin.carries.ToArray()) { if(NowRow(FontAwesomeIcon.PeopleCarry, "Carrying", c.Name.Length > 0 ? c.Name : plugin.NameOf(c.Target), null, $"carry{c.Target:X}")) plugin.CarryStopOne(c, string.Empty); anything = true; }
            foreach(var l in plugin.leashLines.ToArray()) { if(NowRow(FontAwesomeIcon.Link, "Leash", $"on {plugin.NameOf(l.Actor)}", null, $"leash{l.Actor:X}{l.Slot}")) plugin.UnclipLeash(l.Actor); anything = true; }
            if(plugin.leashLines.Count == 0 && plugin.leashCarry) { if(NowRow(FontAwesomeIcon.Link, "Leash", "in your hands", null, "leashcarry")) { plugin.HideMyLeashNow(); plugin.leashCarry = false; } anything = true; }
            if(plugin.fightOn) { if(NowRow(FontAwesomeIcon.FistRaised, "Fight", "you're in one", null, "fightnow")) plugin.FightCommand("leave"); anything = true; }
            if(plugin.phoneUp) { if(NowRow(FontAwesomeIcon.MobileAlt, "Phone", "in your hand", null, "phonenow")) plugin.PutPhoneAway(); anything = true; }
            if((config.DangleParts & LooseAll) != 0) { if(NowRow(FontAwesomeIcon.Feather, "Dangle", "your limbs hang loose", null, "danglenow")) { config.DangleParts = 0; plugin.Save(); } anything = true; }
            if(!anything) ImGui.TextColored(Muted, "Nothing going on. Pick something below.");
            else Hint("The x at the end of a line stops just that one.");

            ImGui.PushStyleColor(ImGuiCol.Button, Stop);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, StopHover);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, StopHover);
            ImGui.PushStyleColor(ImGuiCol.Text, White);
            if(ImGui.Button("STOP ALL##simplestop", new Vector2(-1, ImGui.GetFrameHeight() * 1.4f))) StopAll();
            ImGui.PopStyleColor(4);
            Tip("Everything stops: every hand lets go, your leashes come back into your hands, you put down whoever you carry, all DPS ends,\nthe phone goes away, your limbs stop dangling, you leave a fight, nobody walks with you - and you slip off a pair's leash.\nSame as the let go of all key and /slappy stop.");
        }

        /// <summary>Give or receive, the spots, the heart and the DPS window.</summary>
        private bool SimpleDps() {
            var config = plugin.config;
            var changed = false;
            Hint("For pairs who've agreed to it. Pick whether you give or receive, target your pair, then pick a spot. Click a lit spot again to stop.");
            var bottom = config.CompactBottom;
            if(ImGui.RadioButton("Give##dpsgive", !bottom)) { config.CompactBottom = false; changed = true; }
            Tip("Yours into your target's.  (/slappy top ...)");
            ImGui.SameLine();
            if(ImGui.RadioButton("Receive##dpsreceive", bottom)) { config.CompactBottom = true; changed = true; }
            Tip("Your target's into yours.  (/slappy bot ...)");
            bottom = config.CompactBottom;

            ImGui.SameLine();
            var heartLit = plugin.heartForced;
            if(heartLit) { ImGui.PushStyleColor(ImGuiCol.Button, DpsPinkLit); ImGui.PushStyleColor(ImGuiCol.ButtonHovered, DpsPink); }
            if(ImGui.Button(heartLit ? "Hide climax buttons##dpsheart" : "Climax buttons##dpsheart")) plugin.HeartToggle();
            if(heartLit) ImGui.PopStyleColor(2);
            Tip(heartLit ? "Put the heart's buttons away again.  (/slappy climax)" : "Show the heart with its buttons: Cum and Clean up.  (/slappy climax)");
            ImGui.SameLine();
            if(ImGui.Button("DPS window##dpswindow")) plugin.OpenDps(true);
            Tip("What's going on, the test toy, jiggle, sounds, moans and your spots.  (/slappy dps)");
            ImGui.Spacing();

            int[] order = { 0, 1, 2, DpsTits, DpsLeftHand, DpsRightHand };
            var tiles = new (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[order.Length];
            for(var k = 0; k < order.Length; k++) {
                var which = order[k];
                tiles[k] = (
                    $"{(bottom ? "r" : "g")}{which}",
                    FontAwesomeIcon.Fire,
                    DpsWindowSpots[which],
                    bottom ? plugin.ReceivingIn(which) : plugin.GivingIn(which),
                    () => DpsSpotClicked(which, bottom),
                    (bottom ? $"Your target's into your {DpsNames[which]}." : $"Yours into your target's {DpsNames[which]}.")
                        + (which == 2 || DpsHand(which) ? " You'll pick which part next." : string.Empty)
                        + $"  ({DpsCommandText(which, bottom)})");
            }
            ButtonGrid("dps", tiles, bottom ? DpsPinkLit : AmberLit, (id, label) => {
                var which = order[Array.FindIndex(tiles, t => t.Id == id)];
                return (0, DpsCommandText(which, bottom));
            });
            DpsPartPicker();
            return changed;
        }

        /// <summary>The connection's state and the sync settings.</summary>
        private bool SimpleSync() {
            var config = plugin.config;
            var near = 0;
            foreach(var remote in plugin.remotes.Values) if(remote.Owner != 0) near++;
            Vector4 colour;
            string status;
            if(!config.SyncEnabled) { status = "Sync is off"; colour = Muted; }
            else {
                plugin.KeepOnlineCount();
                var state = plugin.SyncStatus;
                var connected = state == "Connected";
                status = connected ? $"Connected  ·  {plugin.onlineText}" : state;
                colour = connected ? Good : Wait;
            }
            ImGui.TextColored(colour, status);
            ImGui.SameLine();
            ImGui.TextColored(Muted, $"·  {near} pair{(near == 1 ? string.Empty : "s")} near you");
            Hint("Pair with friends using sync codes so you see each other's grabs, leashes and hand holding.");
            ImGui.Separator();
            return plugin.DrawSyncSettings();
        }

        /// <summary>Buttons in as many columns as fit the window, all the same width; lit ones in the colour given.</summary>
        private void ButtonGrid(string id, (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[] tiles, Vector4 lit,
                Func<string, string, (int Key, string Command)>? bind = null) {
            var style = ImGui.GetStyle();
            var avail = ImGui.GetContentRegionAvail().X;
            var least = 100 * S;
            foreach(var t in tiles) least = MathF.Max(least, ImGui.CalcTextSize(t.Label).X + style.FramePadding.X * 2 + 16 * S);
            var columns = Math.Clamp((int)MathF.Floor((avail + style.ItemSpacing.X) / (least + style.ItemSpacing.X)), 1, tiles.Length);
            var width = (avail - style.ItemSpacing.X * (columns - 1)) / columns;
            var height = ImGui.GetFrameHeight() * 1.6f;
            for(var i = 0; i < tiles.Length; i++) {
                var t = tiles[i];
                if(i % columns != 0) ImGui.SameLine();
                if(t.Lit) {
                    ImGui.PushStyleColor(ImGuiCol.Button, lit);
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, lit * new Vector4(1.15f, 1.15f, 1.15f, 1f));
                    ImGui.PushStyleColor(ImGuiCol.Text, White);
                }
                if(ImGui.Button($"{t.Label}##{id}{t.Id}", new Vector2(width, height))) t.Do();
                if(t.Lit) ImGui.PopStyleColor(3);
                Tip(t.Lit ? t.Tip + "\n(On right now.)" : t.Tip);
                var (key, command) = bind?.Invoke(t.Id, t.Label) ?? (TileKey(t.Id), TileCommand(t.Id));
                BindPopup(t.Id, t.Label, key, command);
            }
        }

        /// <summary>A muted line of help that wraps to the window.</summary>
        private static void Hint(string text) {
            ImGui.PushTextWrapPos();
            ImGui.TextColored(Muted, text);
            ImGui.PopTextWrapPos();
        }
    }
}
