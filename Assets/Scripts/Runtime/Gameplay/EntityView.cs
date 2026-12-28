using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    /// <summary>Visible side of an interactive thing. The state is owned by the host and arrives through Change.</summary>
    public abstract class EntityView : MonoBehaviour
    {
        public EntityDef def;
        public LevelRuntime runtime;
        public int state;
        protected readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
        bool shown = true;
        int cellA, cellB;
        float glint;

        protected Session Net => Game.I != null ? Game.I.session : null;
        protected LevelBlueprint Level => runtime.level;

        public virtual float Reach => def.reach;
        public virtual bool Usable => true;
        public virtual float EyeHeight => 1.5f;
        public virtual Vector3 HidePoint => transform.position;

        public void Init(EntityDef def, LevelRuntime runtime)
        {
            this.def = def;
            this.runtime = runtime;
            transform.SetPositionAndRotation(def.pos, Quaternion.Euler(0f, def.yaw, 0f));
            cellA = runtime.level.IndexOf(def.pos + transform.forward * 0.15f);
            cellB = runtime.level.IndexOf(def.pos - transform.forward * 0.15f);
            Setup();
            state = def.init;
            Apply(true);
        }

        /// <summary>Builds the model. The state is applied right afterwards.</summary>
        protected abstract void Setup();

        /// <summary>Brings the model in line with the state.</summary>
        protected virtual void Apply(bool instant) { }

        public void Change(int value, bool instant)
        {
            state = value;
            Apply(instant);
        }

        public virtual void Cue(int code) { }

        public virtual string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = false;
            hold = 0f;
            return "";
        }

        public virtual void Use(LocalPlayer player) => Net.Interact(def.id);

        public virtual bool Hurts(Vector3 feet, Vector3 eye, out HurtKind kind, out float rate)
        {
            kind = HurtKind.Electric;
            rate = 0f;
            return false;
        }

        public virtual bool VisibleIn(bool[] cells) => cells[cellA] || cells[cellB];

        public virtual void SetVisible(bool visible)
        {
            if (visible == shown)
            {
                return;
            }
            shown = visible;
            foreach (MeshRenderer renderer in renderers)
            {
                renderer.forceRenderingOff = !visible;
            }
        }

        public bool Shown => shown;

        protected GameObject Model(string key, Transform parent = null, bool solid = true)
        {
            GameObject prefab = Bank.Prop(key);
            if (prefab == null)
            {
                return null;
            }
            GameObject go = Instantiate(prefab, parent != null ? parent : transform);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.layer = 10;
            var box = go.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.isTrigger = !solid;
            }
            Track(go);
            return go;
        }

        protected void Track(GameObject go)
        {
            foreach (MeshRenderer renderer in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderers.Add(renderer);
            }
        }

        protected GameObject Part(string name, Mesh mesh, Material material, Transform parent = null)
        {
            var go = new GameObject(name) { layer = 10 };
            go.transform.SetParent(parent != null ? parent : transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderers.Add(renderer);
            return go;
        }

        protected BoxCollider Trigger(Vector3 center, Vector3 size)
        {
            gameObject.layer = 10;
            var box = gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = center;
            box.size = size;
            return box;
        }

        /// <summary>Lamp zone that drives the emission and a soft rim that helps to spot small things.</summary>
        protected void Shade(int zone, float highlight)
        {
            uint value = (uint)(zone & 255) | ((uint)Mathf.Clamp(Mathf.RoundToInt(highlight * 255f), 0, 255) << 8);
            foreach (MeshRenderer renderer in renderers)
            {
                renderer.SetShaderUserValue(value);
            }
        }

        /// <summary>Slow shimmer while the player is close.</summary>
        protected void Glint(float strength)
        {
            if (!shown || LocalPlayer.I == null)
            {
                return;
            }
            float distance = Vector3.Distance(LocalPlayer.I.transform.position, transform.position);
            float want = distance < 7f ? strength * (0.45f + 0.55f * Mathf.Max(0f, Mathf.Sin(Time.time * 2.1f + def.id))) : 0f;
            if (LocalPlayer.I.lookEntity == this)
            {
                want = Mathf.Max(want, 0.9f);
            }
            if (Mathf.Abs(want - glint) > 0.02f)
            {
                glint = want;
                Shade(0, glint);
            }
        }
    }

    public static partial class EntityViews
    {
        public static EntityView Create(EntityDef def, LevelRuntime runtime)
        {
            System.Type type = TypeOf(def);
            if (type == null)
            {
                return null;
            }
            var go = new GameObject($"{def.kind} {def.id}");
            go.transform.SetParent(runtime.transform, false);
            var view = (EntityView)go.AddComponent(type);
            view.Init(def, runtime);
            return view;
        }

        static System.Type TypeOf(EntityDef def)
        {
            switch (def.kind)
            {
                case EntityKind.Door: return typeof(DoorView);
                case EntityKind.Gate: return typeof(GateView);
                case EntityKind.Pickup: return typeof(PickupView);
                case EntityKind.Document: return typeof(DocumentView);
                case EntityKind.Tape: return typeof(TapeView);
                case EntityKind.Hide: return typeof(HideView);
                case EntityKind.Container: return typeof(ContainerView);
                case EntityKind.Keypad: return typeof(KeypadView);
                case EntityKind.Clock: return typeof(ClockView);
                case EntityKind.Exit:
                case EntityKind.FakeExit: return typeof(ExitView);
                case EntityKind.Boards: return typeof(BoardsView);
                case EntityKind.Passage: return typeof(PassageView);
                case EntityKind.Symbol: return typeof(SymbolView);
                case EntityKind.Shift when def.text == "aisle": return typeof(AisleView);
                case EntityKind.Shift: return typeof(ShiftView);
                case EntityKind.Anchor: return typeof(AnchorView);
                case EntityKind.Machine: return typeof(HazardView);
                case EntityKind.Portrait: return typeof(PortraitView);
                case EntityKind.Train: return typeof(WagonView);
                case EntityKind.Switch when def.text == "bookcase": return typeof(BookcaseView);
                case EntityKind.Console when def.text == "portal": return typeof(PortalView);
                default: return typeof(DeviceView);
            }
        }

        // ------------------------------------------------------------------ shared meshes

        static Mesh paper;

        /// <summary>A sheet with a slight curl lying flat, 21 x 29.7 cm.</summary>
        public static Mesh Paper
        {
            get
            {
                if (paper == null)
                {
                    const int nx = 7;
                    const int nz = 9;
                    var vertices = new List<Vector3>();
                    var uv = new List<Vector2>();
                    var triangles = new List<int>();
                    for (int z = 0; z < nz; z++)
                    {
                        for (int x = 0; x < nx; x++)
                        {
                            float u = x / (nx - 1f);
                            float v = z / (nz - 1f);
                            float curl = Mathf.Pow(Mathf.Max(0f, (u + v) * 0.5f - 0.62f), 2f) * 0.32f + 0.003f + Mathf.Sin(u * 5f + v * 3f) * 0.0012f;
                            vertices.Add(new Vector3((u - 0.5f) * 0.21f, curl, (v - 0.5f) * 0.297f));
                            uv.Add(new Vector2(u, v));
                            if (x + 1 < nx && z + 1 < nz)
                            {
                                int i = x + z * nx;
                                triangles.AddRange(new[] { i, i + nx, i + 1, i + 1, i + nx, i + nx + 1 });
                            }
                        }
                    }
                    paper = new Mesh { name = "Paper", hideFlags = HideFlags.HideAndDontSave };
                    paper.SetVertices(vertices);
                    paper.SetUVs(0, uv);
                    paper.SetTriangles(triangles, 0);
                    paper.RecalculateNormals();
                    paper.RecalculateTangents();
                    paper.RecalculateBounds();
                }
                return paper;
            }
        }

        static Mesh hand;

        /// <summary>Tapered clock hand of unit length pointing up.</summary>
        public static Mesh ClockHand
        {
            get
            {
                if (hand == null)
                {
                    hand = new Mesh { name = "Clock hand", hideFlags = HideFlags.HideAndDontSave };
                    var p = new[]
                    {
                        new Vector3(-0.055f, -0.16f, 0f), new Vector3(0.055f, -0.16f, 0f), new Vector3(0.018f, 1f, 0f), new Vector3(-0.018f, 1f, 0f),
                        new Vector3(-0.055f, -0.16f, 0.03f), new Vector3(0.055f, -0.16f, 0.03f), new Vector3(0.018f, 1f, 0.03f), new Vector3(-0.018f, 1f, 0.03f),
                    };
                    int[][] quads = { new[] { 4, 5, 6, 7 }, new[] { 1, 0, 3, 2 }, new[] { 0, 4, 7, 3 }, new[] { 5, 1, 2, 6 }, new[] { 7, 6, 2, 3 }, new[] { 0, 1, 5, 4 } };
                    var vertices = new List<Vector3>();
                    var triangles = new List<int>();
                    foreach (int[] q in quads)
                    {
                        int at = vertices.Count;
                        foreach (int i in q)
                        {
                            vertices.Add(p[i]);
                        }
                        triangles.AddRange(new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
                    }
                    hand.SetVertices(vertices);
                    hand.SetTriangles(triangles, 0);
                    hand.RecalculateNormals();
                    hand.RecalculateTangents();
                    hand.RecalculateBounds();
                }
                return hand;
            }
        }

        /// <summary>Box with its origin at the bottom centre, used for wall slabs that come and go.</summary>
        public static Mesh Slab(float width, float height, float depth)
        {
            var mesh = new Mesh { name = "Slab" };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            float x = width * 0.5f;
            float z = depth * 0.5f;
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int at = vertices.Count;
                vertices.AddRange(new[] { a, b, c, d });
                normals.AddRange(new[] { n, n, n, n });
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f;
                triangles.AddRange(flip ? new[] { at, at + 2, at + 1, at, at + 3, at + 2 } : new[] { at, at + 1, at + 2, at, at + 2, at + 3 });
            }
            Face(new Vector3(-x, 0, z), new Vector3(x, 0, z), new Vector3(x, height, z), new Vector3(-x, height, z), Vector3.forward);
            Face(new Vector3(-x, 0, -z), new Vector3(x, 0, -z), new Vector3(x, height, -z), new Vector3(-x, height, -z), Vector3.back);
            Face(new Vector3(-x, 0, -z), new Vector3(-x, 0, z), new Vector3(-x, height, z), new Vector3(-x, height, -z), Vector3.left);
            Face(new Vector3(x, 0, -z), new Vector3(x, 0, z), new Vector3(x, height, z), new Vector3(x, height, -z), Vector3.right);
            Face(new Vector3(-x, height, -z), new Vector3(x, height, -z), new Vector3(x, height, z), new Vector3(-x, height, z), Vector3.up);
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // ------------------------------------------------------------------ doors

    public sealed class DoorView : EntityView
    {
        public const int Closed = 0, Open = 1, Locked = 2;
        Transform hinge;
        BoxCollider leaf;
        float angle, target, rattle;
        bool moving, stamped;
        Vector3 stampedTip;

        void MarkSwing(bool open)
        {
            if (stamped == open || runtime.nav == null || leaf == null) return;
            if (open)
            {
                Quaternion rotation = transform.rotation * Quaternion.Euler(0f, target, 0f);
                stampedTip = hinge.position + rotation * Vector3.right * 0.965f;
            }
            runtime.nav.DoorLeaf(hinge.position, stampedTip, open);
            stamped = open;
        }

        protected override void Setup()
        {
            hinge = new GameObject("Hinge").transform;
            hinge.SetParent(transform, false);
            hinge.localPosition = new Vector3(-0.486f, 0f, 0f);
            GameObject model = Model(def.prop, hinge);
            if (model != null)
            {
                model.transform.localPosition = new Vector3(0.486f, 0f, 0f);
                leaf = model.GetComponent<BoxCollider>();
                if (leaf != null)
                {
                    // the box of the model includes the handles, the leaf itself is thin
                    leaf.size = new Vector3(0.96f, leaf.size.y, 0.06f);
                    leaf.center = new Vector3(0f, leaf.center.y, 0f);
                }
            }
        }

        protected override void Apply(bool instant)
        {
            target = state == Open ? (def.b == 1 ? -98f : 98f) : 0f;
            MarkSwing(state == Open);
            runtime.nav?.SetEdge(def.x, def.z, def.dir, state == Open ? (byte)0 : state == Locked ? (byte)2 : (byte)1);
            if (instant)
            {
                angle = target;
                Settle();
                return;
            }
            moving = true;
            runtime.occlusion.SetBlocked(def.x, def.z, def.dir, false);
            bool metal = def.prop == "kapi_celik" || def.prop == "kapi_yangin" || def.prop == "kapi_metal";
            Sfx.At(state == Open ? (metal ? "door_metal" : "door_open") : "door_close", transform.position + Vector3.up, 0.8f, 20f);
        }

        void Settle()
        {
            moving = false;
            hinge.localRotation = Quaternion.Euler(0f, angle, 0f);
            runtime.occlusion.SetBlocked(def.x, def.z, def.dir, Mathf.Abs(angle) < 2f);
            if (leaf != null)
            {
                leaf.enabled = true;
            }
        }

        void Update()
        {
            if (rattle > 0f)
            {
                rattle -= Time.deltaTime;
                hinge.localRotation = Quaternion.Euler(0f, angle + Mathf.Sin(rattle * 60f) * rattle * 4f, 0f);
            }
            if (!moving)
            {
                return;
            }
            angle = Mathf.MoveTowards(angle, target, Time.deltaTime * Mathf.Lerp(70f, 300f, Mathf.Clamp01(Mathf.Abs(target - angle) / 50f)));
            hinge.localRotation = Quaternion.Euler(0f, angle, 0f);
            if (leaf != null)
            {
                leaf.enabled = false;
            }
            if (Mathf.Abs(angle - target) < 0.1f)
            {
                Settle();
            }
        }

        public override void Cue(int code)
        {
            rattle = 0.35f;
            Sfx.At("door_locked", transform.position + Vector3.up, 0.8f, 16f);
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = true;
            hold = 0f;
            if (state == Locked)
            {
                if ((def.a == 1 && player.bag.Has(Item.Key)) || (def.a == 3 && player.bag.Has(Item.Keycard)))
                {
                    hold = 0.9f;
                    return Loc.T("prompt.unlock");
                }
                return Loc.T(def.a == 1 ? "prompt.locked.key" : def.a == 3 ? "prompt.locked.card" : "prompt.locked");
            }
            if (def.c == 7 && state != Open && Level.cells[Level.IndexOf(player.Feet)].Has(CellFlags.Cold))
            {
                // the handle on the inside is covered with ice
                hold = 2.2f;
                return Loc.T("prompt.frozen");
            }
            return Loc.T(state == Open ? "prompt.close" : "prompt.open");
        }
    }

    /// <summary>Roller shutter in a wide opening.</summary>
    public sealed class GateView : EntityView
    {
        Transform leaf;
        float height, target;
        const float Travel = 2.45f;

        protected override void Setup()
        {
            GameObject model = Model(string.IsNullOrEmpty(def.prop) ? "kepenk_kanat" : def.prop);
            leaf = model.transform;
            leaf.localScale = new Vector3(Level.cs - 0.6f, 1f, 1f);
        }

        protected override void Apply(bool instant)
        {
            target = state == 1 ? Travel : 0f;
            runtime.nav?.SetEdge(def.x, def.z, def.dir, state == 1 ? (byte)0 : (byte)2);
            if (instant)
            {
                height = target;
                Place();
            }
            else
            {
                Sfx.At("shutter", transform.position + Vector3.up, 1f, 34f);
            }
        }

        void Place()
        {
            leaf.localPosition = new Vector3(0f, height, 0f);
            runtime.occlusion.SetBlocked(def.x, def.z, def.dir, height < 0.05f);
        }

        void Update()
        {
            if (Mathf.Abs(height - target) > 0.001f)
            {
                height = Mathf.MoveTowards(height, target, Time.deltaTime * 0.62f);
                Place();
            }
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = false;
            hold = 0f;
            return state == 1 ? "" : Loc.T("prompt.gate");
        }
    }

    // ------------------------------------------------------------------ things to take and to read

    public sealed class PickupView : EntityView
    {
        BoxCollider box;

        protected override void Setup()
        {
            GameObject model = Model(def.prop, null, false);
            if (model != null)
            {
                model.transform.localScale = Vector3.one * def.scale;
                box = model.GetComponent<BoxCollider>();
                PropInfo info = PropTable.Get(def.prop);
                // long tools lie on the ground, small things get a generous target
                if (def.item == Item.Crowbar || def.item == Item.Cutters || def.item == Item.Wrench)
                {
                    model.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    model.transform.localPosition = new Vector3(0f, info.size.z * 0.5f * def.scale, 0f);
                }
                if (def.item == Item.Mask || def.item == Item.LifeVest)
                {
                    model.transform.localRotation = Quaternion.Euler(80f, 0f, 0f);
                    model.transform.localPosition = new Vector3(0f, info.size.z * 0.5f * def.scale, 0f);
                }
                if (box != null)
                {
                    box.size = Vector3.Max(box.size, Vector3.one * (0.16f / def.scale));
                }
            }
        }

        protected override void Apply(bool instant)
        {
            bool there = state == 0;
            foreach (Transform child in transform)
            {
                child.gameObject.SetActive(there);
            }
            if (!there && !instant)
            {
                Sfx.At("pickup", transform.position, 0.7f, 10f);
            }
        }

        public override bool Usable => state == 0;

        void Update()
        {
            if (state == 0)
            {
                Glint(0.42f);
            }
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            hold = 0f;
            possible = true;
            string name = Loc.T(string.IsNullOrEmpty(def.text) ? ItemTable.Of(def.item).key : def.text);
            return Loc.T("prompt.take", def.a > 1 ? name + " x" + def.a : name);
        }
    }

    public sealed class DocumentView : EntityView
    {
        protected override void Setup()
        {
            Material material = Bank.Sign("kagit" + (1 + def.id % 3), false);
            GameObject sheet = Part("Sheet", EntityViews.Paper, material);
            sheet.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (def.a == 1)
            {
                // pinned to the wall
                sheet.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
                Trigger(new Vector3(0f, 0f, 0.03f), new Vector3(0.3f, 0.38f, 0.1f));
            }
            else
            {
                Trigger(new Vector3(0f, 0.05f, 0f), new Vector3(0.34f, 0.14f, 0.42f));
            }
        }

        void Update()
        {
            Glint(state == 0 ? 0.35f : 0.06f);
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            hold = 0f;
            possible = true;
            return Loc.T("prompt.read");
        }

        public override void Use(LocalPlayer player)
        {
            Game.I.ui.Read(def.text);
            Sfx.Flat("paper", 0.8f);
            Net.Interact(def.id);
        }
    }

    /// <summary>Tape recorder with a message. Everybody close by hears it.</summary>
    public sealed class TapeView : EntityView
    {
        public const int Gone = 2;
        AudioSource voice;
        GameObject model;

        protected override void Setup()
        {
            model = Model(def.prop);
        }

        protected override void Apply(bool instant)
        {
            if (model != null)
            {
                model.SetActive(state != Gone);
            }
        }

        public override bool Usable => state != Gone;

        void Update()
        {
            Glint(state == 0 ? 0.45f : 0.08f);
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            hold = 0f;
            possible = true;
            return Loc.T("prompt.tape");
        }

        public override void Cue(int code)
        {
            if (voice == null)
            {
                voice = Sfx.Source(transform);
                voice.maxDistance = 24f;
                voice.minDistance = 1.4f;
                voice.transform.localPosition = Vector3.up * 0.1f;
            }
            var clip = Resources.Load<AudioClip>("Audio/Voice/" + def.text + "_" + Loc.Language);
            if (clip == null)
            {
                clip = Resources.Load<AudioClip>("Audio/Voice/" + def.text + "_tr");
            }
            Sfx.At("cassette", transform.position, 0.8f, 14f);
            float length = 12f;
            if (clip != null)
            {
                voice.clip = clip;
                voice.volume = Settings.Data.effects;
                voice.PlayDelayed(0.6f);
                length = clip.length;
            }
            Game.I.ui?.Subtitles(def.text, length, transform);
        }
    }

    // ------------------------------------------------------------------ furniture with a purpose

    public sealed class HideView : EntityView
    {
        protected override void Setup()
        {
            Model(def.prop);
        }

        public override Vector3 HidePoint => transform.position + transform.forward * 0.05f;
        public override float EyeHeight => def.c > 0 ? def.c / 100f : 1.45f;

        protected override void Apply(bool instant)
        {
            if (!instant)
            {
                Sfx.At("locker", transform.position + Vector3.up, 0.7f, 16f);
            }
            LocalPlayer player = LocalPlayer.I;
            if (player != null && Net != null && state == Net.LocalId + 1 && player.hiding == null && player.Alive)
            {
                player.HideIn(this);
            }
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            hold = 0.35f;
            possible = state == 0;
            return Loc.T(state == 0 ? "prompt.hide" : "prompt.occupied");
        }

        public override void Use(LocalPlayer player) => Net.Interact(def.id, 1);
    }

    public sealed class ContainerView : EntityView
    {
        float shake;
        Transform model;

        protected override void Setup()
        {
            model = Model(def.prop)?.transform;
        }

        protected override void Apply(bool instant)
        {
            if (!instant && state == 1)
            {
                shake = 0.3f;
                Sfx.At("drawer", transform.position + Vector3.up * 0.6f, 0.8f, 15f);
            }
        }

        void Update()
        {
            if (shake > 0f && model != null)
            {
                shake -= Time.deltaTime;
                model.localPosition = new Vector3(0f, 0f, Mathf.Sin(shake * 40f) * 0.006f * Mathf.Clamp01(shake * 4f));
            }
        }

        public override bool Usable => state == 0;

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            hold = 1.1f;
            possible = true;
            return Loc.T("prompt.search");
        }
    }

    public sealed class KeypadView : EntityView
    {
        protected override void Setup()
        {
            Model(def.prop, null, false);
            Trigger(new Vector3(0f, 0.21f, 0.02f), new Vector3(0.24f, 0.5f, 0.14f));
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            hold = 0f;
            possible = state != 2;
            return Loc.T(state == 2 ? "prompt.pad.done" : "prompt.pad");
        }

        public override void Use(LocalPlayer player) => Game.I.ui.OpenKeypad(this);

        /// <summary>1 wrong code, 2 right code, 3 no power.</summary>
        public override void Cue(int code)
        {
            Sfx.At(code == 2 ? "pad_ok" : code == 1 ? "pad_no" : "pad_dead", transform.position + Vector3.up * 0.2f, 0.9f, 14f);
            Game.I.ui?.KeypadResult(this, code);
        }
    }

    public sealed class ClockView : EntityView
    {
        Transform hours, minutes;
        float drift;

        protected override void Setup()
        {
            GameObject model = Model(def.prop, null, false);
            model.transform.localScale = Vector3.one * def.scale;
            Material dark = Bank.Plain(new Color(0.02f, 0.02f, 0.022f), 0.45f);
            hours = Hand(dark, 0.075f, 0.030f);
            minutes = Hand(dark, 0.115f, 0.034f);
            Trigger(new Vector3(0f, 0.175f * def.scale, 0f), new Vector3(0.44f, 0.44f, 0.16f));
        }

        Transform Hand(Material material, float length, float depth)
        {
            GameObject go = Part("Hand", EntityViews.ClockHand, material);
            go.transform.localPosition = new Vector3(0f, 0.175f * def.scale, depth * def.scale);
            go.transform.localScale = new Vector3(length * 1.1f, length, 0.1f) * def.scale;
            return go.transform;
        }

        protected override void Apply(bool instant)
        {
            float minute = def.b;
            float hour = def.a + minute / 60f;
            // the model faces +Z, so clockwise for the viewer is counter clockwise around z
            minutes.localRotation = Quaternion.Euler(0f, 0f, minute * 6f);
            hours.localRotation = Quaternion.Euler(0f, 0f, hour * 30f);
        }

        void Update()
        {
            // the minute hand keeps trembling without getting anywhere
            if (!Shown)
            {
                return;
            }
            float beat = Mathf.Repeat(Time.time + def.id * 0.37f, 1f);
            float kick = beat < 0.12f ? Mathf.Sin(beat / 0.12f * Mathf.PI) * 1.6f : 0f;
            minutes.localRotation = Quaternion.Euler(0f, 0f, def.b * 6f + kick);
            if (beat < drift && LocalPlayer.I != null)
            {
                Sfx.At("tick", transform.position, 0.35f, 7f);
            }
            drift = beat;
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = true;
            hold = 0f;
            return Loc.T("prompt.clock");
        }

        public override void Use(LocalPlayer player)
        {
            Game.I.ui.Toast("toast.clock", def.c.ToString(), $"{def.a:00}:{def.b:00}");
            Net.Interact(def.id);
        }
    }

    // ------------------------------------------------------------------ ways out

    public sealed class ExitView : EntityView
    {
        Transform left, right;
        float open;
        bool lift;
        bool waiting;

        protected override void Setup()
        {
            lift = def.a == 0;
            if (def.a == 2)
            {
                return;         // the train itself
            }
            if (lift)
            {
                left = Model("asansor_kanat")?.transform;
                right = Model("asansor_kanat")?.transform;
                Trigger(new Vector3(0f, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.5f));
                Slide();
            }
            else if (!string.IsNullOrEmpty(def.prop))
            {
                Model(def.prop);
                Trigger(new Vector3(0f, 1.05f, 0.1f), new Vector3(1.1f, 2.1f, 0.3f));
            }
            else
            {
                Trigger(new Vector3(0f, 1f, 0f), new Vector3(1.6f, 2f, 1.6f));
            }
        }

        void Slide()
        {
            if (left != null)
            {
                left.localPosition = new Vector3(-0.267f - open * 0.5f, 0f, -0.03f);
                right.localPosition = new Vector3(0.267f + open * 0.5f, 0f, -0.03f);
                right.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
        }

        protected override void Apply(bool instant)
        {
            if (!lift)
            {
                return;
            }
            runtime.nav?.SetEdge(def.x, def.z, def.dir, 2);
            if (instant)
            {
                open = state == 1 ? 1f : 0f;
                Slide();
                runtime.occlusion.SetBlocked(def.x, def.z, def.dir, state != 1);
            }
            else if (state == 1)
            {
                Sfx.At("lift_bell", transform.position + Vector3.up * 2f, 1f, 40f);
                Sfx.At("lift_door", transform.position + Vector3.up, 1f, 30f);
                runtime.occlusion.SetBlocked(def.x, def.z, def.dir, false);
            }
        }

        void Update()
        {
            float target = state == 1 ? 1f : 0f;
            if (lift && Mathf.Abs(open - target) > 0.001f)
            {
                open = Mathf.MoveTowards(open, target, Time.deltaTime * 0.55f);
                Slide();
            }
            if (Net != null && Net.Me != null && Net.Me.atExit && waiting && LocalPlayer.I != null
                && (LocalPlayer.I.transform.position - transform.position).sqrMagnitude > 16f)
            {
                waiting = false;
                Net.SetAtExit(false);
            }
        }

        bool Blocked
        {
            get
            {
                if (lift)
                {
                    return state != 1;
                }
                return def.b > 0 && Level.Entity(def.b)?.kind == EntityKind.Boards && Net.Get(def.b) < 3 || state == 2;
            }
        }

        public override bool Usable => def.a != 2;

        /// <summary>Boards or a chain that still hold the door shut. Whoever looks at the door deals with them first.</summary>
        EntityView Barrier => def.b > 0 && Level.Entity(def.b)?.kind == EntityKind.Boards && Net.Get(def.b) < 3
            && runtime.entities.TryGetValue(def.b, out EntityView view) ? view : null;

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            EntityView barrier = Barrier;
            if (barrier != null)
            {
                return barrier.Prompt(player, out possible, out hold);
            }
            hold = 0.6f;
            possible = !Blocked;
            if (Blocked)
            {
                return Loc.T(lift ? "prompt.lift.closed" : state == 2 ? "prompt.locked" : Level.Entity(def.b)?.a == 1 ? "prompt.chain.first" : "prompt.boards.first");
            }
            if (Net.Me.atExit)
            {
                possible = false;
                return Loc.T("prompt.waiting");
            }
            return Loc.T(def.kind == EntityKind.FakeExit ? "prompt.home" : "prompt.exit");
        }

        public override void Use(LocalPlayer player)
        {
            EntityView barrier = Barrier;
            if (barrier != null)
            {
                barrier.Use(player);
                return;
            }
            waiting = true;
            Net.Interact(def.id, 1);
        }
    }

    public sealed class BoardsView : EntityView
    {
        Transform model;
        float shake;

        protected override void Setup()
        {
            model = Model(def.prop)?.transform;
        }

        protected override void Apply(bool instant)
        {
            if (model == null)
            {
                return;
            }
            bool chain = def.a == 1;
            if (!instant)
            {
                shake = 0.4f;
                Sfx.At(chain ? "impact" : "wood_break", transform.position + Vector3.up, 1f, 34f);
            }
            if (state >= 3 && chain)
            {
                model.gameObject.SetActive(false);
            }
            else if (state >= 3)
            {
                // torn off, leaning beside the door
                model.localPosition = new Vector3(1.25f, 0.02f, -0.12f);
                model.localRotation = Quaternion.Euler(-9f, 0f, 3f);
                var box = model.GetComponent<BoxCollider>();
                if (box != null)
                {
                    box.enabled = false;
                }
            }
            else
            {
                model.localRotation = Quaternion.Euler(0f, 0f, state * 2.5f);
            }
        }

        void Update()
        {
            if (shake > 0f && state < 3)
            {
                shake -= Time.deltaTime;
                model.localRotation = Quaternion.Euler(0f, 0f, state * 2.5f + Mathf.Sin(shake * 50f) * shake * 5f);
            }
        }

        public override bool Usable => state < 3;

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            bool chain = def.a == 1;
            possible = player.bag.Has(chain ? Item.Cutters : Item.Crowbar);
            hold = 1.5f;
            return Loc.T((chain ? "prompt.chain" : "prompt.boards") + (possible ? "" : ".need"));
        }
    }

    /// <summary>A number set into the tiles, with its place in the row beside it. Creature openings use the same kind without a picture.</summary>
    public sealed class SymbolView : EntityView
    {
        protected override void Setup()
        {
            if (def.text != "digit")
            {
                return;
            }
            Tile("Order", "sira_" + def.c, new Vector3(0.21f, 0f, 0f), 0.3f);
            Tile("Digit", "fayans_" + def.b, new Vector3(-0.15f, 0f, 0f), 0.4f);
            Trigger(new Vector3(0f, 0f, 0.05f), new Vector3(1f, 0.8f, 0.3f));
        }

        void Tile(string name, string image, Vector3 at, float size)
        {
            GameObject tile = Part(name, Bank.Quad, Bank.Sign(Loc.Image(image), false));
            tile.transform.localPosition = at + Vector3.forward * 0.006f;
            tile.transform.localScale = new Vector3(size, size, 1f);
        }

        public override bool Usable => def.text == "digit";

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = true;
            hold = 0f;
            return Loc.T("prompt.read");
        }
    }

    // ------------------------------------------------------------------ walls that are not what they seem

    /// <summary>A wall one can simply walk through.</summary>
    public sealed class PassageView : EntityView
    {
        MeshRenderer slab;
        Mesh mesh;
        bool inside;

        protected override void Setup()
        {
            Cell a = Level.C(def.x + LevelBlueprint.DX[def.dir], def.z + LevelBlueprint.DZ[def.dir]);
            mesh = EntityViews.Slab(Level.cs - 0.01f, a.ceil - a.floor, Level.wall);
            GameObject go = Part("False wall", mesh, Bank.Surface(SurfaceTable.Of(a.wallSurf).key + "_v"));
            slab = go.GetComponent<MeshRenderer>();
            runtime.occlusion?.SetBlocked(def.x, def.z, def.dir, false);
        }

        void Update()
        {
            LocalPlayer player = LocalPlayer.I;
            if (player == null)
            {
                return;
            }
            Vector3 local = transform.InverseTransformPoint(player.Eye);
            bool near = Mathf.Abs(local.z) < 0.35f && Mathf.Abs(local.x) < Level.cs * 0.5f;
            // the camera would see the back side of the slab from inside of it
            slab.enabled = !near;
            if (near && !inside)
            {
                Sfx.Flat("passage", 0.8f);
                Game.I.feelings?.Ripple(0.6f);
                Save.Achieve("secret_room");
                Net.Interact(def.id);
            }
            inside = near;
        }

        public override bool Usable => false;

        void OnDestroy()
        {
            if (mesh != null)
            {
                Destroy(mesh);
            }
        }
    }

    /// <summary>Wall that exists only some of the time. It changes while nobody is watching.</summary>
    public sealed class ShiftView : EntityView
    {
        GameObject slab;
        Mesh mesh;

        protected override void Setup()
        {
            Cell a = Level.C(def.x, def.z);
            mesh = EntityViews.Slab(Level.cs, a.ceil - a.floor, Level.wall);
            slab = Part("Slab", mesh, Bank.Surface(SurfaceTable.Of(a.wallSurf).key + "_v"));
            slab.layer = 8;
            var box = slab.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, (a.ceil - a.floor) * 0.5f, 0f);
            box.size = new Vector3(Level.cs, a.ceil - a.floor, Level.wall);
            if (Level.style.baseboard != Surf.None)
            {
                float h = Level.style.baseboardHeight;
                skirting = EntityViews.Slab(Level.cs, h, Level.wall + Level.style.baseboardDepth * 2f);
                Part("Skirting", skirting, Bank.Surface(SurfaceTable.Of(Level.style.baseboard).key + "_v"), slab.transform);
            }
        }

        Mesh skirting;

        protected override void Apply(bool instant)
        {
            bool wall = state == 1;
            slab.SetActive(wall);
            runtime.occlusion?.SetBlocked(def.x, def.z, def.dir, wall);
            runtime.nav?.SetEdge(def.x, def.z, def.dir, wall ? (byte)2 : (byte)0);
            if (!instant)
            {
                Sfx.At("wall_shift", transform.position + Vector3.up, 0.7f, 26f);
            }
        }

        public override bool Usable => false;

        void OnDestroy()
        {
            Destroy(mesh);
            if (skirting != null)
            {
                Destroy(skirting);
            }
        }
    }

    // ------------------------------------------------------------------ collectibles and hazards

    /// <summary>Reality anchor of the institute. Collecting all of them leads to the hidden ending.</summary>
    public sealed class AnchorView : EntityView
    {
        LoopSound hum;
        Light glow;

        protected override void Setup()
        {
            GameObject model = Model(def.prop);
            if (model != null)
            {
                model.transform.localScale = Vector3.one * def.scale;
            }
            hum = Sfx.Loop("anchor", transform, 0.55f, 13f);
            hum.transform.localPosition = Vector3.up * 0.7f;
            var go = new GameObject("Glow");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.8f, 0.25f);
            glow = go.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 3.2f;
            glow.color = new Color(0.45f, 0.75f, 1f);
            glow.intensity = 0.7f;
        }

        protected override void Apply(bool instant)
        {
            hum.level = state == 0 ? 1f : 0.25f;
            glow.color = state == 0 ? new Color(0.45f, 0.75f, 1f) : new Color(0.55f, 1f, 0.6f);
            if (!instant)
            {
                Sfx.At("anchor_on", transform.position, 1f, 30f);
            }
        }

        void Update()
        {
            glow.enabled = Shown;
            glow.intensity = 0.7f + 0.25f * Mathf.Sin(Time.time * 2.3f);
        }

        public override bool Usable => state == 0;

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = true;
            hold = 2.2f;
            return Loc.T("prompt.anchor");
        }
    }

    /// <summary>Loose alarm clocks, glow sticks and everything players put down.</summary>
    public sealed class LooseView : MonoBehaviour
    {
        public Loose data;
        GameObject model;
        Light glow;
        LoopSound ring;
        Vector3 from;
        float flight;
        float highlight;
        MeshRenderer[] renderers;

        public string Label => Loc.T(ItemTable.Of(data.item).key) + (data.amount > 1 ? " x" + data.amount : "");

        public static LooseView Create(Loose data)
        {
            var go = new GameObject("Loose " + data.id) { layer = 13 };
            if (LevelRuntime.Current != null)
            {
                go.transform.SetParent(LevelRuntime.Current.transform, false);
            }
            var view = go.AddComponent<LooseView>();
            view.data = data;
            view.Build();
            return view;
        }

        void Build()
        {
            transform.SetPositionAndRotation(data.pos, Quaternion.Euler(0f, data.yaw, 0f));
            ItemInfo info = ItemTable.Of(data.item);
            GameObject prefab = Bank.Prop(info.prop);
            PropInfo size = PropTable.Get(info.prop);
            if (prefab != null)
            {
                model = Instantiate(prefab, transform);
                model.transform.localScale = Vector3.one * info.scale;
                if (size.size.y > 0.32f && data.item != Item.FuelCan)
                {
                    model.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    model.transform.localPosition = new Vector3(0f, size.size.z * 0.5f * info.scale, 0f);
                }
                foreach (Collider c in model.GetComponentsInChildren<Collider>())
                {
                    c.enabled = false;
                }
            }
            renderers = GetComponentsInChildren<MeshRenderer>();
            var trigger = gameObject.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.2f;
            trigger.center = Vector3.up * 0.08f;
            Session net = Game.I != null ? Game.I.session : null;
            float age = net != null ? net.Now - data.born : 10f;
            if (age < 1f && net != null && net.players.TryGetValue(data.owner, out PlayerInfo owner))
            {
                from = owner.Head;
                flight = Mathf.Clamp(Vector3.Distance(from, data.pos) / 11f, 0.12f, 1.4f);
            }
            if (data.item == Item.GlowStick && data.mode == 1)
            {
                var go = new GameObject("Glow");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Vector3.up * 0.12f;
                glow = go.AddComponent<Light>();
                glow.type = LightType.Point;
                glow.range = 7.5f;
                glow.color = new Color(0.45f, 1f, 0.5f);
                glow.shadows = LightShadows.None;
            }
            if (data.item == Item.AlarmClock && data.mode == 1)
            {
                ring = Sfx.Loop("alarm_clock", transform, 1f, 38f);
                ring.level = 0f;
            }
        }

        float air;

        void Update()
        {
            Session net = Game.I.session;
            if (net == null)
            {
                return;
            }
            float age = net.Now - data.born;
            if (air < flight)
            {
                air += Time.deltaTime;
                float k = Mathf.Clamp01(air / flight);
                Vector3 p = Vector3.Lerp(from, data.pos, k);
                p.y += Mathf.Sin(k * Mathf.PI) * flight * 1.1f;
                transform.position = p;
                transform.rotation = Quaternion.Euler(air * 620f, data.yaw, air * 380f);
                if (k >= 1f)
                {
                    transform.SetPositionAndRotation(data.pos, Quaternion.Euler(0f, data.yaw, 0f));
                }
            }
            if (glow != null)
            {
                float left = Mathf.Clamp01((210f - age) / 40f);
                glow.intensity = 1.5f * left * (0.93f + 0.07f * Mathf.Sin(Time.time * 5f));
                glow.enabled = left > 0.01f;
            }
            if (ring != null)
            {
                bool on = age > 2.5f && age < 17f;
                ring.level = on ? 1f : 0f;
                if (on && model != null)
                {
                    model.transform.localPosition = new Vector3(Mathf.Sin(Time.time * 70f) * 0.004f, 0f, 0f);
                }
            }
            float want = LocalPlayer.I != null && LocalPlayer.I.lookLoose == this ? 0.9f
                : LocalPlayer.I != null && Vector3.Distance(LocalPlayer.I.transform.position, transform.position) < 6f ? 0.2f : 0f;
            if (Mathf.Abs(want - highlight) > 0.02f)
            {
                highlight = want;
                foreach (MeshRenderer renderer in renderers)
                {
                    renderer.SetShaderUserValue((uint)Mathf.RoundToInt(want * 255f) << 8);
                }
            }
        }
    }
}
