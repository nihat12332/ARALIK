using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Aralik
{
    /// <summary>Things that open over the running game: papers, keypad, machine panels, pockets and journal.</summary>
    public sealed partial class Ui
    {
        VisualElement card;
        float modalSince;
        KeypadView keypad;
        DeviceView device;
        Label keypadText;
        string typed = "";

        VisualElement OpenModal(string classes)
        {
            modal.Clear();
            Show(modal, true);
            modalOpen = true;
            modalSince = Time.unscaledTime;
            keypad = null;
            device = null;
            card = Box(classes, modal);
            Capture(false);
            return card;
        }

        public void CloseModal()
        {
            if (!modalOpen)
            {
                return;
            }
            modalOpen = false;
            keypad = null;
            device = null;
            Show(modal, false);
            modal.Clear();
            Capture(Game.I.phase == Game.Phase.Playing && !menuOpen);
        }

        // ------------------------------------------------------------------ papers

        public void Read(string key)
        {
            Save.AddDocument(key);
            bool hand = Documents.IsHandwritten(key);
            OpenModal("paper" + (hand ? " paper-hand" : ""));
            Texture2D sheet = Bank.Texture("Signs/kagit" + (1 + Mathf.Abs(key.GetHashCode()) % 3) + "_bos");
            if (sheet != null)
            {
                card.style.backgroundImage = new StyleBackground(sheet);
            }
            Text(Documents.TitleOf(key), "paper-title", card);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("paper-scroll");
            card.Add(scroll);
            Text(Documents.BodyOf(key), "paper-text", scroll.contentContainer);
            Text(Loc.T("paper.close", Controls.Name(Controls.Interact)), "paper-close", modal);
        }

        void OpenJournal()
        {
            OpenModal("journal");
            Session session = Game.I.session;
            LevelRuntime level = LevelRuntime.Current;
            Text(Loc.T("journal.title"), "panel-title", card);
            Text(Loc.T("goal." + session.run.biome.ToString().ToLowerInvariant()), "journal-goal", card);
            Text(Loc.T("journal.collected", RunInfo.Count(session.run.tapes), RunInfo.Count(session.run.anchors)), "form-note", card);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("journal-scroll");
            card.Add(scroll);
            int count = 0;
            foreach (EntityDef entity in level.level.entities)
            {
                if ((entity.kind != EntityKind.Document && entity.kind != EntityKind.Ledger) || session.Get(entity.id) == 0)
                {
                    continue;
                }
                string key = entity.text;
                Press(Documents.TitleOf(key), "archive-item", () => Read(key), scroll.contentContainer);
                count++;
            }
            if (count == 0)
            {
                Text(Loc.T("journal.empty"), "form-note", scroll.contentContainer);
            }
        }

        // ------------------------------------------------------------------ keypad

        public void OpenKeypad(KeypadView view)
        {
            OpenModal("keypad");
            keypad = view;
            typed = "";
            keypadText = Text("____", "keypad-text", card);
            var grid = Box("keypad-grid", card);
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "OK" };
            foreach (string key in keys)
            {
                string k = key;
                Press(k, "keypad-key", () => Type(k), grid);
            }
            Text(Loc.T("paper.escape"), "paper-close", modal);
            modal.focusable = true;
            modal.UnregisterCallback<KeyDownEvent>(KeypadKeys);
            modal.RegisterCallback<KeyDownEvent>(KeypadKeys);
            modal.schedule.Execute(() => modal.Focus()).StartingIn(30);
        }

        void KeypadKeys(KeyDownEvent e)
        {
            if (keypad == null)
            {
                return;
            }
            if (e.keyCode >= KeyCode.Alpha0 && e.keyCode <= KeyCode.Alpha9)
            {
                Type(((int)e.keyCode - (int)KeyCode.Alpha0).ToString());
            }
            else if (e.keyCode >= KeyCode.Keypad0 && e.keyCode <= KeyCode.Keypad9)
            {
                Type(((int)e.keyCode - (int)KeyCode.Keypad0).ToString());
            }
            else if (e.keyCode == KeyCode.Backspace)
            {
                Type("C");
            }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Type("OK");
            }
        }

        void Type(string key)
        {
            if (keypad == null)
            {
                return;
            }
            Sfx.At("pad_key", keypad.transform.position, 0.7f, 12f);
            if (key == "C")
            {
                typed = "";
            }
            else if (key == "OK")
            {
                if (typed.Length > 0 && int.TryParse(typed, out int code))
                {
                    Game.I.session.Interact(keypad.def.id, code);
                }
                typed = "";
                return;
            }
            else if (typed.Length < 4)
            {
                typed += key;
            }
            keypadText.RemoveFromClassList("keypad-wrong");
            keypadText.text = typed.PadRight(4, '_');
            if (typed.Length == 4 && int.TryParse(typed, out int full))
            {
                Game.I.session.Interact(keypad.def.id, full);
                typed = "";
            }
        }

        public void KeypadResult(KeypadView view, int code)
        {
            if (keypad != view || keypadText == null)
            {
                return;
            }
            if (code == 2)
            {
                keypadText.text = "OK";
                modal.schedule.Execute(CloseModal).StartingIn(500);
                return;
            }
            keypadText.text = Loc.T(code == 3 ? "pad.nopower" : "pad.wrong");
            keypadText.AddToClassList("keypad-wrong");
        }

        // ------------------------------------------------------------------ machines

        public void OpenPanel(DeviceView view)
        {
            OpenModal("machine");
            device = view;
            DrawPanel();
        }

        void DrawPanel()
        {
            card.Clear();
            Session session = Game.I.session;
            int state = session.Get(device.def.id);
            LevelBlueprint level = LevelRuntime.Current.level;
            if (device.def.kind == EntityKind.Breakers)
            {
                Text(Loc.T("panel.breakers"), "panel-title", card);
                int limit = device.def.b;
                int used = 0;
                for (int i = 0; i < 6; i++)
                {
                    int load = level.vars.TryGetValue("load" + i, out int l) ? l : 0;
                    if (load == 0)
                    {
                        continue;
                    }
                    bool on = (state & (1 << i)) != 0;
                    used += on ? load : 0;
                    int index = i;
                    var row = Box("breaker-row", card);
                    Text(Loc.T("circuit." + level.biome.ToString().ToLowerInvariant() + "." + i), "breaker-name", row);
                    Text(load + " kW", "breaker-load", row);
                    Button lever = Press(on ? Loc.T("on") : Loc.T("off"), "button breaker" + (on ? " breaker-on" : ""), () => session.Interact(device.def.id, index + 1), row);
                    lever.userData = index;
                }
                var track = Box("load-track", card);
                var fill = Box("load-fill", track);
                Fill(fill, used / (float)Mathf.Max(1, limit));
                fill.EnableInClassList("load-over", used > limit);
                Text(Loc.T("panel.load", used, limit), "form-note", card);
            }
            else
            {
                Text(Loc.T("panel.pump"), "panel-title", card);
                Text(Loc.T("panel.pump.note"), "form-note", card);
                var row = Box("pump-row", card);
                for (int i = level.waterLevels.Length - 1; i >= 0; i--)
                {
                    int index = i;
                    Button b = Press(Loc.T("pump." + i), "button pump" + (state - 1 == i ? " breaker-on" : ""), () => session.Interact(device.def.id, index + 1), row);
                    b.SetEnabled(state > 0);
                }
                if (state == 0)
                {
                    Text(Loc.T("pad.nopower"), "form-note", card);
                }
            }
            Text(Loc.T("paper.escape"), "paper-close", card);
        }

        public void PanelResult(DeviceView view, int code)
        {
            if (device == view && modalOpen)
            {
                modal.schedule.Execute(() =>
                {
                    if (device == view)
                    {
                        DrawPanel();
                    }
                }).StartingIn(60);
            }
        }

        // ------------------------------------------------------------------ pockets

        int dragged = -1;

        void OpenBag()
        {
            OpenModal("bag");
            dragged = -1;
            DrawBag();
        }

        void DrawBag()
        {
            card.Clear();
            LocalPlayer player = Game.I.player;
            Bag bag = player.bag;
            Text(Loc.T("bag.title"), "panel-title", card);
            var grid = Box("bag-grid", card);
            var info = Box("bag-info", card);
            void Describe(int index)
            {
                info.Clear();
                Bag.Slot slot = bag.slots[index];
                if (slot.count == 0)
                {
                    return;
                }
                ItemInfo item = ItemTable.Of(slot.item);
                Text(Loc.T(item.key), "bag-name", info);
                Text(Loc.T(item.key + ".info"), "bag-text", info);
                var row = Box("bag-actions", info);
                if (item.usable)
                {
                    Press(Loc.T("bag.use"), "button button-small", () =>
                    {
                        bag.Select(index);
                        CloseModal();
                        player.UseNow();
                    }, row);
                }
                Press(Loc.T("bag.hold"), "button button-small", () =>
                {
                    bag.Select(index);
                    DrawBag();
                }, row);
                Press(Loc.T("bag.drop"), "button button-small", () =>
                {
                    bag.Select(index);
                    player.DropOne();
                    DrawBag();
                }, row);
            }
            for (int i = 0; i < Bag.Size; i++)
            {
                int index = i;
                Bag.Slot slot = bag.slots[i];
                Button cell = Press("", "bag-cell" + (i == bag.selected ? " slot-selected" : "") + (dragged == i ? " bag-dragged" : ""), () =>
                {
                    if (dragged >= 0 && dragged != index)
                    {
                        bag.Swap(dragged, index);
                        dragged = -1;
                        DrawBag();
                        return;
                    }
                    dragged = bag.slots[index].count > 0 && dragged != index ? index : -1;
                    DrawBag();
                }, grid);
                if (slot.count > 0)
                {
                    var icon = Box("bag-icon", cell);
                    icon.style.backgroundImage = new StyleBackground(Icon(slot.item));
                    if (slot.count > 1)
                    {
                        Text(slot.count.ToString(), "slot-count", cell);
                    }
                }
            }
            Describe(dragged >= 0 ? dragged : bag.selected);
            Text(Loc.T("bag.equipment", Mathf.CeilToInt(player.vitals.battery), Mathf.CeilToInt(Mathf.Max(0f, player.maskLeft))), "form-note", card);
            Text(Loc.T("bag.help"), "form-note", card);
        }
    }

    /// <summary>Titles and order of all documents. The first line of a text is its title.</summary>
    public static class Documents
    {
        public static readonly string[] All =
        {
            "l1.arrival", "l1.clocks.hour.forward", "l1.clocks.hour.back", "l1.clocks.minute.forward", "l1.clocks.minute.back", "l1.listener", "l1.walls",
            "l1.memo", "l1.team8", "l1.tape",
            "l2.power", "l2.dimmed", "l2.gas", "l2.shift", "l2.team8", "l2.tape",
            "l3.pressure", "l3.soot", "l3.steam", "l3.crew", "l3.team8", "l3.tape",
            "l4.pumps", "l4.still", "l4.symbols", "l4.lifeguard", "l4.team8", "l4.tape",
            "l5.ledger", "l5.bells", "l5.guest", "l5.doors", "l5.team8", "l5.tape",
            "l6.list", "l6.chime", "l6.announcer", "l6.cold", "l6.team8", "l6.tape",
            "l7.rails", "l7.passenger", "l7.timetable", "l7.driver", "l7.team8", "l7.tape",
            "l8.welcome", "l8.neighbours", "l8.wrong", "l8.home", "l8.team8", "l8.tape",
            "l9.project", "l9.founder", "l9.tapes", "l9.last",
        };

        static bool Split(string key, out string title, out string body)
        {
            string text = Loc.T("doc." + key);
            int at = text.IndexOf('\n');
            title = at > 0 ? text.Substring(0, at).Trim() : text;
            body = at > 0 ? text.Substring(at + 1).Trim('\n') : "";
            return at > 0;
        }

        public static string TitleOf(string key)
        {
            Split(key, out string title, out _);
            return title;
        }

        public static string BodyOf(string key)
        {
            Split(key, out _, out string body);
            // numbers that depend on the level, for example a room or a pressure
            LevelBlueprint level = LevelRuntime.Current != null ? LevelRuntime.Current.level : null;
            int from;
            while ((from = body.IndexOf('{')) >= 0)
            {
                int to = body.IndexOf('}', from);
                if (to < 0)
                {
                    break;
                }
                string name = body.Substring(from + 1, to - from - 1);
                string value = level != null && level.vars.TryGetValue(name, out int number) ? Value(level, name, number) : "?";
                body = body.Substring(0, from) + value + body.Substring(to + 1);
            }
            return body;
        }

        /// <summary>Numbers stay numbers, entries of the shopping list become words.</summary>
        static string Value(LevelBlueprint level, string name, int number)
        {
            if (level.biome != Biome.Market || name.Length != 2 || name[0] != 'p')
            {
                return number.ToString();
            }
            Session net = Game.I.session;
            bool have = false;
            foreach (EntityDef entity in level.entities)
            {
                have |= net != null && entity.kind == EntityKind.Pickup && entity.item == Item.Product && entity.b == number && net.Get(entity.id) == 1;
            }
            return Loc.T("product." + GenMarket.Goods[number]) + (have ? "  " + Loc.T("list.have") : "");
        }

        public static bool IsHandwritten(string key) => key.EndsWith("team8") || key == "l1.walls" || key == "l3.crew" || key == "l8.home" || key == "l9.last"
            || key == "l7.driver" || key == "l5.doors";
    }
}
