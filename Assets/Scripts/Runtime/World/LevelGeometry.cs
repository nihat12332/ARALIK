using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    [StructLayout(LayoutKind.Sequential)]
    public struct LevelVertex
    {
        public Vector3 pos;
        public uint normal;
        public uint color;
        public uint uv;         // lightmap uv, panel uv or stain atlas uv
        public uint zones;

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4),
        };
    }

    public sealed class ChunkData
    {
        public int x, z;
        public readonly List<LevelVertex> vertices = new List<LevelVertex>(1024);
        public readonly SortedDictionary<int, List<int>> triangles = new SortedDictionary<int, List<int>>();
        public readonly List<Vector3> colliderVertices = new List<Vector3>(512);
        public readonly List<int> colliderTriangles = new List<int>(1024);
        public Bounds bounds;
        public bool any;
    }

    /// <summary>Turns a blueprint into chunk meshes, simplified colliders and lightmap charts. Runs off the main thread.</summary>
    public sealed class LevelGeometry
    {
        public const int ChunkCells = 4;
        public const int VolumeLit = 64;
        public const int Glow = 128;
        public const int Stain = 129;
        public const int Glass = 130;

        public readonly List<ChunkData> chunks = new List<ChunkData>();
        public readonly List<BakeChart> charts = new List<BakeChart>();
        public int[] chartOf;
        public int atlasWidth = 2048;
        public int atlasHeight;
        public int chunksX, chunksZ;
        public uint[] zonesOfCell;

        readonly LevelBlueprint L;
        readonly float cs;
        readonly float t2;
        ChunkData chunk;
        int cellX, cellZ, cell;
        uint zones;

        public LevelGeometry(LevelBlueprint level)
        {
            L = level;
            cs = level.cs;
            t2 = level.wall * 0.5f;
            chunksX = Mathf.CeilToInt(level.W / (float)ChunkCells);
            chunksZ = Mathf.CeilToInt(level.H / (float)ChunkCells);
        }

        // ------------------------------------------------------------------ charts

        public void BuildCharts(float density)
        {
            chartOf = new int[L.W * L.H * 6];
            for (int i = 0; i < chartOf.Length; i++)
            {
                chartOf[i] = -1;
            }
            byte n = (byte)Mathf.Clamp(Mathf.RoundToInt(cs * density) + 1, 4, 48);
            for (int z = 0; z < L.H; z++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    if (!L.Open(x, z))
                    {
                        continue;
                    }
                    Cell c = L.C(x, z);
                    int index = x + z * L.W;
                    float4 limit = float4.zero;
                    limit.x = L.Slab(x, z, 2) ? t2 + 0.01f : 0.004f;
                    limit.y = cs - (L.Slab(x, z, 0) ? t2 + 0.01f : 0.004f);
                    limit.z = L.Slab(x, z, 3) ? t2 + 0.01f : 0.004f;
                    limit.w = cs - (L.Slab(x, z, 1) ? t2 + 0.01f : 0.004f);
                    AddChart(index, 0, n, n, 0f, 0f, 0f, limit, SurfaceTable.Of(c.floorSurf).albedo);
                    if (!c.Has(CellFlags.Outdoor))
                    {
                        AddChart(index, 1, n, n, 0f, 0f, 0f, limit, SurfaceTable.Of(c.ceilSurf).albedo);
                    }
                    for (int dir = 0; dir < 4; dir++)
                    {
                        if (!SideSpan(x, z, dir, out float y0, out float y1, out float inset))
                        {
                            continue;
                        }
                        byte m = (byte)Mathf.Clamp(Mathf.RoundToInt((y1 - y0) * density) + 1, 4, 48);
                        bool alongZ = (dir & 1) == 0;
                        var wallLimit = new float4(alongZ ? limit.z : limit.x, alongZ ? limit.w : limit.y, 0f, 0f);
                        AddChart(index, 2 + dir, n, m, y0, y1, inset, wallLimit, SurfaceTable.Of(c.wallSurf).albedo);
                    }
                }
            }
            Pack();
        }

        void AddChart(int index, int side, byte n, byte m, float y0, float y1, float inset, float4 limit, float albedo)
        {
            chartOf[index * 6 + side] = charts.Count;
            charts.Add(new BakeChart
            {
                cell = index,
                side = (byte)side,
                n = n,
                m = m,
                y0 = y0,
                y1 = y1,
                inset = inset,
                limit = limit,
                albedo = albedo,
            });
        }

        void Pack()
        {
            var order = new int[charts.Count];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }
            Array.Sort(order, (a, b) => charts[b].m != charts[a].m ? charts[b].m.CompareTo(charts[a].m) : a.CompareTo(b));
            int x = 0;
            int y = 0;
            int row = 0;
            foreach (int index in order)
            {
                BakeChart chart = charts[index];
                if (x + chart.n > atlasWidth)
                {
                    x = 0;
                    y += row;
                    row = 0;
                }
                chart.px = (ushort)x;
                chart.py = (ushort)y;
                charts[index] = chart;
                x += chart.n;
                row = Mathf.Max(row, chart.m);
            }
            atlasHeight = Mathf.Max(4, (y + row + 3) & ~3);
        }

        /// <summary>Vertical extent of everything visible on one side of a cell.</summary>
        bool SideSpan(int x, int z, int dir, out float y0, out float y1, out float inset)
        {
            Cell c = L.C(x, z);
            int nx = x + LevelBlueprint.DX[dir];
            int nz = z + LevelBlueprint.DZ[dir];
            bool slab = L.Slab(x, z, dir);
            y0 = Mathf.Min(c.floor, c.floor + (c.ramp != 0 ? c.rise : 0f));
            y1 = TopOf(x, z, dir);
            inset = slab ? t2 : 0f;
            if (slab)
            {
                return true;
            }
            if (!L.Open(nx, nz))
            {
                return false;
            }
            float floor = L.SideFloor(x, z, dir);
            float otherFloor = L.SideFloor(nx, nz, LevelBlueprint.Opposite(dir));
            Cell other = L.C(nx, nz);
            bool riser = otherFloor > floor + 0.01f;
            bool drop = !other.Has(CellFlags.Outdoor) && other.ceil < y1 - 0.01f;
            return riser || drop;
        }

        float TopOf(int x, int z, int dir)
        {
            Cell c = L.C(x, z);
            if (!c.Has(CellFlags.Outdoor))
            {
                return c.ceil;
            }
            int nx = x + LevelBlueprint.DX[dir];
            int nz = z + LevelBlueprint.DZ[dir];
            if (L.Open(nx, nz) && !L.C(nx, nz).Has(CellFlags.Outdoor))
            {
                return L.C(nx, nz).ceil + 0.3f;
            }
            return c.floor + 2.4f;
        }

        // ------------------------------------------------------------------ meshes

        public void BuildMeshes()
        {
            for (int cz = 0; cz < chunksZ; cz++)
            {
                for (int cx = 0; cx < chunksX; cx++)
                {
                    chunk = new ChunkData { x = cx, z = cz };
                    chunks.Add(chunk);
                    for (int z = cz * ChunkCells; z < Mathf.Min(L.H, (cz + 1) * ChunkCells); z++)
                    {
                        for (int x = cx * ChunkCells; x < Mathf.Min(L.W, (cx + 1) * ChunkCells); x++)
                        {
                            if (L.Open(x, z))
                            {
                                BuildCell(x, z);
                            }
                        }
                    }
                }
            }
            foreach (ColumnDef column in L.columns)
            {
                Select(column.pos);
                BuildColumn(column);
            }
            foreach (PipeDef pipe in L.pipes)
            {
                BuildPipe(pipe);
            }
            foreach (LampDef lamp in L.lamps)
            {
                if (lamp.kind == LampKind.Panel && lamp.fixture)
                {
                    Select(lamp.pos);
                    BuildPanel(lamp);
                }
            }
            foreach (SignDef sign in L.signs)
            {
                if (sign.image != null && sign.image.StartsWith("stain:"))
                {
                    Select(sign.pos);
                    BuildStain(sign);
                }
            }
        }

        void Select(Vector3 position)
        {
            Vector2Int at = L.CellOf(position);
            cellX = at.x;
            cellZ = at.y;
            cell = at.x + at.y * L.W;
            zones = zonesOfCell[cell];
            chunk = chunks[at.x / ChunkCells + at.y / ChunkCells * chunksX];
        }

        void BuildCell(int x, int z)
        {
            cellX = x;
            cellZ = z;
            cell = x + z * L.W;
            zones = zonesOfCell[cell];
            Cell c = L.C(x, z);
            float x0 = x * cs;
            float x1 = x0 + cs;
            float z0 = z * cs;
            float z1 = z0 + cs;
            if (c.floorSurf != Surf.None)
            {
                BuildFloor(x, z, c, x0, x1, z0, z1);
            }
            if (!c.Has(CellFlags.Outdoor) && c.ceilSurf != Surf.None)
            {
                Quad(new Vector3(x0, c.ceil, z0), new Vector3(x1, c.ceil, z0), new Vector3(x1, c.ceil, z1),
                    new Vector3(x0, c.ceil, z1), Vector3.down, c.ceilSurf, 1, true);
            }
            for (int dir = 0; dir < 4; dir++)
            {
                BuildSide(x, z, dir);
            }
        }

        void BuildFloor(int x, int z, Cell c, float x0, float x1, float z0, float z1)
        {
            float h00 = L.FloorAt(x, z, x0, z0);
            float h10 = L.FloorAt(x, z, x1, z0);
            float h11 = L.FloorAt(x, z, x1, z1);
            float h01 = L.FloorAt(x, z, x0, z1);
            var a = new Vector3(x0, h00, z0);
            var b = new Vector3(x1, h10, z0);
            var d = new Vector3(x1, h11, z1);
            var e = new Vector3(x0, h01, z1);
            bool stairs = c.ramp != 0 && Mathf.Abs(c.rise) / cs > 0.22f;
            Vector3 normal = Vector3.Cross(e - a, b - a).normalized;
            if (!stairs)
            {
                Quad(a, b, d, e, normal, c.floorSurf, 0, true);
                return;
            }
            Collide(a, b, d, e, normal);
            int count = Mathf.Max(2, Mathf.RoundToInt(Mathf.Abs(c.rise) / 0.17f));
            int up = c.ramp - 1;
            Vector3 along = LevelBlueprint.DirVector(up);
            Vector3 side = new Vector3(along.z, 0f, -along.x);
            Vector3 origin = new Vector3(x0 + cs * 0.5f, 0f, z0 + cs * 0.5f) - along * (cs * 0.5f);
            for (int i = 0; i < count; i++)
            {
                float s0 = cs * i / count;
                float s1 = cs * (i + 1) / count;
                float h0 = c.floor + c.rise * i / count;
                float h1 = c.floor + c.rise * (i + 1) / count;
                float tread = c.rise > 0 ? h1 : h0;
                Vector3 p0 = origin + along * s0;
                Vector3 p1 = origin + along * s1;
                Vector3 half = side * (cs * 0.5f);
                Quad(At(p0 - half, tread), At(p0 + half, tread), At(p1 + half, tread), At(p1 - half, tread),
                    Vector3.up, c.floorSurf, 0, false);
                Vector3 edge = c.rise > 0 ? p0 : p1;
                Quad(At(edge - half, h0), At(edge + half, h0), At(edge + half, h1), At(edge - half, h1),
                    c.rise > 0 ? -along : along, c.floorSurf, 0, false);
            }
        }

        static Vector3 At(Vector3 p, float y) => new Vector3(p.x, y, p.z);

        static int AlongDir(int dir, int end) => (dir & 1) == 0 ? (end > 0 ? 1 : 3) : (end > 0 ? 0 : 2);

        float Extend(int x, int z, int dir, int end, out bool cap)
        {
            cap = false;
            int along = AlongDir(dir, end);
            if (L.Slab(x, z, along))
            {
                return -t2;
            }
            int x2 = x + LevelBlueprint.DX[along];
            int z2 = z + LevelBlueprint.DZ[along];
            if (L.Slab(x2, z2, dir))
            {
                return 0f;
            }
            int nx = x + LevelBlueprint.DX[dir];
            int nz = z + LevelBlueprint.DZ[dir];
            cap = !L.Slab(nx, nz, along);
            return t2;
        }

        int side;               // chart side used by helpers
        Vector3 origin;         // cell corner at along = 0
        Vector3 alongAxis;
        Vector3 outward;
        float cellFloor;

        /// <summary>Point on the current side: a along the wall, y world height, depth measured from the cell border inwards.</summary>
        Vector3 P(float a, float y, float depth) => origin + alongAxis * a - outward * depth + Vector3.up * y;

        static int StepsOf(Cell c, float cs) => c.ramp != 0 && Mathf.Abs(c.rise) / cs > 0.22f ? Mathf.Max(2, Mathf.RoundToInt(Mathf.Abs(c.rise) / 0.17f)) : 0;

        /// <summary>Height of a floor as it is drawn, that is with steps.</summary>
        float DrawnFloor(int x, int z, Vector3 point)
        {
            Cell c = L.C(x, z);
            int steps = StepsOf(c, cs);
            float height = L.FloorAt(x, z, point.x, point.z);
            if (steps == 0)
            {
                return height;
            }
            float k = Mathf.Clamp01((height - c.floor) / c.rise);
            float index = Mathf.Min(steps - 1, Mathf.Floor(k * steps));
            return c.floor + c.rise * (c.rise > 0f ? index + 1f : index) / steps;
        }

        /// <summary>Side of a ramp or a flight of steps towards lower ground, and the bank above a ramp that is cut into higher ground.</summary>
        void SlopingSkirt(int x, int z, int nx, int nz, Surf surf)
        {
            int steps = Mathf.Max(StepsOf(L.C(x, z), cs), StepsOf(L.C(nx, nz), cs));
            bool stepped = steps > 0;
            int count = stepped ? steps : 1;
            for (int i = 0; i < count; i++)
            {
                float a0 = cs * i / count;
                float a1 = cs * (i + 1) / count;
                Vector3 m0 = P(stepped ? (a0 + a1) * 0.5f : a0 + 0.001f, 0f, 0f);
                Vector3 m1 = P(stepped ? (a0 + a1) * 0.5f : a1 - 0.001f, 0f, 0f);
                float b0 = DrawnFloor(x, z, m0);
                float b1 = DrawnFloor(x, z, m1);
                float t0 = Mathf.Max(b0, DrawnFloor(nx, nz, m0));
                float t1 = Mathf.Max(b1, DrawnFloor(nx, nz, m1));
                if (t0 < b0 + 0.005f && t1 < b1 + 0.005f)
                {
                    continue;
                }
                Quad(P(a0, b0, 0f), P(a1, b1, 0f), P(a1, t1, 0f), P(a0, t0, 0f), -outward, surf, side, true);
            }
        }

        void BuildSide(int x, int z, int dir)
        {
            Cell c = L.C(x, z);
            int nx = x + LevelBlueprint.DX[dir];
            int nz = z + LevelBlueprint.DZ[dir];
            EdgeKind kind = L.Kind(x, z, dir);
            bool neighbour = L.Open(nx, nz);
            outward = LevelBlueprint.DirVector(dir);
            alongAxis = (dir & 1) == 0 ? Vector3.forward : Vector3.right;
            origin = new Vector3(x * cs, 0f, z * cs);
            if (dir == 0)
            {
                origin.x += cs;
            }
            else if (dir == 1)
            {
                origin.z += cs;
            }
            side = 2 + dir;
            float floor = L.SideFloor(x, z, dir);
            float low = Mathf.Min(c.floor, c.floor + (c.ramp != 0 ? c.rise : 0f));
            cellFloor = floor;
            bool outdoor = c.Has(CellFlags.Outdoor);
            float top = TopOf(x, z, dir);
            Vector3 inward = -outward;

            if (kind == EdgeKind.Open || kind == EdgeKind.Shift || kind == EdgeKind.Fence)
            {
                if (!neighbour)
                {
                    return;
                }
                float otherFloor = L.SideFloor(nx, nz, LevelBlueprint.Opposite(dir));
                Cell other = L.C(nx, nz);
                bool sloping = (c.ramp != 0 && ((c.ramp - 1) & 1) != (dir & 1)) || (other.ramp != 0 && ((other.ramp - 1) & 1) != (dir & 1));
                if (sloping)
                {
                    SlopingSkirt(x, z, nx, nz, c.wallSurf);
                }
                else if (otherFloor > floor + 0.01f)
                {
                    WallPiece(0f, cs, floor, otherFloor, 0f, c.wallSurf, true);
                }
                if (!other.Has(CellFlags.Outdoor) && other.ceil < top - 0.01f)
                {
                    WallPiece(0f, cs, other.ceil, top, 0f, c.wallSurf, true);
                }
                if (kind == EdgeKind.Fence)
                {
                    // shelves and low fences can be thrown over
                    int style0 = L.E(x, z, dir).style;
                    float tall = style0 > 0 ? style0 * 0.1f : 3.2f;
                    Collide(P(0f, floor - 0.2f, 0.02f), P(cs, floor - 0.2f, 0.02f), P(cs, floor + tall, 0.02f),
                        P(0f, floor + tall, 0.02f), inward);
                }
                return;
            }

            float e0 = Extend(x, z, dir, -1, out bool cap0);
            float e1 = Extend(x, z, dir, 1, out bool cap1);
            float a0 = -e0;
            float a1 = cs + e1;
            LevelStyle style = L.style;
            if (kind == EdgeKind.Wall)
            {
                WallBands(a0, a1, low, top, floor, c, outdoor);
                Trims(a0, a1, floor, top, outdoor, c);
                if (outdoor && top < c.floor + 2.5f)
                {
                    Quad(P(a0, top, t2), P(a1, top, t2), P(a1, top, 0f), P(a0, top, 0f), Vector3.up, c.wallSurf, side, true);
                }
            }
            else
            {
                float base0 = neighbour ? Mathf.Max(floor, L.SideFloor(nx, nz, LevelBlueprint.Opposite(dir))) : floor;
                float ceil = neighbour ? Mathf.Min(outdoor ? 1000f : c.ceil,
                    L.C(nx, nz).Has(CellFlags.Outdoor) ? 1000f : L.C(nx, nz).ceil) : c.ceil;
                Opening o = L.OpeningOf(kind, L.E(x, z, dir).style, ceil - base0);
                float y0 = base0 + o.y0;
                float y1 = Mathf.Min(base0 + o.y1, top);
                if (o.u0 > a0 + 0.001f)
                {
                    WallBands(a0, o.u0, low, top, floor, c, outdoor);
                }
                if (o.u1 < a1 - 0.001f)
                {
                    WallBands(o.u1, a1, low, top, floor, c, outdoor);
                }
                float u0 = Mathf.Max(o.u0, a0);
                float u1 = Mathf.Min(o.u1, a1);
                if (y0 > low + 0.001f)
                {
                    WallBands(u0, u1, low, y0, floor, c, outdoor);
                }
                if (y1 < top - 0.001f)
                {
                    WallPiece(u0, u1, y1, top, t2, c.wallSurf, true);
                }
                Surf revealSurf = style.casing != Surf.None && kind != EdgeKind.Half ? style.casing : c.wallSurf;
                if (o.u0 > 0.01f)
                {
                    Quad(P(u0, y0, t2), P(u0, y0, 0f), P(u0, y1, 0f), P(u0, y1, t2), alongAxis, revealSurf, side, true);
                }
                if (o.u1 < cs - 0.01f)
                {
                    Quad(P(u1, y0, t2), P(u1, y0, 0f), P(u1, y1, 0f), P(u1, y1, t2), -alongAxis, revealSurf, side, true);
                }
                if (y1 < top - 0.001f)
                {
                    Quad(P(u0, y1, t2), P(u1, y1, t2), P(u1, y1, 0f), P(u0, y1, 0f), Vector3.down, revealSurf, side, true);
                }
                if (o.y0 > 0.001f)
                {
                    Quad(P(u0, y0, t2), P(u1, y0, t2), P(u1, y0, 0f), P(u0, y0, 0f), Vector3.up,
                        kind == EdgeKind.Half && style.casing != Surf.None ? style.casing : revealSurf, side, true);
                }
                bool cased = style.casing != Surf.None && kind != EdgeKind.Half && kind != EdgeKind.Duct;
                float cw = cased ? style.casingWidth : 0f;
                if (cased)
                {
                    const float depth = 0.022f;
                    TrimBox(u0 - cw, u0, y0, y1 + cw, depth, style.casing);
                    TrimBox(u1, u1 + cw, y0, y1 + cw, depth, style.casing);
                    TrimBox(u0, u1, y1, y1 + cw, depth, style.casing);
                    if (o.y0 > 0.1f)
                    {
                        TrimBox(u0 - cw * 1.4f, u1 + cw * 1.4f, y0 - 0.05f, y0, 0.06f, style.casing);
                    }
                }
                if (o.y0 > 0.1f)
                {
                    Trims(a0, a1, floor, top, outdoor, c);
                }
                else
                {
                    if (u0 - cw > a0 + 0.02f)
                    {
                        Trims(a0, u0 - cw, floor, top, outdoor, c);
                    }
                    if (u1 + cw < a1 - 0.02f)
                    {
                        Trims(u1 + cw, a1, floor, top, outdoor, c);
                    }
                }
                if (kind == EdgeKind.Window)
                {
                    Quad(P(u0, y0, 0.01f), P(u1, y0, 0.01f), P(u1, y1, 0.01f), P(u0, y1, 0.01f), inward, Surf.None, side,
                        true, Glass);
                    float mid = (u0 + u1) * 0.5f;
                    TrimBoxAt(mid - 0.025f, mid + 0.025f, y0, y1, 0f, 0.03f, style.casing);
                    TrimBoxAt(u0, u0 + 0.045f, y0, y1, 0f, 0.03f, style.casing);
                    TrimBoxAt(u1 - 0.045f, u1, y0, y1, 0f, 0.03f, style.casing);
                    TrimBoxAt(u0, u1, y1 - 0.045f, y1, 0f, 0.03f, style.casing);
                    TrimBoxAt(u0, u1, y0, y0 + 0.045f, 0f, 0.03f, style.casing);
                }
                if (kind == EdgeKind.Half)
                {
                    top = y0;
                }
            }
            if (cap0 && e0 > 0f)
            {
                Quad(P(a0, low, t2), P(a0, low, 0f), P(a0, top, 0f), P(a0, top, t2), -alongAxis, c.wallSurf, side, true);
            }
            if (cap1 && e1 > 0f)
            {
                Quad(P(a1, low, t2), P(a1, low, 0f), P(a1, top, 0f), P(a1, top, t2), alongAxis, c.wallSurf, side, true);
            }
        }

        void WallBands(float a0, float a1, float y0, float y1, float floor, Cell c, bool outdoor)
        {
            LevelStyle style = L.style;
            float split = floor + style.wainscotHeight;
            if (style.wainscot != Surf.None && !outdoor && !c.Has(CellFlags.Secret) && y0 < split && y1 > split
                && c.wallSurf != Surf.Tile && c.wallSurf != Surf.TileDirty && c.wallSurf != Surf.ConcreteDirty)
            {
                WallPiece(a0, a1, y0, split, t2, style.wainscot, false);
                WallPiece(a0, a1, split, y1, t2, c.wallSurf, false);
                Collide(P(a0, y0, t2), P(a1, y0, t2), P(a1, y1, t2), P(a0, y1, t2), -outward);
                return;
            }
            WallPiece(a0, a1, y0, y1, t2, c.wallSurf, true);
        }

        void WallPiece(float a0, float a1, float y0, float y1, float depth, Surf surf, bool collide)
        {
            if (a1 - a0 < 0.0005f || y1 - y0 < 0.0005f)
            {
                return;
            }
            Quad(P(a0, y0, depth), P(a1, y0, depth), P(a1, y1, depth), P(a0, y1, depth), -outward, surf, side, collide);
        }

        void Trims(float a0, float a1, float floor, float top, bool outdoor, Cell c)
        {
            LevelStyle style = L.style;
            if (outdoor || c.ramp != 0)
            {
                return;
            }
            bool wet = c.wallSurf == Surf.Tile || c.wallSurf == Surf.TileDirty || c.wallSurf == Surf.ConcreteDirty;
            if (style.baseboard != Surf.None && !wet)
            {
                TrimBox(a0, a1, floor, floor + style.baseboardHeight, style.baseboardDepth, style.baseboard);
            }
            if (style.rail != Surf.None && !wet)
            {
                float y = floor + style.wainscotHeight;
                TrimBox(a0, a1, y - 0.03f, y + 0.03f, 0.03f, style.rail);
            }
            if (style.crown != Surf.None && !wet)
            {
                TrimBox(a0, a1, top - 0.09f, top, 0.05f, style.crown);
            }
        }

        void TrimBox(float a0, float a1, float y0, float y1, float depth, Surf surf) =>
            TrimBoxAt(a0, a1, y0, y1, t2, t2 + depth, surf);

        void TrimBoxAt(float a0, float a1, float y0, float y1, float d0, float d1, Surf surf)
        {
            if (surf == Surf.None || a1 - a0 < 0.001f)
            {
                return;
            }
            Quad(P(a0, y0, d1), P(a1, y0, d1), P(a1, y1, d1), P(a0, y1, d1), -outward, surf, side, false);
            Quad(P(a0, y1, d0), P(a1, y1, d0), P(a1, y1, d1), P(a0, y1, d1), Vector3.up, surf, side, false);
            Quad(P(a0, y0, d0), P(a0, y0, d1), P(a0, y1, d1), P(a0, y1, d0), -alongAxis, surf, side, false);
            Quad(P(a1, y0, d0), P(a1, y0, d1), P(a1, y1, d1), P(a1, y1, d0), alongAxis, surf, side, false);
            if (y0 > cellFloor + 0.3f)
            {
                Quad(P(a0, y0, d0), P(a1, y0, d0), P(a1, y0, d1), P(a0, y0, d1), Vector3.down, surf, side, false);
            }
        }

        // ------------------------------------------------------------------ extra geometry

        void BuildColumn(ColumnDef column)
        {
            int slot = VolumeLit + (int)column.surf;
            float y0 = column.pos.y;
            float y1 = y0 + column.size.y;
            if (column.round)
            {
                const int sides = 20;
                float radius = column.size.x * 0.5f;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    float b = (i + 1) * Mathf.PI * 2f / sides;
                    var na = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var nb = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                    SmoothQuad(At(column.pos + na * radius, y0), At(column.pos + nb * radius, y0),
                        At(column.pos + nb * radius, y1), At(column.pos + na * radius, y1), na, nb, nb, na, slot);
                }
                AddColliderBox(column.pos + Vector3.up * (column.size.y * 0.5f),
                    new Vector3(radius * 0.86f, column.size.y * 0.5f, radius * 0.86f));
                return;
            }
            Vector3 half = column.size * 0.5f;
            BoxFaces(new Vector3(column.pos.x, (y0 + y1) * 0.5f, column.pos.z), half, slot, false);
            AddColliderBox(new Vector3(column.pos.x, (y0 + y1) * 0.5f, column.pos.z), half);
            Vector3 middle = column.pos;
            if (y0 > L.FloorAt(column.pos) + 0.15f)
            {
                // beams and hanging boxes are seen from below
                RawQuad(At(middle + new Vector3(-half.x, 0f, -half.z), y0), At(middle + new Vector3(half.x, 0f, -half.z), y0),
                    At(middle + new Vector3(half.x, 0f, half.z), y0), At(middle + new Vector3(-half.x, 0f, half.z), y0), Vector3.down, slot);
            }
            if (y1 < L.C(cellX, cellZ).ceil - 0.05f)
            {
                RawQuad(At(middle + new Vector3(-half.x, 0f, -half.z), y1), At(middle + new Vector3(half.x, 0f, -half.z), y1),
                    At(middle + new Vector3(half.x, 0f, half.z), y1), At(middle + new Vector3(-half.x, 0f, half.z), y1), Vector3.up, slot);
            }
            if (column.baseSurf != Surf.None)
            {
                float height = L.style.baseboardHeight;
                BoxFaces(new Vector3(column.pos.x, y0 + height * 0.5f, column.pos.z),
                    new Vector3(half.x + 0.018f, height * 0.5f, half.z + 0.018f), VolumeLit + (int)column.baseSurf, true);
            }
        }

        void BoxFaces(Vector3 center, Vector3 half, int slot, bool lid)
        {
            for (int dir = 0; dir < 4; dir++)
            {
                Vector3 n = LevelBlueprint.DirVector(dir);
                var s = new Vector3(n.z, 0f, -n.x);
                float reach = (dir & 1) == 0 ? half.x : half.z;
                float width = (dir & 1) == 0 ? half.z : half.x;
                Vector3 m = center + n * reach;
                RawQuad(m - s * width - Vector3.up * half.y, m + s * width - Vector3.up * half.y,
                    m + s * width + Vector3.up * half.y, m - s * width + Vector3.up * half.y, n, slot);
            }
            if (lid)
            {
                Vector3 m = center + Vector3.up * half.y;
                RawQuad(m + new Vector3(-half.x, 0, -half.z), m + new Vector3(half.x, 0, -half.z),
                    m + new Vector3(half.x, 0, half.z), m + new Vector3(-half.x, 0, half.z), Vector3.up, slot);
            }
        }

        void AddColliderBox(Vector3 center, Vector3 half)
        {
            for (int dir = 0; dir < 4; dir++)
            {
                Vector3 n = LevelBlueprint.DirVector(dir);
                var s = new Vector3(n.z, 0f, -n.x);
                float reach = (dir & 1) == 0 ? half.x : half.z;
                float width = (dir & 1) == 0 ? half.z : half.x;
                Vector3 m = center + n * reach;
                Collide(m - s * width - Vector3.up * half.y, m + s * width - Vector3.up * half.y,
                    m + s * width + Vector3.up * half.y, m - s * width + Vector3.up * half.y, n);
            }
        }

        void BuildPipe(PipeDef pipe)
        {
            const int sides = 10;
            int slot = VolumeLit + (int)pipe.surf;
            for (int i = 0; i + 1 < pipe.points.Count; i++)
            {
                Vector3 a = pipe.points[i];
                Vector3 b = pipe.points[i + 1];
                Vector3 d = (b - a).normalized;
                float length = Vector3.Distance(a, b);
                float trim = pipe.radius * 1.6f;
                bool bendStart = i > 0;
                bool bendEnd = i + 2 < pipe.points.Count;
                Vector3 p0 = bendStart ? a + d * trim : a;
                Vector3 p1 = bendEnd ? b - d * trim : b;
                int steps = Mathf.Max(1, Mathf.CeilToInt(length / 6f));
                for (int s = 0; s < steps; s++)
                {
                    Vector3 q0 = Vector3.Lerp(p0, p1, s / (float)steps);
                    Vector3 q1 = Vector3.Lerp(p0, p1, (s + 1) / (float)steps);
                    Select((q0 + q1) * 0.5f);
                    TubeSegment(q0, q1, d, d, pipe.radius, sides, slot, pipe.tint);
                }
                for (float at = 1.1f; at < length - 0.5f; at += 2.6f)
                {
                    Vector3 q = a + d * at;
                    Select(q);
                    TubeSegment(q - d * 0.035f, q + d * 0.035f, d, d, pipe.radius * 1.32f, sides, slot, pipe.tint);
                    Ring(q - d * 0.035f, -d, pipe.radius, pipe.radius * 1.32f, sides, slot, pipe.tint);
                    Ring(q + d * 0.035f, d, pipe.radius, pipe.radius * 1.32f, sides, slot, pipe.tint);
                }
                if (bendEnd)
                {
                    Vector3 next = (pipe.points[i + 2] - b).normalized;
                    Vector3 from = p1;
                    Vector3 dirFrom = d;
                    Vector3 end = b + next * trim;
                    const int arc = 4;
                    for (int s = 1; s <= arc; s++)
                    {
                        float k = s / (float)arc;
                        Vector3 q = Vector3.Lerp(Vector3.Lerp(p1, b, k), Vector3.Lerp(b, end, k), k);
                        Vector3 tangent = Vector3.Slerp(d, next, k).normalized;
                        Select(q);
                        TubeSegment(from, q, dirFrom, tangent, pipe.radius, sides, slot, pipe.tint);
                        from = q;
                        dirFrom = tangent;
                    }
                }
                if (pipe.collide)
                {
                    Select((a + b) * 0.5f);
                    Vector3 half = new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z)) * (length * 0.5f)
                        + Vector3.one * (pipe.radius * 0.8f);
                    AddColliderBox((a + b) * 0.5f, half);
                }
            }
        }

        static void Frame(Vector3 d, out Vector3 u, out Vector3 v)
        {
            Vector3 up = Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up;
            u = Vector3.Cross(up, d).normalized;
            v = Vector3.Cross(d, u);
        }

        void TubeSegment(Vector3 a, Vector3 b, Vector3 da, Vector3 db, float radius, int sides, int slot, Color tint)
        {
            Frame(da, out Vector3 ua, out Vector3 va);
            Frame(db, out Vector3 ub, out Vector3 vb);
            for (int i = 0; i < sides; i++)
            {
                float t0 = i * Mathf.PI * 2f / sides;
                float t1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 a0 = ua * Mathf.Cos(t0) + va * Mathf.Sin(t0);
                Vector3 a1 = ua * Mathf.Cos(t1) + va * Mathf.Sin(t1);
                Vector3 b0 = ub * Mathf.Cos(t0) + vb * Mathf.Sin(t0);
                Vector3 b1 = ub * Mathf.Cos(t1) + vb * Mathf.Sin(t1);
                SmoothQuad(a + a0 * radius, a + a1 * radius, b + b1 * radius, b + b0 * radius, a0, a1, b1, b0, slot, tint);
            }
        }

        void Ring(Vector3 center, Vector3 normal, float inner, float outer, int sides, int slot, Color tint)
        {
            Frame(normal, out Vector3 u, out Vector3 v);
            for (int i = 0; i < sides; i++)
            {
                float t0 = i * Mathf.PI * 2f / sides;
                float t1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 a = u * Mathf.Cos(t0) + v * Mathf.Sin(t0);
                Vector3 b = u * Mathf.Cos(t1) + v * Mathf.Sin(t1);
                SmoothQuad(center + a * inner, center + a * outer, center + b * outer, center + b * inner,
                    normal, normal, normal, normal, slot, tint);
            }
        }

        void BuildPanel(LampDef lamp)
        {
            Quaternion rotation = Quaternion.Euler(0f, lamp.yaw, 0f);
            Vector3 u = rotation * new Vector3(lamp.size.x * 0.5f, 0f, 0f);
            Vector3 v = rotation * new Vector3(0f, 0f, lamp.size.y * 0.5f);
            Vector3 c = lamp.pos;
            List<int> tris = Slot(Glow);
            int start = chunk.vertices.Count;
            uint normal = PackNormal(Vector3.down);
            uint zoneData = lamp.zone;
            uint color = PackColor(Color.white);
            void Add(Vector3 p, float s, float t) => chunk.vertices.Add(new LevelVertex
            {
                pos = p, normal = normal, color = color, uv = PackUv(s, t), zones = zoneData,
            });
            Add(c - u - v, 0f, 0f);
            Add(c + u - v, 1f, 0f);
            Add(c + u + v, 1f, 1f);
            Add(c - u + v, 0f, 1f);
            Indices(tris, start, c - u - v, c + u - v, c + u + v, Vector3.down);
            // metal rim
            const float rim = 0.035f;
            const float drop = 0.012f;
            Vector3 un = u.normalized;
            Vector3 vn = v.normalized;
            int slot = VolumeLit + (int)Surf.Plaster;
            Vector3 low = Vector3.down * drop;
            RawQuad(c - u - v + low, c + u - v + low, c + u - v - vn * rim + low, c - u - v - vn * rim + low, Vector3.down, slot);
            RawQuad(c - u + v + low, c + u + v + low, c + u + v + vn * rim + low, c - u + v + vn * rim + low, Vector3.down, slot);
            RawQuad(c - u - v - vn * rim + low, c - u + v + vn * rim + low, c - u - un * rim + v + vn * rim + low,
                c - u - un * rim - v - vn * rim + low, Vector3.down, slot);
            RawQuad(c + u - v - vn * rim + low, c + u + v + vn * rim + low, c + u + un * rim + v + vn * rim + low,
                c + u + un * rim - v - vn * rim + low, Vector3.down, slot);
        }

        void BuildStain(SignDef sign)
        {
            int index = int.Parse(sign.image.Substring(6));
            Vector3 n = sign.normal;
            Vector3 up = Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up;
            Vector3 u = Vector3.Cross(n, up).normalized;
            Vector3 v = Vector3.Cross(u, n);
            Quaternion roll = Quaternion.AngleAxis(sign.roll, n);
            u = roll * u * (sign.size.x * 0.5f);
            v = roll * v * (sign.size.y * 0.5f);
            Vector3 c = sign.pos + n * 0.006f;
            int start = chunk.vertices.Count;
            float s0 = (index % 4) * 0.25f;
            float t0 = 0.75f - (index / 4) * 0.25f;
            uint normal = PackNormal(n);
            uint color = PackColor(sign.tint);
            void Add(Vector3 p, float s, float t) => chunk.vertices.Add(new LevelVertex
            {
                pos = p, normal = normal, color = color, uv = PackUv(s, t), zones = zones,
            });
            Add(c - u - v, s0 + 0.004f, t0 + 0.004f);
            Add(c + u - v, s0 + 0.246f, t0 + 0.004f);
            Add(c + u + v, s0 + 0.246f, t0 + 0.246f);
            Add(c - u + v, s0 + 0.004f, t0 + 0.246f);
            Indices(Slot(Stain), start, c - u - v, c + u - v, c + u + v, n);
        }

        // ------------------------------------------------------------------ primitives

        List<int> Slot(int key)
        {
            if (!chunk.triangles.TryGetValue(key, out List<int> list))
            {
                list = new List<int>(256);
                chunk.triangles[key] = list;
            }
            return list;
        }

        static void Indices(List<int> tris, int start, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f;
            if (flip)
            {
                tris.Add(start);
                tris.Add(start + 2);
                tris.Add(start + 1);
                tris.Add(start);
                tris.Add(start + 3);
                tris.Add(start + 2);
            }
            else
            {
                tris.Add(start);
                tris.Add(start + 1);
                tris.Add(start + 2);
                tris.Add(start);
                tris.Add(start + 2);
                tris.Add(start + 3);
            }
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Surf surf, int chartSide, bool collide, int slot = -1)
        {
            if (slot < 0)
            {
                slot = (int)surf;
            }
            int start = chunk.vertices.Count;
            uint n = PackNormal(normal);
            AddLit(a, n, chartSide);
            AddLit(b, n, chartSide);
            AddLit(c, n, chartSide);
            AddLit(d, n, chartSide);
            Indices(Slot(slot), start, a, b, c, normal);
            if (collide)
            {
                Collide(a, b, c, d, normal);
            }
        }

        void AddLit(Vector3 p, uint normal, int chartSide)
        {
            uint uv = uint.MaxValue;
            uint color = 0xFFFFFFFF;
            int index = chartOf[cell * 6 + chartSide];
            if (index >= 0)
            {
                BakeChart chart = charts[index];
                float lx = Mathf.Clamp01(p.x / cs - cellX);
                float lz = Mathf.Clamp01(p.z / cs - cellZ);
                float u;
                float v;
                if (chartSide <= 1)
                {
                    u = lx;
                    v = lz;
                }
                else
                {
                    u = (chartSide & 1) == 0 ? lz : lx;
                    v = Mathf.Clamp01((p.y - chart.y0) / Mathf.Max(0.01f, chart.y1 - chart.y0));
                    // height above the floor and distance to the ceiling, both in units of 4 m, drive the dirt bands
                    color = PackColor(new Color(Mathf.Clamp01((p.y - chart.y0) * 0.25f),
                        Mathf.Clamp01((chart.y1 - p.y) * 0.25f), 1f, 1f));
                }
                uv = PackUv((chart.px + 0.5f + u * (chart.n - 1)) / atlasWidth,
                    (chart.py + 0.5f + v * (chart.m - 1)) / atlasHeight);
            }
            Track(p);
            chunk.vertices.Add(new LevelVertex { pos = p, normal = normal, color = color, uv = uv, zones = zones });
        }

        void RawQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, int slot) =>
            SmoothQuad(a, b, c, d, normal, normal, normal, normal, slot);

        void SmoothQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
            int slot) => SmoothQuad(a, b, c, d, na, nb, nc, nd, slot, Color.white);

        void SmoothQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
            int slot, Color tint)
        {
            int start = chunk.vertices.Count;
            uint color = PackColor(tint);
            void Add(Vector3 p, Vector3 n)
            {
                Track(p);
                chunk.vertices.Add(new LevelVertex
                {
                    pos = p, normal = PackNormal(n), color = color, uv = uint.MaxValue, zones = zones,
                });
            }
            Add(a, na);
            Add(b, nb);
            Add(c, nc);
            Add(d, nd);
            Indices(Slot(slot), start, a, b, c, na + nb + nc);
        }

        void Track(Vector3 p)
        {
            if (!chunk.any)
            {
                chunk.bounds = new Bounds(p, Vector3.zero);
                chunk.any = true;
            }
            else
            {
                chunk.bounds.Encapsulate(p);
            }
        }

        void Collide(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            int start = chunk.colliderVertices.Count;
            chunk.colliderVertices.Add(a);
            chunk.colliderVertices.Add(b);
            chunk.colliderVertices.Add(c);
            chunk.colliderVertices.Add(d);
            Indices(chunk.colliderTriangles, start, a, b, c, normal);
        }

        static uint PackNormal(Vector3 n)
        {
            uint X = (uint)(byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(n.x, -1f, 1f) * 127f);
            uint Y = (uint)(byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(n.y, -1f, 1f) * 127f);
            uint Z = (uint)(byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(n.z, -1f, 1f) * 127f);
            return X | (Y << 8) | (Z << 16);
        }

        static uint PackColor(Color c)
        {
            Color32 v = c;
            return (uint)(v.r | (v.g << 8) | (v.b << 16) | (v.a << 24));
        }

        static uint PackUv(float u, float v)
        {
            uint x = (uint)Mathf.RoundToInt(Mathf.Clamp01(u) * 65535f);
            uint y = (uint)Mathf.RoundToInt(Mathf.Clamp01(v) * 65535f);
            return x | (y << 16);
        }
    }
}
