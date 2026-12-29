using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Aralik
{
    /// <summary>Main menu, lobby, settings, pause, loading and the screens after a level.</summary>
    public sealed partial class Ui
    {
        bool menuOpen;
        Action back;
        VisualElement page;
        VisualElement lobbyList, lobbyChat, foundList;
        Label lobbyInfo;
        Label loadingText;
        VisualElement loadingFill;

        void OpenMenu(string classes, Action onBack, Action again)
        {
            menu.Clear();
            lobbyList = lobbyChat = foundList = null;
            lobbyInfo = null;
            loadingText = null;
            menuOpen = true;
            back = onBack;
            reopen = again;
            Show(hud, false);
            Show(menu, true);
            page = Box(classes, menu);
            Capture(false);
        }

        void CloseMenu()
        {
            menuOpen = false;
            reopen = null;
            Show(menu, false);
            menu.Clear();
            Show(hud, Game.I.phase == Game.Phase.Playing);
        }

        void Back()
        {
            Sfx.Ui("ui_back");
            back?.Invoke();
        }

        VisualElement Side(string title, string note = null)
        {
            var side = Box("side", page);
            Box("logo", side);
            Text(Loc.T("menu.tagline"), "tagline", side);
            if (title != null)
            {
                Text(Loc.T(title), "side-title", side);
            }
            if (note != null)
            {
                Text(Loc.T(note), "side-note", side);
            }
            return side;
        }

        Button Option(VisualElement parent, string key, Action action, bool enabled = true)
        {
            Button button = Press(Loc.T(key), "menu-item", action, parent);
            button.SetEnabled(enabled);
            return button;
        }

        // ------------------------------------------------------------------ start of the game

        VisualElement intro;

        /// <summary>Name and slogan while the picture behind the menu is being built. Any key skips it.</summary>
        public void ShowIntro()
        {
            intro = Box("intro", document.rootVisualElement);
            var sign = Box("intro-logo", intro);
            Label words = Text(Loc.T("menu.tagline"), "intro-line", intro);
            intro.schedule.Execute(() => sign.AddToClassList("intro-logo-on")).StartingIn(120);
            intro.schedule.Execute(() => words.AddToClassList("intro-line-on")).StartingIn(1300);
            intro.schedule.Execute(EndIntro).StartingIn(4200);
        }

        void EndIntro()
        {
            if (intro == null)
            {
                return;
            }
            VisualElement old = intro;
            intro = null;
            old.AddToClassList("intro-off");
            old.pickingMode = PickingMode.Ignore;
            old.schedule.Execute(() => old.RemoveFromHierarchy()).StartingIn(1000);
        }

        void SkipIntro()
        {
            if (intro != null && (UnityEngine.InputSystem.Keyboard.current?.anyKey.wasPressedThisFrame == true
                || UnityEngine.InputSystem.Mouse.current?.leftButton.wasPressedThisFrame == true
                || UnityEngine.InputSystem.Gamepad.current?.buttonSouth.wasPressedThisFrame == true))
            {
                EndIntro();
            }
        }

        // ------------------------------------------------------------------ main menu

        public void ShowMain()
        {
            Show(hud, false);
            CloseModal();
            Lobby.StopSearch();
            OpenMenu("page page-main", null, ShowMain);
            VisualElement side = Side(null);
            var list = Box("menu-list", side);
            SaveData save = Save.Data;
            if (save.hasRun)
            {
                var row = Box("menu-row", list);
                Option(row, "menu.continue", Continue);
                Text((save.runLevel + 1) + ". " + Loc.T("level." + ((Biome)save.runLevel).ToString().ToLowerInvariant()), "menu-note", row);
            }
            Option(list, "menu.alone", ShowAlone);
            Option(list, "menu.together", ShowTogether);
            if (Lobby.LastRoom.Length > 0)
            {
                Option(list, "menu.rejoin", Rejoin);
            }
            Option(list, "menu.endless", ShowEndless);
            Option(list, "menu.archive", ShowArchive);
            Option(list, "menu.settings", () => ShowSettings(ShowMain));
            Option(list, "menu.quit", Quit);
            Text(Loc.T("menu.warning"), "footnote", side);
            Text("v" + Application.version, "version", page);
        }

        void Rejoin()
        {
            joinTarget = Lobby.LastRoom;
            if (Lobby.Rejoin(out string error))
            {
                ShowConnecting();
            }
            else
            {
                Notice(error);
            }
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Continue()
        {
            SaveData d = Save.Data;
            Game.I.StartAlone(new RunInfo
            {
                biome = (Biome)d.runLevel, seed = (ulong)d.runSeed, difficulty = d.runDifficulty, depth = d.runLevel + 1, tapes = d.runTapes,
                anchors = d.runAnchors, flags = d.runFlags,
            }, d.runKit);
        }

        int chosenDifficulty = 1;
        int chosenLevel;

        VisualElement Choice(VisualElement parent, string key, string[] values, int index, Action<int> changed)
        {
            var row = Box("row", parent);
            Text(Loc.T(key), "row-label", row);
            var pick = Box("choice", row);
            Label value = null;
            int current = Mathf.Clamp(index, 0, values.Length - 1);
            void Go(int step)
            {
                current = (current + step + values.Length) % values.Length;
                value.text = values[current];
                changed(current);
            }
            Press("\u2039", "choice-arrow", () => Go(-1), pick);
            value = Text(values[current], "choice-value", pick);
            Press("\u203a", "choice-arrow", () => Go(1), pick);
            return row;
        }

        string[] DifficultyNames() => new[] { Loc.T("difficulty.0"), Loc.T("difficulty.1"), Loc.T("difficulty.2"), Loc.T("difficulty.3") };

        string[] LevelNames()
        {
            int open = Mathf.Clamp(Save.Data.unlocked, 1, 9);
            var names = new string[open];
            for (int i = 0; i < open; i++)
            {
                names[i] = (i + 1) + ". " + Loc.T("level." + ((Biome)i).ToString().ToLowerInvariant());
            }
            return names;
        }

        void ShowAlone()
        {
            OpenMenu("page", ShowMain, ShowAlone);
            VisualElement side = Side("menu.alone");
            var form = Box("form", side);
            Choice(form, "form.level", LevelNames(), chosenLevel, i => chosenLevel = i);
            Label note = null;
            Choice(form, "form.difficulty", DifficultyNames(), chosenDifficulty, i =>
            {
                chosenDifficulty = i;
                note.text = Loc.T("difficulty.note." + i);
            });
            note = Text(Loc.T("difficulty.note." + chosenDifficulty), "form-note", form);
            var list = Box("menu-list", side);
            Option(list, "menu.start", () => Game.I.StartAlone(Launch.NewRun((Biome)Mathf.Clamp(chosenLevel, 0, 8), chosenDifficulty, false)));
            Option(list, "menu.back", Back);
        }

        void ShowEndless()
        {
            OpenMenu("page", ShowMain, ShowEndless);
            VisualElement side = Side("menu.endless", "endless.note");
            var form = Box("form", side);
            Choice(form, "form.difficulty", DifficultyNames(), chosenDifficulty, i => chosenDifficulty = i);
            Text(Loc.T("endless.best", Save.Data.bestDepth), "form-note", form);
            var list = Box("menu-list", side);
            Option(list, "menu.start", () =>
            {
                RunInfo run = Launch.NewRun(Biome.Office, chosenDifficulty, true);
                run.biome = Launch.EndlessBiome(run);
                Game.I.StartAlone(run);
            });
            Option(list, "menu.together", ShowTogether);
            Option(list, "menu.back", Back);
        }

        // ------------------------------------------------------------------ playing together

        string hostName = "", hostPassword = "", joinTarget = "", joinPassword = "";
        int hostLimit = 4;
        bool hostPublic = true;

        TextField Field(VisualElement parent, string key, string value, Action<string> changed, bool secret = false)
        {
            var row = Box("row", parent);
            Text(Loc.T(key), "row-label", row);
            var field = new TextField { value = value, isPasswordField = secret, maxLength = 48 };
            field.AddToClassList("field");
            field.RegisterValueChangedCallback(e => changed(e.newValue));
            row.Add(field);
            return field;
        }

        void ShowTogether()
        {
            OpenMenu("page", ShowMain, ShowTogether);
            VisualElement side = Side("menu.together", "together.note");
            var form = Box("form", side);
            Field(form, "form.name", Settings.Data.playerName, v =>
            {
                Settings.Data.playerName = v;
                Settings.Save();
            });
            Field(form, "form.lobby", hostName, v => hostName = v);
            Field(form, "form.password", hostPassword, v => hostPassword = v, true);
            Choice(form, "form.visibility", new[] { Loc.T("form.private"), Loc.T("form.public") }, hostPublic ? 1 : 0, i => hostPublic = i == 1);
            if (Online.Linked)
            {
                Switch(form, "form.relay", Settings.Data.relay, v =>
                {
                    Settings.Data.relay = v;
                    Settings.Save();
                });
            }
            Switch(form, "form.upnp", Settings.Data.routerMapping, v =>
            {
                Settings.Data.routerMapping = v;
                Settings.Save();
            });
            Choice(form, "form.limit", new[] { "2", "3", "4", "5", "6", "7", "8" }, hostLimit - 2, i => hostLimit = i + 2);
            var list = Box("menu-list", side);
            Option(list, "together.host", () =>
            {
                RunInfo run = Launch.NewRun(Biome.Office, chosenDifficulty, false);
                if (Lobby.Host(run, hostName, hostPassword, hostPublic, hostLimit, out string error))
                {
                    ShowLobby();
                }
                else
                {
                    Notice(error);
                }
            });
            Option(list, "menu.back", Back);

            var panel = Box("panel", page);
            Text(Loc.T("together.join"), "panel-title", panel);
            var joinForm = Box("form", panel);
            Field(joinForm, "form.code", joinTarget, v => joinTarget = v);
            Field(joinForm, "form.password", joinPassword, v => joinPassword = v, true);
            Press(Loc.T("together.connect"), "button", () => Connect(joinTarget, joinPassword), panel);
            Text(Loc.T("together.help"), "form-note", panel);
            Text(Loc.T("together.lan"), "panel-title panel-gap", panel);
            foundList = Box("found", panel);
            Lobby.Search();
            LobbyChanged();
        }

        void Connect(string target, string password)
        {
            if (Lobby.Join(target, password, out string error))
            {
                ShowConnecting();
            }
            else
            {
                Notice(error);
            }
        }

        void ShowConnecting()
        {
            OpenMenu("page page-center", () => Game.I.ToMenu(), ShowConnecting);
            Text(Loc.T("net.connecting"), "big-note", page);
            Label step = Text(Loc.T(Lobby.Status), "form-note", page);
            Press(Loc.T("menu.cancel"), "button", () => Game.I.ToMenu(), page);
            Session session = Game.I.session;
            page.schedule.Execute(() =>
            {
                step.text = Loc.T(Lobby.Status);
                if (session != null && session == Game.I.session && session.Ready && Game.I.phase == Game.Phase.Menu)
                {
                    ShowLobby();
                }
            }).Every(100).Until(() => session == null || session != Game.I.session || session.Ready);
        }

        /// <summary>After a lost connection: why, what is being tried and a way to stop it.</summary>
        public void ShowRecovering()
        {
            OpenMenu("page page-center", () => Game.I.CancelRecovery(), ShowRecovering);
            Text(Loc.T("net.recover.title"), "side-title", page);
            Text(Loc.Reason(Lobby.RecoveryReason), "big-note", page);
            Label step = Text("", "form-note", page);
            Press(Loc.T("menu.cancel"), "button", () => Game.I.CancelRecovery(), page);
            VisualElement mine = page;
            bool over = false;
            page.schedule.Execute(() =>
            {
                Session session = Game.I.session;
                if (session != null && session.Ready && Game.I.phase == Game.Phase.Menu)
                {
                    over = true;
                    ShowLobby();
                    return;
                }
                step.text = Loc.T("net.recover.try", Mathf.Max(1, Lobby.RecoveryTry), Lobby.RecoveryLimit) + (session != null ? "  \u2022  " + Loc.T(Lobby.Status) : "");
            }).Every(150).Until(() => over || mine != page);
        }

        public void ShowLobby()
        {
            Session session = Game.I.session;
            if (session == null)
            {
                ShowMain();
                return;
            }
            Lobby.StopSearch();
            Listen(session);
            OpenMenu("page", () => Game.I.ToMenu(), ShowLobby);
            VisualElement side = Side(null);
            Text(string.IsNullOrEmpty(session.LobbyName) ? Loc.T("lobby.title") : session.LobbyName, "side-title", side);
            var form = Box("form", side);
            if (session.Host)
            {
                Choice(form, "form.mode", new[] { Loc.T("form.story"), Loc.T("menu.endless") }, session.run.endless ? 1 : 0, i =>
                {
                    session.run.endless = i == 1;
                    session.run.depth = 1;
                    session.PublishLobby();
                });
                Choice(form, "form.level", LevelNames(), (int)session.run.biome, i =>
                {
                    session.run.biome = (Biome)i;
                    session.run.depth = i + 1;
                    session.PublishLobby();
                });
                Choice(form, "form.difficulty", DifficultyNames(), session.run.difficulty, i =>
                {
                    session.run.difficulty = i;
                    session.PublishLobby();
                });
            }
            else
            {
                lobbyInfo = Text("", "form-note", form);
            }
            string[] colors = new string[PlayerInfo.Palette.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i] = Loc.T("color." + i);
            }
            int mine = Mathf.Max(0, Array.FindIndex(PlayerInfo.Palette, c => c.r == session.Me.color.r && c.g == session.Me.color.g && c.b == session.Me.color.b));
            Choice(form, "form.color", colors, mine, i => session.SetLook(session.Me.name, PlayerInfo.Palette[i]));
            var list = Box("menu-list", side);
            if (session.Host)
            {
                Option(list, "lobby.start", () =>
                {
                    session.run.seed = Game.NewSeed();
                    if (session.run.endless)
                    {
                        session.run.biome = Launch.EndlessBiome(session.run);
                    }
                    session.LoadLevel();
                });
            }
            else
            {
                Option(list, "lobby.ready", () => session.SetReady(!session.Me.ready));
            }
            Option(list, "lobby.leave", () => Game.I.ToMenu());

            var panel = Box("panel", page);
            if (session.Host)
            {
                codeLabel = null;
                if (Online.Linked)
                {
                    Text(Loc.T("lobby.code.net"), "panel-title", panel);
                    var codeRow = Box("code-row", panel);
                    codeLabel = Text(Lobby.NetCode, "code", codeRow);
                    copyNet = Press(Loc.T("lobby.copy"), "button button-small", () => CopyCode(Lobby.NetCode), codeRow);
                    netLabel = Text("", "form-note", panel);
                }
                else
                {
                    Text(Loc.T("net.relay.unlinked"), "form-note", panel);
                }
                Text(Loc.T("lobby.code.local"), Online.Linked ? "panel-title panel-gap-small" : "panel-title", panel);
                var localRow = Box("code-row", panel);
                localLabel = Text(Lobby.LocalCode, "code code-small", localRow);
                Press(Loc.T("lobby.copy"), "button button-small", () => CopyCode(Lobby.LocalCode), localRow);
                portLabel = Text("", "form-note", panel);
            }
            Text(Loc.T("lobby.team"), "panel-title panel-gap", panel);
            lobbyList = Box("lobby-list", panel);
            Text(Loc.T("lobby.chat"), "panel-title panel-gap", panel);
            lobbyChat = Box("lobby-chat", panel);
            var say = new TextField { maxLength = 160 };
            say.AddToClassList("field");
            say.AddToClassList("say");
            say.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    session.SendChat(say.value);
                    say.value = "";
                    say.Focus();
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            panel.Add(say);
            LobbyChanged();
        }

        Label codeLabel, portLabel, netLabel, localLabel;
        Button copyNet;

        void CopyCode(string code)
        {
            GUIUtility.systemCopyBuffer = code;
            Toast("toast.copied");
        }

        public void LobbyChanged()
        {
            Session session = Game.I != null ? Game.I.session : null;
            if (foundList != null)
            {
                foundList.Clear();
                foreach (Lobby.Entry entry in Lobby.Found)
                {
                    Lobby.Entry e = entry;
                    var row = Box("found-row", foundList);
                    Text(e.name, "found-name", row);
                    Text($"{e.players}/{e.limit}" + (e.locked ? "  \u2022 " + Loc.T("form.password") : "") + (e.playing ? "  \u2022 " + Loc.T("found.playing") : ""), "found-note", row);
                    Press(Loc.T("together.connect"), "button button-small", () => Connect(e.address + ":" + e.port, joinPassword), row);
                }
                if (Lobby.Found.Count == 0)
                {
                    Text(Loc.T("found.none"), "form-note", foundList);
                }
            }
            if (lobbyList == null || session == null)
            {
                return;
            }
            if (codeLabel != null)
            {
                codeLabel.text = Lobby.NetCode.Length > 0 ? Lobby.NetCode : "\u2014";
                copyNet.SetEnabled(Lobby.NetCode.Length > 0);
                netLabel.text = Loc.Reason(Lobby.NetStatus);
            }
            if (localLabel != null)
            {
                localLabel.text = Lobby.LocalCode;
                portLabel.text = string.Join("\n", Lobby.Addresses) + "\n" + Loc.Reason(Lobby.PortStatus);
            }
            lobbyList.Clear();
            foreach (PlayerInfo info in session.players.Values)
            {
                if (!info.connected)
                {
                    continue;
                }
                PlayerInfo p = info;
                var row = Box("lobby-row", lobbyList);
                var dot = Box("team-dot", row);
                dot.style.backgroundColor = (Color)p.color;
                Text(p.name, "lobby-name", row);
                Text(p.id == 0 ? Loc.T("lobby.host") : p.ready ? Loc.T("lobby.isready") : "", "lobby-state", row);
                if (session.Host && !p.local)
                {
                    Press(Loc.T("lobby.kick"), "button button-small", () => session.Kick(p.id), row);
                }
            }
            if (lobbyInfo != null)
            {
                lobbyInfo.text = Loc.T(session.run.endless ? "menu.endless" : "level." + session.run.biome.ToString().ToLowerInvariant()) + "\n"
                    + Loc.T("difficulty." + session.run.difficulty);
            }
        }

        // ------------------------------------------------------------------ settings

        int settingsTab;

        void ShowSettings(Action onBack)
        {
            Action close = () =>
            {
                Settings.Save();
                Settings.Apply();
                onBack();
            };
            OpenMenu("page page-settings", close, () => ShowSettings(onBack));
            VisualElement side = Side("menu.settings");
            var tabs = Box("menu-list", side);
            string[] keys = { "settings.video", "settings.audio", "settings.controls", "settings.game" };
            for (int i = 0; i < keys.Length; i++)
            {
                int index = i;
                Button tab = Option(tabs, keys[i], () =>
                {
                    settingsTab = index;
                    ShowSettings(onBack);
                });
                tab.EnableInClassList("menu-item-on", index == settingsTab);
            }
            Option(tabs, "menu.back", Back);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("settings");
            page.Add(scroll);
            VisualElement form = scroll.contentContainer;
            switch (settingsTab)
            {
                case 0: Video(form, onBack); break;
                case 1: Audio(form); break;
                case 2: Keys(form, onBack); break;
                default: Play(form); break;
            }
        }

        void Slide(VisualElement parent, string key, float value, float min, float max, Action<float> changed, string format = "0%")
        {
            var row = Box("row", parent);
            Text(Loc.T(key), "row-label", row);
            var slider = new Slider(min, max) { value = value };
            slider.AddToClassList("slider");
            row.Add(slider);
            Label number = Text(value.ToString(format), "row-value", row);
            slider.RegisterValueChangedCallback(e =>
            {
                number.text = e.newValue.ToString(format);
                changed(e.newValue);
            });
        }

        void Switch(VisualElement parent, string key, bool value, Action<bool> changed) =>
            Choice(parent, key, new[] { Loc.T("off"), Loc.T("on") }, value ? 1 : 0, i => changed(i == 1));

        void Video(VisualElement form, Action onBack)
        {
            SettingsData d = Settings.Data;
            string[] presets = { Loc.T("preset.0"), Loc.T("preset.1"), Loc.T("preset.2"), Loc.T("preset.3"), Loc.T("preset.4"), Loc.T("preset.5") };
            Choice(form, "video.preset", presets, d.preset, i =>
            {
                d.preset = i;
                if (i < 5)
                {
                    Quality.Fill(d, i);
                }
                Settings.Apply();
                ShowSettings(onBack);
            });
            Text(Loc.T("preset.note." + Mathf.Clamp(d.preset, 0, 5)), "form-note", form);
            var sizes = new List<string>();
            var values = new List<(int, int)>();
            int at = 0;
            foreach (Resolution r in Screen.resolutions)
            {
                if (values.Contains((r.width, r.height)))
                {
                    continue;
                }
                if (r.width == (d.width > 0 ? d.width : Screen.currentResolution.width) && r.height == (d.height > 0 ? d.height : Screen.currentResolution.height))
                {
                    at = values.Count;
                }
                values.Add((r.width, r.height));
                sizes.Add($"{r.width} \u00d7 {r.height}");
            }
            if (values.Count > 0)
            {
                Choice(form, "video.resolution", sizes.ToArray(), at, i =>
                {
                    (d.width, d.height) = values[i];
                    Quality.ApplyWindow(d);
                });
            }
            Choice(form, "video.window", new[] { Loc.T("window.0"), Loc.T("window.1"), Loc.T("window.2") }, d.windowMode, i =>
            {
                d.windowMode = i;
                Quality.ApplyWindow(d);
            });
            Switch(form, "video.vsync", d.vsync, v => { d.vsync = v; Settings.Apply(); });
            int[] limits = { 30, 60, 75, 90, 120, 144, 165, 240, 0 };
            Choice(form, "video.limit", Array.ConvertAll(limits, l => l == 0 ? Loc.T("unlimited") : l + " FPS"), Mathf.Max(0, Array.IndexOf(limits, d.fpsLimit)),
                i => { d.fpsLimit = limits[i]; Settings.Apply(); });
            Choice(form, "video.menulimit", new[] { "30 FPS", "60 FPS" }, d.menuLimit <= 30 ? 0 : 1, i => { d.menuLimit = i == 0 ? 30 : 60; Settings.Apply(); });
            Slide(form, "video.brightness", d.brightness, -1f, 1f, v => { d.brightness = v; Settings.Apply(); }, "+0.0;-0.0;0");
            Slide(form, "video.fov", d.fov, 55f, 95f, v => d.fov = v, "0");
            Switch(form, "video.fps", d.showFps, v => d.showFps = v);
            Switch(form, "video.ping", d.showPing, v => d.showPing = v);
            Switch(form, "video.performance", d.showPerformance, v => d.showPerformance = v);
            Text(Loc.T("video.detail"), "form-title", form);
            void Custom(Action change)
            {
                change();
                d.preset = 5;
                Settings.Apply();
            }
            Slide(form, "video.scale", d.renderScale, 0.5f, 1.25f, v => Custom(() => d.renderScale = v));
            Slide(form, "video.distance", d.viewDistance, 20f, 90f, v => Custom(() => d.viewDistance = v), "0 m");
            Slide(form, "video.lod", d.lodBias, 0.4f, 3f, v => Custom(() => d.lodBias = v), "0.0");
            Choice(form, "video.models", new[] { Loc.T("models.0"), Loc.T("models.1"), Loc.T("models.2") }, d.models, i => Custom(() => d.models = i));
            Choice(form, "video.textures", new[] { Loc.T("texture.0"), Loc.T("texture.1"), Loc.T("texture.2") }, d.textureDrop, i => Custom(() => d.textureDrop = i));
            Choice(form, "video.shadows", new[] { Loc.T("off"), Loc.T("shadow.1"), Loc.T("shadow.2") }, d.shadows, i => Custom(() => d.shadows = i));
            Slide(form, "video.shadowdistance", d.shadowDistance, 6f, 40f, v => Custom(() => d.shadowDistance = v), "0 m");
            Choice(form, "video.lighting", new[] { Loc.T("lighting.0"), Loc.T("lighting.1"), Loc.T("lighting.2") }, d.lighting, i => Custom(() => d.lighting = i));
            Choice(form, "video.reflections", new[] { Loc.T("off"), Loc.T("reflections.1"), Loc.T("reflections.2") }, d.reflections, i => Custom(() => d.reflections = i));
            Choice(form, "video.smoothing", new[] { Loc.T("off"), Loc.T("smoothing.1"), Loc.T("smoothing.2") }, d.smoothing, i => Custom(() => d.smoothing = i));
            Choice(form, "video.air", new[] { Loc.T("off"), Loc.T("air.1"), Loc.T("air.2") }, d.air, i => Custom(() => d.air = i));
            Switch(form, "video.occlusion", d.occlusion, v => Custom(() => d.occlusion = v));
            Switch(form, "video.bloom", d.bloom, v => Custom(() => d.bloom = v));
            Switch(form, "video.motion", d.motionBlur, v => Custom(() => d.motionBlur = v));
            Slide(form, "video.grain", d.grain, 0f, 1f, v => Custom(() => d.grain = v));
            Slide(form, "video.effects", d.cameraEffects, 0f, 1f, v => Custom(() => d.cameraEffects = v));
            Slide(form, "video.particles", d.particles, 0.2f, 1.5f, v => Custom(() => d.particles = v));
            Text(Loc.T("video.lighting.note"), "form-note", form);
        }

        void Audio(VisualElement form)
        {
            SettingsData d = Settings.Data;
            Slide(form, "audio.master", d.master, 0f, 1f, v => { d.master = v; AudioListener.volume = v; });
            Slide(form, "audio.effects", d.effects, 0f, 1f, v => d.effects = v);
            Slide(form, "audio.ambience", d.ambience, 0f, 1f, v => d.ambience = v);
            Slide(form, "audio.music", d.music, 0f, 1f, v => d.music = v);
            Slide(form, "audio.interface", d.interfaceVolume, 0f, 1f, v => d.interfaceVolume = v);
            Text(Loc.T("audio.voice"), "form-title", form);
            Switch(form, "audio.chat", d.voiceChat, v => { d.voiceChat = v; Game.I.voice.Restart(); });
            Slide(form, "audio.voices", d.voices, 0f, 1.5f, v => d.voices = v);
            var devices = new List<string> { Loc.T("audio.default") };
            devices.AddRange(Microphone.devices);
            Choice(form, "audio.microphone", devices.ToArray(), Mathf.Max(0, devices.IndexOf(d.microphone)), i =>
            {
                d.microphone = i == 0 ? "" : devices[i];
                Game.I.voice.Restart();
            });
            Slide(form, "audio.gain", d.micGain, 0.2f, 3f, v => d.micGain = v);
            Switch(form, "audio.open", d.openMic, v => d.openMic = v);
            Switch(form, "audio.creatures", d.creaturesHearMe, v => d.creaturesHearMe = v);
        }

        void Keys(VisualElement form, Action onBack)
        {
            SettingsData d = Settings.Data;
            Slide(form, "control.sensitivity", d.sensitivity, 0.1f, 4f, v => d.sensitivity = v, "0.00");
            Switch(form, "control.invert", d.invertY, v => d.invertY = v);
            Switch(form, "control.crouch", d.toggleCrouch, v => d.toggleCrouch = v);
            Switch(form, "control.sprint", d.toggleSprint, v => d.toggleSprint = v);
            Text(Loc.T("control.bindings"), "form-title", form);
            foreach (Controls.Entry entry in Controls.Entries())
            {
                Controls.Entry e = entry;
                var row = Box("row", form);
                Text(Loc.T(e.key), "row-label", row);
                Button key = null;
                key = Press(Controls.Name(e.action, e.binding), "button key-button", () =>
                {
                    key.text = "\u2026";
                    Controls.Rebind(e, () => ShowSettings(onBack));
                }, row);
            }
            Press(Loc.T("control.reset"), "button", () =>
            {
                Controls.ResetBindings();
                ShowSettings(onBack);
            }, form);
        }

        void Play(VisualElement form)
        {
            SettingsData d = Settings.Data;
            Choice(form, "game.language", new[] { "Türkçe", "English" }, d.language == "en" ? 1 : 0, i =>
            {
                d.language = i == 1 ? "en" : "tr";
                Settings.Save();
                Settings.Apply();
            });
            Switch(form, "game.subtitles", d.subtitles, v => d.subtitles = v);
            Slide(form, "game.bob", d.headBob, 0f, 1f, v => d.headBob = v);
            Slide(form, "game.shake", d.cameraShake, 0f, 1f, v => d.cameraShake = v);
            Slide(form, "game.scares", d.scares, 0f, 1f, v => d.scares = v);
            Switch(form, "game.flashes", d.reduceFlashes, v => d.reduceFlashes = v);
            Text(Loc.T("game.flashes.note"), "form-note", form);
        }

        // ------------------------------------------------------------------ archive

        void ShowArchive()
        {
            OpenMenu("page page-settings", ShowMain, ShowArchive);
            VisualElement side = Side("menu.archive");
            Text(Loc.T("archive.count", Save.Data.documents.Count, Documents.All.Length), "form-note", side);
            var list = Box("menu-list", side);
            Option(list, "menu.back", Back);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("settings");
            page.Add(scroll);
            VisualElement form = scroll.contentContainer;
            Text(Loc.T("archive.documents"), "form-title", form);
            foreach (string key in Documents.All)
            {
                string k = key;
                bool known = Save.Data.documents.Contains(k);
                Button item = Press(known ? Documents.TitleOf(k) : "\u2014", "archive-item", () => Read(k), form);
                item.SetEnabled(known);
            }
            Text(Loc.T("archive.achievements"), "form-title", form);
            foreach (string key in Save.Achievements)
            {
                bool done = Save.Data.achievements.Contains(key);
                var row = Box("ach " + (done ? "ach-on" : "ach-off"), form);
                Text(Loc.T("ach." + key), "ach-name", row);
                Text(Loc.T("ach." + key + ".how"), "ach-how", row);
            }
            Text(Loc.T("archive.credits"), "form-title", form);
            Text(Loc.T("credits"), "form-note", form);
        }

        // ------------------------------------------------------------------ pause, loading, endings

        void OpenPause()
        {
            CloseModal();
            Game.I.Pause(true);
            Action resume = () =>
            {
                Game.I.Pause(false);
                CloseMenu();
                Capture(true);
            };
            OpenMenu("page page-pause", resume, OpenPause);
            VisualElement side = Side("pause.title");
            var list = Box("menu-list", side);
            Option(list, "pause.resume", Back);
            Option(list, "menu.settings", () => ShowSettings(OpenPause));
            Session session = Game.I.session;
            if (session != null && session.Online && session.Host && Lobby.Code.Length > 0)
            {
                Option(list, "pause.invite", () =>
                {
                    GUIUtility.systemCopyBuffer = Lobby.Code;
                    Toast("toast.copied");
                });
            }
            if (session != null && session.Host)
            {
                Option(list, "pause.restart", () =>
                {
                    Game.I.Pause(false);
                    Game.I.Retry();
                });
            }
            Option(list, "pause.leave", () => Game.I.ToMenu());
        }

        public void ShowLoading(RunInfo run)
        {
            Show(hud, false);
            CloseModal();
            OpenMenu("page page-loading", null, null);
            string biome = run.biome.ToString().ToLowerInvariant();
            Texture2D picture = Resources.Load<Texture2D>("UI/Loading/" + biome);
            if (picture != null)
            {
                var back = Box("loading-picture", page);
                back.style.backgroundImage = new StyleBackground(picture);
                back.schedule.Execute(() => back.AddToClassList("loading-picture-near")).StartingIn(60);
            }
            Text(run.endless ? Loc.T("card.endless", run.depth) : Loc.T("card.level", (int)run.biome + 1), "loading-over", page);
            Text(Loc.T("level." + biome), "loading-title", page);
            Text(Loc.T("intro." + biome), "loading-intro", page);
            var track = Box("loading-track", page);
            loadingFill = Box("loading-fill", track);
            loadingText = Text("", "loading-text", page);
            Text(Loc.T("tip." + UnityEngine.Random.Range(0, 12)), "loading-tip", page);
            Capture(true);
        }

        public void Loading(float progress, string stage)
        {
            if (loadingText == null)
            {
                return;
            }
            Fill(loadingFill, progress);
            loadingText.text = Loc.T(stage);
        }

        public void ShowGameOver()
        {
            Show(hud, false);
            ClearSubtitles();
            CloseModal();
            OpenMenu("page page-center page-dark", null, ShowGameOver);
            Text(Loc.T("over.title"), "over-title", page);
            RunInfo run = Game.I.session.run;
            Text(run.endless ? Loc.T("over.endless", run.depth) : Loc.T("over.note"), "big-note", page);
            Sfx.Flat("sting", 0.8f);
            if (Game.I.session.Host)
            {
                Press(Loc.T("over.retry"), "button", () => Game.I.Retry(), page);
            }
            else
            {
                Text(Loc.T("over.wait"), "form-note", page);
            }
            Press(Loc.T("pause.leave"), "button", () => Game.I.ToMenu(), page);
        }

        public void ShowEnding(int ending)
        {
            Show(hud, false);
            ClearSubtitles();
            CloseModal();
            OpenMenu("page page-center page-dark", null, () => ShowEnding(ending));
            Text(Loc.T("ending." + ending + ".title"), "over-title", page);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("ending-scroll");
            page.Add(scroll);
            Text(Loc.T("ending." + ending), "ending-text", scroll.contentContainer);
            Text(Loc.T("ending.count", Save.Data.endings.Count), "form-note", page);
            Press(Loc.T("pause.leave"), "button", () => Game.I.ToMenu(), page);
        }

        /// <summary>Small window with one message, for example a lost connection.</summary>
        public void Notice(string key)
        {
            OpenModal("notice");
            Text(Loc.Reason(key), "notice-text", card);
            var row = Box("notice-row", card);
            Press("OK", "button", CloseModal, row);
            if (key.StartsWith("net."))
            {
                Press(Loc.T("net.log"), "button button-plain", () => Application.OpenURL("file:///" + NetLog.Folder.Replace('\\', '/')), row);
            }
        }
    }
}
