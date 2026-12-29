using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aralik
{
    /// <summary>Plays the game without a human: complete runs, network tests, performance measurements and screenshots.</summary>
    public sealed partial class TestDriver : MonoBehaviour
    {
        string folder;
        StreamWriter log;
        bool failed;
        int errors;

        void Start()
        {
            folder = Launch.Text("out", Path.Combine(Application.persistentDataPath, "tests"));
            Directory.CreateDirectory(folder);
            string name = Launch.Text("name", "solo");
            log = new StreamWriter(Path.Combine(folder, $"test_{name}.log"), false, new UTF8Encoding(false)) { AutoFlush = true };
            Application.logMessageReceived += OnLog;
            Write($"{SystemInfo.graphicsDeviceName} | {SystemInfo.processorType} | {SystemInfo.systemMemorySize} MB | {SystemInfo.graphicsDeviceType} | {Screen.width}x{Screen.height}");
            if (Launch.Has("benchmark"))
            {
                StartCoroutine(Guard(Benchmark()));
            }
            else if (Launch.Has("soak") && !Launch.Has("host") && !Launch.Has("join"))
            {
                StartCoroutine(Guard(Soak()));
            }
            else if (Launch.Has("parade"))
            {
                StartCoroutine(Guard(Parade()));
            }
            else if (Launch.Has("shots"))
            {
                StartCoroutine(Guard(Shots()));
            }
            else if (Launch.Has("uitour"))
            {
                StartCoroutine(Guard(UiTour()));
            }
            else if (Launch.Has("floors"))
            {
                StartCoroutine(Guard(Floors()));
            }
            else if (Launch.Has("joinfail"))
            {
                StartCoroutine(Guard(Refused()));
            }
            else if (Launch.Has("host") || Launch.Has("join"))
            {
                StartCoroutine(Guard(Network()));
            }
            else
            {
                StartCoroutine(Guard(Campaign()));
            }
        }

        void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            {
                errors++;
                if (errors < 60)
                {
                    Write($"[{type}] {message}\n{stack}");
                }
            }
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            soakFile?.Dispose();
            log?.Dispose();
        }

        void Write(string text) => log.WriteLine($"{Time.realtimeSinceStartup:F1} {text}");

        IEnumerator Guard(IEnumerator inner)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(inner);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext())
                    {
                        stack.Pop();
                        continue;
                    }
                    current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    Write("EXCEPTION " + e);
                    failed = true;
                    break;
                }
                if (current is IEnumerator nested)
                {
                    stack.Push(nested);
                    continue;
                }
                yield return current;
            }
            failed |= errors != 0;
            Write($"RESULT {(failed ? "FAILED" : "PASSED")} errors {errors}");
            log.Flush();
            yield return null;
            Application.Quit(failed ? 1 : 0);
        }

        // ------------------------------------------------------------------ helpers

        static LocalPlayer Player => Game.I.player;
        static Session Net => Game.I.session;

        IEnumerator WaitFor(Func<bool> condition, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end)
                {
                    Write("TIMEOUT " + what);
                    failed = true;
                    yield break;
                }
                yield return null;
            }
        }

        static void Take(LocalPlayer player, bool immortal)
        {
            player.bot = (p, d) => { };
            player.Invulnerable = immortal;
        }

        static Vector2 Aim(LocalPlayer player, Vector3 point)
        {
            Vector3 to = point - player.Eye;
            float yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            return new Vector2(yaw, pitch);
        }

        static void Turn(LocalPlayer player, Vector3 point, float speed)
        {
            Vector2 aim = Aim(player, point);
            player.yaw = Mathf.MoveTowardsAngle(player.yaw, aim.x, speed * Time.deltaTime);
            player.pitch = Mathf.MoveTowards(player.pitch, Mathf.Clamp(aim.y, -80f, 80f), speed * Time.deltaTime);
        }

        /// <summary>Walks to a point. Opens doors on the way, swims and climbs when the level needs it.</summary>
        IEnumerator Walk(Vector3 goal, float close, float seconds, bool sprint)
        {
            LevelRuntime runtime = LevelRuntime.Current;
            var path = new List<Vector3>();
            const NavUse use = NavUse.OpenDoors | NavUse.Crawl;
            float end = Time.time + seconds;
            float report = Time.time + 25f;
            int step = 0;
            float again = 0f;
            Vector3 stuckAt = Player.Feet;
            float stuck = 0f;
            float nearest = float.MaxValue;
            float nearestTime = Time.time;
            bool swim = runtime.water != null;
            while (Time.time < end)
            {
                LocalPlayer p = Player;
                if (runtime == null || p == null)
                {
                    yield break;
                }
                if (Creature.Flat(p.Feet, goal) < close + (stuck > 2f ? 0.6f : 0f))
                {
                    p.botMove = Vector2.zero;
                    walked = true;
                    yield break;
                }
                if (Time.time > report)
                {
                    report = Time.time + 25f;
                    Write($"  walking: at {p.Feet} to {goal}, next {(step < path.Count ? path[step].ToString() : "-")} of {path.Count}, swimming {p.swimming}, stuck {stuck:F1}");
                }
                again -= Time.deltaTime;
                if (again <= 0f || step >= path.Count)
                {
                    again = 2.5f;
                    step = 1;
                    if (!runtime.nav.FindPath(p.Feet, goal, path, swim ? use | NavUse.Swim : use))
                    {
                        p.botMove = Vector2.zero;
                        Write($"NO PATH from {p.Feet} to {goal}");
                        walked = false;
                        yield break;
                    }
                }
                if (step < path.Count)
                {
                    Vector3 next = path[step];
                    if (Creature.Flat(p.Feet, next) < 0.32f)
                    {
                        step++;
                        continue;
                    }
                    float left = Creature.Flat(p.Feet, next);
                    for (int i = step + 1; i < path.Count; i++)
                    {
                        left += Creature.Flat(path[i - 1], path[i]);
                    }
                    if (left < nearest - 0.5f)
                    {
                        nearest = left;
                        nearestTime = Time.time;
                    }
                    else if (Time.time - nearestTime > 14f)
                    {
                        // going back and forth without coming closer counts as stuck too
                        nearest = float.MaxValue;
                        nearestTime = Time.time;
                        Write("  no progress, in the way: " + InTheWay(p, next));
                        stuck = 8f;
                    }
                    Turn(p, new Vector3(next.x, p.swimming ? next.y + 1.2f : p.Eye.y, next.z), 420f);
                    float off = Mathf.Abs(Mathf.DeltaAngle(p.yaw, Aim(p, next).x));
                    p.botMove = new Vector2(0f, off < 35f ? 1f : off < 70f ? 0.35f : 0f);
                    p.botSprint = sprint && off < 15f;
                    Ducking(runtime, p, next);
                    DoorAhead(runtime, p, next);
                }
                if (stuck < 7f && (p.Feet - stuckAt).sqrMagnitude > 0.12f)
                {
                    stuckAt = p.Feet;
                    stuck = 0f;
                }
                else
                {
                    stuck += Time.deltaTime;
                    if (stuck > 1.2f)
                    {
                        // sidestep around whatever is in the way
                        p.botMove = new Vector2(Mathf.Sin(Time.time * 2.3f) > 0f ? 1f : -1f, 0.4f);
                    }
                    if (stuck > 3f && Time.time > nextProbe)
                    {
                        nextProbe = Time.time + 20f;
                        Write("  in the way: " + InTheWay(p, step < path.Count ? path[step] : goal));
                    }
                    if (stuck > 7f)
                    {
                        Write($"STUCK at {p.Feet} towards {goal}");
                        if (runtime.nav.Snap(step < path.Count ? path[step] : goal, out Vector3 free, use, 6))
                        {
                            p.Teleport(free, p.yaw);
                        }
                        rescued++;
                        stuck = 0f;
                        again = 0f;
                    }
                }
                yield return null;
            }
            Player.botMove = Vector2.zero;
            walked = false;
            Write($"WALK TIMEOUT to {goal}, still {Creature.Flat(Player.Feet, goal):F1} m");
        }

        float nextProbe;

        /// <summary>Names what the body touches in the direction it wants to go.</summary>
        static string InTheWay(LocalPlayer p, Vector3 next)
        {
            var body = p.GetComponent<CharacterController>();
            Vector3 feet = p.Feet;
            Vector3 low = feet + Vector3.up * (body.radius + 0.05f);
            Vector3 high = feet + Vector3.up * Mathf.Max(body.radius + 0.06f, body.height - body.radius);
            Vector3 way = next - feet;
            way.y = 0f;
            var text = new StringBuilder($"height {body.height:F2} crouched {p.crouched} feet {feet} way {way.normalized}");
            foreach (RaycastHit hit in Physics.CapsuleCastAll(low, high, body.radius, way.normalized, 0.6f, LocalPlayer.Solid, QueryTriggerInteraction.Ignore))
            {
                text.Append($" | {hit.collider.name}/{(hit.collider.transform.parent != null ? hit.collider.transform.parent.name : "")} at {hit.point} normal {hit.normal} distance {hit.distance:F2}");
            }
            return text.ToString();
        }

        bool walked;
        int rescued;

        static void Ducking(LevelRuntime runtime, LocalPlayer p, Vector3 next)
        {
            Vector2Int a = runtime.level.CellOf(p.Feet);
            Vector2Int b = runtime.level.CellOf(next);
            bool low = false;
            foreach (Vector2Int cell in new[] { a, b })
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    if (runtime.level.Kind(cell.x, cell.y, dir) == EdgeKind.Duct
                        && Vector3.Distance(p.Feet, runtime.level.Center(cell.x, cell.y) + LevelBlueprint.DirVector(dir) * (runtime.level.cs * 0.5f)) < 1.4f)
                    {
                        low = true;
                    }
                }
            }
            p.botCrouch = low;
        }

        float doorTime;

        void DoorAhead(LevelRuntime runtime, LocalPlayer p, Vector3 next)
        {
            doorTime -= Time.deltaTime;
            if (doorTime > 0f)
            {
                return;
            }
            foreach (EntityDef entity in runtime.level.entities)
            {
                if (entity.kind == EntityKind.Door && Net.Get(entity.id) == DoorView.Closed && Creature.Flat(entity.pos, p.Feet) < 1.7f
                    && Creature.Flat(entity.pos, next) < 2.2f)
                {
                    doorTime = 1f;
                    Net.Interact(entity.id);
                    return;
                }
            }
        }

        /// <summary>Looks at an entity and holds the interaction key like a person would.</summary>
        IEnumerator Operate(EntityDef entity, int arg, float seconds)
        {
            LevelRuntime runtime = LevelRuntime.Current;
            int before = Net.Get(entity.id);
            operated = false;
            if (!runtime.entities.TryGetValue(entity.id, out EntityView view))
            {
                yield break;
            }
            float end = Time.time + seconds;
            Vector3 point = entity.pos + Vector3.up * 0.3f;
            var box = view.GetComponentInChildren<Collider>();
            if (box != null)
            {
                point = box.bounds.center;
            }
            // let go of the key first, a hold only counts once
            Player.botUse = false;
            yield return null;
            yield return null;
            bool direct = arg != 0 || entity.kind == EntityKind.Keypad;
            int pressed = 0;
            int seen = before;
            float release = 0f;
            while (Time.time < end)
            {
                Turn(Player, point, 380f);
                Vector2 aim = Aim(Player, point);
                bool aimed = Mathf.Abs(Mathf.DeltaAngle(Player.yaw, aim.x)) < 3f && Mathf.Abs(Player.pitch - Mathf.Clamp(aim.y, -80f, 80f)) < 3f;
                if (aimed && direct)
                {
                    Net.Interact(entity.id, arg);
                    operated = true;
                    yield return new WaitForSeconds(0.4f);
                    yield break;
                }
                if (Net.Get(entity.id) != seen)
                {
                    // things that take several goes need the key to be let go in between
                    seen = Net.Get(entity.id);
                    release = Time.time + 0.25f;
                }
                view.Prompt(Player, out _, out float need);
                bool pulse = Time.time % 0.5f < 0.25f;
                bool facing = Player.lookEntity == view || (Player.lookEntity is ExitView door && door.def.b == entity.id);
                Player.botUse = aimed && Time.time > release && (facing && need > 0.01f || pulse);
                pressed += facing && Player.botUse && need <= 0.01f ? 1 : 0;
                if (aimed && !facing && Time.time > end - seconds * 0.5f && !missed.Contains(entity.id))
                {
                    missed.Add(entity.id);
                    string saw = Player.lookEntity != null ? Player.lookEntity.name : "nothing";
                    Write($"  aim problem: {entity.kind} {entity.id} at {point}, eye {Player.Eye}, sees {saw}");
                    Net.Interact(entity.id, entity.kind == EntityKind.Exit ? 1 : 0);
                }
                bool changed = Net.Get(entity.id) != before || (pressed > 4 && (entity.kind == EntityKind.Clock || entity.kind == EntityKind.Bell)) || (entity.kind == EntityKind.Exit && Net.Me.atExit)
                    || runtime != LevelRuntime.Current || Game.I.phase != Game.Phase.Playing;
                if (changed && (entity.kind != EntityKind.Boards || Net.Get(entity.id) >= 3)
                    && (entity.kind != EntityKind.FuseBox || Net.Get(entity.id) >= entity.a))
                {
                    operated = true;
                    break;
                }
                yield return null;
            }
            if (Player != null)
            {
                Player.botUse = false;
            }
        }

        bool operated;
        readonly HashSet<int> missed = new HashSet<int>();

        // ------------------------------------------------------------------ single player run

        IEnumerator Campaign()
        {
            int first = Launch.Int("from", 1) - 1;
            int last = Launch.Int("to", 9) - 1;
            int difficulty = Launch.Int("difficulty", 1);
            Time.timeScale = Launch.Float("speed", 1f);
            for (int level = first; level <= last; level++)
            {
                RunInfo run = Launch.NewRun((Biome)level, difficulty, false);
                if (level == 8)
                {
                    run.tapes = 0xFF;
                    run.anchors = 0xFF;
                }
                Game.I.StartAlone(run);
                yield return WaitFor(() => Game.I.phase == Game.Phase.Playing, 90f, "level start");
                if (failed)
                {
                    yield break;
                }
                Write($"LEVEL {level + 1} {LevelRuntime.Current.buildReport}");
                Take(Player, !Launch.Has("mortal"));
                missed.Clear();
                rescued = 0;
                yield return PlayPlan(level);
                if (failed && !Launch.Has("keepgoing"))
                {
                    yield break;
                }
            }
        }

        /// <summary>Side roads are tried before the real way out. The spare exit itself is only looked at.</summary>
        static List<PlanStep> InOrder(List<PlanStep> plan, bool optional)
        {
            var order = new List<PlanStep>();
            PlanStep last = null;
            foreach (PlanStep step in plan)
            {
                bool exit = LevelRuntime.Current.level.Entity(step.entity).kind == EntityKind.Exit;
                if (exit && !step.optional)
                {
                    last = step;
                }
                else if (!step.optional || (optional && !exit))
                {
                    order.Add(step);
                }
            }
            order.Add(last);
            return order;
        }

        IEnumerator PlayPlan(int level)
        {
            LevelRuntime runtime = LevelRuntime.Current;
            int serial = Net.levelSerial;
            float began = Time.time;
            bool optional = Launch.Has("optional");
            foreach (PlanStep step in InOrder(runtime.level.plan, optional))
            {
                EntityDef entity = runtime.level.Entity(step.entity);
                if (entity.kind == EntityKind.Exit && entity.a == 2)
                {
                    yield return Board(entity, serial);
                    if (failed)
                    {
                        yield break;
                    }
                    break;
                }
                Vector3 goal = entity.pos + Quaternion.Euler(0f, entity.yaw, 0f) * Vector3.forward * 0.95f;
                if (runtime.nav.Snap(goal, out Vector3 free, NavUse.Walk | NavUse.Swim, 6))
                {
                    goal = free;
                }
                Write($" step {step.note} {entity.kind} {entity.id}");
                walked = false;
                yield return Walk(goal, 0.8f, 150f, true);
                if (runtime != LevelRuntime.Current || Net.levelSerial != serial)
                {
                    break;
                }
                yield return Operate(entity, step.arg, entity.kind == EntityKind.Boards ? 16f : 9f);
                if (!operated)
                {
                    Write($"  not operated: {step.note} {entity.kind} {entity.id} state {Net.Get(entity.id)}");
                }
                if (!operated && !step.optional)
                {
                    Write($"STEP FAILED {step.note} {entity.kind} {entity.id} state {Net.Get(entity.id)}");
                    failed = true;
                    yield break;
                }
                if (step.wait > 0f)
                {
                    yield return new WaitForSeconds(step.wait);
                }
            }
            yield return WaitFor(() => Net == null || Net.levelSerial != serial || Game.I.phase == Game.Phase.Ended, 20f, "leaving level " + (level + 1));
            if (!failed)
            {
                Write($"LEVEL {level + 1} DONE in {Time.time - began:F0} s, rescued {rescued} times, aim problems {missed.Count}");
            }
        }

        /// <summary>Waits for the train, steps in through the nearest door and stays inside until it has left.</summary>
        IEnumerator Board(EntityDef exit, int serial)
        {
            Write($" step train {exit.id}");
            yield return Walk(exit.pos, 1.5f, 150f, true);
            yield return WaitFor(() => TrainRuntime.I != null && TrainRuntime.I.state == TrainRuntime.Open, 150f, "the train");
            if (failed)
            {
                yield break;
            }
            yield return new WaitForSeconds(2f);
            TrainRuntime train = TrainRuntime.I;
            if (train == null || Net == null || Net.levelSerial != serial)
            {
                Write("  the train has left without me");
                yield break;
            }
            Vector3 outside = Vector3.zero;
            Vector3 inside = Vector3.zero;
            float best = float.MaxValue;
            for (int car = 0; car < TrainRuntime.Cars; car++)
            {
                for (int door = 0; door < Wagon.DoorsAt.Length; door++)
                {
                    Vector3 point = train.DoorPoint(car, door, 0.8f);
                    if (Creature.Flat(point, Player.Feet) < best)
                    {
                        best = Creature.Flat(point, Player.Feet);
                        outside = point;
                        inside = train.DoorPoint(car, door, -1.4f);
                    }
                }
            }
            yield return Walk(outside, 0.35f, 30f, false);
            if (Net == null || Net.levelSerial != serial || Player == null || TrainRuntime.I != train)
            {
                Write("  the train has left without me");
                yield break;
            }
            float end = Time.time + 9f;
            while (Creature.Flat(Player.Feet, inside) > 0.4f)
            {
                Turn(Player, inside + Vector3.up * 1.5f, 420f);
                Player.botMove = Mathf.Abs(Mathf.DeltaAngle(Player.yaw, Aim(Player, inside).x)) < 20f ? new Vector2(0f, 1f) : Vector2.zero;
                if (Time.time > end)
                {
                    Write($"BOARDING FAILED at {Player.Feet}, door {outside}, aboard {train.Aboard}");
                    failed = true;
                    yield break;
                }
                yield return null;
            }
            Player.botMove = Vector2.zero;
            Write($"  aboard: {train.Aboard}, local {train.ToLocal(Player.Feet)}");
            float shown = 0f;
            float limit = Time.time + 100f;
            while (Net != null && Net.levelSerial == serial && Game.I.phase == Game.Phase.Playing && Time.time < limit && TrainRuntime.I != null)
            {
                if (Time.time > shown)
                {
                    shown = Time.time + 3f;
                    Write($"  train state {train.state} at {train.at:F1} speed {train.speed:F1}, player local {train.ToLocal(Player.Feet)}, aboard {train.Aboard}");
                }
                yield return null;
            }
        }

        // ------------------------------------------------------------------ endless mode

        /// <summary>Plays floors of the endless mode the way they are meant: three anchors, then out.</summary>
        IEnumerator Floors()
        {
            int count = Launch.Int("floors", 3);
            Time.timeScale = Launch.Float("speed", 1f);
            RunInfo run = Launch.NewRun((Biome)Launch.Int("biome", 0), Launch.Int("difficulty", 1), true);
            Game.I.StartAlone(run);
            for (int floor = 1; floor <= count; floor++)
            {
                yield return WaitFor(() => Game.I.phase == Game.Phase.Playing && Player != null && LevelRuntime.Current != null && LevelRuntime.Current.ready, 90f, "floor " + floor);
                if (failed)
                {
                    yield break;
                }
                LevelRuntime runtime = LevelRuntime.Current;
                int serial = Net.levelSerial;
                float began = Time.time;
                Write($"FLOOR {floor} depth {Net.run.depth} difficulty {Net.run.difficulty} {runtime.buildReport}");
                Take(Player, true);
                missed.Clear();
                rescued = 0;
                foreach (EntityDef entity in runtime.level.entities)
                {
                    if (entity.kind == EntityKind.Anchor && entity.text == "floor")
                    {
                        Vector3 goal = runtime.nav.Snap(entity.pos + Quaternion.Euler(0f, entity.yaw, 0f) * Vector3.forward * 0.9f, out Vector3 free, NavUse.Walk | NavUse.Swim, 6) ? free : entity.pos;
                        yield return Walk(goal, 0.9f, 150f, true);
                        yield return Operate(entity, 0, 9f);
                        Write($"  anchor {entity.id} operated {operated}");
                    }
                }
                yield return new WaitForSeconds(4f);
                EntityDef way = null;
                foreach (PlanStep step in runtime.level.plan)
                {
                    EntityDef entity = runtime.level.Entity(step.entity);
                    if (entity.kind == EntityKind.Exit && !step.optional)
                    {
                        way = entity;
                    }
                }
                if (way.a == 2)
                {
                    yield return Board(way, serial);
                }
                else
                {
                    Vector3 goal = runtime.nav.Snap(way.pos + Quaternion.Euler(0f, way.yaw, 0f) * Vector3.forward * 0.95f, out Vector3 free, NavUse.Walk | NavUse.Swim, 6) ? free : way.pos;
                    yield return Walk(goal, 0.8f, 150f, true);
                    yield return Operate(way, 0, 9f);
                }
                if (failed)
                {
                    yield break;
                }
                yield return WaitFor(() => Net == null || Net.levelSerial != serial || Game.I.phase == Game.Phase.Ended, 25f, "leaving floor " + floor);
                Write($"FLOOR {floor} DONE in {Time.time - began:F0} s, rescued {rescued}, aim problems {missed.Count}");
            }
        }

        // ------------------------------------------------------------------ several machines

        IEnumerator Network()
        {
            StartCoroutine(Sync());
            if (Launch.Has("soaklog"))
            {
                StartCoroutine(Sampler());
            }
            bool host = Launch.Has("host");
            int expected = Launch.Int("players", 2);
            int levels = Launch.Int("levels", 1);
            int phaseSeed = 0;
            foreach (char c in Launch.Text("name", "a"))
            {
                phaseSeed = phaseSeed * 31 + c;
            }
            var random = new System.Random(phaseSeed);
            float tone = 180f + random.Next(200);
            double sample = 0;
            float quietUntil = 0f;
            int produced = 0;
            float voiceStart = 0f;
            Game.I.voice.testSource = block =>
            {
                // a humming voice in real time, silent every other second
                if (Net == null || !Net.InLevel || Game.I.phase != Game.Phase.Playing)
                {
                    voiceStart = Time.unscaledTime;
                    produced = 0;
                    return false;
                }
                if (produced * 0.02f > Time.unscaledTime - voiceStart)
                {
                    return false;
                }
                produced++;
                quietUntil = Mathf.Repeat(Time.unscaledTime, 2f);
                for (int i = 0; i < block.Length; i++)
                {
                    sample += tone / VoiceChat.Rate;
                    block[i] = quietUntil < 1f ? Mathf.Sin((float)(sample % 1.0) * Mathf.PI * 2f) * 0.3f : 0f;
                }
                return true;
            };
            if (host)
            {
                RunInfo run = Launch.NewRun((Biome)Mathf.Clamp(Launch.Int("level", 1) - 1, 0, 8), Launch.Int("difficulty", 1), false);
                if (!Lobby.Host(run, "Test", Launch.Text("password", ""), true, 8, out string error))
                {
                    Write("HOST FAILED " + error);
                    failed = true;
                    yield break;
                }
                Write("hosting on port " + Lobby.Port + " code " + Lobby.LocalCode);
                if (Launch.Has("wantrelay"))
                {
                    yield return WaitFor(() => Lobby.NetCode.Length > 0 || (Lobby.NetStatus != "net.relay.starting" && Lobby.NetStatus != "net.relay.binding" && Lobby.NetStatus != "net.relay.ready"), 60f, "relay");
                    Write($"RELAY code {Lobby.NetCode} status {Lobby.NetStatus} :: {Loc.Reason(Lobby.NetStatus)}");
                    File.WriteAllText(Path.Combine(folder, "relay_code.txt"), Lobby.NetCode);
                }
                yield return WaitFor(() => Net.ConnectedCount >= expected, 90f, "players");
                if (failed)
                {
                    yield break;
                }
                yield return new WaitForSeconds(1f);
                Net.SendChat("merhaba");
                Net.LoadLevel();
            }
            else
            {
                if (!Lobby.Join(Launch.Text("join", "127.0.0.1"), Launch.Text("password", ""), out string error))
                {
                    Write("JOIN FAILED " + error);
                    failed = true;
                    yield break;
                }
                yield return WaitFor(() => Net != null && Net.Ready, 60f, "welcome");
                if (failed)
                {
                    yield break;
                }
                Write("joined as " + Net.LocalId);
            }
            if (Launch.Has("netsoak"))
            {
                yield return NetSoak(host, expected);
                yield break;
            }
            for (int level = 0; level < levels; level++)
            {
                yield return WaitFor(() => Game.I.phase == Game.Phase.Playing && LevelRuntime.Current != null && LevelRuntime.Current.ready, 150f, "level start");
                if (failed)
                {
                    yield break;
                }
                int serial = Net.levelSerial;
                Write($"LEVEL {LevelRuntime.Current.buildReport} hash {WorldHash()}");
                Take(Player, true);
                missed.Clear();
                if (host)
                {
                    yield return PlayPlan((int)Net.run.biome);
                }
                else
                {
                    yield return Follow(serial, random);
                }
                if (failed)
                {
                    yield break;
                }
                Write($"level finished, voice samples {Game.I.voice.received}, in {Net?.bytesIn / 1024} KB, out {Net?.bytesOut / 1024} KB, ping {Net?.Me?.ping}");
            }
            yield return new WaitForSeconds(2f);
        }

        /// <summary>Writes the world at the same moments of the shared clock on every machine, so the logs can be compared line by line.</summary>
        IEnumerator Sync()
        {
            int last = int.MinValue;
            string hash = "";
            float changed = 0f;
            while (true)
            {
                if (Net != null && Net.InLevel && Net.Started && Game.I.phase == Game.Phase.Playing && LevelRuntime.Current != null && LevelRuntime.Current.ready)
                {
                    float clock = Net.Now;
                    string now = StateHash();
                    if (now != hash)
                    {
                        hash = now;
                        changed = clock;
                    }
                    int tick = Mathf.FloorToInt(clock / 5f);
                    if (tick != last)
                    {
                        last = tick;
                        Write(string.Format(CultureInfo.InvariantCulture, "WORLD {0} {1} {2}", Net.levelSerial, tick, Rest()));
                        var text = new StringBuilder(string.Format(CultureInfo.InvariantCulture, "SYNC {0} {1} {2} {3:F2} players {4}", Net.levelSerial, tick, hash, clock - changed, Net.ConnectedCount));
                        foreach (KeyValuePair<int, CreatureView> item in Game.I.creatures)
                        {
                            if (item.Value != null)
                            {
                                Vector3 p = item.Value.transform.position;
                                text.Append(string.Format(CultureInfo.InvariantCulture, " {0}:{1:F1}:{2:F1}", item.Key, p.x, p.z));
                            }
                        }
                        Write(text.ToString());
                    }
                }
                yield return null;
            }
        }

        /// <summary>Everything besides entity states: loose things, moved furniture, water, places of the players and what they carry.</summary>
        static string Rest()
        {
            LevelRuntime runtime = LevelRuntime.Current;
            uint things = 17;
            int count = 0;
            foreach (Loose item in Net.loose.Values)
            {
                things = things * 31 + (uint)item.id * 7 + (uint)item.item * 3 + (uint)item.amount + (item.view != null ? 0u : 991u);
                count++;
            }
            uint furniture = 17;
            for (int i = 0; i < runtime.level.props.Count; i++)
            {
                Vector3 p = runtime.props.PositionOf(i);
                furniture = furniture * 31 + (uint)Mathf.RoundToInt(p.x * 8f) * 5 + (uint)Mathf.RoundToInt(p.z * 8f) + (uint)Mathf.RoundToInt(Mathf.Repeat(runtime.props.YawOf(i), 360f) / 5f) % 72;
            }
            var text = new StringBuilder($"loose:{count}:{things:X8} props:{furniture:X8} water:{(runtime.water != null ? runtime.water.target.ToString("F2", CultureInfo.InvariantCulture) : "-")}");
            foreach (PlayerInfo info in Net.players.Values)
            {
                if (!info.connected)
                {
                    continue;
                }
                byte[] bag = info.local ? Game.I.player.bag.Pack() : Net.Host ? info.bag : null;
                uint sum = 17;
                for (int i = 0; bag != null && i < bag.Length - 1; i++)
                {
                    sum = sum * 31 + bag[i];
                }
                Vector3 at = info.local ? Player.Feet : info.pose.pos;
                bool train = info.local ? Player.onTrain : info.Has(PoseFlags.OnTrain);
                text.Append(string.Format(CultureInfo.InvariantCulture, " p{0}:{1}:{2:F1}:{3:F1}:{4}:{5}", info.id, bag != null ? sum.ToString("X8") : "-", at.x, at.z, train ? 1 : 0, (int)info.status));
            }
            return text.ToString();
        }

        /// <summary>Joins once and writes the reason it does not work, the way the menu would show it.</summary>
        IEnumerator Refused()
        {
            if (!Lobby.Join(Launch.Text("joinfail", ""), Launch.Text("password", ""), out string error))
            {
                Write($"REASON at once {error} :: {Loc.Reason(error)}");
                if (Launch.Has("expect")) failed |= (error ?? "").Split('|')[0] != Launch.Text("expect", "");
                yield break;
            }
            string reason = "";
            Session mine = Net;
            mine.Closed += r => reason = r;
            float end = Time.realtimeSinceStartup + 45f;
            float began = Time.realtimeSinceStartup;
            while (reason.Length == 0 && !mine.Ready && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
            Write(mine.Ready ? "JOINED" : $"REASON after {Time.realtimeSinceStartup - began:F1} s {reason} :: {Loc.Reason(reason)}");
            if (Launch.Has("expect")) failed |= reason.Split('|')[0] != Launch.Text("expect", "") || mine.Ready;
            yield return new WaitForSecondsRealtime(1f);
        }

        /// <summary>Pulls the cable for a while and expects the game to come back on its own.</summary>
        IEnumerator Outage(float after, float length)
        {
            yield return new WaitForSecondsRealtime(after);
            Session before = Net;
            byte old = Net.LocalId;
            int originalSerial = Net.levelSerial;
            Player.bag.Add(Item.Pills, 2);
            yield return new WaitForSecondsRealtime(1.5f);
            Vector3 place = Player.Feet;
            Write($"CUT for {length} s as player {old} at {place}, pills {Player.bag.Count(Item.Pills)}");
            float began = Time.realtimeSinceStartup;
            string file = Launch.Text("cutfile", "");      // an outside proxy drops the traffic while this file exists
            if (file.Length > 0)
            {
                File.WriteAllText(file, "cut");
            }
            else
            {
                LagLink.Cut = true;
            }
            yield return new WaitForSecondsRealtime(length);
            LagLink.Cut = false;
            if (file.Length > 0)
            {
                File.Delete(file);
            }
            Write($"cable back, silence {Net?.Silence:F1}, recovering {Lobby.Recovering}, reason {Lobby.RecoveryReason}");
            bool requireNewSession = length > UtpLink.SilenceLimit * 0.001f + 1f;
            yield return WaitFor(() => Net != null && (!requireNewSession || !ReferenceEquals(Net, before)) && Net.Ready && Net.Started
                && Net.levelSerial == originalSerial && Game.I.phase == Game.Phase.Playing && Player != null && !Lobby.Recovering && Net.Silence < 2f,
                120f, "restored session and snapshot");
            if (!failed)
            {
                Take(Player, true);
                Write($"BACK after {Time.realtimeSinceStartup - began:F1} s as player {Net.LocalId}, moved {Creature.Flat(place, Player.Feet):F1} m, pills {Player.bag.Count(Item.Pills)}, tries {Lobby.RecoveryTry}");
                failed |= Net.LocalId != old || Player.bag.Count(Item.Pills) < 2 || (requireNewSession && Lobby.RecoveryTry < 1);
                Write($"RESTORE fresh={!ReferenceEquals(Net, before)} serial={Net.levelSerial} player={Net.LocalId} pills={Player.bag.Count(Item.Pills)} world={WorldHash()} state={StateHash()}");
            }
            outage = false;
        }

        bool outage, cutDone;

        /// <summary>Guests stay close to the host, open cabinets on the way and come along to the exit.</summary>
        IEnumerator Follow(int serial, System.Random random)
        {
            float began = Time.time;
            float check = 0f;
            bool dropped = !Launch.Has("reconnect");
            if (Launch.Has("netcut") && !cutDone)
            {
                cutDone = true;
                outage = true;
                StartCoroutine(Outage(Launch.Float("cutafter", 12f), Launch.Float("netcut", 8f)));
            }
            while (outage || (Net != null && Net.levelSerial == serial && Game.I.phase == Game.Phase.Playing && Time.time - began < 900f))
            {
                if (outage)
                {
                    if (Player != null)
                    {
                        Player.botMove = Vector2.zero;
                    }
                    yield return null;
                    if (!outage && Net != null)
                    {
                        serial = Net.levelSerial;
                    }
                    continue;
                }
                PlayerInfo leader = Net.players[0];
                if (!dropped && Time.time - began > 14f)
                {
                    dropped = true;
                    string address = Launch.Text("join", "127.0.0.1");
                    byte old = Net.LocalId;
                    int states = Net.states.Count;
                    Write($"dropping connection on purpose, states {states}");
                    Net.link.Dispose();
                    yield return new WaitForSeconds(1.5f);
                    Lobby.Join(address, Launch.Text("password", ""), out _);
                    yield return WaitFor(() => Net != null && Net.Ready && Game.I.phase == Game.Phase.Playing && LevelRuntime.Current != null
                        && LevelRuntime.Current.ready, 90f, "reconnect");
                    if (failed)
                    {
                        yield break;
                    }
                    Take(Player, true);
                    Write($"reconnected as {Net.LocalId} (was {old}), states {Net.states.Count}, hash {WorldHash()}");
                    if (old != Net.LocalId)
                    {
                        failed = true;
                        yield break;
                    }
                    serial = Net.levelSerial;
                    continue;
                }
                check -= Time.deltaTime;
                if (check <= 0f)
                {
                    check = 10f;
                    Write($"  states {StateHash()} creatures {Game.I.creatures.Count} leader {Creature.Flat(leader.pose.pos, Player.Feet):F1} m away, players {Net.ConnectedCount}");
                }
                if (TrainRuntime.I != null && TrainRuntime.I.state == TrainRuntime.Open)
                {
                    EntityDef trainExit = LevelRuntime.Current.level.entities.Find(e => e.kind == EntityKind.Exit && e.a == 2);
                    if (trainExit != null)
                    {
                        yield return Board(trainExit, serial);
                        yield break;
                    }
                }
                if (leader.atExit)
                {
                    EntityDef exit = null;
                    foreach (EntityDef entity in LevelRuntime.Current.level.entities)
                    {
                        if (entity.kind == EntityKind.Exit && (exit == null || Creature.Flat(entity.pos, leader.pose.pos) < Creature.Flat(exit.pos, leader.pose.pos)))
                        {
                            exit = entity;
                        }
                    }
                    if (exit != null && !Net.Me.atExit)
                    {
                        yield return Walk(exit.pos + Quaternion.Euler(0f, exit.yaw, 0f) * Vector3.forward, 1.6f, 20f, true);
                        if (Net != null && Net.levelSerial == serial && Game.I.phase == Game.Phase.Playing)
                        {
                            Net.Interact(exit.id, 1);
                            yield return new WaitForSeconds(1f);
                        }
                    }
                }
                else if (leader.pose.time > 0f && Creature.Flat(leader.pose.pos, Player.Feet) > 3.5f)
                {
                    yield return Walk(leader.pose.pos, 2.4f, 4f, true);
                }
                yield return null;
            }
        }

        /// <summary>Same number on all machines when the generated level is identical.</summary>
        static string WorldHash()
        {
            LevelBlueprint level = LevelRuntime.Current.level;
            ulong hash = 1469598103934665603UL;
            void Mix(int value)
            {
                hash = (hash ^ (uint)value) * 1099511628211UL;
            }
            foreach (Cell cell in level.cells)
            {
                Mix(cell.open ? 1 : 0);
                Mix((int)cell.floorSurf);
                Mix(Mathf.RoundToInt(cell.floor * 100f));
            }
            foreach (EntityDef entity in level.entities)
            {
                Mix((int)entity.kind);
                Mix(Mathf.RoundToInt(entity.pos.x * 100f));
                Mix(Mathf.RoundToInt(entity.pos.z * 100f));
                Mix((int)entity.item);
            }
            foreach (PropDef prop in level.props)
            {
                Mix(prop.key);
                Mix(Mathf.RoundToInt(prop.pos.x * 100f));
            }
            return hash.ToString("X16");
        }

        static string StateHash()
        {
            ulong hash = 1469598103934665603UL;
            foreach (EntityDef entity in LevelRuntime.Current.level.entities)
            {
                hash = (hash ^ (uint)Net.Get(entity.id)) * 1099511628211UL;
            }
            return hash.ToString("X8");
        }

        // ------------------------------------------------------------------ performance

        IEnumerator Benchmark()
        {
            var report = new StringBuilder("preset,level,width,height,seconds,avg_fps,low1_fps,avg_ms,p95_ms,p99_ms,chunks,props,ram_mb,gpu\n");
            string presets = Launch.Text("benchmark", "1") == "1" ? "0" : Launch.Text("benchmark", "0");
            string levels = Launch.Text("levels", "1");
            Settings.Data.fpsLimit = 0;
            Settings.Data.vsync = false;
            Settings.Data.showFps = true;
            float seconds = Launch.Float("seconds", 40f);
            if (Launch.Has("soaklog"))
            {
                StartCoroutine(Sampler());
            }
            foreach (string p in presets.Split('+'))
            {
                int preset = int.Parse(p, CultureInfo.InvariantCulture);
                Quality.Fill(Settings.Data, preset);
                Settings.Apply();
                foreach (string l in levels.Split('+'))
                {
                    int level = int.Parse(l, CultureInfo.InvariantCulture) - 1;
                    RunInfo run = Launch.NewRun((Biome)level, 1, false);
                    run.seed = 1987;
                    Game.I.StartAlone(run);
                    yield return WaitFor(() => Game.I.phase == Game.Phase.Playing, 120f, "benchmark level");
                    if (failed)
                    {
                        yield break;
                    }
                    Take(Player, true);
                    yield return new WaitForSeconds(2f);
                    var times = new List<float>(20000);
                    float end = Time.realtimeSinceStartup + seconds;
                    Coroutine tour = StartCoroutine(Tour(seconds));
                    int chunks = 0;
                    int props = 0;
                    while (Time.realtimeSinceStartup < end)
                    {
                        times.Add(Time.unscaledDeltaTime * 1000f);
                        chunks = Mathf.Max(chunks, LevelRuntime.Current.VisibleChunks);
                        props = Mathf.Max(props, LevelRuntime.Current.props.ActiveCount);
                        yield return null;
                    }
                    StopCoroutine(tour);
                    Player.botMove = Vector2.zero;
                    times.Sort();
                    float sum = 0f;
                    foreach (float t in times)
                    {
                        sum += t;
                    }
                    float average = sum / times.Count;
                    float worst = 0f;
                    int tail = Mathf.Max(1, times.Count / 100);
                    for (int i = times.Count - tail; i < times.Count; i++)
                    {
                        worst += times[i];
                    }
                    string line = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4:F0},{5:F1},{6:F1},{7:F2},{8:F2},{9:F2},{10},{11},{12},{13}",
                        preset, level + 1, Screen.width, Screen.height, seconds, 1000f / average, 1000f / (worst / tail), average, times[times.Count * 95 / 100],
                        times[times.Count * 99 / 100], chunks, props, UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / (1024 * 1024),
                        SystemInfo.graphicsDeviceName.Replace(',', ' '));
                    report.AppendLine(line);
                    Write(line);
                }
            }
            File.WriteAllText(Path.Combine(folder, "benchmark.csv"), report.ToString());
        }

        /// <summary>Walks from room to room and looks around, the way a player explores.</summary>
        IEnumerator Tour(float seconds)
        {
            var random = new System.Random(11);
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                if (LevelRuntime.Current.nav.RandomPoint(random, Player.Feet, 10f, 40f, out Vector3 point, NavUse.OpenDoors))
                {
                    yield return Walk(point, 1f, 14f, true);
                }
                float turn = Time.time + 1.2f;
                while (Time.time < turn)
                {
                    Player.yaw += Time.deltaTime * 200f;
                    yield return null;
                }
                yield return null;
            }
        }

        // ------------------------------------------------------------------ pictures

        IEnumerator Shots()
        {
            foreach (string l in Launch.Text("shots", "1").Split('+'))
            {
                int level = int.Parse(l, CultureInfo.InvariantCulture) - 1;
                Game.I.StartAlone(Launch.NewRun((Biome)level, 1, false));
                yield return WaitFor(() => Game.I.phase == Game.Phase.Playing, 120f, "shot level");
                if (failed)
                {
                    yield break;
                }
                Take(Player, true);
                yield return new WaitForSeconds(7f);
                var random = new System.Random(Launch.Int("shotseed", 3));
                int count = Launch.Int("count", 8);
                for (int i = 0; i < count; i++)
                {
                    if (i > 0 && LevelRuntime.Current.nav.RandomPoint(random, LevelRuntime.Current.level.start, 6f, 70f, out Vector3 point))
                    {
                        Player.Teleport(point, Longest(point));
                        Player.pitch = random.Next(-4, 7);
                    }
                    yield return new WaitForSeconds(1.6f);
                    yield return new WaitForEndOfFrame();
                    Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(folder, $"level{level + 1}_{i:00}.png"), shot.EncodeToPNG());
                    Destroy(shot);
                }
            }
        }

        static float Longest(Vector3 from)
        {
            float best = 0f;
            float yaw = 0f;
            for (int i = 0; i < 24; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                float reach = Physics.Raycast(from + Vector3.up * 1.5f, d, out RaycastHit hit, 40f, LocalPlayer.Solid) ? hit.distance : 40f;
                if (reach > best)
                {
                    best = reach;
                    yaw = i * 15f;
                }
            }
            return yaw;
        }
    }
}
