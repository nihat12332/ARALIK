using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Aralik
{
    /// <summary>Counters of the current level, shown on the summary and used for achievements.</summary>
    public sealed class RunStats
    {
        public float started;
        public float walked;
        public float sprinted;
        public int downs;
        public bool torchUsed;
        public bool creatureSeen;

        public void Step(float length, bool sprint)
        {
            walked += length;
            sprinted += sprint ? length : 0f;
        }
    }

    /// <summary>Entry point and glue: menu, loading, playing and everything that has to know about all the others.</summary>
    public sealed partial class Game : MonoBehaviour
    {
        public enum Phase { Boot, Menu, Loading, Playing, Ended }

        public static Game I;
        Phase now = Phase.Boot;

        public Phase phase
        {
            get => now;
            set
            {
                if (now != value)
                {
                    now = value;
                    Quality.LimitFrames();
                }
            }
        }

        public Camera MenuCamera => menuCamera;
        public Session session;
        public LocalPlayer player;
        public Ui ui;
        public Feelings feelings;
        public VoiceChat voice;
        public RunStats Stats = new RunStats();
        public readonly Dictionary<int, CreatureView> creatures = new Dictionary<int, CreatureView>();

        public float Difficulty => session != null ? session.run.difficulty : 1f;
        public float DamageScale => session == null ? 1f : 0.6f + 0.25f * session.run.difficulty;
        public LevelRuntime Level => LevelRuntime.Current;
        public bool Paused { get; private set; }

        readonly List<(float, Action)> later = new List<(float, Action)>();
        Coroutine building;
        Camera menuCamera;
        Scene levelScene;
        bool sceneLoaded;

        void Awake()
        {
            if (I != null)
            {
                Destroy(gameObject);
                return;
            }
            I = this;
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            OldName.MoveFiles();
            Settings.Load();
            Loc.Set(Settings.Data.language);
            Save.Load();
            Launch.Parse();
            Perf.Start();
            NetLog.Open();
            Controls.Init();
            PropTable.EnsureLoaded();
            Sfx.Init(transform);
            feelings = gameObject.AddComponent<Feelings>();
            voice = gameObject.AddComponent<VoiceChat>();
            ui = Ui.Create(transform);
            Settings.Apply();
        }

        void Start()
        {
            if (!Launch.Run(this))
            {
                Settings.Save(); // retain the random local identity between launches
                ShowMenu();
                ui.ShowIntro();
            }
            StartCoroutine(Sfx.Preload());
        }

        void OnDestroy()
        {
            if (I == this)
            {
                session?.Dispose();
                session = null;
                I = null;
            }
        }

        void OnApplicationFocus(bool focus) => Quality.Focus(focus);

        void OnApplicationQuit()
        {
            Save.Data.playTime += Time.realtimeSinceStartup;
            Save.Write();
            session?.Dispose();
            session = null;
            NetLog.Close();
            Perf.Stop();
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            Perf.Frame();
            float delta = Time.deltaTime;
            Lobby.Tick();
            session?.Tick(Paused && !session.Online ? 0f : Time.unscaledDeltaTime);
            for (int i = later.Count - 1; i >= 0; i--)
            {
                (float due, Action action) = later[i];
                if (Time.time >= due)
                {
                    later.RemoveAt(i);
                    action();
                }
            }
            if (phase == Phase.Playing && Level != null && Level.ready)
            {
                Avatars();
                Level.water?.Tick(delta);
                TickBlackout(delta);
            }
            else if (phase == Phase.Menu)
            {
                TickMenu(delta);
            }
        }

        void LateUpdate()
        {
            LevelRuntime runtime = Level;
            if (runtime == null || !runtime.ready)
            {
                return;
            }
            Camera eye = phase == Phase.Menu ? menuCamera : player != null ? player.view : null;
            if (eye == null)
            {
                return;
            }
            Vector3 position = eye.transform.position;
            float time = session != null ? session.Now : Time.time;
            Perf.Begin(Perf.Part.Visibility);
            runtime.Tick(position, time, Time.deltaTime, Settings.Data.viewDistance);
            Perf.End(Perf.Part.Visibility);
            runtime.look?.Tick(runtime, position, Time.deltaTime);
            Torches();
        }

        static readonly int TorchCount = Shader.PropertyToID("_TorchCount");
        static readonly int TorchPos = Shader.PropertyToID("_TorchPos");
        static readonly int TorchDir = Shader.PropertyToID("_TorchDir");
        static readonly int TorchColor = Shader.PropertyToID("_TorchColor");
        readonly Vector4[] torchPos = new Vector4[8];
        readonly Vector4[] torchDir = new Vector4[8];
        readonly Vector4[] torchColor = new Vector4[8];

        /// <summary>Beams for the volumetric air.</summary>
        void Torches()
        {
            int count = 0;
            void Add(Light light, float strength)
            {
                if (light == null || !light.isActiveAndEnabled || count >= 8)
                {
                    return;
                }
                Transform t = light.transform;
                Color c = light.color * (light.intensity * 0.022f * strength);
                torchPos[count] = new Vector4(t.position.x, t.position.y, t.position.z, light.range);
                Vector3 f = t.forward;
                torchDir[count] = new Vector4(f.x, f.y, f.z, Mathf.Cos(light.spotAngle * 0.5f * Mathf.Deg2Rad));
                torchColor[count] = new Vector4(c.r, c.g, c.b, Mathf.Cos(light.innerSpotAngle * 0.5f * Mathf.Deg2Rad));
                count++;
            }
            if (player != null && phase == Phase.Playing)
            {
                Add(player.torch, 0.5f);
            }
            if (session != null)
            {
                foreach (PlayerInfo info in session.players.Values)
                {
                    if (info.avatar != null)
                    {
                        Add(info.avatar.torch, 1f);
                    }
                }
            }
            Shader.SetGlobalInt(TorchCount, count);
            Shader.SetGlobalVectorArray(TorchPos, torchPos);
            Shader.SetGlobalVectorArray(TorchDir, torchDir);
            Shader.SetGlobalVectorArray(TorchColor, torchColor);
        }

        void Avatars()
        {
            if (session == null)
            {
                return;
            }
            foreach (PlayerInfo info in session.players.Values)
            {
                bool wanted = !info.local && info.connected && info.loaded;
                if (wanted && info.avatar == null)
                {
                    PlayerAvatar.Create(info, Level.transform);
                }
                else if (!wanted && info.avatar != null)
                {
                    Destroy(info.avatar.gameObject);
                    info.avatar = null;
                }
            }
        }

        public void Later(float seconds, Action action) => later.Add((Time.time + seconds, action));

        // ------------------------------------------------------------------ starting and leaving games

        /// <summary>The kit belongs to a saved run, a new game starts with what the Institute hands out.</summary>
        public void StartAlone(RunInfo run, RunKit saved = null)
        {
            CloseSession();
            carried = false;
            kit = saved;
            session = Session.Alone(run);
            session.Closed += OnClosed;
            session.LoadLevel();
        }

        public void Attach(Session next)
        {
            CloseSession();
            carried = false;
            kit = null;
            session = next;
            session.Closed += OnClosed;
        }

        void OnClosed(string reason)
        {
            if (Lobby.Recovering)
            {
                CloseSession();
                if (!Lobby.RecoveryFailed(reason))
                {
                    RecoveryEnded(reason);
                }
                return;
            }
            bool comeback = session != null && !session.Host && session.Ready && Lobby.CanRecover(reason);
            if (!comeback)
            {
                ToMenu(reason);
                return;
            }
            ToMenu();
            Lobby.BeginRecovery(reason);
            ui.ShowRecovering();
        }

        /// <summary>The way back is closed. The menu says why and still offers the last room.</summary>
        public void RecoveryEnded(string reason)
        {
            Lobby.StopRecovery();
            CloseSession();
            ui.ShowMain();
            ui.Notice(reason);
        }

        public void CancelRecovery()
        {
            Lobby.StopRecovery();
            CloseSession();
            ui.ShowMain();
        }

        void CloseSession()
        {
            if (session != null)
            {
                session.Closed -= OnClosed;
                session.Dispose();
                session = null;
            }
            Lobby.Close();
        }

        public void ToMenu(string message = null)
        {
            Pause(false);
            CloseSession();
            StopBuilding();
            ClearLevel();
            later.Clear();
            ShowMenu();
            if (!string.IsNullOrEmpty(message))
            {
                ui.Notice(message);
            }
        }

        public void Pause(bool on)
        {
            Paused = on;
            Time.timeScale = on && session != null && !session.Online ? 0f : 1f;
            AudioListener.pause = on && session != null && !session.Online;
        }

        // ------------------------------------------------------------------ levels

        public void BeginLevel(RunInfo run, int serial)
        {
            comeback = null;
            StopBuilding();
            session.ResetStart();
            building = StartCoroutine(Build(run, serial));
        }

        void StopBuilding()
        {
            if (building != null)
            {
                StopCoroutine(building);
                building = null;
            }
        }

        void ClearLevel()
        {
            feelings.Clear();
            creatures.Clear();
            marks.Clear();
            Sfx.StopAll();
            if (player != null)
            {
                player.hiding = null;
                player.transform.SetParent(transform, true);
                player.gameObject.SetActive(false);
            }
            if (session != null)
            {
                foreach (PlayerInfo info in session.players.Values)
                {
                    info.avatar = null;
                }
            }
            if (Level != null)
            {
                Destroy(Level.gameObject);
                LevelRuntime.Current = null;
            }
            Hearing.Forget();
            ui.ClearSubtitles();
        }

        IEnumerator Build(RunInfo run, int serial)
        {
            phase = Phase.Loading;
            feelings.BlackoutNow(1f);
            ui.ShowLoading(run);
            yield return null;
            ClearLevel();
            yield return null;
            if (sceneLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(levelScene);
                sceneLoaded = false;
            }
            Bank.ReleaseLevel();
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            AsyncOperation loading = SceneManager.LoadSceneAsync("Level", LoadSceneMode.Additive);
            if (loading != null)
            {
                yield return loading;
                levelScene = SceneManager.GetSceneByName("Level");
                SceneManager.SetActiveScene(levelScene);
                sceneLoaded = true;
            }
            LevelRuntime runtime = LevelRuntime.Create();
            if (sceneLoaded)
            {
                SceneManager.MoveGameObjectToScene(runtime.gameObject, levelScene);
            }
            // a new camera angle every frame keeps the loading screen alive, so the work is cut into small pieces
            int rays = Quality.LightRays;
            IEnumerator steps = runtime.BuildSteps(run.biome, run.seed, run.difficulty, run.players, run.endless, rays, 3f);
            while (steps.MoveNext())
            {
                if (steps.Current is Task task)
                {
                    while (!task.IsCompleted)
                    {
                        yield return null;
                    }
                }
                else
                {
                    yield return null;
                }
                ui.Loading(runtime.progress, runtime.stage);
            }
            building = null;
            if (!runtime.ready)
            {
                ToMenu("error.level");
                yield break;
            }
            Debug.Log(runtime.buildReport);
            runtime.look.ApplySettings(Settings.Data);
            if (player == null)
            {
                player = LocalPlayer.Create(transform);
            }
            HideMenuCamera();
            player.gameObject.SetActive(true);
            player.Spawn(SpawnPoint(runtime, session.LocalId), runtime.level.startYaw, carried);
            if (!carried)
            {
                Equip(run);
            }
            kit = null;
            player.Frozen = true;
            carried = true;
            Stats = new RunStats { started = Time.time };
            // streaming needs a moment to put the furniture around the first view
            for (int i = 0; i < 6; i++)
            {
                runtime.Tick(player.Eye, session.Now, 0.02f, Settings.Data.viewDistance, 80);
                yield return null;
            }
            session.LocalLoaded(serial);
            ui.Loading(1f, session.Started ? "" : "load.wait");
        }

        bool carried;       // the bag comes along from the level before
        RunKit kit;

        /// <summary>Pockets at the start of a session: from the save, or a small first aid for a late start.</summary>
        void Equip(RunInfo run)
        {
            if (kit?.bag != null && kit.bag.Length == Bag.Size * 2 + 1)
            {
                player.bag.Unpack(kit.bag);
                player.vitals.battery = Mathf.Max(kit.battery, 45f);
                player.vitals.sanity = Mathf.Max(kit.sanity, 70f);
            }
            else if (run.depth > 1 && !run.endless)
            {
                player.bag.Add(Item.Battery, 2);
                player.bag.Add(Item.Bandage, 1);
                player.bag.Add(Item.GlowStick, 2);
            }
        }

        /// <summary>How the host remembers somebody whose connection broke.</summary>
        public sealed class Comeback
        {
            public bool same, placed;
            public float hp, sanity, yaw;
            public PlayerStatus status;
            public Vector3 pos;
        }

        Comeback comeback;

        /// <summary>The host gives the bag back to somebody who has returned. Keys and fuses of an earlier level stay there.</summary>
        public void ReturnBag(byte[] bag, Comeback back)
        {
            if (player == null)
            {
                return;
            }
            player.bag.Unpack(bag);
            if (!back.same)
            {
                player.bag.RemoveLevelItems();
                return;
            }
            comeback = back;
        }

        /// <summary>Same place, same wounds. Losing the connection is neither a way out nor a punishment.</summary>
        void Resume()
        {
            Comeback back = comeback;
            comeback = null;
            if (back == null)
            {
                return;
            }
            player.vitals.sanity = Mathf.Max(5f, back.sanity);
            player.vitals.hp = Mathf.Max(10f, back.hp);
            if (back.placed && Level.nav.Snap(back.pos, out Vector3 free, NavUse.Walk | NavUse.Swim, 4))
            {
                player.Teleport(free, back.yaw);
            }
            if (back.status == PlayerStatus.Dead)
            {
                player.vitals.hp = 0f;
                player.vitals.status = PlayerStatus.Dead;
                LocalStatusChanged();
            }
        }

        static Vector3 SpawnPoint(LevelRuntime runtime, int index)
        {
            float angle = index * Mathf.PI * 2f / 8f + 0.4f;
            Vector3 p = runtime.level.start + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (index == 0 ? 0f : 0.95f);
            return runtime.nav.Snap(p, out Vector3 free, NavUse.Walk, 4) ? free : runtime.level.start;
        }

        public void LevelStarted()
        {
            phase = Phase.Playing;
            player.Frozen = false;
            feelings.Blackout(0f);
            ui.ShowHud(session.run);
            Save.Data.unlocked = session.run.endless ? Save.Data.unlocked : Mathf.Max(Save.Data.unlocked, session.run.depth);
            SaveRun();
            voice.InLevel(true);
            LevelAmbience.Play(Level);
            Resume();
        }

        void SaveRun()
        {
            if (session.Host && !session.run.endless)
            {
                SaveData d = Save.Data;
                d.hasRun = true;
                d.runLevel = (int)session.run.biome;
                d.runSeed = (long)session.run.seed;
                d.runDifficulty = session.run.difficulty;
                d.runTapes = session.run.tapes;
                d.runAnchors = session.run.anchors;
                d.runFlags = session.run.flags;
                d.runKit = new RunKit { bag = player.bag.Pack(), battery = player.vitals.battery, sanity = player.vitals.sanity };
            }
            Save.Write();
        }

        /// <summary>Host: the team has left through this exit.</summary>
        public void NextLevel(EntityDef exit)
        {
            if (session == null || !session.Host)
            {
                return;
            }
            RunInfo run = session.run;
            LevelAchievements(exit);
            if (run.endless)
            {
                run.depth++;
                run.first = run.first < 0 ? run.difficulty : run.first;
                run.difficulty = Mathf.Min(3, run.first + (run.depth - 1) / 3);
                run.biome = Launch.EndlessBiome(run);
                run.seed = NewSeed();
                session.LoadLevel();
                return;
            }
            if (exit != null && exit.kind == EntityKind.FakeExit)
            {
                session.End(1);
                return;
            }
            Biome next = run.biome + 1;
            if (run.biome == Biome.Suburb)
            {
                bool complete = RunInfo.Count(run.anchors) >= 8;
                if (!complete)
                {
                    session.End(0);
                    return;
                }
                next = Biome.Threshold;
            }
            else if (run.biome == Biome.Threshold)
            {
                session.End(2);
                return;
            }
            run.biome = next;
            run.depth++;
            run.seed = NewSeed();
            session.LoadLevel();
        }

        void LevelAchievements(EntityDef exit)
        {
            Save.Achieve("first_escape");
            if (exit != null && exit.a == 1 && session.run.biome == Biome.Office)
            {
                Save.Achieve("stairs");
            }
            if (Stats.sprinted < 1f)
            {
                Save.Achieve("silent");
            }
            if (!Stats.creatureSeen)
            {
                Save.Achieve("unseen");
            }
            if (!Stats.torchUsed)
            {
                Save.Achieve("no_torch");
            }
            if (session.run.endless)
            {
                if (session.run.depth > Save.Data.bestDepth)
                {
                    Save.Data.bestDepth = session.run.depth;
                    Save.Data.bestDepthPlayers = session.ConnectedCount;
                }
                foreach (int mark in new[] { 5, 10, 20 })
                {
                    if (session.run.depth >= mark)
                    {
                        Save.Achieve("deep" + mark);
                    }
                }
            }
            Save.Data.escapes++;
            Save.Write();
        }

        public static ulong NewSeed()
        {
            var bytes = new byte[8];
            using var random = System.Security.Cryptography.RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            return BitConverter.ToUInt64(bytes, 0) >> 1;
        }

        // ------------------------------------------------------------------ endings

        public void LocalStatusChanged()
        {
            if (session != null && session.Host && player != null)
            {
                PlayerInfo me = session.Me;
                PlayerStatus before = me.status;
                me.status = player.vitals.status;
                session.logic?.StatusChanged(me, before);
            }
            ui.StatusChanged(player.vitals.status);
        }

        public void GameOver()
        {
            phase = Phase.Ended;
            voice.InLevel(false);
            ui.ShowGameOver();
        }

        /// <summary>Host: same level, new walls.</summary>
        public void Retry()
        {
            if (session != null && session.Host)
            {
                if (session.run.endless)
                {
                    session.run.depth = 1;
                    session.run.difficulty = session.run.first >= 0 ? session.run.first : session.run.difficulty;
                    session.run.biome = Launch.EndlessBiome(session.run);
                }
                session.run.seed = NewSeed();
                carried = false;
                session.LoadLevel();
            }
        }

        public void ShowEnding(int ending)
        {
            phase = Phase.Ended;
            voice.InLevel(false);
            Save.AddOnce(Save.Data.endings, ending);
            Save.Achieve(ending == 0 ? "ending_open" : ending == 1 ? "ending_home" : "ending_closed");
            Save.Data.hasRun = false;
            Save.Write();
            ui.ShowEnding(ending);
            Music.Play("music_end", false);
        }

        // ------------------------------------------------------------------ messages that concern the world

        public void CreatureSnapshot(NetReader r)
        {
            LevelRuntime runtime = Level;
            float time = r.Float();
            int count = r.Byte();
            for (int i = 0; i < count; i++)
            {
                int id = r.Byte();
                int kind = r.Byte();
                Vector3 position = r.Pos();
                float yaw = r.Angle();
                var mood = (Mood)r.Byte();
                byte flags = r.Byte();
                float pace = r.Byte() / 20f;
                if (runtime == null || !runtime.ready)
                {
                    continue;
                }
                if (!creatures.TryGetValue(id, out CreatureView view) || view == null)
                {
                    view = CreatureView.Create(id, CreatureKinds.NameOf(kind), runtime);
                    creatures[id] = view;
                }
                view.Push(time, position, yaw, mood, flags, pace);
            }
        }

        public void CreatureCue(int id, int code, int arg)
        {
            if (creatures.TryGetValue(id, out CreatureView view) && view != null)
            {
                view.Cue(code, arg);
            }
        }

        /// <summary>The Watcher has gone: the lamps shudder and the place where it stood is empty.</summary>
        public void CreatureVanish(Vector3 where)
        {
            float distance = Vector3.Distance(Hearing.Position, where);
            if (distance > 45f)
            {
                return;
            }
            surgeLeft = Mathf.Max(surgeLeft, 0.7f);
            Sfx.At("gozcu_vanish", where + Vector3.up * 1.8f, 0.9f, 44f);
            feelings?.Ripple(Mathf.InverseLerp(40f, 8f, distance) * 0.35f);
        }

        float blackoutLeft;
        float surgeLeft;

        void TickBlackout(float delta)
        {
            ZoneLights zones = Level.zones;
            blackoutLeft -= delta;
            surgeLeft -= delta;
            float target = blackoutLeft > 0f ? 0f : 1f;
            if (blackoutLeft <= 0f && zones.global < 0.99f && zones.global > 0.01f)
            {
                // lamps come back with a stutter
                zones.global = UnityEngine.Random.value < 0.3f ? 0.15f : Mathf.MoveTowards(zones.global, 1f, delta * 1.4f);
            }
            else
            {
                zones.global = Mathf.MoveTowards(zones.global, target, delta * (target < 0.5f ? 7f : 1.2f));
            }
            if (surgeLeft > 0f)
            {
                zones.unease = Settings.Data.reduceFlashes ? 0.3f : 0.95f;
            }
        }

        public void WorldEvent(WorldEvent kind, int a, int b, Vector3 position)
        {
            LevelRuntime runtime = Level;
            if (runtime == null || !runtime.ready)
            {
                return;
            }
            switch (kind)
            {
                case Aralik.WorldEvent.Circuit:
                    if (runtime.zones.Circuit(a) != (b == 1))
                    {
                        runtime.zones.SetCircuit(a, b == 1);
                        if (phase == Phase.Playing)
                        {
                            Sfx.Flat(b == 1 ? "power_up" : "power_down", 0.8f);
                        }
                    }
                    break;
                case Aralik.WorldEvent.Blackout:
                    blackoutLeft = a * 0.1f;
                    Sfx.Flat("power_down", 0.9f);
                    break;
                case Aralik.WorldEvent.Surge:
                    surgeLeft = a * 0.1f;
                    Sfx.Flat("electric_drop", 0.6f);
                    break;
                case Aralik.WorldEvent.Drift:
                {
                    float yaw = b * 0.1f;       // the host decides, so it stands the same way for everybody
                    Vector3 before = runtime.props.PositionOf(a);
                    runtime.props.Move(a, new Vector3(position.x, before.y, position.z), yaw);
                    Sfx.At("drag", position, 0.5f, 20f);
                    break;
                }
                case Aralik.WorldEvent.Figure:
                    feelings.Appear(position, a, true);
                    break;
                case Aralik.WorldEvent.Whisper: Sfx.At("murmur", position + Vector3.up * 1.5f, 0.8f, 26f); break;
                case Aralik.WorldEvent.Steps: StartCoroutine(WanderingSteps(position, a)); break;
                case Aralik.WorldEvent.Knock: Sfx.At("knock", position + Vector3.up, 0.9f, 28f); break;
                case Aralik.WorldEvent.Scream: Sfx.At("far_scream", position + Vector3.up, 0.8f, 44f); break;
                case Aralik.WorldEvent.Breath: Sfx.At("breath", position + Vector3.up * 1.5f, 0.8f, 12f); break;
                case Aralik.WorldEvent.Phone: Sfx.At("phone_ring", position + Vector3.up * 0.7f, 0.8f, 28f); break;
                case Aralik.WorldEvent.Announce: Announcements.Play(a, b); break;
                case Aralik.WorldEvent.Collapse: ui.Collapse(a, b); break;
                case Aralik.WorldEvent.Achievement:
                    if (a >= 0 && a < Save.Achievements.Length)
                    {
                        Save.Achieve(Save.Achievements[a]);
                    }
                    break;
                case Aralik.WorldEvent.Alarm: Sfx.At("alarm", position + Vector3.up * 2f, 0.9f, 40f); break;
            }
        }

        IEnumerator WanderingSteps(Vector3 from, int seed)
        {
            var random = new System.Random(seed);
            var path = new List<Vector3>();
            LevelRuntime runtime = Level;
            if (!runtime.nav.RandomPoint(random, from, 5f, 12f, out Vector3 to) || !runtime.nav.FindPath(from, to, path))
            {
                yield break;
            }
            float carry = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                float length = Vector3.Distance(path[i - 1], path[i]);
                for (float at = carry; at < length; at += 0.8f)
                {
                    if (runtime == null)
                    {
                        yield break;
                    }
                    Footsteps.Play(Vector3.Lerp(path[i - 1], path[i], at / length), 0.75f, false);
                    yield return new WaitForSeconds(0.52f);
                }
            }
        }

        public void TrainUpdate(float position, float speed, int state) => TrainRuntime.I?.Receive(position, speed, state);

        // ------------------------------------------------------------------ marks

        readonly Queue<GameObject> marks = new Queue<GameObject>();

        /// <summary>Kind 0 is a short lived pointer, 1 an arrow sprayed onto the surface.</summary>
        public void ShowMark(PlayerInfo from, Vector3 position, Vector3 normal, int kind)
        {
            if (from == null || Level == null)
            {
                return;
            }
            if (kind == 0)
            {
                ui.Ping(from, position);
                return;
            }
            var go = new GameObject("Mark") { layer = 8 };
            go.transform.SetParent(Level.transform, false);
            bool floor = Mathf.Abs(normal.y) > 0.6f;
            Vector3 up = floor ? Quaternion.Euler(0f, from.pose.yaw, 0f) * Vector3.forward : Vector3.up;
            go.transform.SetPositionAndRotation(position + normal * 0.012f, Quaternion.LookRotation(normal, up));
            go.transform.localScale = Vector3.one * 0.5f;
            go.AddComponent<MeshFilter>().sharedMesh = Bank.Quad;
            var renderer = go.AddComponent<MeshRenderer>();
            var material = new Material(Bank.Sign("isaret_ok", false, true));
            material.SetColor("_BaseColor", ((Color)from.color).linear * 1.1f);
            renderer.material = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            marks.Enqueue(go);
            if (marks.Count > 60)
            {
                Destroy(marks.Dequeue());
            }
        }

        // ------------------------------------------------------------------ menu backdrop

        float menuTime;
        readonly List<Vector3> menuPath = new List<Vector3>();
        float menuAt;

        void ShowMenu()
        {
            phase = Phase.Menu;
            carried = false;
            voice.InLevel(false);
            ui.ShowMain();
            if (Launch.NoBackdrop)
            {
                feelings.BlackoutNow(0f);
                return;
            }
            building = StartCoroutine(Backdrop());
        }

        IEnumerator Backdrop()
        {
            feelings.BlackoutNow(1f);
            yield return null;
            if (Level != null)
            {
                ClearLevel();
                yield return null;
            }
            LevelRuntime runtime = LevelRuntime.Create();
            IEnumerator steps = runtime.BuildSteps(Biome.Office, 20261987UL, 0, 1, true, 40, 3f);
            while (steps.MoveNext())
            {
                if (steps.Current is Task task)
                {
                    while (!task.IsCompleted)
                    {
                        yield return null;
                    }
                }
                else
                {
                    yield return null;
                }
            }
            building = null;
            if (!runtime.ready)
            {
                feelings.Blackout(0f);
                yield break;
            }
            runtime.look.ApplySettings(Settings.Data);
            if (menuCamera == null)
            {
                var go = new GameObject("Menu camera");
                go.transform.SetParent(transform, false);
                menuCamera = go.AddComponent<Camera>();
                menuCamera.nearClipPlane = 0.05f;
                menuCamera.farClipPlane = 90f;
                menuCamera.fieldOfView = 58f;
                menuCamera.clearFlags = CameraClearFlags.SolidColor;
                menuCamera.backgroundColor = Color.black;
                menuCamera.allowMSAA = false;
                var extra = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(menuCamera);
                extra.renderPostProcessing = true;
                Quality.Smooth(menuCamera);
                go.AddComponent<Hearing>();
            }
            menuCamera.gameObject.SetActive(true);
            menuPath.Clear();
            var random = new System.Random(4);
            for (int i = 0; i < 30 && menuPath.Count < 4; i++)
            {
                if (runtime.nav.RandomPoint(random, runtime.level.start, 14f, 40f, out Vector3 to))
                {
                    runtime.nav.FindPath(runtime.level.start, to, menuPath);
                }
            }
            menuAt = 0f;
            TickMenu(0f);
            for (int i = 0; i < 4; i++)
            {
                runtime.Tick(menuCamera.transform.position, Time.time, 0.02f, 48f, 80);
                yield return null;
            }
            LevelAmbience.Play(runtime);
            Music.Play("music_menu", true);
            feelings.Blackout(0f);
        }

        void HideMenuCamera()
        {
            Music.Stop();
            if (menuCamera != null)
            {
                menuCamera.gameObject.SetActive(false);
            }
        }

        void TickMenu(float delta)
        {
            if (menuCamera == null || !menuCamera.gameObject.activeSelf || menuPath.Count < 2)
            {
                return;
            }
            menuTime += delta;
            menuAt += delta * 0.32f;
            float left = menuAt;
            Vector3 p = menuPath[menuPath.Count - 1];
            Vector3 ahead = p;
            for (int i = 1; i < menuPath.Count; i++)
            {
                float length = Vector3.Distance(menuPath[i - 1], menuPath[i]);
                if (left <= length)
                {
                    p = Vector3.Lerp(menuPath[i - 1], menuPath[i], left / length);
                    ahead = menuPath[i] + (i + 1 < menuPath.Count ? (menuPath[i + 1] - menuPath[i]).normalized * 2f : Vector3.zero);
                    break;
                }
                left -= length;
                if (i == menuPath.Count - 1)
                {
                    menuPath.Reverse();
                    menuAt = 0f;
                }
            }
            Transform t = menuCamera.transform;
            t.position = p + Vector3.up * (1.5f + Mathf.Sin(menuTime * 0.7f) * 0.015f);
            Vector3 look = ahead - p;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
            {
                Quaternion target = Quaternion.LookRotation(look) * Quaternion.Euler(Mathf.Sin(menuTime * 0.31f) * 1.6f, Mathf.Sin(menuTime * 0.23f) * 5f, Mathf.Sin(menuTime * 0.19f) * 0.8f);
                t.rotation = delta <= 0f ? target : Quaternion.Slerp(t.rotation, target, 1f - Mathf.Exp(-delta * 0.7f));
            }
        }
    }
}
