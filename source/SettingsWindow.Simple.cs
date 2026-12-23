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

        /// <summary>(fork) The Character buttons for the simple layout: the idle face and hand signs.</summary>
        private (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[] CharacterTiles() => new (string, FontAwesomeIcon, string, bool, Action, string)[] {
            ("face", FontAwesomeIcon.Smile, "Face", plugin.mainConfig.IdleFace != 0, plugin.idleFaceWindow.Toggle, "Pick an idle face - worn out of a DPS. Pairs near you see it too.  (/slappy face)"),
            ("signs", FontAwesomeIcon.HandPaper, "Signs", plugin.characterSign.Kind != Gesture.None, plugin.signsWindow.Toggle, "Raise either hand or both and make a sign.  (/slappy signs)"),
            ("props", FontAwesomeIcon.GlassMartiniAlt, "RP Props", plugin.RpAnyMine, plugin.rpWindow.Toggle, "Drinks, smokes, flowers, a microphone, a camera: hold them and use them.  (/slappy props)"),
        };
        private static readonly Vector4 Lilac = new(0.72f, 0.6f, 1f, 1f);
        private static readonly Vector4 LilacLit = new(0.5f, 0.38f, 0.82f, 1f);

        /// <summary>The Fun buttons, shared by both layouts.</summary>
        private (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[] FunTiles() => new (string, FontAwesomeIcon, string, bool, Action, string)[] {
            ("fight", FontAwesomeIcon.FistRaised, "Fight", plugin.fightOn, () => plugin.FightCommand(string.Empty), "A fight with your target - or the fight's menu.  (/slappy fight)"),
            ("phone", FontAwesomeIcon.MobileAlt, "Phone", plugin.phoneUp, plugin.PhoneCommand, "A phone in your hand - selfies, the back camera, or watch yourself hold it.  (/slappy phone)"),
            ("dangle", FontAwesomeIcon.Feather, "Dangle", (plugin.config.DangleParts & LooseAll) != 0, plugin.optionsWindow.ShowDangle, "Which of your limbs hang loose.  (/slappy dangle)"),
            ("toys", FontAwesomeIcon.Star, "Toys", plugin.HoldingToys || plugin.toyboxWindow.IsOpen, plugin.toyboxWindow.Toggle, "Toys to hold in either hand - pick, put away, and see the toys on your pairs."),
            ("balloon", BalloonIcon, "Balloon", plugin.leashLines.Exists(l => l.Balloon), plugin.BalloonButton, "Your target on a string, floating above your hand like a balloon - an NPC or a pair. Nobody targeted: the Balloons window.  (/slappy balloon)"),
        };

        private void SimplePreDraw() {
            Flags = ImGuiWindowFlags.None;
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 240), MaximumSize = new Vector2(4000, 4000) };
            foldHoveredBefore = foldHovered;
            foldHovered = null;
        }

        private float simpleContentHeight = -1f;   // (how tall what's in it was last time it fitted - fitted again only when that changes)

        private void DrawSimple() {
            var config = plugin.config;
            var changed = false;
            UiZoom = 1f;
            // (just switched from the classic layout, which sized the window itself: a sensible width, the height fitted below)
            if(drewClassic) { drewClassic = false; simpleContentHeight = -1f; ImGui.SetWindowSize(new Vector2(560 * S, ImGui.GetWindowSize().Y)); }
            var contentTop = ImGui.GetCursorPosY();
            if(plugin.CapturingKey != 0 && ImGui.GetFrameCount() != keysDrawnFrame) { plugin.CaptureGuardTick(); CaptureKey(config); }
            if(!string.IsNullOrEmpty(plugin.hookProblem)) {
                ImGui.PushTextWrapPos();
                ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), plugin.hookProblem);
                ImGui.PopTextWrapPos();
                ImGui.Spacing();
            }

            changed |= SimpleHeader();

            ImGui.BeginDisabled(!config.Enabled);
            SimpleRightNow();
            ImGui.Spacing();

            // ---- the sections: all on one page, each folds on its own (kept as last left)
            if(Section("Together", "Together", TogetherSummary(), Coral, ref config.TogetherOpen, ref changed)) {
                Hint("Target someone first - these act on your target. Pairs are asked before anything happens, unless they always allow you.");
                ButtonGrid("together", TogetherTiles(), Coral, CoralLit);
                Hint("Grabbing and slapping need no button: hold your grab key (Alt by default) and click someone's body. A quick click slaps, holding grabs.");
                ImGui.Spacing();
            }
            if(Section("Fun", "Fun", FunSummary(), Teal, ref config.FunOpen, ref changed)) {
                ButtonGrid("fun", FunTiles(), Teal, TealLit);
                ImGui.Spacing();
            }
            if(Section("Character", "Character", CharacterSummary(), Lilac, ref config.CharacterOpen, ref changed)) {
                ButtonGrid("character", CharacterTiles(), Lilac, LilacLit);
                ImGui.Spacing();
            }
            if(Section("DPS", "Dynamic Penetration System (18+)", DpsSummary(), Amber, ref config.DpsSectionOpen, ref changed)) {
                changed |= SimpleDps();
                ImGui.Spacing();
            }
            if(Section("Sync", $"Sync ({PairsNear()} near)", SyncSummary(out _), Sky, ref syncOpen, ref changed)) {
                changed |= SimpleSync();
                ImGui.Spacing();
            }

            ImGui.Spacing();
            Hint("Right-click any action button to see or set its keybind and copy its chat command.");
            ImGui.EndDisabled();

            if(changed) plugin.Save();

            // (neat: as tall as what's in it whenever that changes - a section opened or closed - up to most of the screen;
            // past that it scrolls. Dragged by you, it stays how you left it until what's in it changes again)
            var content = ImGui.GetCursorPosY() - contentTop;
            if(MathF.Abs(content - simpleContentHeight) > 0.5f) {
                simpleContentHeight = content;
                var cap = ImGui.GetMainViewport().Size.Y * 0.85f;
                var want = MathF.Min(MathF.Ceiling(contentTop + content + ImGui.GetStyle().WindowPadding.Y), cap);
                ImGui.SetWindowSize(new Vector2(ImGui.GetWindowSize().X, want));
            }
        }

        /// <summary>A section's foldable header, in its colour, with a short summary at the right. True while open.</summary>
        private string CharacterSummary() {
            var face = plugin.mainConfig.IdleFace != 0;
            var sign = plugin.characterSign.Kind != Gesture.None;
            return face && sign ? "face and sign on" : face ? "face on" : sign ? "sign up" : "face, signs";
        }

        private bool Section(string id, string title, string summary, Vector4 accent, ref bool open, ref bool changed) {
            ImGui.PushStyleColor(ImGuiCol.Header, accent * new Vector4(0.35f, 0.35f, 0.35f, 1f));
            ImGui.PushStyleColor(ImGuiCol.HeaderHovered, accent * new Vector4(0.5f, 0.5f, 0.5f, 1f));
            ImGui.PushStyleColor(ImGuiCol.HeaderActive, accent * new Vector4(0.6f, 0.6f, 0.6f, 1f));
            ImGui.SetNextItemOpen(open, ImGuiCond.Always);
            var now = ImGui.CollapsingHeader($"{title}###section{id}");
            ImGui.PopStyleColor(3);
            if(now != open) { open = now; changed = true; }
            if(summary.Length > 0) {
                var min = ImGui.GetItemRectMin();
                var max = ImGui.GetItemRectMax();
                var size = ImGui.CalcTextSize(summary);
                ImGui.GetWindowDrawList().AddText(new Vector2(max.X - size.X - ImGui.GetStyle().FramePadding.X * 2, min.Y + (max.Y - min.Y - size.Y) / 2),
                    ImGui.GetColorU32(Soft), summary);
            }
            return open;
        }

        private string TogetherSummary() {
            var on = 0;
            foreach(var t in TogetherTiles()) if(t.Lit) on++;
            return on == 0 ? string.Empty : $"{on} going";
        }

        private string FunSummary() {
            var on = 0;
            foreach(var t in FunTiles()) if(t.Lit) on++;
            return on == 0 ? string.Empty : $"{on} going";
        }

        private string DpsSummary() {
            bool giving = false, receiving = false;
            for(var w = 0; w < 6; w++) { giving |= plugin.GivingIn(w); receiving |= plugin.ReceivingIn(w); }
            return giving && receiving ? "giving & receiving" : giving ? "giving" : receiving ? "receiving" : string.Empty;
        }

        private int PairsNear() {
            var near = 0;
            foreach(var remote in plugin.remotes.Values) if(remote.Owner != 0) near++;
            return near;
        }

        private string SyncSummary(out Vector4 colour) {
            var config = plugin.config;
            if(!config.Enabled) { colour = Muted; return "Slappy is off"; }
            if(!config.SyncEnabled) { colour = Muted; return "off"; }
            plugin.KeepOnlineCount();
            var state = plugin.SyncStatus;
            var connected = state == "Connected";
            colour = connected ? Good : Wait;
            return connected ? $"Connected  ·  {plugin.onlineText}" : state;
        }

        /// <summary>The on/off switch at the left; the round buttons and Discord / Ko-Fi at the right - as the original's.</summary>
        private bool SimpleHeader() {
            var config = plugin.config;
            var changed = false;
            var draw = ImGui.GetWindowDrawList();
            var top = ImGui.GetCursorScreenPos();
            var width = ImGui.GetContentRegionAvail().X;
            var height = 34 * S;
            var round = 28 * S;
            var gap = 6 * S;
            changed |= OnOffSwitch(top + new Vector2(2 * S, (height - 20 * S) / 2));

            var buttons = new System.Collections.Generic.List<(string Id, FontAwesomeIcon Icon, Action Do, string Tip)>();
            if(plugin.IsDev()) buttons.Add(("dev", FontAwesomeIcon.Wrench, plugin.devWindow.Toggle, "Dev tools"));
            buttons.Add(("classic", FontAwesomeIcon.ThLarge, () => { config.ClassicMainWindow = true; plugin.Save(); }, "Original main window - the Slappy & Grabby layout with its cards and tiles (Settings > General: Original main window)"));
            buttons.Add(("help", FontAwesomeIcon.QuestionCircle, () => plugin.introWindow.IsOpen = true, "Help - the introduction: how grabbing, slapping and the rest work  (/slappy intro)"));
            buttons.Add(("stats", FontAwesomeIcon.ChartBar, plugin.statsWindow.Toggle, "Your stats"));
            buttons.Add(("keys", FontAwesomeIcon.Keyboard, plugin.optionsWindow.ShowKeys, "Keybinds - your keys, and when they work"));
            buttons.Add(("settings", FontAwesomeIcon.Cog, plugin.optionsWindow.Toggle, "Settings - consent, undress, sound, kissing, hand holding...  (/slappy settings)"));

            var linkWidth = MathF.Max(ImGui.CalcTextSize("Discord").X, ImGui.CalcTextSize("Ko-Fi").X) * 0.8f + 22 * S;
            var buttonsWidth = buttons.Count * (round + gap);
            var switchWidth = 52 * S;
            // (too narrow for it all on one line: the buttons under the switch)
            var oneLine = switchWidth + buttonsWidth + linkWidth <= width;
            var rowY = oneLine ? top.Y : top.Y + height;
            var x = top.X + width - linkWidth - buttonsWidth;
            for(var i = 0; i < buttons.Count; i++) {
                ImGui.SetCursorScreenPos(new Vector2(x + i * (round + gap), rowY + (height - round) / 2));
                if(RoundIcon(buttons[i].Id, buttons[i].Icon, round)) buttons[i].Do();
                Tip(buttons[i].Tip);
            }
            ImGui.SetCursorScreenPos(new Vector2(top.X + width - linkWidth, rowY));
            SplitLinks(linkWidth, height, 0.8f);
            var lineY = rowY + height + 6 * S;
            draw.AddRectFilledMultiColor(new Vector2(top.X, lineY), new Vector2(top.X + width, lineY + 2 * S),
                ImGui.GetColorU32(Coral), ImGui.GetColorU32(Amber), ImGui.GetColorU32(Amber), ImGui.GetColorU32(Coral));
            ImGui.SetCursorScreenPos(new Vector2(top.X, lineY + 8 * S));
            ImGui.Dummy(new Vector2(width, 0));
            return changed;
        }

        /// <summary>What's going on right now (each with its own end button) and STOP ALL beside it.</summary>
        private void SimpleRightNow() {
            var config = plugin.config;
            var width = ImGui.GetContentRegionAvail().X;
            var stopWidth = MathF.Min(130 * S, width * 0.3f);
            var startX = ImGui.GetCursorPosX();
            var startY = ImGui.GetCursorPosY();
            ImGui.TextColored(Coral, "RIGHT NOW");
            plugin.layoutLeft = startX - CardInset;
            nowRight = startX + width - stopWidth - 10 * S;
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
            if(!anything) {
                ImGui.PushTextWrapPos(nowRight);
                ImGui.TextColored(Muted, "Nothing going on. Target someone and pick something below.");
                ImGui.PopTextWrapPos();
            }
            var rowsEnd = ImGui.GetCursorPosY();
            var stopHeight = MathF.Max(rowsEnd - startY - ImGui.GetStyle().ItemSpacing.Y, 52 * S);
            ImGui.SetCursorPos(new Vector2(startX + width - stopWidth, startY));
            if(StopButton(new Vector2(stopWidth, stopHeight), anything)) StopAll();
            Tip("Everything stops: every hand lets go, your leashes come back into your hands, you put down whoever you carry, all DPS ends,\nthe phone goes away, your limbs stop dangling, you leave a fight, nobody walks with you - and you slip off a pair's leash.\nSame as the let go of all key and /slappy stop.");
            ImGui.SetCursorPos(new Vector2(startX, MathF.Max(rowsEnd, startY + stopHeight + ImGui.GetStyle().ItemSpacing.Y)));
        }

        /// <summary>The heart, give or receive, the DPS window - and a button for each spot.</summary>
        private bool SimpleDps() {
            var config = plugin.config;
            var changed = false;
            Hint("For pairs who've agreed to it. Pick give or receive, target your pair, then a spot - click a lit spot again to stop.");
            var width = ImGui.GetContentRegionAvail().X;
            var round = ImGui.GetFrameHeight() + 4 * S;
            var gap = 6 * S;
            var rowTop = ImGui.GetCursorScreenPos();
            // (the heart at the left, the switch in the middle, the DPS window's button at the right - as the original's)
            HeartRound("simple", round);
            ImGui.SetCursorScreenPos(rowTop + new Vector2(round + gap, (round - ImGui.GetFrameHeight() - 2 * S) / 2));
            changed |= DpsRoleSwitch(width - round * 2 - gap * 2, out _);
            ImGui.SetCursorScreenPos(new Vector2(rowTop.X + width - round, rowTop.Y));
            if(RoundIcon("dpssettings", FontAwesomeIcon.SlidersH, round)) plugin.OpenDps(true);
            Tip("The DPS window - what's going on, starting and stopping, and its settings  (/slappy dps)");
            ImGui.SetCursorScreenPos(new Vector2(rowTop.X, rowTop.Y + round + gap));
            ImGui.Dummy(new Vector2(width, 0));

            var bottom = config.CompactBottom;
            int[] order = { 0, 1, 2, DpsTits, DpsLeftHand, DpsRightHand };
            var tiles = new (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[order.Length];
            for(var k = 0; k < order.Length; k++) {
                var which = order[k];
                tiles[k] = (
                    $"{(bottom ? "r" : "g")}{which}",
                    NoIcon,
                    DpsWindowSpots[which],
                    bottom ? plugin.ReceivingIn(which) : plugin.GivingIn(which),
                    () => DpsSpotClicked(which, bottom),
                    (bottom ? $"Your target's into your {DpsNames[which]}." : $"Yours into your target's {DpsNames[which]}.")
                        + (which == 2 || DpsHand(which) ? " You'll pick which part next." : string.Empty)
                        + $"  ({DpsCommandText(which, bottom)})");
            }
            ButtonGrid("dps", tiles, Amber, bottom ? DpsPinkLit : AmberLit, id => {
                var which = order[Array.FindIndex(tiles, t => t.Id == id)];
                return (0, DpsCommandText(which, bottom));
            });
            DpsPartPicker();
            return changed;
        }

        /// <summary>The connection's state and the sync settings.</summary>
        private bool SimpleSync() {
            var status = SyncSummary(out var colour);
            ImGui.TextColored(colour, status);
            Hint("Pair with friends using sync codes so you see each other's grabs, leashes and hand holding.");
            ImGui.Separator();
            return plugin.DrawSyncSettings();
        }

        private const FontAwesomeIcon NoIcon = 0;

        /// <summary>Buttons in as many columns as fit the window, all the same width - an icon and a word each (as the
        /// original's tiles); lit ones in the colour given.</summary>
        private void ButtonGrid(string id, (string Id, FontAwesomeIcon Icon, string Label, bool Lit, Action Do, string Tip)[] tiles, Vector4 accent, Vector4 lit,
                Func<string, (int Key, string Command)>? bind = null) {
            var style = ImGui.GetStyle();
            var avail = ImGui.GetContentRegionAvail().X;
            var iconRoom = ImGui.GetFontSize() + 6 * S;
            var least = 96 * S;
            foreach(var t in tiles) least = MathF.Max(least, ImGui.CalcTextSize(t.Label).X + (t.Icon != NoIcon ? iconRoom : 0) + 20 * S);
            var columns = Math.Clamp((int)MathF.Floor((avail + style.ItemSpacing.X) / (least + style.ItemSpacing.X)), 1, tiles.Length);
            var width = (avail - style.ItemSpacing.X * (columns - 1)) / columns;
            var height = ImGui.GetFrameHeight() * 1.7f;
            var draw = ImGui.GetWindowDrawList();
            for(var i = 0; i < tiles.Length; i++) {
                var t = tiles[i];
                if(i % columns != 0) ImGui.SameLine();
                if(t.Lit) {
                    ImGui.PushStyleColor(ImGuiCol.Button, lit);
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, lit * new Vector4(1.15f, 1.15f, 1.15f, 1f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, lit * new Vector4(1.25f, 1.25f, 1.25f, 1f));
                }
                var at = ImGui.GetCursorScreenPos();
                if(ImGui.Button($"##{id}{t.Id}", new Vector2(width, height))) t.Do();
                if(t.Lit) ImGui.PopStyleColor(3);
                // (the icon and the word, centred together)
                var textSize = ImGui.CalcTextSize(t.Label);
                var total = textSize.X + (t.Icon != NoIcon ? iconRoom : 0);
                var x = at.X + (width - total) / 2;
                if(t.Icon != NoIcon) {
                    IconText(draw, new Vector2(x + ImGui.GetFontSize() / 2, at.Y + height / 2), t.Icon, t.Lit ? White : accent, 1f);
                    x += iconRoom;
                }
                draw.AddText(new Vector2(x, at.Y + (height - textSize.Y) / 2), ImGui.GetColorU32(t.Lit ? White : Soft), t.Label);
                Tip(t.Lit ? t.Tip + "\n(On right now.)" : t.Tip);
                var (key, command) = bind?.Invoke(t.Id) ?? (TileKey(t.Id), TileCommand(t.Id));
                BindPopup(t.Id, t.Label, key, command);
            }
        }

        /// <summary>(A hand's part picker) Penis, Pussy or Butthole - always all three; one the body can't do greyed out,
        /// with why on hover.</summary>
        private void HandPartPicker(int which, bool bottom, bool? going) {
            var body = plugin.DpsPartOwner(which, bottom);
            var me = Objects.LocalPlayer?.Address ?? 0;
            var mine = body == me;
            var whose = mine ? "Your" : $"{plugin.NameOf(body)}'s";
            var (penisRead, pussy, bones) = plugin.DpsPartsOf(body);
            // (a penis: whenever the skeleton has the shaft bones - not read off the mesh, that can miss a mod's)
            bool? penis = bones ? true : penisRead == null ? null : false;
            var meshSaysNone = bones && penisRead != true;   // (stroking it needs telling: the rest of the plugin goes by the mesh)
            var fingering = plugin.fingerWanted.Contains((body, which));
            var forcedStroke = plugin.strokeWanted.Contains((body, which));
            ImGui.TextDisabled($"{(which == DpsLeftHand ? "Left" : "Right")} hand on {(mine ? "you" : plugin.NameOf(body))}");
            ImGui.Separator();

            // (going on the front already: Penis / Pussy just switches what the hand does - no stop and start)
            var frontGoing = going == false;
            var penisOn = frontGoing && !fingering && (penisRead == true || forcedStroke);
            var pussyOn = frontGoing && !penisOn;

            ImGui.BeginDisabled(penis == false);
            if(ImGui.Selectable("Penis##partpenis", penisOn)) {
                plugin.fingerWanted.Remove((body, which));
                if(meshSaysNone) { plugin.strokeWanted.Add((body, which)); plugin.NotePartPick(body, which); }
                if(!frontGoing) plugin.DpsCommand(which, bottom, false);
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            if(penis == false && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(mine && !bottom
                    ? "Your skeleton has no penis bones (it needs a body or skeleton mod with them).\nTo use your hand on your target, switch to Receive."
                    : $"{whose} skeleton has no penis bones (it needs a body or skeleton mod with them).");
            else Tip(meshSaysNone ? "Stroking. Your pairs see this only if they use this version too." : "Stroking.");

            ImGui.BeginDisabled(pussy == false);
            if(ImGui.Selectable("Pussy##partpussy", pussyOn)) {
                plugin.strokeWanted.Remove((body, which));
                if(penis == true) { plugin.fingerWanted.Add((body, which)); plugin.NotePartPick(body, which); }
                else plugin.fingerWanted.Remove((body, which));
                if(!frontGoing) plugin.DpsCommand(which, bottom, false);
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            if(pussy == false && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip(mine && !bottom
                    ? "Your body reads as male - no pussy to finger.\nTo use your hand on your target, switch to Receive."
                    : $"{whose} body reads as male - no pussy to finger.");
            else Tip(penis == true ? "Fingering - on a body that also has a penis.\nYour pairs see this only if they use this version too; otherwise they see stroking." : "Fingering.");

            if(ImGui.Selectable("Butthole##partback", going == true)) {
                plugin.strokeWanted.Remove((body, which));
                if(going != true) plugin.DpsCommand(which, bottom, true);
                ImGui.CloseCurrentPopup();
            }
            Tip("Fingering the butthole.");

            if(going != null) {
                ImGui.Separator();
                if(ImGui.Selectable("Stop##partstop")) {
                    plugin.fingerWanted.Remove((body, which));
                    plugin.strokeWanted.Remove((body, which));
                    plugin.DpsCommand(which, bottom, going.Value);
                    ImGui.CloseCurrentPopup();
                }
            }
            if(penis == null && pussy == null) {
                ImGui.Separator();
                ImGui.TextDisabled("(still reading the body - all shown)");
            }
            ImGui.Spacing();
            ImGui.TextDisabled(bottom ? "Receive: your hand on them." : "Give: their hand on you.");
        }

        /// <summary>A muted line of help that wraps to the window.</summary>
        private static void Hint(string text) {
            ImGui.PushTextWrapPos();
            ImGui.TextColored(Muted, text);
            ImGui.PopTextWrapPos();
        }
    }
}
