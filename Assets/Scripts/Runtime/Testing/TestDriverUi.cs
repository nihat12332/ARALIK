using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;

namespace Aralik
{
    /// <summary>Opens every screen of the interface in turn and keeps a picture of each. Started with -uitour tr+en.</summary>
    public sealed partial class TestDriver
    {
        string pictures = "";

        /// <summary>Saves what is on the screen now, interface included.</summary>
        IEnumerator Snap(string name)
        {
            yield return new WaitForEndOfFrame();
            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, pictures + name + ".jpg"), shot.EncodeToJPG(92));
            Destroy(shot);
        }

        /// <summary>The screens are private to the interface, a test may open them all the same.</summary>
        static void Open(string method, params object[] values)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo found = typeof(Ui).GetMethod(method, flags);
            if (found == null)
            {
                throw new MissingMethodException("Ui." + method);
            }
            found.Invoke(Game.I.ui, values);
        }

        static void Field(string name, object value) =>
            typeof(Ui).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(Game.I.ui, value);

        static void ScrollDown()
        {
            VisualElement root = Game.I.ui.GetComponent<UIDocument>().rootVisualElement;
            root.Query<ScrollView>().ForEach(view => view.verticalScroller.value = view.verticalScroller.highValue);
        }

        IEnumerator UiTour()
        {
            string wanted = Launch.Text("uitour", "1");
            SaveData save = Save.Data;
            save.hasRun = true;
            save.runLevel = 4;
            save.unlocked = 9;
            save.bestDepth = 7;
            foreach (string language in (wanted == "1" ? "tr+en" : wanted).Split('+'))
            {
                pictures = language + "_";
                Settings.Data.language = language;
                Settings.Apply();
                Game.I.ToMenu();
                yield return new WaitForSecondsRealtime(1f);
                yield return WaitFor(() => LevelRuntime.Current != null && LevelRuntime.Current.ready, 90f, "backdrop");
                yield return new WaitForSecondsRealtime(3f);
                yield return Menus();
                yield return InGame(Biome.Underground, EntityKind.Breakers);
                if (!failed)
                {
                    yield return InGame(Biome.Pools, EntityKind.Pump);
                }
                if (failed)
                {
                    yield break;
                }
            }
        }

        IEnumerator Menus()
        {
            var wait = new WaitForSecondsRealtime(0.5f);
            Open("ShowMain");
            yield return wait;
            yield return Snap("01_main");
            Open("ShowAlone");
            yield return wait;
            yield return Snap("02_alone");
            Open("ShowEndless");
            yield return wait;
            yield return Snap("03_endless");
            Open("ShowTogether");
            yield return new WaitForSecondsRealtime(2f);
            yield return Snap("04_together");
            for (int tab = 0; tab < 4; tab++)
            {
                Field("settingsTab", tab);
                Open("ShowSettings", (Action)(() => { }));
                yield return wait;
                yield return Snap("05_settings_" + tab);
                if (tab == 0 || tab == 2)
                {
                    ScrollDown();
                    yield return wait;
                    yield return Snap("05_settings_" + tab + "_end");
                }
            }
            for (int i = 0; i < Documents.All.Length; i += 2)
            {
                Save.AddDocument(Documents.All[i]);
            }
            foreach (string key in new[] { "first_escape", "stairs", "unseen" })
            {
                if (!Save.Data.achievements.Contains(key))
                {
                    Save.Data.achievements.Add(key);
                }
            }
            Open("ShowArchive");
            yield return wait;
            yield return Snap("06_archive");
            ScrollDown();
            yield return wait;
            yield return Snap("06_archive_end");
            Open("Read", Documents.All[0]);
            yield return wait;
            yield return Snap("07_read_menu");
            Game.I.ui.CloseModal();
            Game.I.ui.Notice("error.level");
            yield return wait;
            yield return Snap("08_notice");
            Game.I.ui.CloseModal();
            if (Lobby.Host(Launch.NewRun(Biome.Pipes, 2, false), "Gece vardiyası", "", true, 4, out string error))
            {
                Game.I.ui.ShowLobby();
                yield return new WaitForSecondsRealtime(1.5f);
                Net.SendChat("Merhaba, hazır mısınız?");
                yield return wait;
                yield return Snap("09_lobby");
            }
            else
            {
                Write("lobby not opened: " + error);
            }
            Game.I.ToMenu();
            yield return new WaitForSecondsRealtime(1f);
            for (int level = 0; level < 9; level += 4)
            {
                Game.I.ui.ShowLoading(Launch.NewRun((Biome)level, 1, false));
                Game.I.ui.Loading(0.62f, "load.light");
                yield return wait;
                yield return Snap("10_loading_" + (level + 1));
            }
        }

        IEnumerator InGame(Biome biome, EntityKind machine)
        {
            RunInfo run = Launch.NewRun(biome, 1, false);
            run.seed = 5;
            run.tapes = 1;
            Game.I.StartAlone(run);
            yield return WaitFor(() => Game.I.phase == Game.Phase.Playing, 120f, "level for the interface");
            if (failed)
            {
                yield break;
            }
            Take(Player, true);
            string prefix = "g" + ((int)biome + 1) + "_";
            var wait = new WaitForSecondsRealtime(0.6f);
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Snap(prefix + "01_card");
            foreach ((Item item, int count) in new[] { (Item.Battery, 3), (Item.MedKit, 1), (Item.Pills, 2), (Item.GlowStick, 4), (Item.Fuse, 2), (Item.AlarmClock, 1), (Item.Mask, 1) })
            {
                Player.bag.Add(item, count);
            }
            Vitals vitals = Player.vitals;
            vitals.hp = 62f;
            vitals.sanity = 48f;
            vitals.stamina = 40f;
            vitals.battery = 17f;
            vitals.breath = 55f;
            Game.I.ui.Toast("toast.achievement", "@ach.first_escape");
            Game.I.ui.Toast("toast.copied");
            Game.I.ui.Subtitles("doc.l" + ((int)biome + 1) + ".tape", 60f, null);
            Game.I.ui.Ping(Net.Me, Player.Eye + Player.transform.forward * 5f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Snap(prefix + "02_hud");
            LevelRuntime runtime = LevelRuntime.Current;
            foreach (EntityKind kind in new[] { EntityKind.Pickup, EntityKind.Door, EntityKind.Document, machine })
            {
                EntityDef found = null;
                foreach (EntityDef entity in runtime.level.entities)
                {
                    if (entity.kind == kind && (found == null || Creature.Flat(entity.pos, Player.Feet) < Creature.Flat(found.pos, Player.Feet)))
                    {
                        found = entity;
                    }
                }
                if (found == null)
                {
                    continue;
                }
                Vector3 front = found.pos + Quaternion.Euler(0f, found.yaw, 0f) * Vector3.forward * 1.1f;
                if (runtime.nav.Snap(front, out Vector3 free, NavUse.Walk, 5))
                {
                    Player.Teleport(free, 0f);
                }
                yield return new WaitForSecondsRealtime(0.8f);
                var box = runtime.entities[found.id].GetComponentInChildren<Collider>();
                Vector2 aim = Aim(Player, box != null ? box.bounds.center : found.pos);
                Player.yaw = aim.x;
                Player.pitch = Mathf.Clamp(aim.y, -80f, 80f);
                yield return wait;
                yield return Snap(prefix + "03_prompt_" + kind);
                if (kind == machine && runtime.entities[found.id] is DeviceView device)
                {
                    Game.I.ui.OpenPanel(device);
                    yield return wait;
                    yield return Snap(prefix + "04_panel");
                    Game.I.ui.CloseModal();
                }
            }
            Open("OpenBag");
            yield return wait;
            yield return Snap(prefix + "05_bag");
            Game.I.ui.CloseModal();
            foreach (EntityDef entity in runtime.level.entities)
            {
                if (entity.kind == EntityKind.Document)
                {
                    Net.Interact(entity.id);
                }
            }
            yield return wait;
            Game.I.ui.CloseModal();
            Open("OpenJournal");
            yield return wait;
            yield return Snap(prefix + "06_journal");
            int page = 0;
            foreach (string key in Documents.All)
            {
                if (key.StartsWith("l" + ((int)biome + 1) + "."))
                {
                    Game.I.ui.Read(key);
                    yield return wait;
                    yield return Snap(prefix + "07_read_" + page++);
                }
            }
            Game.I.ui.CloseModal();
            KeypadView pad = FindFirstObjectByType<KeypadView>();
            if (pad != null)
            {
                Game.I.ui.OpenKeypad(pad);
                yield return wait;
                yield return Snap(prefix + "08_keypad");
                Game.I.ui.KeypadResult(pad, 1);
                yield return wait;
                yield return Snap(prefix + "08_keypad_wrong");
                Game.I.ui.CloseModal();
            }
            Open("OpenPause");
            yield return wait;
            yield return Snap(prefix + "09_pause");
            Game.I.Pause(false);
            Open("CloseMenu");
            Game.I.ui.ShowGameOver();
            yield return wait;
            yield return Snap(prefix + "10_over");
            if (biome == Biome.Underground)
            {
                for (int ending = 0; ending < 3; ending++)
                {
                    Game.I.ui.ShowEnding(ending);
                    yield return wait;
                    yield return Snap("11_ending_" + ending);
                    ScrollDown();
                    yield return wait;
                    yield return Snap("11_ending_" + ending + "_end");
                }
            }
        }
    }
}
