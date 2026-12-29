using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Particle effects assembled in code from three materials: smoke, spark and dust.</summary>
    public static class Fx
    {
        struct Known
        {
            public ParticleSystem system;
            public int max;
            public float rate;
        }

        static readonly List<Known> known = new List<Known>();
        static float density = 1f;

        /// <summary>Graphics setting. Changes the effects that already exist as well.</summary>
        public static void Density(float value)
        {
            density = Mathf.Clamp(value, 0.1f, 2f);
            for (int i = known.Count - 1; i >= 0; i--)
            {
                Known item = known[i];
                if (item.system == null)
                {
                    known.RemoveAt(i);
                    continue;
                }
                ParticleSystem.MainModule main = item.system.main;
                main.maxParticles = Mathf.Max(8, Mathf.RoundToInt(item.max * density));
                ParticleSystem.EmissionModule emission = item.system.emission;
                emission.rateOverTimeMultiplier = item.rate * density;
            }
        }

        /// <summary>Remembers the full rate of an effect and applies the setting to it.</summary>
        static ParticleSystem Scale(ParticleSystem system, int max)
        {
            known.RemoveAll(k => k.system == null);
            ParticleSystem.EmissionModule emission = system.emission;
            known.Add(new Known { system = system, max = max, rate = emission.rateOverTimeMultiplier });
            emission.rateOverTimeMultiplier *= density;
            return system;
        }

        static ParticleSystem Make(string name, Transform parent, Material material, int max)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.maxParticles = Mathf.Max(8, Mathf.RoundToInt(max * density));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.maxParticleSize = 4f;
            go.SetActive(true);
            return system;
        }

        static void Sheet(ParticleSystem system)
        {
            ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 2;
            sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 1f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
        }

        static Gradient Fade(float inAt, float outAt, float alpha)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, inAt), new GradientAlphaKey(alpha, outAt), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        /// <summary>Jet of steam along the local forward axis.</summary>
        public static ParticleSystem Steam(Transform parent, float speed, float size, float rate, float life)
        {
            ParticleSystem system = Make("Steam", parent, Bank.Surface("smoke"), 160);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.8f, speed * 1.2f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life * 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(0.9f, 0.92f, 0.95f, 0.36f);
            main.gravityModifier = -0.05f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = rate;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 0.03f;
            ParticleSystem.SizeOverLifetimeModule growth = system.sizeOverLifetime;
            growth.enabled = true;
            growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.25f, 1f, 2.6f));
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            colour.color = Fade(0.08f, 0.45f, 1f);
            ParticleSystem.LimitVelocityOverLifetimeModule limit = system.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = speed * 0.25f;
            limit.dampen = 0.09f;
            Sheet(system);
            return Scale(system, 160);
        }

        /// <summary>Heavy fog that hangs over a place, used for gas and cold air.</summary>
        public static ParticleSystem Cloud(Transform parent, Vector3 box, Color color, float rate)
        {
            ParticleSystem system = Make("Cloud", parent, Bank.Surface("smoke"), 90);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = 0.06f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 3.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = color;
            main.prewarm = true;
            main.loop = true;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = rate;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            colour.color = Fade(0.3f, 0.7f, 1f);
            ParticleSystem.RotationOverLifetimeModule turn = system.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            Sheet(system);
            Scale(system, 90);
            system.Play();
            return system;
        }

        /// <summary>Glowing sparks that fall and bounce.</summary>
        public static ParticleSystem Sparks(Transform parent)
        {
            ParticleSystem system = Make("Sparks", parent, Bank.Surface("spark"), 120);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 4.2f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.022f);
            main.startColor = new Color(3.2f, 2.0f, 0.9f, 1f);
            main.gravityModifier = 0.9f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.04f;
            ParticleSystem.CollisionModule collision = system.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.collidesWith = 1 << 8;
            collision.bounce = 0.35f;
            collision.lifetimeLoss = 0.25f;
            collision.quality = ParticleSystemCollisionQuality.Low;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.04f;
            renderer.lengthScale = 1f;
            return system;
        }

        /// <summary>Dust that floats around the camera and only shows where there is light.</summary>
        public static ParticleSystem Dust(Transform parent)
        {
            ParticleSystem system = Make("Dust", parent, Bank.Surface("dust"), 170);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = 0.03f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.013f);
            main.startColor = new Color(1f, 0.98f, 0.92f, 0.5f);
            main.prewarm = true;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 24f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(9f, 2.6f, 9f);
            ParticleSystem.NoiseModule noise = system.noise;
            noise.enabled = true;
            noise.strength = 0.06f;
            noise.frequency = 0.4f;
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            colour.color = Fade(0.25f, 0.75f, 1f);
            Scale(system, 170);
            system.Play();
            return system;
        }

        /// <summary>Bubbles below the surface, drops above it.</summary>
        public static ParticleSystem Bubbles(Transform parent)
        {
            ParticleSystem system = Make("Bubbles", parent, Bank.Surface("dust"), 60);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.05f);
            main.startColor = new Color(0.85f, 1f, 1f, 0.7f);
            main.gravityModifier = -0.12f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.14f;
            return system;
        }
    }

    /// <summary>Everything in the surroundings that wounds: live carpets, steam, gas, cold and arcs.</summary>
    public sealed class HazardView : EntityView
    {
        public const int Wet = 1, SteamJet = 2, Gas = 3, Cold = 4, Arc = 5, Rail = 6, Rift = 7;

        ParticleSystem effect;
        Light flash;
        LoopSound sound;
        float spark;
        readonly HashSet<int> cells = new HashSet<int>();

        protected override void Setup()
        {
            runtime.hazards.Add(this);
            if (!string.IsNullOrEmpty(def.prop))
            {
                Model(def.prop);
            }
            switch (def.a)
            {
                case Wet:
                    Flood(CellFlags.Hazard);
                    effect = Fx.Sparks(transform);
                    effect.transform.localPosition = new Vector3(0f, Level.C(def.x, def.z).ceil - Level.C(def.x, def.z).floor - 0.6f, 0f);
                    Flash(new Color(0.6f, 0.8f, 1f), effect.transform.localPosition);
                    sound = Sfx.Loop("arc", transform, 0.5f, 14f);
                    break;
                case SteamJet:
                    effect = Fx.Steam(transform, 5.5f, 0.42f, 46f, 0.75f);
                    sound = Sfx.Loop("steam", transform, 0.75f, 17f);
                    break;
                case Gas:
                    Flood(CellFlags.Hazard);
                    effect = Fx.Cloud(transform, Area(1.3f), new Color(0.72f, 0.78f, 0.42f, 0.13f), 4f + cells.Count * 0.7f);
                    effect.transform.position = Centre(0.55f);
                    break;
                case Cold:
                    Flood(CellFlags.Cold);
                    effect = Fx.Cloud(transform, Area(0.8f), new Color(0.75f, 0.85f, 0.95f, 0.12f), 3f + cells.Count * 0.6f);
                    effect.transform.position = Centre(0.35f);
                    break;
                case Arc:
                    effect = Fx.Sparks(transform);
                    Flash(new Color(0.55f, 0.75f, 1f), Vector3.zero);
                    sound = Sfx.Loop("arc", transform, 0.7f, 18f);
                    break;
                case Rail:
                    Flood(CellFlags.Track);
                    break;
                case Rift:
                    Flood(CellFlags.Hazard);
                    effect = Fx.Cloud(transform, Area(1.8f), new Color(0.035f, 0.03f, 0.06f, 0.30f), 5f + cells.Count * 1.6f);
                    effect.transform.position = Centre(0.9f);
                    sound = Sfx.Loop("anchor", transform, 0.45f, 13f);
                    Debris();
                    break;
            }
        }

        readonly List<Transform> floating = new List<Transform>();

        /// <summary>Things that have forgotten how to fall.</summary>
        void Debris()
        {
            string[] keys = { "yemek_sandalyesi", "cuce", "posta_kutusu", "koli", "plastik_sandalye", "vazo" };
            for (int i = 0; i < 5; i++)
            {
                GameObject model = Model(keys[(def.id + i * 2) % keys.Length], null, false);
                if (model == null)
                {
                    continue;
                }
                float a = (i * 137.5f + def.id * 31f) * Mathf.Deg2Rad;
                Vector3 centre = Centre(0f);
                model.transform.position = centre + new Vector3(Mathf.Cos(a) * (0.6f + i * 0.32f), 0.7f + i * 0.42f, Mathf.Sin(a) * (0.5f + i * 0.2f));
                model.transform.rotation = Quaternion.Euler(i * 47f, i * 83f, i * 29f);
                foreach (Collider c in model.GetComponentsInChildren<Collider>())
                {
                    c.enabled = false;
                }
                floating.Add(model.transform);
            }
        }

        void Float(bool live)
        {
            for (int i = 0; i < floating.Count; i++)
            {
                Transform t = floating[i];
                if (live)
                {
                    t.Rotate(new Vector3(7f, 13f, 4f) * (Time.deltaTime * (1f + i * 0.3f)), Space.World);
                    t.position += Vector3.up * (Mathf.Sin(Time.time * 0.7f + i * 1.9f) * 0.1f * Time.deltaTime);
                }
                else if (t.position.y > def.pos.y + 0.12f)
                {
                    // the world remembers its laws
                    t.position += Vector3.down * (Time.deltaTime * 5f);
                }
            }
        }

        void Flash(Color color, Vector3 at)
        {
            var go = new GameObject("Flash");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            flash = go.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = color;
            flash.range = 7f;
            flash.intensity = 0f;
            flash.shadows = LightShadows.None;
            flash.enabled = false;
        }

        void Flood(CellFlags flag)
        {
            var queue = new Queue<Vector2Int>();
            Vector2Int first = Level.CellOf(def.pos);
            queue.Enqueue(first);
            cells.Add(first.x + first.y * Level.W);
            while (queue.Count > 0 && cells.Count < 400)
            {
                Vector2Int at = queue.Dequeue();
                for (int dir = 0; dir < 4; dir++)
                {
                    var next = new Vector2Int(at.x + LevelBlueprint.DX[dir], at.y + LevelBlueprint.DZ[dir]);
                    if (Level.Open(next.x, next.y) && Level.C(next.x, next.y).Has(flag) && cells.Add(next.x + next.y * Level.W))
                    {
                        queue.Enqueue(next);
                    }
                }
            }
        }

        Vector3 Area(float height)
        {
            Bounds b = Box();
            return new Vector3(b.size.x, height, b.size.z);
        }

        Vector3 Centre(float height)
        {
            Vector3 c = Box().center;
            c.y = def.pos.y + height;
            return c;
        }

        Bounds Box()
        {
            var b = new Bounds(def.pos, Vector3.one);
            foreach (int cell in cells)
            {
                Vector3 c = Level.Center(cell % Level.W, cell / Level.W);
                b.Encapsulate(c + new Vector3(Level.cs * 0.4f, 0f, Level.cs * 0.4f));
                b.Encapsulate(c - new Vector3(Level.cs * 0.4f, 0f, Level.cs * 0.4f));
            }
            return b;
        }

        /// <summary>State 0 = dangerous unless the blueprint says otherwise, 1 = switched off, 2 = dangerous all the time.</summary>
        bool Live
        {
            get
            {
                if (state == 1)
                {
                    return false;
                }
                if (def.a == Wet || def.a == Arc)
                {
                    if (state == 2)
                    {
                        return true;
                    }
                    float t = Mathf.Repeat((Net != null ? Net.Now : Time.time) + def.id * 1.7f, 4.4f);
                    return t < 2.3f;
                }
                if (def.a == SteamJet && state != 2)
                {
                    float period = def.c > 0 ? def.c * 0.1f : 5f;
                    float t = Mathf.Repeat((Net != null ? Net.Now : Time.time) + def.id * 1.13f, period);
                    return t < period * 0.52f;
                }
                return true;
            }
        }

        void Update()
        {
            bool live = Live;
            float distance = Vector3.Distance(Hearing.Position, transform.position);
            if (sound != null)
            {
                sound.level = live ? 1f : 0f;
            }
            bool near = distance < 26f && Shown;
            Float(live);
            if (effect != null && (def.a == SteamJet || def.a == Gas || def.a == Cold || def.a == Rift))
            {
                bool on = live && near;
                if (on && !effect.isEmitting)
                {
                    effect.Play();
                }
                else if (!on && effect.isEmitting)
                {
                    effect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
            if (flash != null)
            {
                spark -= Time.deltaTime;
                if (live && near && spark <= 0f)
                {
                    spark = Random.Range(0.05f, 0.35f);
                    effect.Emit(Random.Range(2, 9));
                    flash.intensity = Settings.Data.reduceFlashes ? 1.2f : Random.Range(1.5f, 5f);
                }
                flash.intensity = Mathf.MoveTowards(flash.intensity, 0f, Time.deltaTime * 26f);
                flash.enabled = flash.intensity > 0.05f;
            }
        }

        public override bool Usable => false;

        public override bool Hurts(Vector3 feet, Vector3 eye, out HurtKind kind, out float rate)
        {
            kind = HurtKind.Electric;
            rate = 0f;
            if (!Live)
            {
                return false;
            }
            switch (def.a)
            {
                case Wet:
                    rate = 15f;
                    return cells.Contains(Level.IndexOf(feet)) && feet.y < def.pos.y + 0.35f;
                case SteamJet:
                {
                    kind = HurtKind.Steam;
                    rate = 21f;
                    float reach = def.b > 0 ? def.b * 0.1f : 2.3f;
                    return InJet(feet + Vector3.up * 0.3f, reach) || InJet(eye, reach) || InJet((feet + eye) * 0.5f, reach);
                }
                case Gas:
                    kind = HurtKind.Gas;
                    rate = 5.5f;
                    return cells.Contains(Level.IndexOf(feet));
                case Cold:
                    kind = HurtKind.Cold;
                    rate = 2.4f;
                    return cells.Contains(Level.IndexOf(feet));
                case Rift:
                    kind = HurtKind.Void;
                    rate = 3.6f;
                    return cells.Contains(Level.IndexOf(feet));
                case Arc:
                {
                    rate = 34f;
                    Vector3 end = def.pos + transform.forward * (def.b * 0.1f);
                    return Near(feet + Vector3.up * 0.9f, def.pos, end) < 0.75f || Near(eye, def.pos, end) < 0.75f;
                }
                case Rail:
                {
                    // the live rail runs beside the track at def.b centimetres from the middle
                    rate = 60f;
                    Vector3 local = transform.InverseTransformPoint(feet);
                    return cells.Contains(Level.IndexOf(feet)) && Mathf.Abs(local.x - def.b * 0.01f) < 0.28f && feet.y < def.pos.y + 0.45f;
                }
            }
            return false;
        }

        bool InJet(Vector3 point, float reach)
        {
            Vector3 local = transform.InverseTransformPoint(point);
            return local.z > -0.1f && local.z < reach && new Vector2(local.x, local.y).magnitude < 0.28f + local.z * 0.16f;
        }

        static float Near(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float k = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
            return Vector3.Distance(p, a + ab * k);
        }

        /// <summary>Is this cell dangerous for creatures and test bots as well?</summary>
        public bool Covers(int cell) => cells.Contains(cell);
    }
}
