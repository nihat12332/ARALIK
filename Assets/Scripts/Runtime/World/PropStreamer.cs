using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    /// <summary>Spawns the furniture around the camera from pools and hides what cannot be seen.</summary>
    public sealed class PropStreamer
    {
        sealed class Live
        {
            public int index;
            public int key;
            public int cell;
            public GameObject go;
            public MeshRenderer[] renderers;
            public bool shown;
            public float seen;
            public int[] around;        // cells that show a tall thing, null for everything else
        }

        readonly LevelBlueprint L;
        readonly Transform parent;
        readonly List<int>[] byCell;
        readonly Live[] live;
        readonly List<Live> active = new List<Live>(256);
        readonly Dictionary<int, Stack<Live>> pool = new Dictionary<int, Stack<Live>>();
        readonly List<int> tall = new List<int>();
        readonly Dictionary<int, int[]> surroundings = new Dictionary<int, int[]>();
        readonly Vector3[] moved;
        readonly float[] turned;

        public int ActiveCount => active.Count;

        public PropStreamer(LevelBlueprint level, Transform parent)
        {
            L = level;
            this.parent = parent;
            byCell = new List<int>[level.W * level.H];
            live = new Live[level.props.Count];
            moved = new Vector3[level.props.Count];
            turned = new float[level.props.Count];
            for (int i = 0; i < level.props.Count; i++)
            {
                PropDef prop = level.props[i];
                moved[i] = prop.pos;
                turned[i] = prop.yaw;
                if ((prop.flags & PropDef.Tall) != 0)
                {
                    tall.Add(i);
                    surroundings[i] = Around(prop);
                    continue;
                }
                int cell = level.IndexOf(prop.pos);
                byCell[cell] ??= new List<int>();
                byCell[cell].Add(i);
            }
        }

        int[] Around(PropDef prop)
        {
            Vector3 size = PropTable.Get(prop.key).size * prop.scale;
            Vector2Int middle = L.CellOf(prop.pos);
            int reach = Mathf.CeilToInt(Mathf.Max(size.x, size.z) * 0.5f / L.cs) + 1;
            var cells = new List<int>();
            for (int z = middle.y - reach; z <= middle.y + reach; z++)
            {
                for (int x = middle.x - reach; x <= middle.x + reach; x++)
                {
                    if (L.Open(x, z) && L.C(x, z).Has(CellFlags.Outdoor))
                    {
                        cells.Add(x + z * L.W);
                    }
                }
            }
            return cells.ToArray();
        }

        static bool Any(int[] cells, bool[] visible)
        {
            foreach (int cell in cells)
            {
                if (visible[cell])
                {
                    return true;
                }
            }
            return false;
        }

        public void Tick(Vector3 eye, bool[] visible, float range, int budget, float now)
        {
            foreach (int index in tall)
            {
                Vector3 to = moved[index] - eye;
                if (live[index] == null && to.x * to.x + to.z * to.z < (range + 6f) * (range + 6f) && Any(surroundings[index], visible))
                {
                    Spawn(index, L.IndexOf(L.props[index].pos));
                    if (live[index] != null)
                    {
                        live[index].around = surroundings[index];
                    }
                }
            }
            Vector2Int at = L.CellOf(eye);
            int radius = Mathf.CeilToInt(range / L.cs);
            for (int ring = 0; ring <= radius && budget > 0; ring++)
            {
                for (int z = at.y - ring; z <= at.y + ring && budget > 0; z++)
                {
                    bool edge = z == at.y - ring || z == at.y + ring;
                    for (int x = at.x - ring; x <= at.x + ring && budget > 0; x += edge ? 1 : Mathf.Max(1, ring * 2))
                    {
                        if (!L.In(x, z))
                        {
                            continue;
                        }
                        int cell = x + z * L.W;
                        List<int> items = byCell[cell];
                        if (items == null || (!visible[cell] && ring > 2))
                        {
                            continue;
                        }
                        foreach (int index in items)
                        {
                            if (live[index] == null)
                            {
                                Spawn(index, cell);
                                budget--;
                            }
                        }
                    }
                }
            }
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Live item = active[i];
                bool show = item.around != null ? Any(item.around, visible) : visible[item.cell];
                if (show)
                {
                    item.seen = now;
                }
                if (item.shown != show)
                {
                    Show(item, show);
                }
                Vector3 p = moved[item.index];
                float dx = p.x - eye.x;
                float dz = p.z - eye.z;
                float far = dx * dx + dz * dz;
                bool near = far < L.cs * L.cs * 9f;
                if (!near && (far > (range + 8f) * (range + 8f) || now - item.seen > 12f))
                {
                    Release(item);
                    active[i] = active[active.Count - 1];
                    active.RemoveAt(active.Count - 1);
                }
            }
        }

        static void Show(Live item, bool show)
        {
            item.shown = show;
            foreach (MeshRenderer renderer in item.renderers)
            {
                renderer.forceRenderingOff = !show;
            }
        }

        void Spawn(int index, int cell)
        {
            PropDef prop = L.props[index];
            Live item;
            if (pool.TryGetValue(prop.key, out Stack<Live> stack) && stack.Count > 0)
            {
                item = stack.Pop();
                item.go.SetActive(true);
            }
            else
            {
                GameObject prefab = Bank.Prop(PropTable.Get(prop.key).key);
                if (prefab == null)
                {
                    live[index] = new Live { index = index, key = prop.key, cell = cell, renderers = System.Array.Empty<MeshRenderer>() };
                    return;
                }
                item = new Live { key = prop.key, go = Object.Instantiate(prefab, parent) };
                item.go.layer = 9;
                item.renderers = item.go.GetComponentsInChildren<MeshRenderer>(true);
            }
            item.index = index;
            item.cell = cell;
            item.shown = true;
            Transform t = item.go.transform;
            t.SetPositionAndRotation(moved[index], Quaternion.Euler(0f, turned[index], 0f));
            t.localScale = Vector3.one * prop.scale;
            var box = item.go.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.enabled = (prop.flags & PropDef.NoCollide) == 0;
            }
            foreach (MeshRenderer renderer in item.renderers)
            {
                renderer.forceRenderingOff = false;
                renderer.SetShaderUserValue(prop.zone);
                renderer.shadowCastingMode = (prop.flags & PropDef.NoShadow) != 0 ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            live[index] = item;
            active.Add(item);
        }

        void Release(Live item)
        {
            live[item.index] = null;
            item.around = null;
            if (item.go == null)
            {
                return;
            }
            item.go.SetActive(false);
            if (!pool.TryGetValue(item.key, out Stack<Live> stack))
            {
                stack = new Stack<Live>();
                pool[item.key] = stack;
            }
            stack.Push(item);
        }

        /// <summary>Moves a prop that nobody is looking at. Returns false when it is on screen.</summary>
        public void Move(int index, Vector3 position, float yaw)
        {
            moved[index] = position;
            turned[index] = yaw;
            Live item = live[index];
            if (item != null && item.go != null)
            {
                item.go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            }
        }

        public Vector3 PositionOf(int index) => moved[index];
        public float YawOf(int index) => turned[index];
    }
}
