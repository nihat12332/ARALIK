using UnityEngine;

namespace Aralik
{
    /// <summary>Run time occlusion culling: fans rays through the cell grid and remembers which cells can be seen.</summary>
    public sealed class GridOcclusion
    {
        readonly LevelBlueprint L;
        readonly int width, height;
        public readonly bool[] visible;
        readonly bool[] blockedV, blockedH;         // closed doors, shutters and shifted walls
        readonly float[] lowV, lowH;                // height of shelves and fences one can look over
        Vector3 lastEye = new Vector3(1e6f, 0f, 0f);
        float lastRange;
        bool dirty = true;
        const int Rays = 420;
        static readonly float[] sin = new float[Rays];
        static readonly float[] cos = new float[Rays];

        public int VisibleCells { get; private set; }

        static GridOcclusion()
        {
            for (int i = 0; i < Rays; i++)
            {
                float a = i * Mathf.PI * 2f / Rays + 0.0037f;
                sin[i] = Mathf.Sin(a);
                cos[i] = Mathf.Cos(a);
            }
        }

        public GridOcclusion(LevelBlueprint level)
        {
            L = level;
            width = level.W;
            height = level.H;
            visible = new bool[width * height];
            blockedV = new bool[(width + 1) * height];
            blockedH = new bool[width * (height + 1)];
            lowV = new float[(width + 1) * height];
            lowH = new float[width * (height + 1)];
            for (int i = 0; i < lowV.Length; i++)
            {
                lowV[i] = level.vEdges[i].kind == EdgeKind.Fence ? level.vEdges[i].style * 0.1f : 0f;
            }
            for (int i = 0; i < lowH.Length; i++)
            {
                lowH[i] = level.hEdges[i].kind == EdgeKind.Fence ? level.hEdges[i].style * 0.1f : 0f;
            }
        }

        public void SetBlocked(int x, int z, int dir, bool blocked)
        {
            switch (dir)
            {
                case 0: blockedV[x + 1 + z * (width + 1)] = blocked; break;
                case 1: blockedH[x + (z + 1) * width] = blocked; break;
                case 2: blockedV[x + z * (width + 1)] = blocked; break;
                default: blockedH[x + z * width] = blocked; break;
            }
            dirty = true;
        }

        /// <summary>Furniture on an edge that hides what is lower than itself. Does not affect rendering.</summary>
        public void SetLow(int x, int z, int dir, float tall)
        {
            switch (dir)
            {
                case 0: lowV[x + 1 + z * (width + 1)] = tall; break;
                case 1: lowH[x + (z + 1) * width] = tall; break;
                case 2: lowV[x + z * (width + 1)] = tall; break;
                default: lowH[x + z * width] = tall; break;
            }
        }

        float Low(int x, int z, int dir)
        {
            switch (dir)
            {
                case 0: return lowV[x + 1 + z * (width + 1)];
                case 1: return lowH[x + (z + 1) * width];
                case 2: return lowV[x + z * (width + 1)];
                default: return lowH[x + z * width];
            }
        }

        public bool Blocked(int x, int z, int dir)
        {
            switch (dir)
            {
                case 0: return blockedV[x + 1 + z * (width + 1)];
                case 1: return blockedH[x + (z + 1) * width];
                case 2: return blockedV[x + z * (width + 1)];
                default: return blockedH[x + z * width];
            }
        }

        /// <summary>Returns true when the visible set has been recomputed.</summary>
        public bool Update(Vector3 eye, float range)
        {
            if (!dirty && (eye - lastEye).sqrMagnitude < 0.06f && Mathf.Abs(range - lastRange) < 0.5f)
            {
                return false;
            }
            dirty = false;
            lastEye = eye;
            lastRange = range;
            System.Array.Clear(visible, 0, visible.Length);
            Vector2Int at = L.CellOf(eye);
            Mark(at.x, at.y);
            for (int dir = 0; dir < 4; dir++)
            {
                if (!L.Slab(at.x, at.y, dir))
                {
                    Mark(at.x + LevelBlueprint.DX[dir], at.y + LevelBlueprint.DZ[dir]);
                }
            }
            for (int i = 0; i < Rays; i++)
            {
                Cast(eye.x, eye.z, cos[i], sin[i], range, at.x, at.y);
            }
            int count = 0;
            foreach (bool v in visible)
            {
                if (v)
                {
                    count++;
                }
            }
            VisibleCells = count;
            return true;
        }

        void Mark(int x, int z)
        {
            if (x >= 0 && z >= 0 && x < width && z < height)
            {
                visible[x + z * width] = true;
            }
        }

        void Cast(float ox, float oz, float dx, float dz, float range, int x, int z)
        {
            float cs = L.cs;
            int stepX = dx > 0f ? 1 : -1;
            int stepZ = dz > 0f ? 1 : -1;
            float invX = Mathf.Abs(dx) > 1e-5f ? 1f / Mathf.Abs(dx) : 1e9f;
            float invZ = Mathf.Abs(dz) > 1e-5f ? 1f / Mathf.Abs(dz) : 1e9f;
            float tx = (stepX > 0 ? (x + 1) * cs - ox : ox - x * cs) * invX;
            float tz = (stepZ > 0 ? (z + 1) * cs - oz : oz - z * cs) * invZ;
            for (int guard = 0; guard < 96; guard++)
            {
                bool alongX = tx < tz;
                float t = alongX ? tx : tz;
                if (t > range)
                {
                    return;
                }
                int dir = alongX ? (stepX > 0 ? 0 : 2) : (stepZ > 0 ? 1 : 3);
                if (!L.Open(x, z))
                {
                    return;
                }
                float u = alongX ? oz + dz * t - z * cs : ox + dx * t - x * cs;
                if (!Passes(x, z, dir, u))
                {
                    return;
                }
                if (alongX)
                {
                    x += stepX;
                    tx += cs * invX;
                }
                else
                {
                    z += stepZ;
                    tz += cs * invZ;
                }
                if (x < 0 || z < 0 || x >= width || z >= height)
                {
                    return;
                }
                visible[x + z * width] = true;
            }
        }

        bool Passes(int x, int z, int dir, float u)
        {
            EdgeKind kind = L.Kind(x, z, dir);
            switch (kind)
            {
                case EdgeKind.Wall: return false;
                case EdgeKind.Open:
                case EdgeKind.Half:
                case EdgeKind.Fence: return true;
                case EdgeKind.Shift: return !Blocked(x, z, dir);
            }
            if (Blocked(x, z, dir))
            {
                return false;
            }
            Opening o = L.OpeningOf(kind, L.E(x, z, dir).style, 3f);
            return u > o.u0 - 0.15f && u < o.u1 + 0.15f;
        }

        /// <summary>Straight line test between two points at head height. Used by creatures and by the sound system.</summary>
        public bool Clear(Vector3 a, Vector3 b)
        {
            Vector2Int at = L.CellOf(a);
            Vector2Int to = L.CellOf(b);
            int x = at.x;
            int z = at.y;
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            float length = Mathf.Sqrt(dx * dx + dz * dz);
            if (length < 0.001f)
            {
                return true;
            }
            dx /= length;
            dz /= length;
            float cs = L.cs;
            int stepX = dx > 0f ? 1 : -1;
            int stepZ = dz > 0f ? 1 : -1;
            float invX = Mathf.Abs(dx) > 1e-5f ? 1f / Mathf.Abs(dx) : 1e9f;
            float invZ = Mathf.Abs(dz) > 1e-5f ? 1f / Mathf.Abs(dz) : 1e9f;
            float tx = (stepX > 0 ? (x + 1) * cs - a.x : a.x - x * cs) * invX;
            float tz = (stepZ > 0 ? (z + 1) * cs - a.z : a.z - z * cs) * invZ;
            for (int guard = 0; guard < 160; guard++)
            {
                if (x == to.x && z == to.y)
                {
                    return true;
                }
                bool alongX = tx < tz;
                float t = alongX ? tx : tz;
                if (t > length)
                {
                    return true;
                }
                if (!L.Open(x, z))
                {
                    return false;
                }
                int dir = alongX ? (stepX > 0 ? 0 : 2) : (stepZ > 0 ? 1 : 3);
                float u = alongX ? a.z + dz * t - z * cs : a.x + dx * t - x * cs;
                float y = Mathf.Lerp(a.y, b.y, t / length);
                if (!PassesAt(x, z, dir, u, y))
                {
                    return false;
                }
                if (alongX)
                {
                    x += stepX;
                    tx += cs * invX;
                }
                else
                {
                    z += stepZ;
                    tz += cs * invZ;
                }
                if (x < 0 || z < 0 || x >= width || z >= height)
                {
                    return false;
                }
            }
            return false;
        }

        bool PassesAt(int x, int z, int dir, float u, float y)
        {
            EdgeKind kind = L.Kind(x, z, dir);
            if (kind == EdgeKind.Wall)
            {
                return false;
            }
            float low = Low(x, z, dir);
            if (low > 0f && y - L.C(x, z).floor < low)
            {
                return false;
            }
            if (kind == EdgeKind.Open || kind == EdgeKind.Fence)
            {
                return true;
            }
            if (Blocked(x, z, dir))
            {
                return false;
            }
            if (kind == EdgeKind.Shift)
            {
                return true;
            }
            float floor = L.C(x, z).floor;
            Opening o = L.OpeningOf(kind, L.E(x, z, dir).style, 3f);
            return u > o.u0 && u < o.u1 && y - floor > o.y0 && y - floor < o.y1;
        }
    }
}
