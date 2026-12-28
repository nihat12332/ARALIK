using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 4, the water labyrinth. White tiles without end and one water level for all pools.</summary>
    public sealed class GenPools : SharedGenerator
    {
        public const float LowWater = -2.6f, MiddleWater = -0.12f, HighWater = 1.5f;
        const float Deep = -3.4f, Pit = -5.2f, Shallow = -0.95f, Raised = 1.75f;

        enum Kind { Hall, Shallow, Canal, Deep, Tower, Pump }

        sealed class Region
        {
            public RectInt rect;
            public Kind kind;
            public Room room;
            public float ceil = 3.6f;
            public RectInt pool;
            public bool special;
        }

        readonly List<Region> regions = new List<Region>();
        int[] regionOf;
        int reserve;            // first row behind the outer wall, used by the drowned passage

        static readonly Color White = new Color(0.88f, 1f, 0.97f);
        static readonly Color Teal = new Color(0.42f, 0.95f, 0.88f);
        static readonly Color Warm = new Color(1f, 0.93f, 0.78f);

        protected override void Build()
        {
            int size = endless ? 26 : 28 + difficulty + Mathf.Min(players, 4) / 2;
            Begin(size, size, 3f);
            ceilLimit = 4.5f;
            Look();
            reserve = size - 2;
            Split(new RectInt(1, 1, size - 2, size - 3));
            regionOf = new int[L.W * L.H];
            System.Array.Fill(regionOf, -1);
            Assign();
            foreach (Region region in regions)
            {
                region.room = Carve("havuz", region.rect, Surf.TileLarge, Surf.Tile, Surf.Plaster, 0f, region.ceil, CellFlags.Water);
                foreach (Vector2Int cell in region.room.cells)
                {
                    regionOf[cell.x + cell.y * L.W] = regions.IndexOf(region);
                }
            }
            foreach (Region region in regions)
            {
                Border(region.rect);
            }
            Region exitPool = First(Kind.Deep, 0);
            Region wellPool = First(Kind.Deep, 1);
            foreach (Region region in regions)
            {
                switch (region.kind)
                {
                    case Kind.Deep: DeepPool(region, region == wellPool); break;
                    case Kind.Shallow: ShallowPool(region); break;
                    case Kind.Canal: Canal(region); break;
                    case Kind.Hall: Hall(region); break;
                }
            }
            JoinRegions();
            Region tower = First(Kind.Tower, 0);
            Region pumpRegion = First(Kind.Pump, 0);

            Region home = null;
            foreach (Region region in regions)
            {
                if (region.kind == Kind.Hall && !region.special)
                {
                    home = region;
                }
            }
            if (home == null)
            {
                throw new GenerationException("no entrance hall");
            }
            Vector2Int startCell = DryCell(home);
            ConnectAll(startCell, (x, z, dir) => Level(x, z) && Level(x + DX[dir], z + DZ[dir]));

            EntityDef pump = PumpRoom(pumpRegion, startCell);
            Vector3Int gallery = Tower(tower);
            Vector2Int hidden = Drowned(wellPool);
            int[] distance = Distances(startCell);

            // the four numbers between the tiles
            int code = 0;
            var numbers = new int[4];
            for (int i = 0; i < 4; i++)
            {
                numbers[i] = R.Range(0, 10);
                code = code * 10 + numbers[i];
            }
            var order = new List<int> { 0, 1, 2, 3 };
            R.Shuffle(order);
            EntityDef deepOne = SymbolAt(PoolWall(exitPool), Deep + 1.5f, order[0], numbers[order[0]]);
            EntityDef deepTwo = SymbolAt(PoolWall(wellPool), Deep + 1.5f, order[1], numbers[order[1]]);
            Vector3Int edge = NeedWall(OpenCells((x, z) => Level(x, z) && distance[x + z * L.W] > 7 && !L.C(x, z).Has(CellFlags.NoSpawn)), "symbol on the deck");
            EntityDef middle = SymbolOnWall(edge, 1.35f, order[2], numbers[order[2]]);
            EntityDef high = SymbolOnWall(gallery, 1.15f, order[3], numbers[order[3]]);

            // the drain gate at the bottom of the first deep pool
            Vector3Int gateWall = PoolWall(exitPool);
            Vector3 inward = LevelBlueprint.DirVector(gateWall.z);
            Vector3 foot = L.Center(gateWall.x, gateWall.y) + inward * (L.cs * 0.5f - 0.16f);
            EntityDef hatch = Add(EntityKind.Exit, "kapak_su", foot, FacingRoom(gateWall.z));
            hatch.x = gateWall.x;
            hatch.z = gateWall.y;
            hatch.dir = gateWall.z;
            hatch.a = 1;
            hatch.init = 2;
            hatch.reach = 2.8f;
            Vector3 along = (gateWall.z & 1) == 0 ? Vector3.forward : Vector3.right;
            EntityDef pad = Add(EntityKind.Keypad, "tus_takimi", foot + along * 1.18f + Vector3.up * 1.0f + inward * 0.13f, FacingRoom(gateWall.z));
            pad.b = code;
            pad.c = hatch.id;
            L.signs.Add(new SignDef
            {
                image = "levha_tahliyekapi", pos = foot + Vector3.up * 2.42f + inward * 0.155f, normal = -inward, size = new Vector2(1.1f, 0.25f), tint = Color.white,
            });
            L.vars["code"] = code;
            L.vars["pad"] = pad.id;
            L.vars["hatch"] = hatch.id;
            L.vars["pump"] = pump.id;

            // second way out, for those who find the crowbar on the gallery
            Vector3Int spareWall = NeedWall(OpenCells((x, z) => Level(x, z) && distance[x + z * L.W] > 12 && !L.C(x, z).Has(CellFlags.NoSpawn)), "spare exit");
            EntityDef spare = SpareExit(spareWall, "kapi_yangin", false, out EntityDef boards);
            Vector3 ledge = L.Center(gallery.x, gallery.y);
            EntityDef crowbar = Pickup(Item.Crowbar, ledge + new Vector3(0.4f, 0.03f, 0.3f), R.Range(0f, 360f));

            Lights(startCell);
            Furnish(startCell, distance);
            WallPaper("l4.still", distance, 5);
            WallPaper("l4.symbols", distance, 6);
            WallPaper("l4.lifeguard", distance, 4);
            Document("l4.team8", L.Center(hidden.x, hidden.y) + new Vector3(0.6f, 0.01f, 0.5f), 80f);
            AnchorIn(hidden, new Vector3(-0.5f, 0f, -0.4f));
            Bags(distance);
            Patina();

            L.waterLevels = new[] { LowWater, MiddleWater, HighWater };
            L.waterInit = 1;
            L.vars["climb"] = 1;
            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = StartYaw(startCell);

            Step(middle.id, "plan.symbol");
            Step(pump.id, "plan.water.high", Item.None, Item.None, 3, 7f);
            Step(high.id, "plan.symbol");
            Step(crowbar.id, "plan.crowbar", Item.None, Item.Crowbar, 0, 0f, true);
            Step(pump.id, "plan.water.low", Item.None, Item.None, 1, 13f);
            Step(deepTwo.id, "plan.symbol");
            Step(deepOne.id, "plan.symbol");
            Step(pad.id, "plan.code", Item.None, Item.None, code);
            Step(hatch.id, "plan.leave");
            Step(boards.id, "plan.boards", Item.Crowbar, Item.None, 0, 0f, true);
            Step(spare.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            Region lair = exitPool;
            Vector2Int nest = lair.pool.position + new Vector2Int(lair.pool.width / 2, lair.pool.height / 2);
            L.spawns.Add(new SpawnDef { creature = "durgun", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f) });
            if (difficulty >= 2 || players >= 5)
            {
                nest = wellPool.pool.position + new Vector2Int(wellPool.pool.width / 2, wellPool.pool.height / 2);
                L.spawns.Add(new SpawnDef { creature = "durgun", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f), a = 1 });
            }
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.None;
            style.casing = Surf.None;
            style.fogColor = new Color(0.50f, 0.68f, 0.66f);
            style.fogDensity = 0.015f;
            style.ambient = new Color(0.020f, 0.026f, 0.026f);
            style.shadowsTint = new Color(0.92f, 1.02f, 1.02f);
            style.highlightsTint = new Color(1f, 1f, 0.97f);
            style.saturation = -4f;
            style.contrast = 10f;
            style.viewDistance = 60f;
            style.wetness = 0.55f;
            style.stain = 0.35f;
            style.caustics = 1f;
            style.reverbRoom = 0.95f;
            style.bounce = 1.5f;
            style.bounceTint = new Color(0.93f, 1f, 0.98f);
            style.exposure = 1.25f;
        }

        // ------------------------------------------------------------------ plan

        void Split(RectInt r)
        {
            const int min = 6;
            bool wide = r.width >= r.height;
            int length = wide ? r.width : r.height;
            if (length < min * 2 || (length <= 13 && R.Chance(0.2f)))
            {
                regions.Add(new Region { rect = r });
                return;
            }
            int cut = R.Range(min, length - min + 1);
            if (wide)
            {
                Split(new RectInt(r.x, r.y, cut, r.height));
                Split(new RectInt(r.x + cut, r.y, r.width - cut, r.height));
            }
            else
            {
                Split(new RectInt(r.x, r.y, r.width, cut));
                Split(new RectInt(r.x, r.y + cut, r.width, r.height - cut));
            }
        }

        void Assign()
        {
            R.Shuffle(regions);
            // the well pool has to touch the outer wall with enough room beside it for the drowned passage
            Region well = null;
            foreach (Region region in regions)
            {
                if (region.rect.yMax == reserve && region.rect.width >= 6 && region.rect.height >= 6)
                {
                    well = region;
                    break;
                }
            }
            Region exit = null;
            foreach (Region region in regions)
            {
                if (region != well && region.rect.width >= 7 && region.rect.height >= 6 || region != well && region.rect.width >= 6 && region.rect.height >= 7)
                {
                    if (exit == null || region.rect.width * region.rect.height > exit.rect.width * exit.rect.height)
                    {
                        exit = region;
                    }
                }
            }
            if (well == null || exit == null)
            {
                throw new GenerationException("no room for the deep pools");
            }
            Set(exit, Kind.Deep, 4.6f);
            Set(well, Kind.Deep, 4.6f);
            regions.Remove(exit);
            regions.Remove(well);
            regions.Insert(0, well);
            regions.Insert(0, exit);
            Kind[] needed = { Kind.Tower, Kind.Pump, Kind.Hall };
            float[] heights = { 6.2f, 4.6f, 3.6f };
            int at = 0;
            foreach (Region region in regions)
            {
                if (region.special)
                {
                    continue;
                }
                if (at < needed.Length)
                {
                    Set(region, needed[at], heights[at]);
                    region.special = needed[at] != Kind.Hall;
                    at++;
                    continue;
                }
                float roll = R.Value;
                region.kind = roll < 0.34f ? Kind.Shallow : roll < 0.68f ? Kind.Canal : roll < 0.84f ? Kind.Hall : Kind.Deep;
                region.ceil = region.kind == Kind.Canal ? 2.9f : region.kind == Kind.Deep ? 4.6f : R.Chance(0.4f) ? 4.6f : 3.6f;
            }
            if (at < needed.Length)
            {
                throw new GenerationException("too few halls");
            }
        }

        static void Set(Region region, Kind kind, float ceil)
        {
            region.kind = kind;
            region.ceil = ceil;
            region.special = true;
        }

        Region First(Kind kind, int skip)
        {
            foreach (Region region in regions)
            {
                if (region.kind == kind && skip-- == 0)
                {
                    return region;
                }
            }
            throw new GenerationException("missing " + kind);
        }

        bool Level(int x, int z) => L.Open(x, z) && L.C(x, z).floor > -0.35f && L.C(x, z).floor < 0.05f && L.C(x, z).ramp == 0;

        void Floor(int x, int z, float y, Surf surf)
        {
            ref Cell c = ref L.C(x, z);
            c.floor = y;
            c.floorSurf = surf;
        }

        void Stair(int x, int z, int up, float bottom, float rise)
        {
            ref Cell c = ref L.C(x, z);
            c.floor = bottom;
            c.rise = rise;
            c.ramp = (byte)(1 + up);
            c.floorSurf = Surf.TileLarge;
            c.flags |= CellFlags.Path;
        }

        void DeepPool(Region region, bool well)
        {
            RectInt r = region.rect;
            var pool = new RectInt(r.x + 1, r.y + 1, r.width - 2, r.height - 2);
            if (well)
            {
                // reaches the outer wall, the passage starts at its foot
                pool = new RectInt(r.x + 1, r.y + 1, r.width - 2, r.height - 1);
            }
            region.pool = pool;
            foreach (Vector2Int cell in pool.allPositionsWithin)
            {
                Floor(cell.x, cell.y, Deep, Surf.Tile);
                L.C(cell.x, cell.y).flags |= CellFlags.Hazard;
            }
            bool along = pool.width >= pool.height;
            bool flip = R.Chance(0.5f);
            int side = along ? pool.yMin : (flip ? pool.xMin : pool.xMax - 1);
            for (int k = 0; k < 2; k++)
            {
                // two flights along the wall, down from the deck
                int x = along ? (flip ? pool.xMax - 1 - k : pool.xMin + k) : side;
                int z = along ? side : pool.yMin + k;
                int up = along ? (flip ? 0 : 2) : 3;
                Stair(x, z, up, Deep * (k + 1) * 0.5f, -Deep * 0.5f);
            }
            if (!well)
            {
                for (int i = 0; i < 4; i++)
                {
                    float px = (i & 1) == 0 ? pool.xMin : pool.xMax;
                    float pz = (i & 2) == 0 ? pool.yMin : pool.yMax;
                    Round(px, pz, 0f, region.ceil, 0.8f);
                }
            }
        }

        void Round(float nodeX, float nodeZ, float floor, float ceil, float width)
        {
            L.columns.Add(new ColumnDef
            {
                pos = new Vector3(nodeX * L.cs, floor, nodeZ * L.cs), size = new Vector3(width, ceil - floor, width), surf = Surf.Tile, baseSurf = Surf.None, round = true,
            });
        }

        void ShallowPool(Region region)
        {
            RectInt r = region.rect;
            int margin = r.width >= 8 && r.height >= 8 && R.Chance(0.5f) ? 2 : 1;
            var pool = new RectInt(r.x + margin, r.y + margin, r.width - margin * 2, r.height - margin * 2);
            region.pool = pool;
            foreach (Vector2Int cell in pool.allPositionsWithin)
            {
                Floor(cell.x, cell.y, Shallow, Surf.Tile);
            }
            Stair(pool.xMin, R.Range(pool.yMin, pool.yMax), 2, Shallow, -Shallow);
            if (pool.width > 2)
            {
                Stair(pool.xMax - 1, R.Range(pool.yMin, pool.yMax), 0, Shallow, -Shallow);
            }
            for (int z = pool.yMin; z <= pool.yMax; z += 2)
            {
                Round(pool.xMin, z, 0f, region.ceil, 0.6f);
                Round(pool.xMax, z, 0f, region.ceil, 0.6f);
            }
        }

        /// <summary>Ankle deep corridors between tiled walls.</summary>
        void Canal(Region region)
        {
            RectInt r = region.rect;
            foreach (Vector2Int cell in r.allPositionsWithin)
            {
                Floor(cell.x, cell.y, -0.3f, Surf.Tile);
            }
            for (int z = r.yMin; z < r.yMax; z++)
            {
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    if (x + 1 < r.xMax)
                    {
                        Edge(x, z, 0, EdgeKind.Wall);
                    }
                    if (z + 1 < r.yMax)
                    {
                        Edge(x, z, 1, EdgeKind.Wall);
                    }
                }
            }
            var seen = new HashSet<Vector2Int>();
            var stack = new Stack<Vector2Int>();
            var at = new Vector2Int(R.Range(r.xMin, r.xMax), R.Range(r.yMin, r.yMax));
            seen.Add(at);
            stack.Push(at);
            var options = new List<int>();
            while (stack.Count > 0)
            {
                at = stack.Peek();
                options.Clear();
                for (int dir = 0; dir < 4; dir++)
                {
                    var next = new Vector2Int(at.x + DX[dir], at.y + DZ[dir]);
                    if (r.Contains(next) && !seen.Contains(next))
                    {
                        options.Add(dir);
                    }
                }
                if (options.Count == 0)
                {
                    stack.Pop();
                    continue;
                }
                int go = R.Pick(options);
                Edge(at.x, at.y, go, R.Chance(0.45f) ? EdgeKind.Arch : EdgeKind.Open);
                var to = new Vector2Int(at.x + DX[go], at.y + DZ[go]);
                seen.Add(to);
                stack.Push(to);
            }
            for (int z = r.yMin; z < r.yMax; z++)
            {
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    for (int dir = 0; dir < 2; dir++)
                    {
                        if (r.Contains(new Vector2Int(x + DX[dir], z + DZ[dir])) && L.E(x, z, dir).kind == EdgeKind.Wall && R.Chance(0.42f))
                        {
                            Edge(x, z, dir, R.Chance(0.5f) ? EdgeKind.Arch : EdgeKind.Open);
                        }
                    }
                }
            }
        }

        void Hall(Region region)
        {
            RectInt r = region.rect;
            for (int z = r.yMin + 2; z < r.yMax - 1; z += 2)
            {
                for (int x = r.xMin + 2; x < r.xMax - 1; x += 2)
                {
                    Round(x, z, 0f, region.ceil, 0.55f);
                }
            }
            for (int i = 0; i < 3; i++)
            {
                int x = R.Range(r.xMin, r.xMax - 1);
                int z = R.Range(r.yMin, r.yMax - 1);
                int dir = R.Range(0, 2);
                Edge(x, z, dir, R.Chance(0.4f) ? EdgeKind.Window : EdgeKind.Wall);
            }
        }

        void JoinRegions()
        {
            var borders = new Dictionary<long, List<Vector3Int>>();
            for (int z = 0; z < L.H; z++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    int a = regionOf[x + z * L.W];
                    for (int dir = 0; dir < 2 && a >= 0; dir++)
                    {
                        int nx = x + DX[dir];
                        int nz = z + DZ[dir];
                        if (!L.Open(nx, nz) || !Level(x, z) || !Level(nx, nz))
                        {
                            continue;
                        }
                        int b = regionOf[nx + nz * L.W];
                        if (b < 0 || b == a)
                        {
                            continue;
                        }
                        long key = Mathf.Min(a, b) * 1000L + Mathf.Max(a, b);
                        if (!borders.TryGetValue(key, out List<Vector3Int> list))
                        {
                            list = new List<Vector3Int>();
                            borders[key] = list;
                        }
                        list.Add(new Vector3Int(x, z, dir));
                    }
                }
            }
            var keys = new List<long>(borders.Keys);
            keys.Sort();
            R.Shuffle(keys);
            var parent = new int[regions.Count];
            for (int i = 0; i < parent.Length; i++)
            {
                parent[i] = i;
            }
            int Root(int i)
            {
                while (parent[i] != i)
                {
                    i = parent[i];
                }
                return i;
            }
            foreach (long key in keys)
            {
                int a = Root((int)(key / 1000));
                int b = Root((int)(key % 1000));
                if (a == b && !R.Chance(0.6f))
                {
                    continue;
                }
                parent[a] = b;
                List<Vector3Int> edges = borders[key];
                Vector3Int pick = edges[R.Range(0, edges.Count)];
                Edge(pick.x, pick.y, pick.z, R.Chance(0.75f) ? EdgeKind.Arch : EdgeKind.Open);
                if (edges.Count > 3 && R.Chance(0.4f))
                {
                    Vector3Int view = edges[R.Range(0, edges.Count)];
                    if (view != pick)
                    {
                        Edge(view.x, view.y, view.z, EdgeKind.Window);
                    }
                }
            }
        }

        Vector2Int DryCell(Region region)
        {
            for (int i = 0; i < 60; i++)
            {
                Vector2Int cell = R.Pick(region.room.cells);
                if (Level(cell.x, cell.y))
                {
                    return cell;
                }
            }
            throw new GenerationException("no dry cell");
        }

        // ------------------------------------------------------------------ special places

        /// <summary>Control room above the highest water level, reached by a flight of steps.</summary>
        EntityDef PumpRoom(Region region, Vector2Int start)
        {
            RectInt r = region.rect;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                bool left = R.Chance(0.5f);
                bool low = R.Chance(0.5f);
                var rect = new RectInt(left ? r.xMin : r.xMax - 3, low ? r.yMin : r.yMax - 2, 3, 2);
                int stairX = left ? rect.xMax : rect.xMin - 1;
                int stairZ = low ? rect.yMin : rect.yMax - 1;
                int up = left ? 2 : 0;
                var used = new List<Vector2Int>();
                foreach (Vector2Int cell in rect.allPositionsWithin)
                {
                    used.Add(cell);
                }
                used.Add(new Vector2Int(stairX, stairZ));
                bool clear = true;
                foreach (Vector2Int cell in used)
                {
                    for (int dir = 0; dir < 4; dir++)
                    {
                        // no doorway of the region may end up below the platform
                        int nx = cell.x + DX[dir];
                        int nz = cell.y + DZ[dir];
                        clear &= !L.Open(nx, nz) || regionOf[nx + nz * L.W] == regionOf[cell.x + cell.y * L.W] || !Walkable(L.Kind(cell.x, cell.y, dir));
                    }
                }
                if (!clear)
                {
                    continue;
                }
                foreach (Vector2Int cell in rect.allPositionsWithin)
                {
                    region.room.cells.Remove(cell);
                }
                Room room = Carve("pompa", rect, Surf.TileDirty, Surf.TileDirty, Surf.ConcreteDark, Raised, Raised + 2.7f, CellFlags.NoSpawn);
                Border(rect);
                Stair(stairX, stairZ, up, 0f, Raised);
                L.C(stairX, stairZ).ceil = Raised + 2.7f;
                int entry = LevelBlueprint.Opposite(up);
                Edge(stairX, stairZ, up, EdgeKind.Arch, 1);
                Edge(stairX, stairZ, low ? 1 : 3, EdgeKind.Wall);
                L.columns.RemoveAll(column => column.pos.x > (rect.xMin - 1.3f) * L.cs && column.pos.x < (rect.xMax + 1.3f) * L.cs
                    && column.pos.z > (rect.yMin - 0.4f) * L.cs && column.pos.z < (rect.yMax + 0.4f) * L.cs);
                int back = low ? 3 : 1;
                EntityDef pump = AddAtWall(EntityKind.Pump, "pompa_konsolu", new Vector3Int(rect.xMin + 1, stairZ, back), 0f, 0f, 1f, 0.03f);
                pump.init = 2;
                Vector3Int outer = new Vector3Int(stairX, stairZ, back);
                Sign("levha_pompa", outer.x, outer.y, outer.z, 0f, 2.6f, new Vector2(1.0f, 0.25f));
                Paper("l4.pumps", new List<Vector2Int> { new Vector2Int(rect.xMin, stairZ), new Vector2Int(rect.xMax - 1, stairZ) }, 1f);
                Vector3Int tapeWall = NeedWall(room.cells, "tape");
                TapeOn("l4.tape", tapeWall, "masa", 0.632f);
                Vector3Int? wall = FindWall(room.cells);
                if (wall != null)
                {
                    PutAtWall("pompa", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 0f, 1f, 0.1f, 0, 90f);
                }
                byte light = Zone(Warm, 1f, Flicker.Nervous, 0, L.Center(rect.xMin + 1, rect.yMin));
                Vector3 top = L.Center(rect.xMin + 1, rect.yMin) + new Vector3(0f, 2.7f, L.cs * 0.5f);
                Tube(top, true, light, 2.2f, 10f);
                L.vars["pumpEntry"] = entry;
                if (Distances(start)[stairX + stairZ * L.W] < 0)
                {
                    throw new GenerationException("pump room is cut off");
                }
                return pump;
            }
            throw new GenerationException("no pump room");
        }

        /// <summary>Tall hall with a ledge that can only be reached when the water is high. Returns a wall on the ledge.</summary>
        Vector3Int Tower(Region region)
        {
            RectInt r = region.rect;
            var pool = new RectInt(r.x + 1, r.y + 1, r.width - 2, r.height - 2);
            region.pool = pool;
            foreach (Vector2Int cell in pool.allPositionsWithin)
            {
                Floor(cell.x, cell.y, Shallow, Surf.Tile);
            }
            Stair(pool.xMin, pool.yMin, 2, Shallow, -Shallow);
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int side = R.Range(0, 4);
                bool vertical = (side & 1) == 0;
                int length = vertical ? r.height : r.width;
                int from = R.Range(1, length - 3);
                var cells = new List<Vector2Int>();
                for (int k = 0; k < 3; k++)
                {
                    int x = vertical ? (side == 0 ? r.xMax - 1 : r.xMin) : r.xMin + from + k;
                    int z = vertical ? r.yMin + from + k : (side == 1 ? r.yMax - 1 : r.yMin);
                    cells.Add(new Vector2Int(x, z));
                }
                bool clear = true;
                foreach (Vector2Int cell in cells)
                {
                    clear &= L.Kind(cell.x, cell.y, side) == EdgeKind.Wall && Level(cell.x, cell.y);
                }
                if (!clear)
                {
                    continue;
                }
                foreach (Vector2Int cell in cells)
                {
                    Floor(cell.x, cell.y, Raised, Surf.TileLarge);
                    L.C(cell.x, cell.y).flags = CellFlags.NoSpawn;
                }
                Vector2Int middle = cells[1];
                for (int i = 0; i < 2; i++)
                {
                    // slim columns carry nothing in front of the ledge
                    Vector3 c = L.Center(cells[i * 2].x, cells[i * 2].y);
                    Vector3 front = c - LevelBlueprint.DirVector(side) * (L.cs * 0.5f + 0.35f);
                    Round(front.x / L.cs, front.z / L.cs, 0f, region.ceil, 0.5f);
                }
                byte light = Zone(Teal, 0.9f, Flicker.Pulse, 0, L.Center(middle.x, middle.y));
                Lamp(LampKind.Bulb, L.Center(middle.x, middle.y) + Vector3.up * 2.4f, 0f, new Vector2(0.4f, 0.4f), 1.5f, 9f, light);
                return new Vector3Int(middle.x, middle.y, side);
            }
            throw new GenerationException("no ledge");
        }

        /// <summary>A flooded passage behind the outer wall: down the pit, along, and up into a dry room.</summary>
        Vector2Int Drowned(Region well)
        {
            RectInt pool = well.pool;
            int row = pool.yMax;                // first row behind the wall
            int need = 11;
            bool right = pool.center.x < L.W * 0.5f;
            int x0 = right ? pool.xMax - 2 : pool.xMin + 1;
            int step = right ? 1 : -1;
            int end = x0 + step * need;
            if (end < 1 || end > L.W - 2)
            {
                right = !right;
                step = -step;
                x0 = right ? pool.xMax - 2 : pool.xMin + 1;
                end = x0 + step * need;
                if (end < 1 || end > L.W - 2)
                {
                    throw new GenerationException("no room for the drowned passage");
                }
            }
            Floor(x0, row - 1, Pit, Surf.TileDirty);
            Floor(x0, row - 2, L.C(x0, row - 2).ramp == 0 ? Pit : L.C(x0, row - 2).floor, Surf.TileDirty);
            for (int k = 0; k <= need; k++)
            {
                int x = x0 + step * k;
                bool stair = k >= 6 && k < 10;
                bool room = k >= 10;
                float floor = room ? Raised : stair ? Pit + (k - 6) * 1.7375f : Pit;
                float ceil = room ? Raised + 2.6f : stair ? floor + 4.3f : Pit + 2.35f;
                Carve(room ? "gizli" : "gecit", new RectInt(x, row, 1, 1), room ? Surf.TileDirty : Surf.Tile, room ? Surf.PlasterBroken : Surf.TileDirty,
                    Surf.ConcreteDark, floor, ceil, room ? CellFlags.NoSpawn | CellFlags.Secret : CellFlags.Water | CellFlags.NoSpawn);
                for (int dir = 0; dir < 4; dir++)
                {
                    Edge(x, row, dir, EdgeKind.Wall);
                }
                if (stair)
                {
                    ref Cell c = ref L.C(x, row);
                    c.ramp = (byte)(1 + (right ? 0 : 2));
                    c.rise = 1.7375f;
                }
            }
            for (int k = 0; k < need; k++)
            {
                Edge(x0 + step * k, row, right ? 0 : 2, EdgeKind.Open);
            }
            Edge(x0, row, 3, EdgeKind.Arch, 0);
            byte glow = Zone(Teal, 0.7f, Flicker.Pulse, 0, L.Center(x0, row));
            Lamp(LampKind.Bulb, L.Center(x0 + step * 2, row) + Vector3.up * 1.6f, 0f, new Vector2(0.2f, 0.2f), 0.9f, 8f, glow);
            Lamp(LampKind.Bulb, L.Center(x0 + step * 7, row) + Vector3.up * 3f, 0f, new Vector2(0.2f, 0.2f), 1.0f, 9f, glow);
            return new Vector2Int(end, row);
        }

        /// <summary>A wall under the deck at the foot of a deep pool.</summary>
        Vector3Int PoolWall(Region region)
        {
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in region.pool.allPositionsWithin)
            {
                Cell c = L.C(cell.x, cell.y);
                if (c.ramp != 0 || c.floor < Deep - 0.1f || !Free(cell.x, cell.y, 4))
                {
                    continue;
                }
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    if (L.Open(nx, nz) && L.C(nx, nz).floor > -0.1f && L.C(nx, nz).ramp == 0 && Free(cell.x, cell.y, dir))
                    {
                        options.Add(new Vector3Int(cell.x, cell.y, dir));
                    }
                }
            }
            if (options.Count == 0)
            {
                throw new GenerationException("no wall in the pool");
            }
            Vector3Int pick = R.Pick(options);
            UseAll(pick.x, pick.y);
            return pick;
        }

        EntityDef SymbolAt(Vector3Int wall, float y, int order, int digit)
        {
            Vector3 d = LevelBlueprint.DirVector(wall.z);
            Vector3 pos = L.Center(wall.x, wall.y) + d * (L.cs * 0.5f - 0.02f);
            pos.y = y;
            return SymbolEntity(pos, wall, order, digit);
        }

        EntityDef SymbolOnWall(Vector3Int wall, float y, int order, int digit)
        {
            Use(wall.x, wall.y, wall.z);
            return SymbolEntity(OnWall(wall.x, wall.y, wall.z, 0f, y, 0.02f), wall, order, digit);
        }

        EntityDef SymbolEntity(Vector3 pos, Vector3Int wall, int order, int digit)
        {
            EntityDef symbol = Add(EntityKind.Symbol, "", pos, FacingRoom(wall.z));
            symbol.x = wall.x;
            symbol.z = wall.y;
            symbol.dir = wall.z;
            symbol.b = digit;
            symbol.c = order + 1;
            symbol.text = "digit";
            symbol.reach = 3.4f;
            return symbol;
        }

        // ------------------------------------------------------------------ light and things

        void Lights(Vector2Int start)
        {
            int dark = 1 + difficulty;
            foreach (Region region in regions)
            {
                RectInt r = region.rect;
                bool home = r.Contains(start);
                bool dim = !home && dark > 0 && !region.special && R.Chance(0.35f);
                dark -= dim ? 1 : 0;
                float roll = R.Value;
                Flicker flicker = home || roll < 0.8f ? Flicker.Steady : roll < 0.93f ? Flicker.Nervous : Flicker.Dying;
                byte zone = Zone(Color.Lerp(White, R.Chance(0.3f) ? Teal : Warm, R.Value * 0.35f), dim ? 0.12f : R.Range(0.85f, 1.1f), flicker, 0,
                    L.Center(r.x + r.width / 2, r.y + r.height / 2));
                bool rotate = r.width > r.height;
                for (int z = r.yMin; z < r.yMax; z++)
                {
                    for (int x = r.xMin; x < r.xMax; x++)
                    {
                        if (!L.Open(x, z) || L.C(x, z).Has(CellFlags.NoSpawn) || (x - r.xMin) % 2 != 1 || (z - r.yMin) % 2 != 1)
                        {
                            continue;
                        }
                        bool tall = L.C(x, z).ceil > 4f;
                        Panel(x, z, zone, tall ? 3.4f : 2.1f, rotate, tall ? 13f : 9.5f);
                    }
                }
                if (region.kind == Kind.Deep || region.kind == Kind.Tower)
                {
                    byte under = Zone(Teal, 1f, Flicker.Steady, 0, L.Center(r.x + r.width / 2, r.y + r.height / 2));
                    float y = region.kind == Kind.Deep ? -1.5f : -0.5f;
                    for (int i = 0; i < 4; i++)
                    {
                        float px = Mathf.Lerp(region.pool.xMin + 0.25f, region.pool.xMax - 0.25f, (i & 1) == 0 ? 0f : 1f) * L.cs;
                        float pz = Mathf.Lerp(region.pool.yMin + 0.25f, region.pool.yMax - 0.25f, (i & 2) == 0 ? 0f : 1f) * L.cs;
                        Lamp(LampKind.Bulb, new Vector3(px, y, pz), 0f, new Vector2(0.2f, 0.2f), region.kind == Kind.Deep ? 2.2f : 0.9f, 11f, under);
                    }
                }
            }
        }

        void Furnish(Vector2Int start, int[] distance)
        {
            List<Vector2Int> deck = OpenCells((x, z) => Level(x, z) && L.C(x, z).floor > -0.05f && !L.C(x, z).Has(CellFlags.NoSpawn) && !L.C(x, z).Has(CellFlags.Path));
            Along(deck, "sezlong", 6, 0.1f, 180f);
            Along(deck, "plastik_sandalye", 7, 0.15f, 0f);
            Along(deck, "havuz_merdiveni", 2, 0.1f, 0f);
            Along(deck, "bust", 3, 0.1f, 0f);
            Along(deck, "saksi", 6, 0.12f, 0f);
            Scatter(deck, "can_simidi", 6, 1.1f, 1f, PropDef.NoCollide);
            for (int i = 0; i < 5; i++)
            {
                Vector2Int cell = R.Pick(deck);
                Put("ordek", L.Center(cell.x, cell.y) + Jitter(1.1f), R.Range(0f, 360f), 1f, PropDef.Drift | PropDef.NoCollide);
            }
            Vector2Int odd = R.Pick(deck);
            if (Free(odd.x, odd.y, 4))
            {
                Put("flamingo", L.Center(odd.x, odd.y), R.Range(0f, 360f), 1f, PropDef.Drift);
                Use(odd.x, odd.y, 4);
            }
            Hides(deck, "dolap_tek", 4 + players / 3);
            string[] plates = { "levha_kosma", "levha_derin", "levha_soyunma", "levha_dus", "derinlik_1", "derinlik_2" };
            foreach (string plate in plates)
            {
                Vector3Int? wall = FindWall(deck);
                if (wall != null)
                {
                    bool depth = plate.StartsWith("derinlik");
                    Sign(plate, wall.Value.x, wall.Value.y, wall.Value.z, 0f, depth ? 0.5f : 1.9f, depth ? new Vector2(0.6f, 0.3f) : new Vector2(0.9f, plate.Length > 11 ? 0.22f : 0.4f));
                    Use(wall.Value.x, wall.Value.y, wall.Value.z);
                }
            }
            foreach (Region region in regions)
            {
                if (region.kind != Kind.Deep)
                {
                    continue;
                }
                Vector3Int? wall = null;
                foreach (Vector2Int cell in region.pool.allPositionsWithin)
                {
                    for (int dir = 0; dir < 4 && wall == null; dir++)
                    {
                        int nx = cell.x + DX[dir];
                        int nz = cell.y + DZ[dir];
                        if (L.C(cell.x, cell.y).ramp == 0 && Free(cell.x, cell.y, dir) && L.Open(nx, nz) && L.C(nx, nz).floor > -0.1f && L.C(nx, nz).ramp == 0 && R.Chance(0.2f))
                        {
                            wall = new Vector3Int(cell.x, cell.y, dir);
                        }
                    }
                }
                if (wall != null)
                {
                    Vector3 d = LevelBlueprint.DirVector(wall.Value.z);
                    Vector3 pos = L.Center(wall.Value.x, wall.Value.y) + d * (L.cs * 0.5f - 0.012f);
                    pos.y = -0.42f;
                    L.signs.Add(new SignDef { image = "derinlik_3", pos = pos, normal = -d, size = new Vector2(0.6f, 0.3f), tint = Color.white });
                }
            }
        }

        void Along(List<Vector2Int> cells, string key, int count, float gap, float turn)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                PutAtWall(key, wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.6f, 0.6f), 0f, 1f, gap, PropDef.Drift, turn + R.Range(-14f, 14f));
            }
        }

        void WallPaper(string text, int[] distance, int near)
        {
            Vector3Int wall = NeedWall(OpenCells((x, z) => distance[x + z * L.W] >= near && Level(x, z) && !L.C(x, z).Has(CellFlags.NoSpawn)), "paper " + text);
            Use(wall.x, wall.y, wall.z);
            Document(text, OnWall(wall.x, wall.y, wall.z, 0.2f, 1.66f, 0.01f), FacingRoom(wall.z), 1).dir = wall.z;
        }

        /// <summary>Supplies lie on dry steps, benches and the raised places.</summary>
        void Bags(int[] distance)
        {
            int count = SupplyCount(1.3f);
            List<Vector2Int> cells = OpenCells((x, z) => distance[x + z * L.W] >= 2 && Level(x, z) && L.C(x, z).floor > -0.05f && !L.C(x, z).Has(CellFlags.NoSpawn));
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                Item item = i == 0 ? Item.LifeVest : i < 3 ? Item.Battery : Supply();
                Pickup(item, OnWall(wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.8f, 0.8f), 0.01f, 0.28f), R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
                Use(wall.Value.x, wall.Value.y, wall.Value.z);
            }
        }

        void Patina()
        {
            foreach (Vector2Int cell in OpenCells((x, z) => !L.C(x, z).Has(CellFlags.NoSpawn)))
            {
                Cell c = L.C(cell.x, cell.y);
                for (int dir = 0; dir < 4 && c.ramp == 0; dir++)
                {
                    if (SolidWall(cell.x, cell.y, dir) && R.Chance(0.05f))
                    {
                        MarkWall(R.Chance(0.6f) ? Mould : Drip, cell.x, cell.y, dir, R.Range(-0.6f, 0.6f), R.Range(0.5f, 2.2f), R.Range(0.9f, 1.8f), R.Range(0.25f, 0.55f));
                    }
                }
                if (R.Chance(0.04f) && c.ramp == 0)
                {
                    MarkFloor(R.Chance(0.5f) ? Hands : Mould, L.Center(cell.x, cell.y) + Jitter(0.8f), R.Range(0.7f, 1.4f), R.Range(0.3f, 0.6f));
                }
            }
        }
    }
}
