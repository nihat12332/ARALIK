using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Aralik
{
    public struct BakeChart
    {
        public int cell;
        public byte side;           // 0 floor, 1 ceiling, 2..5 wall
        public byte n, m;
        public ushort px, py;
        public float y0, y1;
        public float inset;
        public float4 limit;        // usable range in metres: u min/max, v min/max
        public float albedo;
    }

    public struct BakeLight
    {
        public int kind;
        public float3 pos;
        public float3 axisU;
        public float3 axisV;
        public float power;
        public float range;
        public int zone;
    }

    /// <summary>
    /// Bakes direct and bounced light for a generated level while it loads. Light is stored per zone in four
    /// channels, so lamps can flicker, fail or be switched on by a puzzle without baking again.
    /// </summary>
    public sealed class LightBaker : IDisposable
    {
        public const float Range = 5f;
        public const int GiGrid = 4;
        public const int VolSide = 3;

        public Texture2D lightmap;
        public Texture2D direction;
        public Texture3D volume;
        public Texture3D volumeDirection;
        public Texture2D cellZones;
        public Texture2D ceilingGlow;
        public Texture2D cellCeiling;
        public LightField field;
        public Vector4 volumeParams;
        public uint[] zonesOfCell;
        public float bakeMilliseconds;

        readonly LevelBlueprint level;
        readonly int atlasWidth;
        readonly int atlasHeight;
        readonly int volumeLayers;
        readonly float volumeBottom;
        readonly float volumeStep;

        TraceWorld world;
        NativeArray<BakeChart> charts;
        NativeArray<int> chartOf;
        NativeArray<BakeLight> lights;
        NativeArray<int> lightStart;
        NativeArray<int> lightList;
        NativeArray<uint> cellZoneIds;
        NativeArray<float4> direct;
        NativeArray<float4> directDirection;
        NativeArray<float4> gi;
        NativeArray<float4> giNext;
        NativeArray<float> occlusion;
        NativeArray<float4> cellAverage;
        NativeArray<float3> hemisphere;
        NativeArray<float3> sphere;
        NativeArray<Color32> outLight;
        NativeArray<Color32> outDirection;
        NativeArray<Color32> outVolume;
        NativeArray<Color32> outVolumeDirection;
        JobHandle handle;
        System.Diagnostics.Stopwatch watch;
        bool disposed;

        public LightBaker(LevelBlueprint level, List<BakeChart> chartList, int[] chartIndex, int atlasWidth,
            int atlasHeight, float skyPower)
        {
            this.level = level;
            this.atlasWidth = atlasWidth;
            this.atlasHeight = atlasHeight;
            this.skyPower = skyPower;
            charts = new NativeArray<BakeChart>(chartList.ToArray(), Allocator.Persistent);
            chartOf = new NativeArray<int>(chartIndex, Allocator.Persistent);
            float low = float.MaxValue;
            float high = float.MinValue;
            foreach (Cell cell in level.cells)
            {
                if (!cell.open)
                {
                    continue;
                }
                low = Mathf.Min(low, cell.floor);
                high = Mathf.Max(high, cell.Has(CellFlags.Outdoor) ? cell.floor + 6f : cell.ceil);
            }
            volumeLayers = Mathf.Clamp(Mathf.CeilToInt((high - low) / 0.75f) + 1, 4, 16);
            volumeBottom = low;
            volumeStep = (high - low) / (volumeLayers - 1);
            volumeParams = new Vector4(low, 1f / Mathf.Max(0.01f, high - low), volumeLayers, 0f);
            BuildWorld();
        }

        readonly float skyPower;

        void BuildWorld()
        {
            int count = level.W * level.H;
            world.W = level.W;
            world.H = level.H;
            world.cs = level.cs;
            world.inv = 1f / level.cs;
            var cells = new NativeArray<TraceCell>(count, Allocator.Persistent);
            var perCell = new List<int>[count];
            var boxes = new List<TraceBox>();
            CollectBoxes(boxes, perCell);
            var boxList = new List<int>();
            for (int i = 0; i < count; i++)
            {
                Cell source = level.cells[i];
                cells[i] = new TraceCell
                {
                    floor = source.floor,
                    ceil = source.ceil,
                    rise = source.rise,
                    ramp = source.ramp,
                    solid = (byte)(source.open ? 0 : 1),
                    outdoor = (byte)(source.Has(CellFlags.Outdoor) ? 1 : 0),
                    boxStart = boxList.Count,
                    boxCount = perCell[i] == null ? 0 : perCell[i].Count,
                };
                if (perCell[i] != null)
                {
                    boxList.AddRange(perCell[i]);
                }
            }
            world.cells = cells;
            world.boxList = new NativeArray<int>(boxList.ToArray(), Allocator.Persistent);
            world.boxes = new NativeArray<TraceBox>(boxes.ToArray(), Allocator.Persistent);
            world.vEdges = new NativeArray<TraceEdge>(level.vEdges.Length, Allocator.Persistent);
            world.hEdges = new NativeArray<TraceEdge>(level.hEdges.Length, Allocator.Persistent);
            for (int z = 0; z < level.H; z++)
            {
                for (int x = 0; x <= level.W; x++)
                {
                    world.vEdges[x + z * (level.W + 1)] = x < level.W
                        ? MakeEdge(x, z, 2)
                        : MakeEdge(x - 1, z, 0);
                }
            }
            for (int z = 0; z <= level.H; z++)
            {
                for (int x = 0; x < level.W; x++)
                {
                    world.hEdges[x + z * level.W] = z < level.H
                        ? MakeEdge(x, z, 3)
                        : MakeEdge(x, z - 1, 1);
                }
            }
        }

        TraceEdge MakeEdge(int x, int z, int dir)
        {
            EdgeKind kind = level.Kind(x, z, dir);
            switch (kind)
            {
                case EdgeKind.Open:
                case EdgeKind.Fence:
                case EdgeKind.Shift:
                    return default;
                case EdgeKind.Wall:
                case EdgeKind.Door:
                case EdgeKind.Gate:
                    return new TraceEdge { kind = 1 };
            }
            int nx = x + LevelBlueprint.DX[dir];
            int nz = z + LevelBlueprint.DZ[dir];
            float floor = Mathf.Max(level.SideFloor(x, z, dir), level.SideFloor(nx, nz, LevelBlueprint.Opposite(dir)));
            float ceil = Mathf.Min(level.C(x, z).ceil, level.C(nx, nz).ceil);
            Opening opening = level.OpeningOf(kind, level.E(x, z, dir).style, ceil - floor);
            return new TraceEdge
            {
                kind = 2,
                u0 = opening.u0,
                u1 = opening.u1,
                y0 = floor + opening.y0,
                y1 = floor + opening.y1,
            };
        }

        void CollectBoxes(List<TraceBox> boxes, List<int>[] perCell)
        {
            foreach (PropDef prop in level.props)
            {
                if ((prop.flags & PropDef.NoShadow) != 0)
                {
                    continue;
                }
                PropInfo info = PropTable.Get(prop.key);
                Vector3 size = info.size * prop.scale;
                if (size.x * size.y * size.z < 0.02f)
                {
                    continue;
                }
                AddBox(boxes, perCell, prop.pos + Vector3.up * (size.y * 0.5f), size * 0.5f, prop.yaw, info.opacity);
            }
            foreach (EntityDef entity in level.entities)
            {
                if (string.IsNullOrEmpty(entity.prop) || entity.kind == EntityKind.Door || entity.kind == EntityKind.Pickup)
                {
                    continue;
                }
                PropInfo info = PropTable.Get(entity.prop);
                Vector3 size = info.size * entity.scale;
                if (size.x * size.y * size.z < 0.02f)
                {
                    continue;
                }
                AddBox(boxes, perCell, entity.pos + Vector3.up * (size.y * 0.5f), size * 0.5f, entity.yaw, info.opacity);
            }
            foreach (ColumnDef column in level.columns)
            {
                AddBox(boxes, perCell, column.pos + Vector3.up * (column.size.y * 0.5f), column.size * 0.5f, 0f, 1f);
            }
        }

        void AddBox(List<TraceBox> boxes, List<int>[] perCell, Vector3 center, Vector3 half, float yaw, float opacity)
        {
            float angle = yaw * Mathf.Deg2Rad;
            int index = boxes.Count;
            boxes.Add(new TraceBox
            {
                center = center,
                half = half * 0.94f,
                rot = float2(Mathf.Cos(angle), Mathf.Sin(angle)),
                opacity = opacity,
            });
            float radius = Mathf.Sqrt(half.x * half.x + half.z * half.z);
            Vector2Int from = level.CellOf(center - new Vector3(radius, 0f, radius));
            Vector2Int to = level.CellOf(center + new Vector3(radius, 0f, radius));
            for (int z = from.y; z <= to.y; z++)
            {
                for (int x = from.x; x <= to.x; x++)
                {
                    int cell = x + z * level.W;
                    if (!level.cells[cell].open)
                    {
                        continue;
                    }
                    perCell[cell] ??= new List<int>();
                    if (perCell[cell].Count < 48)
                    {
                        perCell[cell].Add(index);
                    }
                }
            }
        }

        /// <summary>Light to cell visibility and zone channel assignment. Quick, runs on the calling thread.</summary>
        public void Prepare()
        {
            watch = System.Diagnostics.Stopwatch.StartNew();
            var lightItems = new List<BakeLight>();
            foreach (LampDef lamp in level.lamps)
            {
                Quaternion rotation = Quaternion.Euler(0f, lamp.yaw, 0f);
                lightItems.Add(new BakeLight
                {
                    kind = (int)lamp.kind,
                    pos = lamp.pos,
                    axisU = lamp.kind == LampKind.Moon
                        ? Quaternion.Euler(-lamp.size.x, lamp.yaw, 0f) * Vector3.forward   // size.x is the elevation in degrees
                        : rotation * new Vector3(lamp.size.x * 0.5f, 0f, 0f),
                    axisV = rotation * new Vector3(0f, 0f, lamp.size.y * 0.5f),
                    power = lamp.power,
                    range = lamp.range,
                    zone = lamp.zone,
                });
            }
            lights = new NativeArray<BakeLight>(lightItems.ToArray(), Allocator.Persistent);

            int count = level.W * level.H;
            var pairs = new NativeList<int2>(Allocator.TempJob);
            for (int i = 0; i < lights.Length; i++)
            {
                BakeLight light = lights[i];
                if (light.kind == (int)LampKind.Moon)
                {
                    for (int cell = 0; cell < count; cell++)
                    {
                        if (level.cells[cell].open)
                        {
                            pairs.Add(int2(i, cell));
                        }
                    }
                    continue;
                }
                Vector2Int from = level.CellOf((Vector3)light.pos - new Vector3(light.range, 0f, light.range));
                Vector2Int to = level.CellOf((Vector3)light.pos + new Vector3(light.range, 0f, light.range));
                for (int z = from.y; z <= to.y; z++)
                {
                    for (int x = from.x; x <= to.x; x++)
                    {
                        if (level.Open(x, z))
                        {
                            pairs.Add(int2(i, x + z * level.W));
                        }
                    }
                }
            }
            var visible = new NativeArray<byte>(pairs.Length, Allocator.TempJob);
            new LightCellJob
            {
                world = world,
                lights = lights,
                pairs = pairs.AsArray(),
                visible = visible,
            }.Schedule(pairs.Length, 32).Complete();

            AssignZones(pairs.AsArray(), visible);

            var perCell = new List<int>[count];
            for (int i = 0; i < pairs.Length; i++)
            {
                if (visible[i] == 0)
                {
                    continue;
                }
                int cell = pairs[i].y;
                int channel = ChannelOf(zonesOfCell[cell], lights[pairs[i].x].zone);
                if (channel < 0)
                {
                    continue;
                }
                perCell[cell] ??= new List<int>();
                perCell[cell].Add(pairs[i].x * 4 + channel);
            }
            var starts = new int[count + 1];
            var list = new List<int>();
            for (int i = 0; i < count; i++)
            {
                starts[i] = list.Count;
                if (perCell[i] != null)
                {
                    list.AddRange(perCell[i]);
                }
            }
            starts[count] = list.Count;
            lightStart = new NativeArray<int>(starts, Allocator.Persistent);
            lightList = new NativeArray<int>(list.ToArray(), Allocator.Persistent);
            cellZoneIds = new NativeArray<uint>(zonesOfCell, Allocator.Persistent);
            pairs.Dispose();
            visible.Dispose();
        }

        static int ChannelOf(uint zones, int zone)
        {
            for (int i = 0; i < 4; i++)
            {
                if (((zones >> (i * 8)) & 255) == zone)
                {
                    return i;
                }
            }
            return -1;
        }

        public int[] zoneColor;

        void AssignZones(NativeArray<int2> pairs, NativeArray<byte> visible)
        {
            int count = level.W * level.H;
            int zoneCount = level.zones.Count;
            var strength = new Dictionary<int, float>[count];
            void Add(int cell, int zone, float value)
            {
                strength[cell] ??= new Dictionary<int, float>();
                strength[cell].TryGetValue(zone, out float current);
                strength[cell][zone] = current + value;
            }
            for (int i = 0; i < pairs.Length; i++)
            {
                if (visible[i] == 0)
                {
                    continue;
                }
                BakeLight light = lights[pairs[i].x];
                int cell = pairs[i].y;
                float value = 1f;
                if (light.kind != (int)LampKind.Moon)
                {
                    float dx = (cell % level.W + 0.5f) * level.cs - light.pos.x;
                    float dz = (cell / level.W + 0.5f) * level.cs - light.pos.z;
                    value = light.power * visible[i] / 25f / (dx * dx + dz * dz + 4f);
                }
                Add(cell, light.zone, value);
            }
            // bounced light reaches a little further than direct light
            for (int pass = 0; pass < 2; pass++)
            {
                var spread = new List<(int cell, int zone, float value)>();
                for (int z = 0; z < level.H; z++)
                {
                    for (int x = 0; x < level.W; x++)
                    {
                        int cell = x + z * level.W;
                        if (strength[cell] == null)
                        {
                            continue;
                        }
                        for (int dir = 0; dir < 4; dir++)
                        {
                            EdgeKind kind = level.Kind(x, z, dir);
                            if (!level.Open(x + LevelBlueprint.DX[dir], z + LevelBlueprint.DZ[dir])
                                || kind == EdgeKind.Wall || kind == EdgeKind.Door || kind == EdgeKind.Gate)
                            {
                                continue;
                            }
                            int other = cell + LevelBlueprint.DX[dir] + LevelBlueprint.DZ[dir] * level.W;
                            foreach (KeyValuePair<int, float> pair in strength[cell])
                            {
                                if (strength[other] == null || !strength[other].ContainsKey(pair.Key))
                                {
                                    spread.Add((other, pair.Key, pair.Value * 0.05f));
                                }
                            }
                        }
                    }
                }
                foreach ((int cell, int zone, float value) in spread)
                {
                    Add(cell, zone, value);
                }
            }

            var conflict = new float[zoneCount, zoneCount];
            var total = new float[zoneCount];
            foreach (Dictionary<int, float> map in strength)
            {
                if (map == null)
                {
                    continue;
                }
                foreach (KeyValuePair<int, float> a in map)
                {
                    total[a.Key] += a.Value;
                    foreach (KeyValuePair<int, float> b in map)
                    {
                        if (a.Key != b.Key)
                        {
                            conflict[a.Key, b.Key] += Mathf.Min(a.Value, b.Value);
                        }
                    }
                }
            }
            var order = new List<int>();
            for (int i = 1; i < zoneCount; i++)
            {
                order.Add(i);
            }
            order.Sort((a, b) => total[b].CompareTo(total[a]));
            zoneColor = new int[zoneCount];
            for (int i = 0; i < zoneCount; i++)
            {
                zoneColor[i] = -1;
            }
            foreach (int zone in order)
            {
                var cost = new float[4];
                for (int other = 1; other < zoneCount; other++)
                {
                    if (zoneColor[other] >= 0)
                    {
                        cost[zoneColor[other]] += conflict[zone, other];
                    }
                }
                int best = 0;
                for (int i = 1; i < 4; i++)
                {
                    if (cost[i] < cost[best] - 1e-6f)
                    {
                        best = i;
                    }
                }
                zoneColor[zone] = best;
            }
            zonesOfCell = new uint[count];
            for (int cell = 0; cell < count; cell++)
            {
                if (strength[cell] == null)
                {
                    continue;
                }
                var bestZone = new int[4];
                var bestValue = new float[4];
                foreach (KeyValuePair<int, float> pair in strength[cell])
                {
                    int color = Mathf.Max(0, zoneColor[pair.Key]);
                    if (pair.Value > bestValue[color])
                    {
                        bestValue[color] = pair.Value;
                        bestZone[color] = pair.Key;
                    }
                }
                zonesOfCell[cell] = (uint)(bestZone[0] | (bestZone[1] << 8) | (bestZone[2] << 16) | (bestZone[3] << 24));
            }
        }

        public void Schedule(int raysPerPoint)
        {
            int pixels = atlasWidth * atlasHeight;
            int cellCount = level.W * level.H;
            direct = new NativeArray<float4>(pixels, Allocator.Persistent);
            directDirection = new NativeArray<float4>(pixels, Allocator.Persistent);
            gi = new NativeArray<float4>(charts.Length * GiGrid * GiGrid, Allocator.Persistent);
            giNext = new NativeArray<float4>(charts.Length * GiGrid * GiGrid, Allocator.Persistent);
            occlusion = new NativeArray<float>(charts.Length * GiGrid * GiGrid, Allocator.Persistent);
            cellAverage = new NativeArray<float4>(cellCount, Allocator.Persistent);
            outLight = new NativeArray<Color32>(pixels, Allocator.Persistent);
            outDirection = new NativeArray<Color32>(pixels, Allocator.Persistent);
            int volumePixels = level.W * VolSide * level.H * VolSide * volumeLayers;
            outVolume = new NativeArray<Color32>(volumePixels, Allocator.Persistent);
            outVolumeDirection = new NativeArray<Color32>(volumePixels, Allocator.Persistent);
            hemisphere = new NativeArray<float3>(raysPerPoint, Allocator.Persistent);
            sphere = new NativeArray<float3>(32, Allocator.Persistent);
            for (int i = 0; i < raysPerPoint; i++)
            {
                float u = (i + 0.5f) / raysPerPoint;
                float angle = i * 2.39996323f;
                float radius = Mathf.Sqrt(u);
                hemisphere[i] = float3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, Mathf.Sqrt(1f - u));
            }
            for (int i = 0; i < sphere.Length; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / sphere.Length;
                float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                float angle = i * 2.39996323f;
                sphere[i] = float3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
            }

            handle = new DirectJob
            {
                world = world,
                charts = charts,
                lights = lights,
                lightStart = lightStart,
                lightList = lightList,
                atlasWidth = atlasWidth,
                direct = direct,
                direction = directDirection,
            }.Schedule(charts.Length, 8);
            handle = new AverageJob
            {
                charts = charts,
                chartOf = chartOf,
                direct = direct,
                atlasWidth = atlasWidth,
                average = cellAverage,
            }.Schedule(cellCount, 32, handle);
            int skyZone = level.vars.TryGetValue("skyZone", out int value) ? value : 0;
            var gather = new GatherJob
            {
                world = world,
                charts = charts,
                chartOf = chartOf,
                cellZones = cellZoneIds,
                direct = direct,
                average = cellAverage,
                rays = hemisphere,
                atlasWidth = atlasWidth,
                skyZone = skyZone,
                skyPower = skyPower,
                bounce = level.style.bounce,
                previous = gi,
                result = giNext,
                occlusion = occlusion,
            };
            handle = gather.Schedule(charts.Length, 8, handle);
            gather.previous = giNext;
            gather.result = gi;
            handle = gather.Schedule(charts.Length, 8, handle);
            JobHandle combine = new CombineJob
            {
                charts = charts,
                direct = direct,
                direction = directDirection,
                gi = gi,
                occlusion = occlusion,
                atlasWidth = atlasWidth,
                outLight = outLight,
                outDirection = outDirection,
            }.Schedule(charts.Length, 16, handle);
            JobHandle probes = new VolumeJob
            {
                world = world,
                charts = charts,
                chartOf = chartOf,
                cellZones = cellZoneIds,
                lights = lights,
                lightStart = lightStart,
                lightList = lightList,
                direct = direct,
                gi = gi,
                rays = sphere,
                atlasWidth = atlasWidth,
                layers = volumeLayers,
                bottom = volumeBottom,
                step = volumeStep,
                skyZone = skyZone,
                skyPower = skyPower,
                bounce = level.style.bounce,
                outVolume = outVolume,
                outDirection = outVolumeDirection,
            }.Schedule(cellCount, 4, handle);
            handle = JobHandle.CombineDependencies(combine, probes);
            JobHandle.ScheduleBatchedJobs();
        }

        public bool Done => handle.IsCompleted;

        public void Finish()
        {
            handle.Complete();
            lightmap = MakeTexture(outLight, "Level light");
            direction = MakeTexture(outDirection, "Level direction");
            field = new LightField(level, outVolume.ToArray(), volumeLayers, volumeParams, zonesOfCell);
            volume = MakeVolume(outVolume, "Level volume");
            volumeDirection = MakeVolume(outVolumeDirection, "Level volume direction");
            cellZones = new Texture2D(level.W, level.H, TextureFormat.RGBA32, false, true)
            {
                name = "Cell zones",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            cellZones.SetPixelData(cellZoneIds, 0);
            cellZones.Apply(false, true);
            BuildCeilingGlow();
            BuildCeilingHeight();
            bakeMilliseconds = (float)watch.Elapsed.TotalMilliseconds;
            ReleaseNative();
        }

        Texture2D MakeTexture(NativeArray<Color32> data, string name)
        {
            var texture = new Texture2D(atlasWidth, atlasHeight, TextureFormat.RGBA32, false, true)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixelData(data, 0);
            texture.Apply(false, true);
            return texture;
        }

        Texture3D MakeVolume(NativeArray<Color32> data, string name)
        {
            var texture = new Texture3D(level.W * VolSide, level.H * VolSide, volumeLayers, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixelData(data, 0);
            texture.Apply(false, true);
            return texture;
        }

        void BuildCeilingHeight()
        {
            var data = new float[level.W * level.H];
            for (int i = 0; i < data.Length; i++)
            {
                Cell cell = level.cells[i];
                data[i] = !cell.open ? -1000f : cell.Has(CellFlags.Outdoor) ? 1000f : cell.ceil;
            }
            cellCeiling = new Texture2D(level.W, level.H, TextureFormat.RFloat, false, true)
            {
                name = "Cell ceiling",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            cellCeiling.SetPixelData(data, 0);
            cellCeiling.Apply(false, true);
        }

        void BuildCeilingGlow()
        {
            const int perCell = 10;
            int width = level.W * perCell;
            int height = level.H * perCell;
            var data = new Color32[width * height];
            foreach (LampDef lamp in level.lamps)
            {
                if (lamp.kind == LampKind.Moon || lamp.kind == LampKind.Spot)
                {
                    continue;
                }
                int color = Mathf.Max(0, zoneColor[lamp.zone]);
                Vector3 u = Quaternion.Euler(0f, lamp.yaw, 0f) * new Vector3(Mathf.Max(0.15f, lamp.size.x * 0.5f), 0f, 0f);
                Vector3 v = Quaternion.Euler(0f, lamp.yaw, 0f) * new Vector3(0f, 0f, Mathf.Max(0.15f, lamp.size.y * 0.5f));
                float ex = Mathf.Abs(u.x) + Mathf.Abs(v.x);
                float ez = Mathf.Abs(u.z) + Mathf.Abs(v.z);
                float scale = perCell / level.cs;
                int x0 = Mathf.FloorToInt((lamp.pos.x - ex) * scale);
                int x1 = Mathf.CeilToInt((lamp.pos.x + ex) * scale);
                int z0 = Mathf.FloorToInt((lamp.pos.z - ez) * scale);
                int z1 = Mathf.CeilToInt((lamp.pos.z + ez) * scale);
                for (int z = z0; z < z1; z++)
                {
                    for (int x = x0; x < x1; x++)
                    {
                        if (x < 0 || z < 0 || x >= width || z >= height)
                        {
                            continue;
                        }
                        Color32 pixel = data[x + z * width];
                        byte value = (byte)Mathf.Clamp(lamp.power * 45f, 0f, 255f);
                        switch (color)
                        {
                            case 0: pixel.r = value; break;
                            case 1: pixel.g = value; break;
                            case 2: pixel.b = value; break;
                            default: pixel.a = value; break;
                        }
                        data[x + z * width] = pixel;
                    }
                }
            }
            ceilingGlow = new Texture2D(width, height, TextureFormat.RGBA32, true, true)
            {
                name = "Ceiling glow",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            ceilingGlow.SetPixels32(data);
            ceilingGlow.Apply(true, true);
        }

        void ReleaseNative()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            void Free<T>(NativeArray<T> array) where T : struct
            {
                if (array.IsCreated)
                {
                    array.Dispose();
                }
            }
            Free(world.cells);
            Free(world.vEdges);
            Free(world.hEdges);
            Free(world.boxList);
            Free(world.boxes);
            Free(charts);
            Free(chartOf);
            Free(lights);
            Free(lightStart);
            Free(lightList);
            Free(cellZoneIds);
            Free(direct);
            Free(directDirection);
            Free(gi);
            Free(giNext);
            Free(occlusion);
            Free(cellAverage);
            Free(hemisphere);
            Free(sphere);
            Free(outLight);
            Free(outDirection);
            Free(outVolume);
            Free(outVolumeDirection);
        }

        public void Dispose()
        {
            handle.Complete();
            ReleaseNative();
            foreach (UnityEngine.Object item in new UnityEngine.Object[]
                { lightmap, direction, volume, volumeDirection, cellZones, ceilingGlow })
            {
                if (item != null)
                {
                    UnityEngine.Object.Destroy(item);
                }
            }
        }

        // ------------------------------------------------------------------ shared helpers

        static void Locate(in BakeChart c, in TraceWorld w, float fu, float fv, out float3 p, out float3 n,
            out float3 t, out float3 b)
        {
            int cx = c.cell % w.W;
            int cz = c.cell / w.W;
            float bx = cx * w.cs;
            float bz = cz * w.cs;
            float u = clamp(fu * w.cs, c.limit.x, c.limit.y);
            if (c.side <= 1)
            {
                float v = clamp(fv * w.cs, c.limit.z, c.limit.w);
                TraceCell cell = w.cells[c.cell];
                p.x = bx + u;
                p.z = bz + v;
                if (c.side == 0)
                {
                    p.y = w.FloorAt(cell, cx, cz, p.x, p.z) + 0.012f;
                    n = float3(0, 1, 0);
                }
                else
                {
                    p.y = cell.ceil - 0.012f;
                    n = float3(0, -1, 0);
                }
                t = float3(1, 0, 0);
                b = float3(0, 0, 1);
                return;
            }
            float y = clamp(lerp(c.y0, c.y1, fv), c.y0 + 0.02f, c.y1 - 0.02f);
            float off = c.inset + 0.012f;
            b = float3(0, 1, 0);
            switch (c.side)
            {
                case 2:
                    p = float3(bx + w.cs - off, y, bz + u);
                    n = float3(-1, 0, 0);
                    t = float3(0, 0, 1);
                    break;
                case 3:
                    p = float3(bx + u, y, bz + w.cs - off);
                    n = float3(0, 0, -1);
                    t = float3(1, 0, 0);
                    break;
                case 4:
                    p = float3(bx + off, y, bz + u);
                    n = float3(1, 0, 0);
                    t = float3(0, 0, 1);
                    break;
                default:
                    p = float3(bx + u, y, bz + off);
                    n = float3(0, 0, 1);
                    t = float3(1, 0, 0);
                    break;
            }
        }

        static float Emit(in BakeLight light, float3 p, float3 n, bool receiver, in TraceWorld w, bool boxes, int quality,
            out float3 dir)
        {
            dir = 0f;
            float sum = 0f;
            if (light.kind == (int)LampKind.Moon)
            {
                float3 d = normalize(light.axisU);
                float cosine = receiver ? dot(n, d) : 1f;
                if (cosine <= 0f)
                {
                    return 0f;
                }
                bool hit = w.Cast(p, d, 300f, boxes, out TraceHit info);
                if (hit && info.side != TraceHit.Sky)
                {
                    return 0f;
                }
                dir = d;
                return light.power * cosine;
            }
            float3 toCenter = light.pos - p;
            float dist2 = lengthsq(toCenter);
            float range2 = light.range * light.range;
            if (dist2 > range2)
            {
                return 0f;
            }
            float window = 1f - (dist2 / range2) * (dist2 / range2);
            window *= window;
            int nu = 1;
            int nv = 1;
            if (light.kind == (int)LampKind.Panel)
            {
                nu = quality > 1 && dist2 < 12f ? 3 : 2;
                nv = nu;
            }
            else if (light.kind == (int)LampKind.Tube)
            {
                nv = quality > 1 ? 4 : 2;
            }
            float weight = 1f / (nu * nv);
            for (int a = 0; a < nu; a++)
            {
                for (int b = 0; b < nv; b++)
                {
                    float3 s = light.pos + light.axisU * ((a + 0.5f) / nu * 2f - 1f) + light.axisV * ((b + 0.5f) / nv * 2f - 1f);
                    float3 l = s - p;
                    float d2 = lengthsq(l);
                    float3 ld = l * rsqrt(max(d2, 1e-5f));
                    float cosine = receiver ? dot(n, ld) : 1f;
                    if (cosine <= 0f)
                    {
                        continue;
                    }
                    float shape = 1f;
                    if (light.kind == (int)LampKind.Panel)
                    {
                        shape = ld.y;
                    }
                    else if (light.kind == (int)LampKind.Tube)
                    {
                        shape = 0.55f + 0.45f * ld.y;
                    }
                    else if (light.kind == (int)LampKind.Spot)
                    {
                        shape = smoothstep(0.35f, 0.8f, ld.y);
                    }
                    if (shape <= 0f)
                    {
                        continue;
                    }
                    float vis = w.Visibility(p, s - ld * 0.03f, boxes);
                    if (vis <= 0f)
                    {
                        continue;
                    }
                    float e = light.power * cosine * shape / (d2 + 0.06f) * vis * weight;
                    sum += e;
                    dir += ld * e;
                }
            }
            if (sum > 0f)
            {
                dir = normalizesafe(dir);
            }
            return sum * window;
        }

        static float4 Remap(float4 value, uint from, uint to)
        {
            if (from == to)
            {
                return value;
            }
            float4 result = 0f;
            for (int i = 0; i < 4; i++)
            {
                uint zone = (from >> (i * 8)) & 255;
                if (zone == 0)
                {
                    continue;
                }
                for (int j = 0; j < 4; j++)
                {
                    if (((to >> (j * 8)) & 255) == zone)
                    {
                        result[j] += value[i];
                        break;
                    }
                }
            }
            return result;
        }

        static float4 SampleGi(NativeArray<float4> gi, int chart, float fu, float fv)
        {
            float x = saturate(fu) * (GiGrid - 1);
            float y = saturate(fv) * (GiGrid - 1);
            int x0 = min((int)x, GiGrid - 2);
            int y0 = min((int)y, GiGrid - 2);
            float ax = x - x0;
            float ay = y - y0;
            int start = chart * GiGrid * GiGrid;
            float4 a = lerp(gi[start + x0 + y0 * GiGrid], gi[start + x0 + 1 + y0 * GiGrid], ax);
            float4 b = lerp(gi[start + x0 + (y0 + 1) * GiGrid], gi[start + x0 + 1 + (y0 + 1) * GiGrid], ax);
            return lerp(a, b, ay);
        }

        static float4 Radiance(in TraceHit hit, in TraceWorld w, NativeArray<BakeChart> charts, NativeArray<int> chartOf,
            NativeArray<float4> direct, NativeArray<float4> gi, int atlasWidth)
        {
            int index = chartOf[hit.cell * 6 + hit.side];
            if (index < 0)
            {
                return 0f;
            }
            BakeChart c = charts[index];
            float fu = saturate(hit.u * w.inv);
            float fv = c.side <= 1 ? saturate(hit.v * w.inv) : saturate((hit.v - c.y0) / max(0.01f, c.y1 - c.y0));
            int tx = c.px + (int)round(fu * (c.n - 1));
            int ty = c.py + (int)round(fv * (c.m - 1));
            return (direct[tx + ty * atlasWidth] + SampleGi(gi, index, fu, fv)) * c.albedo;
        }

        static byte Pack(float value, float dither) => (byte)clamp(value * 255f + dither, 0f, 255f);

        static float Dither(int x, int y) => frac(52.9829189f * frac(0.06711056f * x + 0.00583715f * y));

        static Color32 Encode(float4 value, float dither)
        {
            float4 v = sqrt(saturate(value / Range));
            return new Color32(Pack(v.x, dither), Pack(v.y, dither), Pack(v.z, dither), Pack(v.w, dither));
        }

        // ------------------------------------------------------------------ jobs

        [BurstCompile(FloatMode = FloatMode.Fast)]
        struct LightCellJob : IJobParallelFor
        {
            [ReadOnly] public TraceWorld world;
            [ReadOnly] public NativeArray<BakeLight> lights;
            [ReadOnly] public NativeArray<int2> pairs;
            public NativeArray<byte> visible;

            public void Execute(int index)
            {
                BakeLight light = lights[pairs[index].x];
                int cell = pairs[index].y;
                TraceCell info = world.cells[cell];
                float x = (cell % world.W) * world.cs;
                float z = (cell / world.W) * world.cs;
                int hits = 0;
                for (int i = 0; i < 25; i++)
                {
                    float3 p;
                    p.x = x + world.cs * (0.06f + 0.22f * (i % 5));
                    p.z = z + world.cs * (0.06f + 0.22f * (i / 5));
                    float ground = info.floor + max(info.rise, 0f) * (info.ramp > 0 ? 1f : 0f);
                    float top = info.outdoor != 0 ? ground + 4f : info.ceil;
                    p.y = lerp(ground, top, (i & 1) == 0 ? 0.75f : 0.3f);
                    if (light.kind == (int)LampKind.Moon)
                    {
                        bool blocked = world.Cast(p, normalize(light.axisU), 300f, false, out TraceHit hit);
                        hits += !blocked || hit.side == TraceHit.Sky ? 1 : 0;
                    }
                    else
                    {
                        hits += world.Visibility(p, light.pos, false) > 0f ? 1 : 0;
                    }
                }
                visible[index] = (byte)hits;
            }
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        struct DirectJob : IJobParallelFor
        {
            [ReadOnly] public TraceWorld world;
            [ReadOnly] public NativeArray<BakeChart> charts;
            [ReadOnly] public NativeArray<BakeLight> lights;
            [ReadOnly] public NativeArray<int> lightStart;
            [ReadOnly] public NativeArray<int> lightList;
            public int atlasWidth;
            [NativeDisableParallelForRestriction] public NativeArray<float4> direct;
            [NativeDisableParallelForRestriction] public NativeArray<float4> direction;

            public void Execute(int index)
            {
                BakeChart c = charts[index];
                int from = lightStart[c.cell];
                int to = lightStart[c.cell + 1];
                if (from == to)
                {
                    return;
                }
                for (int j = 0; j < c.m; j++)
                {
                    for (int i = 0; i < c.n; i++)
                    {
                        Locate(c, world, i / (c.n - 1f), j / (c.m - 1f), out float3 p, out float3 n, out _, out _);
                        float4 sum = 0f;
                        float3 dirSum = 0f;
                        for (int k = from; k < to; k++)
                        {
                            BakeLight light = lights[lightList[k] >> 2];
                            float e = Emit(light, p, n, true, world, true, 2, out float3 dir);
                            sum[lightList[k] & 3] += e;
                            dirSum += dir * e;
                        }
                        int pixel = c.px + i + (c.py + j) * atlasWidth;
                        direct[pixel] = sum;
                        direction[pixel] = float4(dirSum, 0f);
                    }
                }
            }
        }

        [BurstCompile]
        struct AverageJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<BakeChart> charts;
            [ReadOnly] public NativeArray<int> chartOf;
            [ReadOnly] public NativeArray<float4> direct;
            public int atlasWidth;
            public NativeArray<float4> average;

            public void Execute(int cell)
            {
                float4 sum = 0f;
                int count = 0;
                for (int side = 0; side < 6; side++)
                {
                    int index = chartOf[cell * 6 + side];
                    if (index < 0)
                    {
                        continue;
                    }
                    BakeChart c = charts[index];
                    for (int j = 0; j < c.m; j += 3)
                    {
                        for (int i = 0; i < c.n; i += 3)
                        {
                            sum += direct[c.px + i + (c.py + j) * atlasWidth];
                            count++;
                        }
                    }
                }
                average[cell] = count > 0 ? sum / count : 0f;
            }
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        struct GatherJob : IJobParallelFor
        {
            [ReadOnly] public TraceWorld world;
            [ReadOnly] public NativeArray<BakeChart> charts;
            [ReadOnly] public NativeArray<int> chartOf;
            [ReadOnly] public NativeArray<uint> cellZones;
            [ReadOnly] public NativeArray<float4> direct;
            [ReadOnly] public NativeArray<float4> average;
            [ReadOnly] public NativeArray<float3> rays;
            [ReadOnly] public NativeArray<float4> previous;
            public int atlasWidth;
            public int skyZone;
            public float skyPower;
            public float bounce;
            [NativeDisableParallelForRestriction] public NativeArray<float4> result;
            [NativeDisableParallelForRestriction] public NativeArray<float> occlusion;

            public void Execute(int index)
            {
                BakeChart c = charts[index];
                uint zones = cellZones[c.cell];
                for (int j = 0; j < GiGrid; j++)
                {
                    for (int i = 0; i < GiGrid; i++)
                    {
                        float fu = lerp(0.03f, 0.97f, i / (GiGrid - 1f));
                        float fv = lerp(0.03f, 0.97f, j / (GiGrid - 1f));
                        Locate(c, world, fu, fv, out float3 p, out float3 n, out float3 t, out float3 b);
                        float4 sum = 0f;
                        float open = 0f;
                        for (int r = 0; r < rays.Length; r++)
                        {
                            float3 local = rays[r];
                            float3 d = t * local.x + b * local.y + n * local.z;
                            if (!world.Cast(p, d, 60f, true, out TraceHit hit))
                            {
                                open += 1f;
                                continue;
                            }
                            open += saturate(hit.t * 0.8f);
                            if (hit.side == TraceHit.Sky)
                            {
                                sum += SkyLight(zones, skyZone, skyPower);
                                continue;
                            }
                            uint from = cellZones[hit.cell];
                            float4 radiance = hit.side == TraceHit.Box
                                ? average[hit.cell] * 0.3f
                                : Radiance(hit, world, charts, chartOf, direct, previous, atlasWidth);
                            sum += Remap(radiance, from, zones);
                        }
                        int slot = index * GiGrid * GiGrid + i + j * GiGrid;
                        result[slot] = sum * (bounce / rays.Length);
                        occlusion[slot] = open / rays.Length;
                    }
                }
            }
        }

        static float4 SkyLight(uint zones, int zone, float power)
        {
            float4 value = 0f;
            if (zone == 0)
            {
                return value;
            }
            for (int j = 0; j < 4; j++)
            {
                if (((zones >> (j * 8)) & 255) == zone)
                {
                    value[j] = power;
                    break;
                }
            }
            return value;
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        struct CombineJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<BakeChart> charts;
            [ReadOnly] public NativeArray<float4> direct;
            [ReadOnly] public NativeArray<float4> direction;
            [ReadOnly] public NativeArray<float4> gi;
            [ReadOnly] public NativeArray<float> occlusion;
            public int atlasWidth;
            [NativeDisableParallelForRestriction] public NativeArray<Color32> outLight;
            [NativeDisableParallelForRestriction] public NativeArray<Color32> outDirection;

            public void Execute(int index)
            {
                BakeChart c = charts[index];
                int start = index * GiGrid * GiGrid;
                for (int j = 0; j < c.m; j++)
                {
                    for (int i = 0; i < c.n; i++)
                    {
                        int x = c.px + i;
                        int y = c.py + j;
                        int pixel = x + y * atlasWidth;
                        float fu = i / (c.n - 1f);
                        float fv = j / (c.m - 1f);
                        // small tent filter inside the chart softens stepped penumbrae
                        float4 center = direct[pixel] * 2f;
                        float weight = 2f;
                        if (i > 0) { center += direct[pixel - 1] * 0.5f; weight += 0.5f; }
                        if (i < c.n - 1) { center += direct[pixel + 1] * 0.5f; weight += 0.5f; }
                        if (j > 0) { center += direct[pixel - atlasWidth] * 0.5f; weight += 0.5f; }
                        if (j < c.m - 1) { center += direct[pixel + atlasWidth] * 0.5f; weight += 0.5f; }
                        float4 value = center / weight + SampleGi(gi, index, fu, fv);
                        outLight[pixel] = Encode(value, Dither(x, y));
                        float3 d = direction[pixel].xyz / max(1e-4f, csum(value));
                        float gx = fu * (GiGrid - 1);
                        float gy = fv * (GiGrid - 1);
                        int x0 = min((int)gx, GiGrid - 2);
                        int y0 = min((int)gy, GiGrid - 2);
                        float ao = lerp(
                            lerp(occlusion[start + x0 + y0 * GiGrid], occlusion[start + x0 + 1 + y0 * GiGrid], gx - x0),
                            lerp(occlusion[start + x0 + (y0 + 1) * GiGrid], occlusion[start + x0 + 1 + (y0 + 1) * GiGrid], gx - x0),
                            gy - y0);
                        d = d * 0.5f + 0.5f;
                        outDirection[pixel] = new Color32(Pack(d.x, 0.5f), Pack(d.y, 0.5f), Pack(d.z, 0.5f), Pack(ao, 0.5f));
                    }
                }
            }
        }

        [BurstCompile(FloatMode = FloatMode.Fast)]
        struct VolumeJob : IJobParallelFor
        {
            [ReadOnly] public TraceWorld world;
            [ReadOnly] public NativeArray<BakeChart> charts;
            [ReadOnly] public NativeArray<int> chartOf;
            [ReadOnly] public NativeArray<uint> cellZones;
            [ReadOnly] public NativeArray<BakeLight> lights;
            [ReadOnly] public NativeArray<int> lightStart;
            [ReadOnly] public NativeArray<int> lightList;
            [ReadOnly] public NativeArray<float4> direct;
            [ReadOnly] public NativeArray<float4> gi;
            [ReadOnly] public NativeArray<float3> rays;
            public int atlasWidth;
            public int layers;
            public float bottom;
            public float step;
            public int skyZone;
            public float skyPower;
            public float bounce;
            [NativeDisableParallelForRestriction] public NativeArray<Color32> outVolume;
            [NativeDisableParallelForRestriction] public NativeArray<Color32> outDirection;

            float Margin(int x, int z, int dir)
            {
                TraceEdge edge = dir == 0 ? world.vEdges[x + 1 + z * (world.W + 1)]
                    : dir == 2 ? world.vEdges[x + z * (world.W + 1)]
                    : dir == 1 ? world.hEdges[x + (z + 1) * world.W]
                    : world.hEdges[x + z * world.W];
                return edge.kind == 0 ? 0.01f : 0.28f;
            }

            public void Execute(int cell)
            {
                TraceCell info = world.cells[cell];
                int cx = cell % world.W;
                int cz = cell / world.W;
                int width = world.W * VolSide;
                int depth = world.H * VolSide;
                if (info.solid != 0)
                {
                    return;
                }
                float x0 = Margin(cx, cz, 2);
                float x1 = world.cs - Margin(cx, cz, 0);
                float z0 = Margin(cx, cz, 3);
                float z1 = world.cs - Margin(cx, cz, 1);
                uint zones = cellZones[cell];
                int from = lightStart[cell];
                int to = lightStart[cell + 1];
                float top = info.outdoor != 0 ? 1e6f : info.ceil - 0.15f;
                for (int k = 0; k < layers; k++)
                {
                    for (int j = 0; j < VolSide; j++)
                    {
                        for (int i = 0; i < VolSide; i++)
                        {
                            float3 p;
                            p.x = cx * world.cs + clamp(world.cs * i / (VolSide - 1f), x0, x1);
                            p.z = cz * world.cs + clamp(world.cs * j / (VolSide - 1f), z0, z1);
                            float ground = world.FloorAt(info, cx, cz, p.x, p.z) + 0.15f;
                            p.y = clamp(bottom + step * k, ground, max(ground, top));
                            float4 sum = 0f;
                            float3 dirSum = 0f;
                            for (int l = from; l < to; l++)
                            {
                                BakeLight light = lights[lightList[l] >> 2];
                                float e = Emit(light, p, 0f, false, world, false, 1, out float3 dir);
                                sum[lightList[l] & 3] += e;
                                dirSum += dir * e;
                            }
                            float4 ambient = 0f;
                            float open = 0f;
                            for (int r = 0; r < rays.Length; r++)
                            {
                                if (!world.Cast(p, rays[r], 60f, false, out TraceHit hit))
                                {
                                    open += 1f;
                                    continue;
                                }
                                open += saturate(hit.t * 0.6f);
                                if (hit.side == TraceHit.Sky)
                                {
                                    ambient += SkyLight(zones, skyZone, skyPower);
                                }
                                else if (hit.side != TraceHit.Box)
                                {
                                    ambient += Remap(Radiance(hit, world, charts, chartOf, direct, gi, atlasWidth),
                                        cellZones[hit.cell], zones);
                                }
                            }
                            sum += ambient * (bounce / rays.Length);
                            float3 d = dirSum / max(1e-4f, csum(sum)) * 0.5f + 0.5f;
                            int slot = cx * VolSide + i + (cz * VolSide + j) * width + k * width * depth;
                            outVolume[slot] = Encode(sum, 0.5f);
                            outDirection[slot] = new Color32(Pack(d.x, 0.5f), Pack(d.y, 0.5f), Pack(d.z, 0.5f),
                                Pack(open / rays.Length, 0.5f));
                        }
                    }
                }
            }
        }
    }
}
