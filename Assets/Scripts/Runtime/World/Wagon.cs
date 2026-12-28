using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Puts a metro wagon together: shell, seats, sliding doors and the simple boxes that carry and stop people.</summary>
    public sealed class Wagon
    {
        public const float Length = 14.66f, HalfWidth = 1.36f, Floor = 1.1f, DoorHalf = 0.66f;
        public static readonly float[] DoorsAt = { -4.6f, 0f, 4.6f };
        public static readonly string[] Parts = { "vagon", "vagon_kapi", "vagon_koltuk" };

        struct Leaf
        {
            public Transform transform;
            public float door, half;
            public int side;
        }

        public readonly Transform root;
        public readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
        readonly List<Leaf> leaves = new List<Leaf>();
        readonly List<BoxCollider> solid = new List<BoxCollider>();
        readonly BoxCollider[,] gates = new BoxCollider[2, 3];
        readonly float[] open = new float[2];

        public Wagon(Transform parent, float offset)
        {
            root = new GameObject("Wagon").transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(offset, 0f, 0f);
            Place("vagon", Vector3.zero, 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float x in new[] { -2.3f, 2.3f })
                {
                    Place("vagon_koltuk", new Vector3(x, Floor, side * 0.955f), side > 0 ? 180f : 0f);
                    Box(new Vector3(x, Floor + 0.25f, side * 0.98f), new Vector3(2.9f, 0.5f, 0.52f));
                }
                for (int door = 0; door < DoorsAt.Length; door++)
                {
                    for (int half = -1; half <= 1; half += 2)
                    {
                        Transform leaf = Place("vagon_kapi", Vector3.zero, side > 0 ? 0f : 180f);
                        leaves.Add(new Leaf { transform = leaf, door = DoorsAt[door], half = half, side = side });
                    }
                    BoxCollider gate = Box(new Vector3(DoorsAt[door], Floor + 1f, side * (HalfWidth - 0.05f)), new Vector3(DoorHalf * 2f, 2f, 0.1f));
                    gates[side > 0 ? 1 : 0, door] = gate;
                }
                float from = -Length * 0.5f;
                for (int part = 0; part <= DoorsAt.Length; part++)
                {
                    float to = part < DoorsAt.Length ? DoorsAt[part] - DoorHalf : Length * 0.5f;
                    Box(new Vector3((from + to) * 0.5f, Floor + 0.95f, side * (HalfWidth - 0.05f)), new Vector3(to - from, 1.9f, 0.1f));
                    from = part < DoorsAt.Length ? DoorsAt[part] + DoorHalf : 0f;
                }
                Box(new Vector3(side * (Length * 0.5f - 0.06f), Floor + 0.95f, 0f), new Vector3(0.12f, 1.9f, HalfWidth * 2f));
            }
            Box(new Vector3(0f, Floor * 0.5f + 0.005f, 0f), new Vector3(Length, Floor, HalfWidth * 2f));
            // a little higher than the lining, so that nobody scrapes along it
            Box(new Vector3(0f, 3.4f, 0f), new Vector3(Length, 0.5f, HalfWidth * 2f));
            Doors(0, 0f);
            Doors(1, 0f);
        }

        Transform Place(string key, Vector3 at, float yaw)
        {
            GameObject prefab = Bank.Prop(key);
            var go = prefab != null ? Object.Instantiate(prefab, root) : new GameObject(key);
            go.transform.SetParent(root, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.layer = 9;
            foreach (Collider c in go.GetComponentsInChildren<Collider>())
            {
                c.enabled = false;
            }
            renderers.AddRange(go.GetComponentsInChildren<MeshRenderer>(true));
            return go.transform;
        }

        BoxCollider Box(Vector3 centre, Vector3 size)
        {
            var go = new GameObject("Body") { layer = 9 };
            go.transform.SetParent(root, false);
            var box = go.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            solid.Add(box);
            return box;
        }

        /// <summary>Side 0 is local -z, side 1 is +z. Amount 1 = wide open.</summary>
        public void Doors(int side, float amount)
        {
            open[side] = amount;
            float slide = Mathf.SmoothStep(0f, 1f, amount) * 0.63f;
            foreach (Leaf leaf in leaves)
            {
                if ((leaf.side > 0 ? 1 : 0) == side)
                {
                    leaf.transform.localPosition = new Vector3(leaf.door + leaf.half * (0.333f + slide), Floor, leaf.side * (HalfWidth - 0.062f));
                }
            }
            for (int door = 0; door < DoorsAt.Length; door++)
            {
                gates[side, door].enabled = bodies && amount < 0.5f;
            }
        }

        bool bodies = true;

        /// <summary>A train at full speed must not push anybody through a wall, so its bodies only exist while they are needed.</summary>
        public void Solid(bool on)
        {
            if (bodies == on)
            {
                return;
            }
            bodies = on;
            foreach (BoxCollider box in solid)
            {
                box.enabled = on;
            }
            Doors(0, open[0]);
            Doors(1, open[1]);
        }

        public void Light(int zone)
        {
            foreach (MeshRenderer renderer in renderers)
            {
                renderer.SetShaderUserValue((uint)zone);
            }
        }

        public void Show(bool on)
        {
            foreach (MeshRenderer renderer in renderers)
            {
                renderer.forceRenderingOff = !on;
            }
        }
    }

    /// <summary>A wagon that will never move again. a: 1 its doors stand open towards c (0 = -z, 1 = +z), 2 shut.</summary>
    public sealed class WagonView : EntityView
    {
        Wagon wagon;

        protected override void Setup()
        {
            wagon = new Wagon(transform, 0f);
            foreach (MeshRenderer renderer in wagon.renderers)
            {
                renderers.Add(renderer);
            }
            if (def.a == 1)
            {
                wagon.Doors(def.c, 1f);
            }
            wagon.Light(def.b);
        }

        public override bool VisibleIn(bool[] cells)
        {
            for (int k = -2; k <= 2; k++)
            {
                Vector3 p = def.pos + transform.right * (k * Wagon.Length * 0.24f);
                if (cells[Level.IndexOf(p)])
                {
                    return true;
                }
            }
            return false;
        }

        public override bool Usable => false;
    }
}
