using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace Aralik
{
    /// <summary>Whole user interface, built in code on UI Toolkit. This part owns the layers and the HUD.</summary>
    public sealed partial class Ui : MonoBehaviour
    {
        UIDocument document;
        VisualElement root, hud, menu, modal, over;
        bool modalOpen;

        /// <summary>The player cannot act while a menu or a panel is open.</summary>
        public bool Blocks => modalOpen || menuOpen || Game.I.phase != Game.Phase.Playing;

        public bool Typing => root?.panel?.focusController?.focusedElement is TextField || (chatField != null && chatField.style.display == DisplayStyle.Flex);

        public static Ui Create(Transform parent)
        {
            var go = new GameObject("Interface");
            go.transform.SetParent(parent, false);
            var ui = go.AddComponent<Ui>();
            ui.document = go.AddComponent<UIDocument>();
            ui.document.panelSettings = Resources.Load<PanelSettings>("UI/Panel");
            ui.Build();
            Loc.Changed += ui.Rebuild;
            Save.Unlocked += ui.AchievementUnlocked;
            Lobby.FoundChanged += ui.LobbyChanged;
            return ui;
        }

        void OnDestroy()
        {
            Loc.Changed -= Rebuild;
            Save.Unlocked -= AchievementUnlocked;
            Lobby.FoundChanged -= LobbyChanged;
        }

        void Build()
        {
            root = document.rootVisualElement;
            root.Clear();
            root.AddToClassList("root");
            var style = Resources.Load<StyleSheet>("UI/Style");
            if (style != null)
            {
                root.styleSheets.Add(style);
            }
            root.pickingMode = PickingMode.Ignore;
            hud = Layer("hud");
            hud.pickingMode = PickingMode.Ignore;
            menu = Layer("menu");
            modal = Layer("modal");
            over = Layer("over");
            over.pickingMode = PickingMode.Ignore;
            BuildHud();
            BuildOver();
            Show(hud, false);
            Show(menu, false);
            Show(modal, false);
        }

        void Rebuild()
        {
            // texts are baked into the elements, so a language change starts from scratch
            Game.Phase phase = Game.I != null ? Game.I.phase : Game.Phase.Menu;
            Action again = reopen;
            Build();
            if (phase == Game.Phase.Playing)
            {
                Show(hud, true);
            }
            again?.Invoke();
        }

        Action reopen;

        VisualElement Layer(string name)
        {
            var layer = new VisualElement { name = name };
            layer.AddToClassList("layer");
            root.Add(layer);
            return layer;
        }

        static void Show(VisualElement element, bool on) => element.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        // ------------------------------------------------------------------ building blocks

        static VisualElement Box(string classes, VisualElement parent = null)
        {
            var box = new VisualElement();
            foreach (string c in classes.Split(' '))
            {
                box.AddToClassList(c);
            }
            parent?.Add(box);
            return box;
        }

        static Label Text(string text, string classes, VisualElement parent = null)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            foreach (string c in classes.Split(' '))
            {
                label.AddToClassList(c);
            }
            parent?.Add(label);
            return label;
        }

        static Button Press(string text, string classes, Action action, VisualElement parent = null)
        {
            var button = new Button(() =>
            {
                Sfx.Ui("ui_click");
                action();
            }) { text = text };
            button.RemoveFromClassList("unity-button");
            foreach (string c in classes.Split(' '))
            {
                button.AddToClassList(c);
            }
            button.RegisterCallback<MouseEnterEvent>(_ => Sfx.Ui("ui_hover"));
            parent?.Add(button);
            return button;
        }

        // ------------------------------------------------------------------ hud

        Label prompt, promptKey, title, subtitle, fps, spectate, downText, collapse, objective, talk;
        VisualElement promptRow, crosshair, ring, health, stamina, mind, breath, breathRow, battery, slots, toasts, team, pings, vitalsBox;
        readonly VisualElement[] slotBoxes = new VisualElement[Bag.Size];
        readonly VisualElement[] slotIcons = new VisualElement[Bag.Size];
        readonly Label[] slotCounts = new Label[Bag.Size];
        float progress;
        float slotsVisible;
        float titleTime;

        void BuildHud()
        {
            hud.Clear();
            teamRows.Clear();
            marks.Clear();
            crosshair = Box("crosshair", hud);
            ring = Box("ring", hud);
            ring.generateVisualContent += DrawRing;
            promptRow = Box("prompt-row", hud);
            promptKey = Text("E", "key", promptRow);
            prompt = Text("", "prompt", promptRow);
            Show(promptRow, false);

            vitalsBox = Box("vitals", hud);
            health = Bar("hud.health", "bar-health");
            stamina = Bar("hud.stamina", "bar-stamina");
            mind = Bar("hud.mind", "bar-mind");
            breathRow = Box("breath-row", hud);
            Text(Loc.T("hud.breath"), "breath-label", breathRow);
            var breathTrack = Box("breath-track", breathRow);
            breath = Box("breath-fill", breathTrack);

            var right = Box("corner-right", hud);
            var cell = Box("battery", right);
            battery = Box("battery-fill", cell);
            slots = Box("slots", hud);
            for (int i = 0; i < Bag.Size; i++)
            {
                slotBoxes[i] = Box("slot", slots);
                slotIcons[i] = Box("slot-icon", slotBoxes[i]);
                Text((i + 1).ToString(), "slot-number", slotBoxes[i]);
                slotCounts[i] = Text("", "slot-count", slotBoxes[i]);
            }
            team = Box("team", hud);
            pings = Box("layer", hud);
            pings.pickingMode = PickingMode.Ignore;
            var card = Box("card", hud);
            title = Text("", "card-title", card);
            subtitle = Text("", "card-subtitle", card);
            objective = Text("", "objective", hud);
            spectate = Text("", "spectate", hud);
            downText = Text("", "down", hud);
            collapse = Text("", "collapse", hud);
            silence = Text("", "silence", hud);
            talk = Text("", "talk", hud);
            chatLog = Box("chat-log", hud);
            chatField = new TextField { maxLength = 160 };
            chatField.AddToClassList("chat-field");
            hud.Add(chatField);
            Show(chatField, false);
            chatField.RegisterCallback<KeyDownEvent>(OnChatKey, TrickleDown.TrickleDown);
        }

        VisualElement Bar(string key, string fill)
        {
            var row = Box("bar-row", vitalsBox);
            Text(Loc.T(key), "bar-label", row);
            var track = Box("bar-track", row);
            return Box("bar-fill " + fill, track);
        }

        Label fpsText;
        VisualElement toastBox, subtitleBox;
        Label subtitleText;

        void BuildOver()
        {
            over.Clear();
            toasts = Box("toasts", over);
            subtitleBox = Box("subtitle-box", over);
            subtitleText = Text("", "subtitle", subtitleBox);
            Show(subtitleBox, false);
            fps = Text("", "fps", over);
        }

        void DrawRing(MeshGenerationContext context)
        {
            if (progress <= 0.001f)
            {
                return;
            }
            Painter2D painter = context.painter2D;
            Rect r = ring.contentRect;
            painter.lineWidth = 3f;
            painter.strokeColor = new Color(0.91f, 0.88f, 0.81f, 0.2f);
            painter.BeginPath();
            painter.Arc(r.center, r.width * 0.42f, 0f, 360f);
            painter.Stroke();
            painter.strokeColor = new Color(0.85f, 0.69f, 0.23f, 0.95f);
            painter.BeginPath();
            painter.Arc(r.center, r.width * 0.42f, -90f, -90f + 360f * Mathf.Clamp01(progress));
            painter.Stroke();
        }

        public void Prompt(string text, bool possible)
        {
            bool on = !string.IsNullOrEmpty(text);
            Show(promptRow, on);
            crosshair.EnableInClassList("crosshair-on", on);
            if (!on)
            {
                return;
            }
            if (prompt.text != text)
            {
                prompt.text = text;
            }
            promptRow.EnableInClassList("prompt-off", !possible);
            Show(promptKey, possible);
            if (possible)
            {
                promptKey.text = Controls.Name(Controls.Interact);
            }
        }

        public void Progress(float value)
        {
            if (Mathf.Abs(progress - value) < 0.0005f)
            {
                return;
            }
            progress = value;
            ring.MarkDirtyRepaint();
        }

        static string Resolve(string value) => value.StartsWith("@") ? Loc.T(value.Substring(1)) : value;

        public void Toast(string key, string a = "", string b = "")
        {
            string text;
            try
            {
                text = string.Format(Loc.T(key), Resolve(a), Resolve(b));
            }
            catch (FormatException)
            {
                text = Loc.T(key);
            }
            var toast = Text(text, "toast", toasts);
            toast.schedule.Execute(() => toast.AddToClassList("toast-in")).StartingIn(20);
            toast.schedule.Execute(() => toast.RemoveFromClassList("toast-in")).StartingIn(4200);
            toast.schedule.Execute(() => toast.RemoveFromHierarchy()).StartingIn(4800);
            while (toasts.childCount > 5)
            {
                toasts.RemoveAt(0);
            }
        }

        void AchievementUnlocked(string key)
        {
            Toast("toast.achievement", "@ach." + key);
            Sfx.Ui("ui_achievement");
        }

        // ------------------------------------------------------------------ subtitles

        readonly List<(string text, float start, float end)> lines = new List<(string, float, float)>();
        Transform speaker;

        /// <summary>Shows the text of a recording in step with its length.</summary>
        public void Subtitles(string key, float length, Transform from)
        {
            if (!Settings.Data.subtitles)
            {
                return;
            }
            speaker = from;
            lines.Clear();
            string all = Loc.T(key);
            string[] parts = all.Split(new[] { "\n" }, StringSplitOptions.RemoveEmptyEntries);
            float total = 0f;
            foreach (string part in parts)
            {
                total += part.Length + 12;
            }
            float at = Time.time + 0.6f;
            foreach (string part in parts)
            {
                float take = Mathf.Max(1.2f, length * (part.Length + 12) / Mathf.Max(1f, total));
                lines.Add((part, at, at + take));
                at += take;
            }
        }

        /// <summary>A recording belongs to its level: nothing of it may be read in the menu or under an ending.</summary>
        public void ClearSubtitles()
        {
            lines.Clear();
            TickSubtitles();
        }

        void TickSubtitles()
        {
            subtitleBox.EnableInClassList("subtitle-high", modalOpen);
            string now = "";
            if (lines.Count > 0)
            {
                bool near = speaker == null || Vector3.Distance(Hearing.Position, speaker.position) < 26f;
                foreach ((string text, float start, float end) in lines)
                {
                    if (near && Time.time >= start && Time.time < end)
                    {
                        now = text;
                    }
                }
                if (Time.time > lines[lines.Count - 1].end)
                {
                    lines.Clear();
                }
            }
            if (subtitleText.text != now)
            {
                subtitleText.text = now;
                Show(subtitleBox, now.Length > 0);
            }
        }

        // ------------------------------------------------------------------ level card and states

        public void ShowHud(RunInfo run)
        {
            CloseMenu();
            CloseModal();
            Show(hud, true);
            string name = "level." + run.biome.ToString().ToLowerInvariant();
            title.text = run.endless ? Loc.T("card.endless", run.depth) : Loc.T("card.level", (int)run.biome + 1);
            subtitle.text = Loc.T(name);
            titleTime = 6f;
            collapse.text = "";
            StatusChanged(PlayerStatus.Alive);
            BagChanged();
            if (Game.I.player != null)
            {
                Game.I.player.bag.Changed -= BagChanged;
                Game.I.player.bag.Changed += BagChanged;
            }
            objective.text = Loc.T("goal." + run.biome.ToString().ToLowerInvariant());
            Capture(true);
        }

        public void StatusChanged(PlayerStatus status)
        {
            hud.EnableInClassList("hud-dead", status == PlayerStatus.Dead);
            if (status != PlayerStatus.Alive)
            {
                CloseModal();
            }
        }

        void BagChanged()
        {
            slotsVisible = 4.5f;
            Bag bag = Game.I.player.bag;
            for (int i = 0; i < Bag.Size; i++)
            {
                Bag.Slot slot = bag.slots[i];
                slotBoxes[i].EnableInClassList("slot-selected", i == bag.selected);
                slotIcons[i].style.backgroundImage = slot.count > 0 ? new StyleBackground(Icon(slot.item)) : new StyleBackground();
                slotCounts[i].text = slot.count > 1 ? slot.count.ToString() : "";
            }
        }

        public static Texture2D Icon(Item item) => item == Item.None ? null : Resources.Load<Texture2D>("UI/Icons/" + ItemTable.Of(item).prop);

        static void Fill(VisualElement bar, float value) => bar.style.width = Length.Percent(Mathf.Clamp01(value) * 100f);

        float fpsTime;
        int fpsFrames;

        void Update()
        {
            Perf.Begin(Perf.Part.Interface);
            Refresh();
            Perf.End(Perf.Part.Interface);
        }

        void Refresh()
        {
            TickFps();
            SkipIntro();
            TickSubtitles();
            TickKeys();
            Game game = Game.I;
            if (game.phase != Game.Phase.Playing || game.player == null)
            {
                return;
            }
            LocalPlayer player = game.player;
            Vitals v = player.vitals;
            Fill(health, v.hp / 100f);
            Fill(stamina, v.stamina / 100f);
            Fill(mind, v.sanity / 100f);
            health.parent.parent.style.opacity = v.hp < 99f ? 1f : 0.35f;
            stamina.parent.parent.style.opacity = v.stamina < 97f ? 1f : 0.25f;
            mind.parent.parent.style.opacity = v.sanity < 80f ? 1f : 0.35f;
            Fill(battery, v.battery / 100f);
            battery.EnableInClassList("battery-low", v.battery < 20f);
            Show(breathRow, v.breath < 99f && player.Alive);
            Fill(breath, v.breath / 100f);
            breathRow.EnableInClassList("breath-low", v.breath < 30f);
            slotsVisible -= Time.deltaTime;
            slots.style.opacity = Mathf.Clamp01(slotsVisible) * 0.85f + 0.15f;
            titleTime -= Time.deltaTime;
            float card = Mathf.Clamp01(titleTime) * Mathf.Clamp01((6f - titleTime) * 0.7f);
            title.parent.style.opacity = card;
            crosshair.style.opacity = player.Alive && player.hiding == null ? 1f : 0f;
            downText.text = v.status == PlayerStatus.Down ? Loc.T("hud.down", Mathf.CeilToInt(v.bleed)) : "";
            spectate.text = v.status == PlayerStatus.Dead && player.Watching != null ? Loc.T("hud.watching", player.Watching.name) : "";
            bool help = !Blocks && Controls.Bag != null && Controls.Bag.IsPressed();
            objective.style.opacity = Mathf.MoveTowards(objective.style.opacity.value, help || titleTime > 0f || modalOpen ? 1f : 0f, Time.deltaTime * 2.5f);
            TickTeam();
            TickPings();
            TickCollapse();
            float quiet = game.session != null && game.session.Online ? game.session.Silence : 0f;
            silence.text = quiet > 4f ? Loc.T("hud.silence", Mathf.FloorToInt(quiet)) : "";
            VoiceChat voice = game.voice;
            talk.text = voice != null && voice.Sending ? Loc.T(voice.RadioKey ? "hud.radio" : "hud.talk") : "";
        }

        readonly System.Text.StringBuilder line = new System.Text.StringBuilder(256);

        void TickFps()
        {
            fpsFrames++;
            fpsTime += Time.unscaledDeltaTime;
            if (fpsTime < 0.5f)
            {
                return;
            }
            float rate = fpsFrames / fpsTime;
            fpsTime = 0f;
            fpsFrames = 0;
            SettingsData d = Settings.Data;
            line.Clear();
            if (d.showFps || d.showPerformance)
            {
                line.Append(Mathf.RoundToInt(rate)).Append(" FPS");
            }
            Session session = Game.I.session;
            if (d.showPing && session != null && session.Online && !session.Host && session.Me != null)
            {
                int ping = session.Me.ping;
                line.Append(line.Length > 0 ? "   " : "").Append(ping).Append(" ms ")
                    .Append(Loc.T(ping < 90 ? "ping.good" : ping < 180 ? "ping.fair" : "ping.poor"));
            }
            if (d.showPerformance && !Launch.Has("soak") && !Launch.Has("soaklog"))
            {
                Perf.Reading r = Perf.Read();
                line.Append("\n%1 ").Append(Mathf.RoundToInt(r.low)).Append("   CPU ").Append(r.cpu.ToString("F1")).Append(" ms   GPU ").Append(r.gpu.ToString("F1")).Append(" ms");
                line.Append("\n").Append(r.draws).Append(" draw   ").Append(r.passes).Append(" setpass   ").Append(r.triangles / 1000).Append("k tri");
                line.Append("\nAI ").Append(r.ai.ToString("F2")).Append("   PHYS ").Append(r.physics.ToString("F2")).Append("   NET ").Append(r.net.ToString("F2")).Append(" ms");
                line.Append("\nRAM ").Append(Mathf.RoundToInt(r.systemMb)).Append(" MB");
            }
            fps.text = line.ToString();
        }

        // ------------------------------------------------------------------ team

        readonly Dictionary<byte, (VisualElement row, Label name, VisualElement hp, Label state)> teamRows =
            new Dictionary<byte, (VisualElement, Label, VisualElement, Label)>();

        void TickTeam()
        {
            Session session = Game.I.session;
            if (session == null || !session.Online)
            {
                if (teamRows.Count > 0)
                {
                    team.Clear();
                    teamRows.Clear();
                }
                return;
            }
            foreach (PlayerInfo info in session.players.Values)
            {
                if (info.local)
                {
                    continue;
                }
                if (!info.connected)
                {
                    if (teamRows.TryGetValue(info.id, out var gone))
                    {
                        gone.row.RemoveFromHierarchy();
                        teamRows.Remove(info.id);
                    }
                    continue;
                }
                if (!teamRows.TryGetValue(info.id, out var row))
                {
                    row.row = Box("team-row", team);
                    var dot = Box("team-dot", row.row);
                    dot.style.backgroundColor = (Color)info.color;
                    row.name = Text(info.name, "team-name", row.row);
                    var track = Box("team-track", row.row);
                    row.hp = Box("team-fill", track);
                    row.state = Text("", "team-state", row.row);
                    teamRows[info.id] = row;
                }
                row.name.text = info.name;
                Fill(row.hp, info.hp / 100f);
                bool speaks = Game.I.voice != null && Game.I.voice.Talking(info.id);
                row.state.text = info.status == PlayerStatus.Down ? Loc.T("team.down") : info.status == PlayerStatus.Dead ? Loc.T("team.dead")
                    : info.atExit ? Loc.T("team.exit") : speaks ? Loc.T("team.talk") : !info.loaded ? Loc.T("team.loading") : "";
                row.row.EnableInClassList("team-alert", info.status == PlayerStatus.Down);
            }
        }

        // ------------------------------------------------------------------ pointers in the world

        sealed class Mark
        {
            public Vector3 position;
            public float until;
            public VisualElement element;
        }

        readonly List<Mark> marks = new List<Mark>();

        public void Ping(PlayerInfo from, Vector3 position)
        {
            var element = Box("ping", pings);
            var dot = Box("ping-dot", element);
            dot.style.borderTopColor = dot.style.borderBottomColor = dot.style.borderLeftColor = dot.style.borderRightColor = (Color)from.color;
            Text(from.name, "ping-name", element);
            marks.Add(new Mark { position = position, until = Time.time + 7f, element = element });
            Sfx.At("ping", position, 0.6f, 40f);
        }

        void TickPings()
        {
            Camera eye = Game.I.player.view;
            Rect area = root.contentRect;
            for (int i = marks.Count - 1; i >= 0; i--)
            {
                Mark mark = marks[i];
                Vector3 screen = eye.WorldToViewportPoint(mark.position + Vector3.up * 0.1f);
                if (Time.time > mark.until)
                {
                    mark.element.RemoveFromHierarchy();
                    marks.RemoveAt(i);
                    continue;
                }
                Show(mark.element, screen.z > 0.2f);
                mark.element.style.left = screen.x * area.width;
                mark.element.style.top = (1f - screen.y) * area.height;
                mark.element.style.opacity = Mathf.Clamp01(mark.until - Time.time);
            }
        }

        // ------------------------------------------------------------------ endless mode

        float collapseAt = -1f;
        int collapseLeft;

        public void Collapse(int seconds, int left)
        {
            collapseAt = Time.time + seconds;
            collapseLeft = left;
        }

        void TickCollapse()
        {
            if (collapseAt < 0f)
            {
                return;
            }
            float left = Mathf.Max(0f, collapseAt - Time.time);
            collapse.text = Loc.T("hud.collapse", $"{(int)left / 60}:{(int)left % 60:00}", collapseLeft);
            collapse.EnableInClassList("collapse-near", left < 60f);
        }

        // ------------------------------------------------------------------ chat

        Label silence;
        VisualElement chatLog;
        TextField chatField;
        Session listening;

        void Listen(Session session)
        {
            if (listening == session)
            {
                return;
            }
            if (listening != null)
            {
                listening.ChatReceived -= ChatLine;
                listening.PlayersChanged -= LobbyChanged;
            }
            listening = session;
            if (session != null)
            {
                session.ChatReceived += ChatLine;
                session.PlayersChanged += LobbyChanged;
            }
        }

        void ChatLine(PlayerInfo from, string text)
        {
            void Add(VisualElement into, int limit, bool fades)
            {
                if (into == null)
                {
                    return;
                }
                var line = Box("chat-line", into);
                var name = Text(from.name, "chat-name", line);
                name.style.color = (Color)from.color;
                Text(text, "chat-text", line);
                if (fades)
                {
                    line.schedule.Execute(() => line.RemoveFromHierarchy()).StartingIn(9000);
                }
                while (into.childCount > limit)
                {
                    into.RemoveAt(0);
                }
            }
            Add(chatLog, 6, true);
            Add(lobbyChat, 40, false);
            Sfx.Ui("ui_hover");
        }

        void OnChatKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Game.I.session?.SendChat(chatField.value);
                CloseChat();
                e.StopPropagation();
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                CloseChat();
                e.StopPropagation();
            }
        }

        void CloseChat()
        {
            chatField.value = "";
            chatField.Blur();
            Show(chatField, false);
            modalOpen = false;
            chatClosed = Time.frameCount;
            Capture(true);
        }

        int chatClosed;

        // ------------------------------------------------------------------ cursor and keys

        static void Capture(bool on)
        {
            if (Application.isBatchMode)
            {
                return;
            }
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        void TickKeys()
        {
            Listen(Game.I.session);
            if (Controls.Pause == null)
            {
                return;
            }
            bool escape = Controls.Pause.WasPressedThisFrame();
            if (Game.I.phase == Game.Phase.Playing)
            {
                if (escape && chatClosed != Time.frameCount)
                {
                    if (modalOpen)
                    {
                        CloseModal();
                    }
                    else if (menuOpen)
                    {
                        Back();
                    }
                    else
                    {
                        OpenPause();
                    }
                    return;
                }
                if (menuOpen || Typing)
                {
                    return;
                }
                if (Controls.Chat.WasPressedThisFrame() && Game.I.session != null && Game.I.session.Online && chatClosed != Time.frameCount)
                {
                    Show(chatField, true);
                    modalOpen = true;
                    chatField.Focus();
                    Capture(false);
                    return;
                }
                if (Controls.Journal.WasPressedThisFrame())
                {
                    if (modalOpen)
                    {
                        CloseModal();
                    }
                    else
                    {
                        OpenJournal();
                    }
                }
                else if (Controls.Bag.WasPressedThisFrame())
                {
                    if (modalOpen)
                    {
                        CloseModal();
                    }
                    else if (Game.I.player.Alive)
                    {
                        OpenBag();
                    }
                }
                else if (modalOpen && Controls.Interact.WasPressedThisFrame() && Time.unscaledTime - modalSince > 0.25f && !(keypad != null))
                {
                    CloseModal();
                }
            }
            else if (modalOpen && (escape || (Controls.Interact.WasPressedThisFrame() && Time.unscaledTime - modalSince > 0.25f)))
            {
                CloseModal();
            }
            else if (escape && menuOpen)
            {
                Back();
            }
        }
    }
}
