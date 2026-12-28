using Unity.Collections;
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Aralik
{
    public struct TraceCell
    {
        public float floor, ceil, rise;
        public byte ramp, solid, outdoor;
        public int boxStart, boxCount;
    }

    public struct TraceEdge
    {
        public byte kind;               // 0 open, 1 wall, 2 wall with an opening
        public float u0, u1, y0, y1;    // opening, y in world space
    }

    public struct TraceBox
    {
        public float3 center;
        public float3 half;
        public float2 rot;              // cos, sin of the yaw
        public float opacity;
    }

    public struct TraceHit
    {
        public const int Box = 6;
        public const int Sky = 7;

        public float t;
        public int cell;
        public int side;                // 0 floor, 1 ceiling, 2..5 wall direction, 6 box, 7 sky
        public float u;                 // metres inside the cell
        public float v;                 // floors: metres in z, walls: world height
    }

    /// <summary>Ray marcher over the cell grid. Walls live on cell borders, props are yaw rotated boxes.</summary>
    public struct TraceWorld
    {
        public int W, H;
        public float cs, inv;
        [ReadOnly] public NativeArray<TraceCell> cells;
        [ReadOnly] public NativeArray<TraceEdge> vEdges;
        [ReadOnly] public NativeArray<TraceEdge> hEdges;
        [ReadOnly] public NativeArray<int> boxList;
        [ReadOnly] public NativeArray<TraceBox> boxes;

        public float FloorAt(in TraceCell c, int x, int z, float px, float pz)
        {
            if (c.ramp == 0)
            {
                return c.floor;
            }
            float fx = saturate(px * inv - x);
            float fz = saturate(pz * inv - z);
            float k = c.ramp == 1 ? fx : c.ramp == 2 ? fz : c.ramp == 3 ? 1f - fx : 1f - fz;
            return c.floor + c.rise * k;
        }

        static bool HitBox(in TraceBox box, float3 o, float3 d, out float near, out float far)
        {
            float3 q = o - box.center;
            float3 lo = float3(q.x * box.rot.x - q.z * box.rot.y, q.y, q.x * box.rot.y + q.z * box.rot.x);
            float3 ld = float3(d.x * box.rot.x - d.z * box.rot.y, d.y, d.x * box.rot.y + d.z * box.rot.x);
            float3 id = 1f / select(ld, float3(1e-7f), abs(ld) < 1e-7f);
            float3 a = (-box.half - lo) * id;
            float3 b = (box.half - lo) * id;
            float3 mn = min(a, b);
            float3 mx = max(a, b);
            near = cmax(mn);
            far = cmin(mx);
            return far > max(near, 0f);
        }

        /// <summary>Transmittance between two points; props attenuate by their opacity.</summary>
        public float Visibility(float3 a, float3 b, bool useBoxes)
        {
            float3 d = b - a;
            float len = length(d);
            if (len < 1e-4f)
            {
                return 1f;
            }
            float trans = 1f;
            bool hit = March(a, d / len, len - 0.015f, useBoxes, false, ref trans, out _);
            return hit ? 0f : trans;
        }

        public bool Cast(float3 o, float3 d, float maxT, bool useBoxes, out TraceHit hit)
        {
            float trans = 1f;
            return March(o, d, maxT, useBoxes, true, ref trans, out hit);
        }

        bool March(float3 o, float3 d, float maxT, bool useBoxes, bool solidBoxes, ref float trans, out TraceHit hit)
        {
            hit = default;
            int x = clamp((int)floor(o.x * inv), 0, W - 1);
            int z = clamp((int)floor(o.z * inv), 0, H - 1);
            int sx = d.x >= 0f ? 1 : -1;
            int sz = d.z >= 0f ? 1 : -1;
            float ax = abs(d.x);
            float az = abs(d.z);
            float dtx = ax > 1e-6f ? cs / ax : 1e30f;
            float dtz = az > 1e-6f ? cs / az : 1e30f;
            float tx = ax > 1e-6f ? (d.x > 0f ? (x + 1) * cs - o.x : o.x - x * cs) / ax : 1e30f;
            float tz = az > 1e-6f ? (d.z > 0f ? (z + 1) * cs - o.z : o.z - z * cs) / az : 1e30f;
            float t = 0f;
            const float eps = 0.0005f;

            for (int guard = 0; guard < 256; guard++)
            {
                int ci = x + z * W;
                TraceCell c = cells[ci];
                if (c.solid != 0)
                {
                    hit.t = t;
                    hit.cell = ci;
                    hit.side = TraceHit.Box;
                    return true;
                }
                float te = min(min(tx, tz), maxT);
                float ys = o.y + d.y * t;
                float ye = o.y + d.y * te;
                float hitT = te;
                int side = -1;

                float fe = FloorAt(c, x, z, o.x + d.x * te, o.z + d.z * te);
                if (ye < fe - eps)
                {
                    float fs = FloorAt(c, x, z, o.x + d.x * t, o.z + d.z * t);
                    float above = ys - fs;
                    float below = fe - ye;
                    hitT = above <= 0f ? t : lerp(t, te, above / (above + below));
                    side = 0;
                }
                else if (ye > c.ceil + eps)
                {
                    hitT = ys >= c.ceil ? t : lerp(t, te, (c.ceil - ys) / (ye - ys));
                    side = c.outdoor != 0 ? TraceHit.Sky : 1;
                }

                if (useBoxes && c.boxCount > 0)
                {
                    float best = hitT;
                    bool boxHit = false;
                    for (int i = 0; i < c.boxCount; i++)
                    {
                        TraceBox box = boxes[boxList[c.boxStart + i]];
                        if (!HitBox(box, o, d, out float near, out float far))
                        {
                            continue;
                        }
                        float entry = max(near, 0f);
                        if (entry < t - eps || entry > hitT)
                        {
                            continue;
                        }
                        if (solidBoxes)
                        {
                            if (box.opacity >= 0.5f && entry < best)
                            {
                                best = entry;
                                boxHit = true;
                            }
                        }
                        else
                        {
                            trans *= 1f - box.opacity;
                            if (trans < 0.02f)
                            {
                                return true;
                            }
                        }
                    }
                    if (boxHit)
                    {
                        hit.t = best;
                        hit.cell = ci;
                        hit.side = TraceHit.Box;
                        return true;
                    }
                }

                if (side >= 0)
                {
                    hit.t = hitT;
                    hit.cell = ci;
                    hit.side = side;
                    hit.u = o.x + d.x * hitT - x * cs;
                    hit.v = o.z + d.z * hitT - z * cs;
                    return true;
                }
                if (te >= maxT)
                {
                    return false;
                }

                TraceEdge edge;
                float u;
                int dir;
                if (tx < tz)
                {
                    edge = vEdges[(d.x >= 0f ? x + 1 : x) + z * (W + 1)];
                    u = o.z + d.z * te - z * cs;
                    dir = d.x >= 0f ? 0 : 2;
                }
                else
                {
                    edge = hEdges[x + (d.z >= 0f ? z + 1 : z) * W];
                    u = o.x + d.x * te - x * cs;
                    dir = d.z >= 0f ? 1 : 3;
                }
                bool blocked = edge.kind == 1
                    || (edge.kind == 2 && (u < edge.u0 || u > edge.u1 || ye < edge.y0 || ye > edge.y1));
                int nx = tx < tz ? x + sx : x;
                int nz = tx < tz ? z : z + sz;
                if (!blocked)
                {
                    if (nx < 0 || nz < 0 || nx >= W || nz >= H)
                    {
                        blocked = true;
                    }
                    else
                    {
                        TraceCell next = cells[nx + nz * W];
                        blocked = next.solid != 0
                            || ye < FloorAt(next, nx, nz, o.x + d.x * te, o.z + d.z * te) - eps
                            || (next.outdoor == 0 && ye > next.ceil + eps);
                    }
                }
                if (blocked)
                {
                    hit.t = te;
                    hit.cell = ci;
                    hit.side = 2 + dir;
                    hit.u = u;
                    hit.v = ye;
                    return true;
                }
                if (tx < tz)
                {
                    tx += dtx;
                }
                else
                {
                    tz += dtz;
                }
                x = nx;
                z = nz;
                t = te;
            }
            return false;
        }
    }
}
