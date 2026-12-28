using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    [Flags]
    public enum NavUse : byte
    {
        Walk = 0,
        OpenDoors = 1,
        Crawl = 2,
        Swim = 4,
        Climb = 8,
    }

    /// <summary>Half metre walk grid. Paths are searched cell by cell first and refined on the fine grid afterwards.</summary>
    public sealed class NavGrid
    {
        public const float Step = 0.5f;

        readonly LevelBlueprint L;
        public readonly int per;            // nodes along one cell
        public readonly int width, height;
        readonly byte[] block;              // 0 free, 1 blocked, 2 crawl only
        readonly float[] floor;
        readonly byte[] edgeV, edgeH;       // 0 free, 1 closed door, 2 impassable
        readonly byte[] strip;              // furniture that comes and goes

        // fine search state
        readonly float[] cost;
        readonly int[] from;
        readonly int[] stamp;
        readonly byte[] closed;
        int run;
        readonly Heap heap = new Heap();

        // cell search state
        readonly float[] cellCost;
        readonly int[] cellFrom;
        readonly int[] cellStamp;
        int cellRun;
        readonly Heap cellHeap = new Heap();
        readonly List<int> corridor = new List<int>();
        readonly int[] corridorStamp;

        public NavGrid(LevelBlueprint level)
        {
            L = level;
            per = Mathf.RoundToInt(level.cs / Step);
            width = level.W * per;
            height = level.H * per;
            block = new byte[width * height];
            strip = new byte[width * height];
            floor = new float[width * height];
            edgeV = new byte[(level.W + 1) * level.H];
            edgeH = new byte[level.W * (level.H + 1)];
            cost = new float[width * height];
            from = new int[width * height];
            stamp = new int[width * height];
            closed = new byte[width * height];
            int cells = level.W * level.H;
            cellCost = new float[cells];
            cellFrom = new int[cells];
            cellStamp = new int[cells];
            corridorStamp = new int[cells];
            Fill();
        }

        void Fill()
        {
            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    int cx = x / per;
                    int cz = z / per;
                    int i = x + z * width;
                    if (!L.Open(cx, cz))
                    {
                        block[i] = 1;
                        continue;
                    }
                    float px = (x + 0.5f) * Step;
                    float pz = (z + 0.5f) * Step;
                    floor[i] = L.FloorAt(cx, cz, px, pz);
                    int lx = x - cx * per;
                    int lz = z - cz * per;
                    for (int dir = 0; dir < 4 && block[i] == 0; dir++)
                    {
                        bool near = dir == 0 ? lx == per - 1 : dir == 1 ? lz == per - 1 : dir == 2 ? lx == 0 : lz == 0;
                        if (near)
                        {
                            block[i] = Side(cx, cz, dir, (dir & 1) == 0 ? pz - cz * L.cs : px - cx * L.cs);
                        }
                    }
                }
            }
            foreach (ColumnDef column in L.columns)
            {
                // beams under the ceiling are columns too, and so are pavements one simply steps onto
                if (column.pos.y - L.FloorAt(column.pos) < 1.9f && column.size.y > 0.25f)
                {
                    Stamp(column.pos, column.size * 0.5f, 0f);
                }
            }
            foreach (PropDef prop in L.props)
            {
                PropInfo info = PropTable.Get(prop.key);
                Vector3 size = info.size * prop.scale;
                float base0 = prop.pos.y - L.FloorAt(prop.pos);
                if ((prop.flags & PropDef.NoCollide) != 0 || size.y < 0.3f || base0 > 1.4f)
                {
                    continue;
                }
                Stamp(prop.pos, size * 0.5f, prop.yaw);
            }
            foreach (BlockDef item in L.blocks)
            {
                Stamp(item.pos, item.half - new Vector3(0.1f, 0f, 0.1f), 0f);
            }
            foreach (EntityDef entity in L.entities)
            {
                if (string.IsNullOrEmpty(entity.prop))
                {
                    continue;
                }
                switch (entity.kind)
                {
                    case EntityKind.Hide:
                    case EntityKind.Container:
                    case EntityKind.Generator:
                    case EntityKind.Pump:
                    case EntityKind.Machine:
                    case EntityKind.Register:
                    case EntityKind.Console:
                    case EntityKind.Anchor:
                    case EntityKind.Station:
                        PropInfo info = PropTable.Get(entity.prop);
                        if (entity.pos.y - L.FloorAt(entity.pos) < 1.2f)
                        {
                            Stamp(entity.pos, info.size * (0.5f * entity.scale), entity.yaw);
                        }
                        break;
                }
            }
        }

        byte Side(int x, int z, int dir, float u)
        {
            EdgeKind kind = L.Kind(x, z, dir);
            switch (kind)
            {
                case EdgeKind.Open:
                case EdgeKind.Shift: return 0;
                case EdgeKind.Wall:
                case EdgeKind.Half:
                case EdgeKind.Window:
                case EdgeKind.Fence: return 1;
            }
            Opening o = L.OpeningOf(kind, L.E(x, z, dir).style, 3f);
            if (u < o.u0 + 0.12f || u > o.u1 - 0.12f)
            {
                return 1;
            }
            return kind == EdgeKind.Duct ? (byte)2 : (byte)0;
        }

        void Stamp(Vector3 centre, Vector3 half, float yaw)
        {
            const float grow = 0.17f;
            float hx = half.x + grow;
            float hz = half.z + grow;
            float reach = Mathf.Sqrt(hx * hx + hz * hz);
            int x0 = Mathf.Max(0, Mathf.FloorToInt((centre.x - reach) / Step));
            int x1 = Mathf.Min(width - 1, Mathf.FloorToInt((centre.x + reach) / Step));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((centre.z - reach) / Step));
            int z1 = Mathf.Min(height - 1, Mathf.FloorToInt((centre.z + reach) / Step));
            float a = yaw * Mathf.Deg2Rad;
            float cos = Mathf.Cos(a);
            float sin = Mathf.Sin(a);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f) * Step - centre.x;
                    float dz = (z + 0.5f) * Step - centre.z;
                    float lx = dx * cos - dz * sin;
                    float lz = dx * sin + dz * cos;
                    if (Mathf.Abs(lx) < hx && Mathf.Abs(lz) < hz)
                    {
                        block[x + z * width] = 1;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ dynamic edges

        /// <summary>Stamp a swung-open door into the moving obstacles, not just the line in the wall.</summary>
        public void DoorLeaf(Vector3 hinge, Vector3 tip, bool add)
        {
            Vector2 a = new Vector2(hinge.x, hinge.z), b = new Vector2(tip.x, tip.z);
            Vector2 along = b - a;
            const float margin = 0.345f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - margin) / Step));
            int x1 = Mathf.Min(width - 1, Mathf.FloorToInt((Mathf.Max(a.x, b.x) + margin) / Step));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - margin) / Step));
            int z1 = Mathf.Min(height - 1, Mathf.FloorToInt((Mathf.Max(a.y, b.y) + margin) / Step));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) * Step, (z + 0.5f) * Step);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, along) / Mathf.Max(0.001f, along.sqrMagnitude));
                    if ((p - (a + along * t)).sqrMagnitude > margin * margin) continue;
                    int at = x + z * width;
                    strip[at] = (byte)Mathf.Clamp(strip[at] + (add ? 1 : -1), 0, 255);
                }
        }

        public void SetEdge(int x, int z, int dir, byte state)
        {
            switch (dir)
            {
                case 0: edgeV[x + 1 + z * (L.W + 1)] = state; break;
                case 1: edgeH[x + (z + 1) * L.W] = state; break;
                case 2: edgeV[x + z * (L.W + 1)] = state; break;
                default: edgeH[x + z * L.W] = state; break;
            }
        }

        /// <summary>Takes away or gives back the nodes along both sides of an edge, for furniture that stands on it.</summary>
        public void Strip(int x, int z, int dir, bool taken)
        {
            for (int side = 0; side < 2; side++)
            {
                int cx = side == 0 ? x : x + LevelBlueprint.DX[dir];
                int cz = side == 0 ? z : z + LevelBlueprint.DZ[dir];
                int d = side == 0 ? dir : LevelBlueprint.Opposite(dir);
                if (!L.Open(cx, cz))
                {
                    continue;
                }
                for (int k = 0; k < per; k++)
                {
                    int lx = d == 0 ? per - 1 : d == 2 ? 0 : k;
                    int lz = d == 1 ? per - 1 : d == 3 ? 0 : k;
                    int node = cx * per + lx + (cz * per + lz) * width;
                    strip[node] = (byte)Mathf.Max(0, strip[node] + (taken ? 1 : -1));
                }
            }
        }

        public byte EdgeState(int x, int z, int dir)
        {
            switch (dir)
            {
                case 0: return edgeV[x + 1 + z * (L.W + 1)];
                case 1: return edgeH[x + (z + 1) * L.W];
                case 2: return edgeV[x + z * (L.W + 1)];
                default: return edgeH[x + z * L.W];
            }
        }

        // ------------------------------------------------------------------ queries

        public int NodeAt(Vector3 p)
        {
            int x = Mathf.Clamp(Mathf.FloorToInt(p.x / Step), 0, width - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(p.z / Step), 0, height - 1);
            return x + z * width;
        }

        public Vector3 PointOf(int node) => new Vector3((node % width + 0.5f) * Step, floor[node], (node / width + 0.5f) * Step);

        bool Usable(int node, NavUse use) => strip[node] == 0 && (block[node] == 0 || (block[node] == 2 && (use & NavUse.Crawl) != 0));

        public bool Walkable(Vector3 p, NavUse use = NavUse.Walk) => Usable(NodeAt(p), use);

        /// <summary>Closest free node around a point.</summary>
        public bool Snap(Vector3 p, out Vector3 result, NavUse use = NavUse.Walk, int reach = 6)
        {
            int cx = Mathf.Clamp(Mathf.FloorToInt(p.x / Step), 0, width - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt(p.z / Step), 0, height - 1);
            float best = float.MaxValue;
            int found = -1;
            for (int ring = 0; ring <= reach; ring++)
            {
                for (int z = cz - ring; z <= cz + ring; z++)
                {
                    for (int x = cx - ring; x <= cx + ring; x++)
                    {
                        if (Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(z - cz)) != ring || x < 0 || z < 0 || x >= width || z >= height)
                        {
                            continue;
                        }
                        int node = x + z * width;
                        if (!Usable(node, use))
                        {
                            continue;
                        }
                        Vector3 q = PointOf(node);
                        float d = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z) + Mathf.Abs(q.y - p.y) * 2f;
                        if (d < best)
                        {
                            best = d;
                            found = node;
                        }
                    }
                }
                if (found >= 0 && ring >= 1)
                {
                    break;
                }
            }
            result = found >= 0 ? PointOf(found) : p;
            return found >= 0;
        }

        /// <summary>May a body go from one node to its neighbour? dx and dz are -1, 0 or 1.</summary>
        /// <summary>Height of the water surface. Swimmers get up to a ledge only as far as the water carries them.</summary>
        public float water = -1000f;

        bool Reaches(float from, float to, NavUse use)
        {
            if (Mathf.Abs(from - to) <= 0.4f || (use & NavUse.Climb) != 0)
            {
                return true;
            }
            if ((use & NavUse.Swim) == 0)
            {
                return false;
            }
            // only somebody who floats is carried up to an edge
            return to < from ? from - to < 4.5f : water - from > 1.15f && water > to - 1.0f;
        }

        bool Link(int x, int z, int dx, int dz, NavUse use, out float extra)
        {
            extra = 0f;
            int nx = x + dx;
            int nz = z + dz;
            if (nx < 0 || nz < 0 || nx >= width || nz >= height)
            {
                return false;
            }
            int a = x + z * width;
            int b = nx + nz * width;
            if (!Usable(b, use))
            {
                return false;
            }
            if (dx != 0 && dz != 0)
            {
                return Link(x, z, dx, 0, use, out float e0) && Link(x, z, 0, dz, use, out float e1) && e0 + e1 < 0.01f
                    && Link(nx, z, 0, dz, use, out _) && Link(x, nz, dx, 0, use, out _);
            }
            if (!Reaches(floor[a], floor[b], use))
            {
                return false;
            }
            int cx = x / per;
            int cz = z / per;
            int mx = nx / per;
            int mz = nz / per;
            if (cx != mx || cz != mz)
            {
                int dir = mx > cx ? 0 : mz > cz ? 1 : mx < cx ? 2 : 3;
                byte state = EdgeState(cx, cz, dir);
                if (state == 2 || (state == 1 && (use & NavUse.OpenDoors) == 0))
                {
                    return false;
                }
                if (state == 1)
                {
                    extra = 2.5f;
                }
            }
            return true;
        }

        static readonly int[] stepX = { 1, 0, -1, 0, 1, 1, -1, -1 };
        static readonly int[] stepZ = { 0, 1, 0, -1, 1, -1, 1, -1 };

        public bool FindPath(Vector3 start, Vector3 goal, List<Vector3> path, NavUse use = NavUse.Walk)
        {
            path.Clear();
            if (!Snap(start, out Vector3 a, use) || !Snap(goal, out Vector3 b, use))
            {
                return false;
            }
            Vector2Int ca = L.CellOf(a);
            Vector2Int cb = L.CellOf(b);
            if (!CellPath(ca, cb, use))
            {
                return false;
            }
            cellRun++;
            foreach (int cell in corridor)
            {
                int x = cell % L.W;
                int z = cell / L.W;
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (L.In(x + dx, z + dz))
                        {
                            corridorStamp[x + dx + (z + dz) * L.W] = cellRun;
                        }
                    }
                }
            }
            if (!Fine(NodeAt(a), NodeAt(b), use, path, 24000))
            {
                // the short way is full of furniture: look everywhere, but not for ever
                Array.Fill(corridorStamp, cellRun);
                if (!Fine(NodeAt(a), NodeAt(b), use, path, 70000))
                {
                    return false;
                }
            }
            Smooth(path, use);
            return true;
        }

        bool Fine(int start, int goal, NavUse use, List<Vector3> path, int limit)
        {
            run++;
            heap.Clear();
            stamp[start] = run;
            cost[start] = 0f;
            from[start] = -1;
            closed[start] = 0;
            heap.Push(start, 0f);
            int gx = goal % width;
            int gz = goal / width;
            int guard = 0;
            while (heap.Count > 0 && guard++ < limit)
            {
                int at = heap.Pop();
                if (closed[at] == 1 && stamp[at] == run)
                {
                    continue;
                }
                closed[at] = 1;
                if (at == goal)
                {
                    var reversed = new List<Vector3>();
                    for (int n = goal; n >= 0; n = from[n])
                    {
                        reversed.Add(PointOf(n));
                    }
                    for (int i = reversed.Count - 1; i >= 0; i--)
                    {
                        path.Add(reversed[i]);
                    }
                    return true;
                }
                int x = at % width;
                int z = at / width;
                for (int k = 0; k < 8; k++)
                {
                    if (!Link(x, z, stepX[k], stepZ[k], use, out float extra))
                    {
                        continue;
                    }
                    int next = x + stepX[k] + (z + stepZ[k]) * width;
                    if (corridorStamp[next % width / per + next / width / per * L.W] != cellRun)
                    {
                        continue;
                    }
                    float g = cost[at] + (k < 4 ? 1f : 1.414f) + extra + Crowd(next);
                    if (stamp[next] == run && cost[next] <= g)
                    {
                        continue;
                    }
                    stamp[next] = run;
                    closed[next] = 0;
                    cost[next] = g;
                    from[next] = at;
                    int hx = Mathf.Abs(next % width - gx);
                    int hz = Mathf.Abs(next / width - gz);
                    heap.Push(next, g + Mathf.Max(hx, hz) + 0.414f * Mathf.Min(hx, hz));
                }
            }
            return false;
        }

        /// <summary>Keeps bodies a little away from obstacles.</summary>
        float Crowd(int node)
        {
            int x = node % width;
            int z = node / width;
            float sum = 0f;
            for (int k = 0; k < 4; k++)
            {
                int nx = x + stepX[k];
                int nz = z + stepZ[k];
                if (nx < 0 || nz < 0 || nx >= width || nz >= height || block[nx + nz * width] == 1 || strip[nx + nz * width] != 0)
                {
                    sum += 0.35f;
                }
            }
            return sum;
        }

        bool CellPath(Vector2Int start, Vector2Int goal, NavUse use)
        {
            corridor.Clear();
            cellRun++;
            int a = start.x + start.y * L.W;
            int b = goal.x + goal.y * L.W;
            cellHeap.Clear();
            cellStamp[a] = cellRun;
            cellCost[a] = 0f;
            cellFrom[a] = -1;
            cellHeap.Push(a, 0f);
            while (cellHeap.Count > 0)
            {
                int at = cellHeap.Pop();
                if (at == b)
                {
                    for (int n = b; n >= 0; n = cellFrom[n])
                    {
                        corridor.Add(n);
                    }
                    return true;
                }
                int x = at % L.W;
                int z = at / L.W;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (!CellLink(x, z, dir, use, out float extra))
                    {
                        continue;
                    }
                    int next = x + LevelBlueprint.DX[dir] + (z + LevelBlueprint.DZ[dir]) * L.W;
                    float g = cellCost[at] + 1f + extra;
                    if (cellStamp[next] == cellRun && cellCost[next] <= g)
                    {
                        continue;
                    }
                    cellStamp[next] = cellRun;
                    cellCost[next] = g;
                    cellFrom[next] = at;
                    cellHeap.Push(next, g + Mathf.Abs(next % L.W - goal.x) + Mathf.Abs(next / L.W - goal.y));
                }
            }
            return false;
        }

        public bool CellLink(int x, int z, int dir, NavUse use, out float extra)
        {
            extra = 0f;
            int nx = x + LevelBlueprint.DX[dir];
            int nz = z + LevelBlueprint.DZ[dir];
            if (!L.Open(nx, nz))
            {
                return false;
            }
            EdgeKind kind = L.Kind(x, z, dir);
            switch (kind)
            {
                case EdgeKind.Wall:
                case EdgeKind.Half:
                case EdgeKind.Window:
                case EdgeKind.Fence: return false;
                case EdgeKind.Duct:
                    if ((use & NavUse.Crawl) == 0)
                    {
                        return false;
                    }
                    break;
            }
            byte state = EdgeState(x, z, dir);
            if (state == 2 || (state == 1 && (use & NavUse.OpenDoors) == 0))
            {
                return false;
            }
            extra = state == 1 ? 0.8f : 0f;
            return Reaches(L.SideFloor(x, z, dir), L.SideFloor(nx, nz, LevelBlueprint.Opposite(dir)), use);
        }

        void Smooth(List<Vector3> path, NavUse use)
        {
            if (path.Count < 3)
            {
                return;
            }
            var result = new List<Vector3> { path[0] };
            int anchor = 0;
            while (anchor < path.Count - 1)
            {
                int far = anchor + 1;
                int limit = Mathf.Min(path.Count - 1, anchor + 24);
                for (int i = limit; i > anchor + 1; i--)
                {
                    if (Straight(path[anchor], path[i], use))
                    {
                        far = i;
                        break;
                    }
                }
                result.Add(path[far]);
                anchor = far;
            }
            path.Clear();
            path.AddRange(result);
        }

        /// <summary>Can a body walk straight from a to b without touching anything?</summary>
        public bool Straight(Vector3 a, Vector3 b, NavUse use = NavUse.Walk)
        {
            float length = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 0.2f));
            int previous = NodeAt(a);
            for (int i = 1; i <= steps; i++)
            {
                int node = NodeAt(Vector3.Lerp(a, b, i / (float)steps));
                if (node == previous)
                {
                    continue;
                }
                int dx = node % width - previous % width;
                int dz = node / width - previous / width;
                if (Mathf.Abs(dx) > 1 || Mathf.Abs(dz) > 1 || !Link(previous % width, previous / width, dx, dz, use, out float extra)
                    || extra > 0.01f)
                {
                    return false;
                }
                previous = node;
            }
            return true;
        }

        // ------------------------------------------------------------------ sound

        readonly Dictionary<int, float> heard = new Dictionary<int, float>();

        /// <summary>Length of the way sound takes through openings, in metres. Closed doors and walls cost extra.</summary>
        public float SoundDistance(Vector3 source, Vector3 ear, float limit)
        {
            Vector2Int a = L.CellOf(source);
            Vector2Int b = L.CellOf(ear);
            float direct = Vector3.Distance(source, ear);
            if (direct > limit)
            {
                return float.MaxValue;
            }
            if (Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) <= 1)
            {
                return direct;
            }
            int goal = b.x + b.y * L.W;
            cellRun++;
            cellHeap.Clear();
            int start = a.x + a.y * L.W;
            cellStamp[start] = cellRun;
            cellCost[start] = 0f;
            cellHeap.Push(start, 0f);
            while (cellHeap.Count > 0)
            {
                int at = cellHeap.Pop();
                float so = cellCost[at];
                if (at == goal)
                {
                    return Mathf.Max(direct, so * 0.88f);
                }
                if (so > limit)
                {
                    break;
                }
                int x = at % L.W;
                int z = at / L.W;
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = x + LevelBlueprint.DX[dir];
                    int nz = z + LevelBlueprint.DZ[dir];
                    if (!L.Open(nx, nz))
                    {
                        continue;
                    }
                    EdgeKind kind = L.Kind(x, z, dir);
                    float step = L.cs;
                    if (kind == EdgeKind.Wall)
                    {
                        step += 13f;
                    }
                    else if (kind == EdgeKind.Window)
                    {
                        step += 5f;
                    }
                    else if (EdgeState(x, z, dir) != 0)
                    {
                        step += 6f;
                    }
                    int next = nx + nz * L.W;
                    float g = so + step;
                    if (cellStamp[next] == cellRun && cellCost[next] <= g)
                    {
                        continue;
                    }
                    cellStamp[next] = cellRun;
                    cellCost[next] = g;
                    cellHeap.Push(next, g);
                }
            }
            return float.MaxValue;
        }

        /// <summary>Free spot at roughly the wanted walking distance. Used for patrols and spawns.</summary>
        public bool RandomPoint(System.Random random, Vector3 around, float near, float far, out Vector3 point, NavUse use = NavUse.Walk,
            Func<int, int, bool> test = null)
        {
            for (int i = 0; i < 40; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float radius = Mathf.Lerp(near, far, Mathf.Sqrt((float)random.NextDouble()));
                Vector3 p = around + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Vector2Int cell = new Vector2Int(Mathf.FloorToInt(p.x / L.cs), Mathf.FloorToInt(p.z / L.cs));
                if (!L.Open(cell.x, cell.y) || (test != null && !test(cell.x, cell.y)))
                {
                    continue;
                }
                if (Snap(p, out point, use, 3))
                {
                    return true;
                }
            }
            point = around;
            return false;
        }

        sealed class Heap
        {
            int[] items = new int[1024];
            float[] keys = new float[1024];
            public int Count { get; private set; }

            public void Clear() => Count = 0;

            public void Push(int item, float key)
            {
                if (Count == items.Length)
                {
                    Array.Resize(ref items, Count * 2);
                    Array.Resize(ref keys, Count * 2);
                }
                int i = Count++;
                while (i > 0)
                {
                    int up = (i - 1) >> 1;
                    if (keys[up] <= key)
                    {
                        break;
                    }
                    items[i] = items[up];
                    keys[i] = keys[up];
                    i = up;
                }
                items[i] = item;
                keys[i] = key;
            }

            public int Pop()
            {
                int result = items[0];
                Count--;
                int item = items[Count];
                float key = keys[Count];
                int i = 0;
                while (true)
                {
                    int down = i * 2 + 1;
                    if (down >= Count)
                    {
                        break;
                    }
                    if (down + 1 < Count && keys[down + 1] < keys[down])
                    {
                        down++;
                    }
                    if (keys[down] >= key)
                    {
                        break;
                    }
                    items[i] = items[down];
                    keys[i] = keys[down];
                    i = down;
                }
                items[i] = item;
                keys[i] = key;
                return result;
            }
        }
    }
}
