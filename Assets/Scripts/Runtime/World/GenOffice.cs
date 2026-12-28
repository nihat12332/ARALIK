using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 1, the endless office. Stopped clocks give the lift code, the lift needs power, the fire stairs are boarded up.</summary>
    public sealed class GenOffice : SharedGenerator
    {
        public const int LiftCircuit = 1, WetCircuit = 2;
        const float Height = 2.76f;

        enum Pattern { Maze, Pillars, Cubicles, Offices, Halls, Hall }

        sealed class Region
        {
            public RectInt rect;
            public Pattern pattern;
            public Room room;
            public byte zone;
            public bool dark;
            public bool reserved;
        }

        readonly List<Region> regions = new List<Region>();
        int[] regionOf;

        static readonly Color Warm = new Color(1f, 0.90f, 0.62f);
        static readonly Color Pale = new Color(0.96f, 0.97f, 0.82f);
        static readonly Color Sick = new Color(0.86f, 0.96f, 0.66f);

        protected override void Build()
        {
            int size = endless ? 26 : 32 + difficulty * 2 + Mathf.Min(players, 4) * 2;
            Begin(size, size, 3f);
            LevelStyle style = L.style;
            style.baseboard = Surf.Parquet;
            style.baseboardHeight = 0.10f;
            style.casing = Surf.Parquet;
            style.casingWidth = 0.07f;
            style.fogColor = new Color(0.62f, 0.53f, 0.30f);
            style.fogDensity = 0.020f;
            style.ambient = new Color(0.016f, 0.014f, 0.009f);
            style.shadowsTint = new Color(0.98f, 1.0f, 0.90f);
            style.highlightsTint = new Color(1.0f, 0.985f, 0.93f);
            style.saturation = -6f;
            style.contrast = 12f;
            style.viewDistance = 48f;
            style.wetness = 0.10f;
            style.stain = 0.85f;
            style.reverbRoom = 0.22f;
            style.bounceTint = new Color(1f, 0.93f, 0.72f);
            style.bounce = 1.7f;
            style.exposure = 1.75f;

            Split(new RectInt(1, 1, size - 2, size - 2));
            regionOf = new int[L.W * L.H];
            System.Array.Fill(regionOf, -1);
            for (int i = 0; i < regions.Count; i++)
            {
                Region region = regions[i];
                region.room = Carve("ofis", region.rect, Surf.OfficeCarpet, Surf.OfficeWall, Surf.OfficeCeiling, 0f, Height);
                foreach (Vector2Int cell in region.room.cells)
                {
                    regionOf[cell.x + cell.y * L.W] = i;
                }
            }
            foreach (Region region in regions)
            {
                Border(region.rect);
                region.pattern = Choose(region.rect);
                Fill(region);
            }
            JoinRegions();

            // the entrance is an ordinary spot in the middle of nowhere
            Region first = regions[R.Range(0, regions.Count)];
            Vector2Int startCell = first.room.Middle;
            ConnectAll(startCell, (x, z, dir) => true);
            int[] distance = Distances(startCell);

            Lift(distance, out EntityDef lift, out EntityDef pad);
            distance = Distances(startCell);
            Closet(distance, out EntityDef closetDoor, out EntityDef breaker);
            distance = Distances(startCell);
            List<EntityDef> clocks = Clocks(distance, startCell);
            EntityDef stairs = Stairs(distance, out EntityDef boards);
            Secret(distance, startCell, out EntityDef passage, out Vector2Int hidden);
            Lighting(startCell);
            WetCarpet(distance, startCell);
            ShiftingWalls(startCell);
            Furnish(startCell, distance);

            // key somewhere far from its door
            EntityDef keyBox = KeyCabinet(distance, closetDoor);
            Papers(distance, startCell, hidden);
            EntityDef crowbar = Pickup(Item.Crowbar, L.Center(hidden.x, hidden.y) + new Vector3(0.7f, 0.05f, 0.3f), 35f);
            EntityDef anchor = Add(EntityKind.Anchor, "capa", L.Center(hidden.x, hidden.y) + new Vector3(-0.6f, 0f, -0.4f), 20f);
            Supplies(distance, startCell);
            Signs(distance, startCell);
            Decay();

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = StartYaw(startCell);
            L.vars["breaker"] = breaker.id;
            L.vars["pad"] = pad.id;
            L.vars["lift"] = lift.id;
            L.vars["passage"] = passage.id;
            L.vars["anchor"] = anchor.id;

            Step(keyBox.id, "plan.key", Item.None, Item.Key);
            Step(closetDoor.id, "plan.unlock", Item.Key);
            Step(breaker.id, "plan.power");
            foreach (EntityDef clock in clocks)
            {
                Step(clock.id, "plan.clock");
            }
            Step(pad.id, "plan.code", Item.None, Item.None, pad.b);
            Step(lift.id, "plan.leave");
            Step(crowbar.id, "plan.crowbar", Item.None, Item.Crowbar, 0, 0f, true);
            Step(boards.id, "plan.boards", Item.Crowbar, Item.None, 0, 0f, true);
            Step(stairs.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            Vector2Int nest = FarCell(distance, startCell, 0.62f);
            L.spawns.Add(new SpawnDef { creature = "dinleyen", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f) });
            if (difficulty >= 2 || players >= 5)
            {
                Vector2Int second = FarCell(distance, startCell, 0.45f);
                L.spawns.Add(new SpawnDef { creature = "dinleyen", pos = L.Center(second.x, second.y), yaw = R.Range(0f, 360f), a = 1 });
            }
        }

        // ------------------------------------------------------------------ plan of the floor

        void Split(RectInt r)
        {
            const int min = 5;
            bool wide = r.width >= r.height;
            int length = wide ? r.width : r.height;
            if (length < min * 2 || (length <= 10 && R.Chance(0.25f)))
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

        Pattern Choose(RectInt r)
        {
            int area = r.width * r.height;
            float roll = R.Value;
            if (area >= 48 && roll < 0.12f)
            {
                return Pattern.Hall;
            }
            if (r.width >= 6 && r.height >= 6 && roll < 0.36f)
            {
                return Pattern.Offices;
            }
            if (roll < 0.45f)
            {
                return Pattern.Cubicles;
            }
            if (roll < 0.62f)
            {
                return Pattern.Pillars;
            }
            return roll < 0.74f ? Pattern.Halls : Pattern.Maze;
        }

        void Fill(Region region)
        {
            RectInt r = region.rect;
            switch (region.pattern)
            {
                case Pattern.Maze: Maze(r); break;
                case Pattern.Pillars: Pillars(r, 2, 0.42f, true); break;
                case Pattern.Cubicles: Cubicles(r); break;
                case Pattern.Offices: Offices(r); break;
                case Pattern.Halls: Halls(r); break;
                case Pattern.Hall:
                    foreach (Vector2Int cell in region.room.cells)
                    {
                        L.C(cell.x, cell.y).ceil = 3.9f;
                    }
                    Pillars(r, 3, 0.62f, false);
                    break;
            }
        }

        void Maze(RectInt r)
        {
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
            var visited = new HashSet<Vector2Int>();
            var stack = new Stack<Vector2Int>();
            var at = new Vector2Int(R.Range(r.xMin, r.xMax), R.Range(r.yMin, r.yMax));
            visited.Add(at);
            stack.Push(at);
            var options = new List<int>();
            while (stack.Count > 0)
            {
                at = stack.Peek();
                options.Clear();
                for (int dir = 0; dir < 4; dir++)
                {
                    var next = new Vector2Int(at.x + DX[dir], at.y + DZ[dir]);
                    if (r.Contains(next) && !visited.Contains(next))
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
                Edge(at.x, at.y, go, R.Chance(0.16f) ? EdgeKind.Arch : EdgeKind.Open, 1);
                var to = new Vector2Int(at.x + DX[go], at.y + DZ[go]);
                visited.Add(to);
                stack.Push(to);
            }
            for (int z = r.yMin; z < r.yMax; z++)
            {
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    for (int dir = 0; dir < 2; dir++)
                    {
                        var next = new Vector2Int(x + DX[dir], z + DZ[dir]);
                        if (r.Contains(next) && L.E(x, z, dir).kind == EdgeKind.Wall && R.Chance(0.40f))
                        {
                            Edge(x, z, dir, R.Chance(0.2f) ? EdgeKind.Arch : EdgeKind.Open);
                        }
                    }
                }
            }
        }

        void Pillars(RectInt r, int step, float width, bool screens)
        {
            for (int z = r.yMin + 1; z < r.yMax; z++)
            {
                for (int x = r.xMin + 1; x < r.xMax; x++)
                {
                    if ((x - r.xMin) % step != 0 || (z - r.yMin) % step != 0 || R.Chance(0.12f))
                    {
                        continue;
                    }
                    float height = L.C(x, z).ceil;
                    L.columns.Add(new ColumnDef
                    {
                        pos = new Vector3(x * L.cs, 0f, z * L.cs), size = new Vector3(width, height, width),
                        surf = Surf.OfficeWall, baseSurf = Surf.Parquet,
                    });
                }
            }
            if (!screens)
            {
                return;
            }
            int count = Mathf.RoundToInt(r.width * r.height / 4.2f);
            for (int i = 0; i < count; i++)
            {
                int dir = R.Range(0, 2);
                int length = R.Range(1, 4);
                int x = R.Range(r.xMin, r.xMax);
                int z = R.Range(r.yMin, r.yMax);
                for (int k = 0; k < length; k++)
                {
                    int cx = dir == 0 ? x : x + k;
                    int cz = dir == 0 ? z + k : z;
                    var a = new Vector2Int(cx, cz);
                    var b = new Vector2Int(cx + DX[dir], cz + DZ[dir]);
                    if (r.Contains(a) && r.Contains(b))
                    {
                        Edge(cx, cz, dir, EdgeKind.Wall);
                    }
                }
            }
        }

        void Cubicles(RectInt r)
        {
            bool alongX = r.width >= r.height;
            int a0 = alongX ? r.xMin : r.yMin;
            int a1 = alongX ? r.xMax : r.yMax;
            int b0 = alongX ? r.yMin : r.xMin;
            int b1 = alongX ? r.yMax : r.xMax;
            for (int b = b0 + 1; b + 1 < b1; b += 3)
            {
                for (int a = a0 + 1; a < a1 - 1; a++)
                {
                    int x = alongX ? a : b;
                    int z = alongX ? b : a;
                    // spine between two rows of desks, short walls on both sides of every seat
                    if (b + 1 < b1 - 0)
                    {
                        Edge(x, z, alongX ? 1 : 0, EdgeKind.Half);
                    }
                    if (a + 1 < a1 - 1)
                    {
                        Edge(x, z, alongX ? 0 : 1, EdgeKind.Half);
                        int x2 = alongX ? a : b + 1;
                        int z2 = alongX ? b + 1 : a;
                        if (b + 1 < b1)
                        {
                            Edge(x2, z2, alongX ? 0 : 1, EdgeKind.Half);
                        }
                    }
                }
            }
        }

        void Offices(RectInt r)
        {
            bool alongX = r.width >= r.height;
            int span = alongX ? r.height : r.width;
            int length = alongX ? r.width : r.height;
            int hall = R.Range(2, span - 2);
            for (int side = 0; side < 2; side++)
            {
                int from = side == 0 ? 0 : hall + 1;
                int to = side == 0 ? hall : span;
                int a = 0;
                while (a < length)
                {
                    int wide = Mathf.Min(length - a, R.Range(2, 4));
                    if (length - a - wide == 1)
                    {
                        wide++;
                    }
                    var room = alongX
                        ? new RectInt(r.xMin + a, r.yMin + from, wide, to - from)
                        : new RectInt(r.xMin + from, r.yMin + a, to - from, wide);
                    Border(room);
                    int at = a + R.Range(0, wide);
                    int x = alongX ? r.xMin + at : r.xMin + (side == 0 ? hall - 1 : hall + 1);
                    int z = alongX ? r.yMin + (side == 0 ? hall - 1 : hall + 1) : r.yMin + at;
                    int dir = alongX ? (side == 0 ? 1 : 3) : (side == 0 ? 0 : 2);
                    if (R.Chance(0.72f))
                    {
                        doorways.Add(new Vector3Int(x, z, dir));
                    }
                    Edge(x, z, dir, EdgeKind.Door);
                    // some offices look out into the corridor
                    if (wide > 1 && R.Chance(0.45f))
                    {
                        int other = at == a ? a + 1 : a;
                        int wx = alongX ? r.xMin + other : x;
                        int wz = alongX ? z : r.yMin + other;
                        Edge(wx, wz, dir, EdgeKind.Window);
                    }
                    rooms.Add(room);
                    a += wide;
                }
            }
        }

        readonly List<Vector3Int> doorways = new List<Vector3Int>();
        readonly List<RectInt> rooms = new List<RectInt>();

        void Halls(RectInt r)
        {
            bool alongX = r.width >= r.height;
            int lanes = alongX ? r.height : r.width;
            int length = alongX ? r.width : r.height;
            for (int lane = 0; lane + 1 < lanes; lane++)
            {
                int gap = R.Range(0, length);
                int gap2 = R.Range(0, length);
                for (int a = 0; a < length; a++)
                {
                    if (a == gap || (a == gap2 && lane % 2 == 0))
                    {
                        continue;
                    }
                    int x = alongX ? r.xMin + a : r.xMin + lane;
                    int z = alongX ? r.yMin + lane : r.yMin + a;
                    Edge(x, z, alongX ? 1 : 0, EdgeKind.Wall);
                }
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
                        if (!L.Open(x + DX[dir], z + DZ[dir]))
                        {
                            continue;
                        }
                        int b = regionOf[x + DX[dir] + (z + DZ[dir]) * L.W];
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
                bool needed = a != b;
                if (!needed && !R.Chance(0.55f))
                {
                    continue;
                }
                parent[a] = b;
                List<Vector3Int> edges = borders[key];
                int at = R.Range(0, edges.Count);
                int run = R.Chance(0.35f) ? R.Range(2, 4) : 1;
                EdgeKind kind = run > 1 ? EdgeKind.Open : R.Chance(0.5f) ? EdgeKind.Arch : EdgeKind.Open;
                int style = R.Range(0, 2);
                for (int k = 0; k < run && at + k < edges.Count; k++)
                {
                    Vector3Int e = edges[at + k];
                    if (k > 0 && (Mathf.Abs(e.x - edges[at + k - 1].x) + Mathf.Abs(e.y - edges[at + k - 1].y) > 1
                        || e.z != edges[at].z))
                    {
                        break;
                    }
                    Edge(e.x, e.y, e.z, kind, style);
                }
            }
        }

        // ------------------------------------------------------------------ objective rooms

        void Lift(int[] distance, out EntityDef lift, out EntityDef pad)
        {
            Vector3Int niche = PickNiche(distance, 0.72f, 1f, "lift");
            var cell = new Vector2Int(niche.x, niche.y);
            int dir = niche.z;
            Enclose(cell, dir, "asansor", Surf.MetalOld, Surf.MetalPainted, Surf.MetalPainted, Height, EdgeKind.Door, 2);
            var outside = new Vector2Int(cell.x + DX[dir], cell.y + DZ[dir]);
            Vector3 centre = L.Center(cell.x, cell.y);
            float yaw = LevelBlueprint.YawOf(dir);
            Vector3 forward = LevelBlueprint.DirVector(dir);
            Put("asansor_kabin", centre + forward * 0.36f, yaw, 1f, PropDef.NoShadow);
            UseAll(cell.x, cell.y);
            lift = Add(EntityKind.Exit, "", EdgePoint(cell.x, cell.y, dir), yaw);
            lift.x = cell.x;
            lift.z = cell.y;
            lift.dir = dir;
            lift.reach = 2.6f;
            int back = LevelBlueprint.Opposite(dir);
            Use(outside.x, outside.y, back);
            L.C(outside.x, outside.y).flags |= CellFlags.Path;
            byte light = Zone(new Color(0.92f, 0.97f, 1f), 0.9f, Flicker.Steady, LiftCircuit, centre);
            Lamp(LampKind.Bulb, centre + forward * 0.3f + Vector3.up * 2.2f, 0f, new Vector2(0.5f, 0.5f), 0.55f, 7f, light);
            pad = Add(EntityKind.Keypad, "tus_takimi", OnWall(outside.x, outside.y, back, 0.92f, 1.05f, 0.022f), FacingRoom(back));
            pad.c = lift.id;
            Sign("levha_asansor", outside.x, outside.y, back, 0f, 2.34f, new Vector2(0.9f, 0.22f));
            L.vars["liftCell"] = cell.x + cell.y * L.W;
        }

        void Closet(int[] distance, out EntityDef door, out EntityDef breaker)
        {
            Vector3Int niche = PickNiche(distance, 0.3f, 0.75f, "closet");
            var cell = new Vector2Int(niche.x, niche.y);
            int dir = niche.z;
            Enclose(cell, dir, "elektrik", Surf.ConcreteDirty, Surf.ConcreteWall, Surf.ConcreteDark, 2.6f, EdgeKind.Door, 0);
            door = Door(cell.x, cell.y, dir, "kapi_celik", 1);
            int back = LevelBlueprint.Opposite(dir);
            Sign("levha_elektrik", cell.x + DX[dir], cell.y + DZ[dir], back, 0f, 2.28f, new Vector2(0.62f, 0.2f));
            breaker = AddAtWall(EntityKind.Breakers, "elektrik_panosu", new Vector3Int(cell.x, cell.y, back), 0f, 0.55f);
            breaker.a = 1;
            int side = (dir + 1) & 3;
            PutAtWall("pano_gri", cell.x, cell.y, side, 0.3f, 1.2f, 1f, 0.01f, PropDef.NoCollide);
            PutAtWall("celik_raf", cell.x, cell.y, (dir + 3) & 3, -0.4f);
            Vector3 centre = L.Center(cell.x, cell.y);
            byte light = Zone(new Color(1f, 0.72f, 0.42f), 0.7f, Flicker.Nervous, 0, centre);
            Lamp(LampKind.Bulb, centre + Vector3.up * 2.35f, 0f, new Vector2(0.1f, 0.1f), 0.5f, 6f, light);
            Put("kafes_aplik", centre + Vector3.up * 2.39f, 0f, 1f, PropDef.NoCollide | PropDef.NoShadow, light);
            UseAll(cell.x, cell.y);
        }

        List<EntityDef> Clocks(int[] distance, Vector2Int start)
        {
            var clocks = new List<EntityDef>();
            int code = 0;
            bool backwards = R.Chance(0.5f);
            bool minutes = R.Chance(0.4f);
            L.vars["codeBackwards"] = backwards ? 1 : 0;
            L.vars["codeMinutes"] = minutes ? 1 : 0;
            var digits = new int[4];
            var usedRegions = new HashSet<int>();
            for (int i = 0; i < 4; i++)
            {
                Vector3Int wall = NeedWall(OpenCells((x, z) => distance[x + z * L.W] > 6 && !L.C(x, z).Has(CellFlags.NoSpawn)
                    && !usedRegions.Contains(regionOf[x + z * L.W])), "clock");
                usedRegions.Add(regionOf[wall.x + wall.y * L.W]);
                int hour = R.Range(1, 10);
                int minute = R.Range(1, 10) * 5;
                digits[i] = minutes ? minute / 5 : hour;
                EntityDef clock = AddAtWall(EntityKind.Clock, "saat_govde", wall, 0f, 1.75f, 1.15f, 0.01f);
                clock.a = hour;
                clock.b = minute;
                clock.c = i + 1;
                clock.reach = 3.2f;
                clocks.Add(clock);
                Sign("rakam_" + (i + 1), wall.x, wall.y, wall.z, 0f, 1.56f, new Vector2(0.22f, 0.22f));
            }
            for (int i = 0; i < 4; i++)
            {
                code = code * 10 + digits[backwards ? 3 - i : i];
            }
            L.vars["code"] = code;
            foreach (EntityDef entity in L.entities)
            {
                if (entity.kind == EntityKind.Keypad)
                {
                    entity.b = code;
                }
            }
            return clocks;
        }

        EntityDef Stairs(int[] distance, out EntityDef boards)
        {
            Vector3Int wall = NeedWall(OpenCells((x, z) => distance[x + z * L.W] > 10 && !L.C(x, z).Has(CellFlags.NoSpawn)
                && L.C(x, z).ceil < 3f), "stairs");
            Vector3 pos = OnWall(wall.x, wall.y, wall.z, 0f, 0f, 0f);
            EntityDef exit = Add(EntityKind.Exit, "kapi_yangin", pos, FacingRoom(wall.z));
            exit.x = wall.x;
            exit.z = wall.y;
            exit.dir = wall.z;
            exit.a = 1;
            Put("cikis_kutusu", OnWall(wall.x, wall.y, wall.z, 0f, 2.2f, 0.05f), FacingRoom(wall.z), 1f, PropDef.NoCollide | PropDef.NoShadow);
            boards = Add(EntityKind.Boards, "barikat", OnWall(wall.x, wall.y, wall.z, 0f, 0.12f, 0.24f), FacingRoom(wall.z));
            boards.x = wall.x;
            boards.z = wall.y;
            boards.dir = wall.z;
            boards.b = exit.id;
            exit.b = boards.id;
            Use(wall.x, wall.y, wall.z);
            byte light = Zone(new Color(0.35f, 1f, 0.55f), 0.5f, Flicker.Nervous, 0, pos);
            Lamp(LampKind.Bulb, OnWall(wall.x, wall.y, wall.z, 0f, 2.35f, 0.3f), 0f, new Vector2(0.4f, 0.1f), 0.22f, 5f, light);
            return exit;
        }

        /// <summary>A room behind a wall that is not really there.</summary>
        void Secret(int[] distance, Vector2Int start, out EntityDef passage, out Vector2Int hidden)
        {
            Vector3Int niche = PickNiche(distance, 0.25f, 0.85f, "secret");
            hidden = new Vector2Int(niche.x, niche.y);
            Enclose(hidden, niche.z, "gizli", Surf.ConcreteDirty, Surf.PlasterBroken, Surf.ConcreteDark, 2.6f, EdgeKind.Shift, 1);
            L.C(hidden.x, hidden.y).flags |= CellFlags.Secret;
            passage = Add(EntityKind.Passage, "", EdgePoint(hidden.x, hidden.y, niche.z), LevelBlueprint.YawOf(niche.z));
            passage.x = hidden.x;
            passage.z = hidden.y;
            passage.dir = niche.z;
            int back = LevelBlueprint.Opposite(niche.z);
            Use(hidden.x + DX[niche.z], hidden.y + DZ[niche.z], back);
            // the hint: fingers have worn the wallpaper around the false wall
            MarkWall(Hands, hidden.x + DX[niche.z], hidden.y + DZ[niche.z], back, 0.35f, 1.25f, 0.7f, 0.8f);
            MarkWall(Symbol, hidden.x, hidden.y, back, 0f, 1.35f, 1.1f, 1f);
            Vector3 centre = L.Center(hidden.x, hidden.y);
            byte light = Zone(new Color(0.55f, 0.75f, 1f), 0.55f, Flicker.Pulse, 0, centre);
            Lamp(LampKind.Bulb, centre + new Vector3(-0.6f, 1.0f, -0.4f), 0f, new Vector2(0.2f, 0.2f), 0.3f, 5f, light);
            Use(hidden.x, hidden.y, back);
        }

        // ------------------------------------------------------------------ light

        void Lighting(Vector2Int start)
        {
            int darkLeft = Mathf.RoundToInt(regions.Count * (0.08f + difficulty * 0.04f));
            foreach (Region region in regions)
            {
                RectInt r = region.rect;
                bool home = r.Contains(start);
                float roll = R.Value;
                Flicker flicker = roll < 0.74f ? Flicker.Steady : roll < 0.88f ? Flicker.Nervous : roll < 0.95f ? Flicker.Broken
                    : Flicker.Dying;
                if (home)
                {
                    flicker = Flicker.Steady;
                }
                if (!home && darkLeft > 0 && R.Chance(0.3f))
                {
                    region.dark = true;
                    darkLeft--;
                }
                Color color = Color.Lerp(R.Chance(0.25f) ? Sick : Warm, Pale, R.Value * 0.6f);
                float level = R.Range(0.82f, 1.12f) * (region.pattern == Pattern.Hall ? 1.25f : 1f);
                Vector3 middle = L.Center(region.room.Middle.x, region.room.Middle.y);
                region.zone = Zone(color, level, flicker, 0, middle);
                byte odd = Zone(color, level * 0.9f, R.Chance(0.5f) ? Flicker.Nervous : Flicker.Broken, 0, middle);
                bool rotate = r.width > r.height;
                int step = region.pattern == Pattern.Maze || region.pattern == Pattern.Halls ? 2 : 2;
                int ox = R.Range(0, 2);
                int oz = R.Range(0, 2);
                foreach (Vector2Int cell in region.room.cells)
                {
                    bool grid = (cell.x + ox) % step == 0 && (cell.y + oz) % step == 0;
                    bool extra = region.pattern == Pattern.Maze && R.Chance(0.10f);
                    if (!grid && !extra)
                    {
                        continue;
                    }
                    if (region.dark ? !R.Chance(0.10f) : R.Chance(0.08f))
                    {
                        // dead lamp: fixture without light
                        Panel(cell.x, cell.y, DeadZone(), 0f, rotate, 0.1f);
                        continue;
                    }
                    bool strange = R.Chance(0.10f);
                    Panel(cell.x, cell.y, strange ? odd : region.zone, L.C(cell.x, cell.y).ceil > 3f ? 3.6f : 2.5f, rotate,
                        L.C(cell.x, cell.y).ceil > 3f ? 13f : 10.5f);
                    L.C(cell.x, cell.y).flags &= ~CellFlags.Dark;
                }
                if (region.dark)
                {
                    foreach (Vector2Int cell in region.room.cells)
                    {
                        L.C(cell.x, cell.y).flags |= CellFlags.Dark;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ hazards and changing walls

        void WetCarpet(int[] distance, Vector2Int start)
        {
            int left = 1 + difficulty / 2 + (endless ? 0 : 1);
            foreach (Region region in Shuffled())
            {
                if (left == 0)
                {
                    break;
                }
                if (region.rect.Contains(start) || region.pattern == Pattern.Offices || region.pattern == Pattern.Cubicles)
                {
                    continue;
                }
                Vector2Int centre = R.Pick(region.room.cells);
                if (distance[centre.x + centre.y * L.W] < 8 || L.C(centre.x, centre.y).Has(CellFlags.NoSpawn))
                {
                    continue;
                }
                var cells = new List<Vector2Int> { centre };
                for (int i = 0; i < cells.Count && cells.Count < 4; i++)
                {
                    for (int dir = 0; dir < 4 && cells.Count < 4; dir++)
                    {
                        if (L.Kind(cells[i].x, cells[i].y, dir) == EdgeKind.Open && R.Chance(0.6f))
                        {
                            var next = new Vector2Int(cells[i].x + DX[dir], cells[i].y + DZ[dir]);
                            if (!cells.Contains(next) && !L.C(next.x, next.y).Has(CellFlags.NoSpawn))
                            {
                                cells.Add(next);
                            }
                        }
                    }
                }
                foreach (Vector2Int cell in cells)
                {
                    L.C(cell.x, cell.y).flags |= CellFlags.Hazard | CellFlags.Path;
                    MarkFloor(Dark, L.Center(cell.x, cell.y) + Jitter(0.4f), 3.0f, 1f);
                }
                Vector3 pos = L.Center(centre.x, centre.y);
                pos.y = L.C(centre.x, centre.y).ceil - 0.62f;
                Put("armatur_tek", pos, R.Range(0f, 360f), 1f, PropDef.NoCollide | PropDef.NoShadow, DeadZone());
                EntityDef machine = Add(EntityKind.Machine, "", L.Center(centre.x, centre.y), 0f);
                machine.a = 1;                      // electrified carpet
                machine.b = WetCircuit;
                machine.text = "wet";
                left--;
            }
        }

        List<Region> Shuffled()
        {
            var list = new List<Region>(regions);
            R.Shuffle(list);
            return list;
        }

        void ShiftingWalls(Vector2Int start)
        {
            int wanted = endless ? 6 : 9 + difficulty * 3;
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in OpenCells((x, z) => !L.C(x, z).Has(CellFlags.NoSpawn) && !L.C(x, z).Has(CellFlags.Hazard)))
            {
                for (int dir = 0; dir < 2; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    if (!L.Open(nx, nz) || L.C(nx, nz).Has(CellFlags.NoSpawn) || L.C(nx, nz).ceil != L.C(cell.x, cell.y).ceil)
                    {
                        continue;
                    }
                    EdgeKind kind = L.Kind(cell.x, cell.y, dir);
                    if (kind == EdgeKind.Open && Mathf.Abs(cell.x - start.x) + Mathf.Abs(cell.y - start.y) > 3)
                    {
                        // only narrow passages, a slab in the middle of a hall would look absurd
                        int left = (dir + 1) & 3;
                        int right = (dir + 3) & 3;
                        if (L.Kind(cell.x, cell.y, left) == EdgeKind.Wall && L.Kind(cell.x, cell.y, right) == EdgeKind.Wall)
                        {
                            options.Add(new Vector3Int(cell.x, cell.y, dir));
                        }
                    }
                }
            }
            R.Shuffle(options);
            int made = 0;
            foreach (Vector3Int option in options)
            {
                if (made >= wanted)
                {
                    break;
                }
                Edge(option.x, option.y, option.z, EdgeKind.Shift);
                int[] reach = Distances(start);
                bool whole = true;
                for (int i = 0; i < reach.Length && whole; i++)
                {
                    whole = !L.cells[i].open || reach[i] >= 0 || L.cells[i].Has(CellFlags.Secret);
                }
                if (!whole)
                {
                    Edge(option.x, option.y, option.z, EdgeKind.Open);
                    continue;
                }
                EntityDef shift = Add(EntityKind.Shift, "", EdgePoint(option.x, option.y, option.z), LevelBlueprint.YawOf(option.z));
                shift.x = option.x;
                shift.z = option.y;
                shift.dir = option.z;
                shift.init = R.Chance(0.4f) ? 1 : 0;        // 1 = wall present
                Use(option.x, option.y, option.z);
                Use(option.x + DX[option.z], option.y + DZ[option.z], LevelBlueprint.Opposite(option.z));
                made++;
            }
        }

        // ------------------------------------------------------------------ furniture

        void Furnish(Vector2Int start, int[] distance)
        {
            foreach (Vector3Int doorway in doorways)
            {
                if (L.E(doorway.x, doorway.y, doorway.z).kind == EdgeKind.Door
                    && !L.C(doorway.x, doorway.y).Has(CellFlags.NoSpawn)
                    && !L.C(doorway.x + DX[doorway.z], doorway.y + DZ[doorway.z]).Has(CellFlags.NoSpawn)
                    && Free(doorway.x, doorway.y, doorway.z))
                {
                    Door(doorway.x, doorway.y, doorway.z, "kapi_ofis", 0, R.Chance(0.35f));
                }
            }
            foreach (Region region in regions)
            {
                List<Vector2Int> cells = region.room.cells;
                switch (region.pattern)
                {
                    case Pattern.Cubicles:
                        foreach (Vector2Int cell in cells)
                        {
                            for (int dir = 0; dir < 4; dir++)
                            {
                                if (L.Kind(cell.x, cell.y, dir) == EdgeKind.Half && Free(cell.x, cell.y, dir) && HasSide(cell, dir)
                                    && R.Chance(0.62f))
                                {
                                    Desk(cell.x, cell.y, dir, R.Range(-0.3f, 0.3f), R.Chance(0.6f));
                                    break;
                                }
                            }
                        }
                        break;
                    case Pattern.Pillars:
                    case Pattern.Hall:
                        if (R.Chance(0.55f))
                        {
                            Pile(R.Pick(cells));
                        }
                        if (R.Chance(0.35f))
                        {
                            Lounge(cells);
                        }
                        break;
                    case Pattern.Halls:
                    case Pattern.Maze:
                        if (R.Chance(0.5f))
                        {
                            Pile(R.Pick(cells));
                        }
                        break;
                }
            }
            foreach (RectInt rect in rooms)
            {
                OfficeRoom(rect);
            }
            // things that hang on walls or stand along them
            List<Vector2Int> all = OpenCells((x, z) => !L.C(x, z).Has(CellFlags.NoSpawn));
            Scatter(all, "yangin_tupu", 5, 0.35f, 1f, PropDef.NoCollide);
            Scatter(all, "yangin_alarmi", 5, 1.45f, 1f, PropDef.NoCollide);
            Scatter(all, "menfez", 14, 0f, 1f, PropDef.NoCollide, 0.12f);
            Scatter(all, "su_sebili", 4);
            Scatter(all, "cop_kovasi", 6);
            Scatter(all, "fotokopi", 3);
            Scatter(all, "guvenlik_kamerasi", 5, 2.35f, 1f, PropDef.NoCollide);
            Scatter(all, "otomat", 2);
            int hides = Mathf.Max(4, all.Count / 95);
            for (int i = 0; i < hides; i++)
            {
                Vector3Int? wall = FindWall(all);
                if (wall != null)
                {
                    AddAtWall(EntityKind.Hide, "dolap_tek", wall.Value, R.Range(-0.4f, 0.4f));
                }
            }
        }

        bool HasSide(Vector2Int cell, int dir)
        {
            EdgeKind a = L.Kind(cell.x, cell.y, (dir + 1) & 3);
            EdgeKind b = L.Kind(cell.x, cell.y, (dir + 3) & 3);
            return a == EdgeKind.Half || b == EdgeKind.Half || a == EdgeKind.Wall || b == EdgeKind.Wall;
        }

        void Desk(int x, int z, int dir, float u, bool computer)
        {
            Vector3 pos = WallPose("masa", x, z, dir, u, 0f, 1f, 0.03f, out float yaw);
            Put("masa", pos, yaw);
            Use(x, z, dir);
            Vector3 along = (dir & 1) == 0 ? Vector3.forward : Vector3.right;
            Vector3 room = -LevelBlueprint.DirVector(dir);
            if (computer)
            {
                Put("bilgisayar", pos + Vector3.up * 0.632f + along * R.Range(-0.3f, 0.3f) - room * 0.04f, yaw + R.Range(-14f, 14f), 1f,
                    PropDef.NoCollide, DeadZone());
            }
            if (R.Chance(0.4f))
            {
                Put("telefon", pos + Vector3.up * 0.632f + along * (R.Chance(0.5f) ? 0.58f : -0.58f), yaw + R.Range(-30f, 30f), 1f,
                    PropDef.NoCollide | PropDef.NoShadow);
            }
            if (R.Chance(0.35f))
            {
                Put(R.Chance(0.5f) ? "klasor" : "not_defterleri", pos + Vector3.up * 0.634f + along * R.Range(-0.5f, 0.5f) + room * 0.16f,
                    yaw + R.Range(-40f, 40f), 1f, PropDef.NoCollide | PropDef.NoShadow);
            }
            if (R.Chance(0.85f))
            {
                Put("sandalye", pos + room * R.Range(0.62f, 0.95f) + along * R.Range(-0.35f, 0.35f), yaw + 180f + R.Range(-60f, 60f), 1f,
                    PropDef.Drift);
            }
        }

        void OfficeRoom(RectInt rect)
        {
            var cells = new List<Vector2Int>();
            foreach (Vector2Int cell in rect.allPositionsWithin)
            {
                if (L.Open(cell.x, cell.y) && !L.C(cell.x, cell.y).Has(CellFlags.NoSpawn))
                {
                    cells.Add(cell);
                }
            }
            if (cells.Count == 0)
            {
                return;
            }
            float roll = R.Value;
            if (roll < 0.48f)
            {
                int desks = Mathf.Clamp(cells.Count / 2, 1, 3);
                for (int i = 0; i < desks; i++)
                {
                    Vector3Int? wall = FindWall(cells);
                    if (wall != null)
                    {
                        Desk(wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.4f, 0.4f), R.Chance(0.75f));
                    }
                }
                Cabinets(cells, R.Range(0, 3));
            }
            else if (roll < 0.66f)
            {
                // archive
                Cabinets(cells, R.Range(2, 6));
                Vector3Int? wall = FindWall(cells);
                if (wall != null)
                {
                    PutAtWall("celik_raf2", wall.Value.x, wall.Value.y, wall.Value.z);
                }
                Boxes(R.Pick(cells), R.Range(2, 5));
            }
            else if (roll < 0.84f && cells.Count >= 4)
            {
                // meeting room
                Vector3 centre = (L.Center(rect.xMin, rect.yMin) + L.Center(rect.xMax - 1, rect.yMax - 1)) * 0.5f;
                float yaw = rect.width >= rect.height ? 0f : 90f;
                Put("yemek_masasi", centre, yaw);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                for (int i = 0; i < 6; i++)
                {
                    if (R.Chance(0.2f))
                    {
                        continue;
                    }
                    float side = i < 3 ? 1f : -1f;
                    Vector3 offset = turn * new Vector3((i % 3 - 1) * 0.62f, 0f, side * R.Range(0.85f, 1.15f));
                    Put("seminer_sandalye", centre + offset, yaw + (side > 0f ? 180f : 0f) + R.Range(-25f, 25f), 1f, PropDef.Drift);
                }
                foreach (Vector2Int cell in cells)
                {
                    Use(cell.x, cell.y, 4);
                }
                Vector3Int? wall = FindWall(cells);
                if (wall != null)
                {
                    PutAtWall("kara_tahta", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 0f, 1f, 0.05f);
                }
            }
            else
            {
                Boxes(R.Pick(cells), R.Range(3, 7));
                Cabinets(cells, 1);
            }
        }

        void Cabinets(List<Vector2Int> cells, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                bool old = R.Chance(0.4f);
                Item item = R.Chance(0.55f) ? Supply() : Item.None;
                EntityDef box = Container(old ? "eski_dolap" : "dosya_dolabi", wall.Value, item, 1, R.Range(-0.5f, 0.5f));
                box.text = "cabinet";
            }
        }

        void Boxes(Vector2Int cell, int count)
        {
            Vector3 centre = L.Center(cell.x, cell.y) + Jitter(0.5f);
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = centre + Jitter(0.75f);
                Put("koli", pos, R.Range(0f, 360f), R.Range(0.85f, 1.15f));
                if (R.Chance(0.35f))
                {
                    Put("koli", pos + Vector3.up * 0.318f, R.Range(0f, 360f), R.Range(0.7f, 0.9f), PropDef.NoCollide);
                }
            }
            Use(cell.x, cell.y, 4);
        }

        /// <summary>Furniture that somebody, or something, has pushed together.</summary>
        void Pile(Vector2Int cell)
        {
            if (!Free(cell.x, cell.y, 4) || L.C(cell.x, cell.y).Has(CellFlags.Hazard) || L.C(cell.x, cell.y).Has(CellFlags.NoSpawn))
            {
                return;
            }
            Vector3 centre = L.Center(cell.x, cell.y);
            int count = R.Range(3, 7);
            for (int i = 0; i < count; i++)
            {
                string key = R.Pick(new[] { "sandalye", "seminer_sandalye", "koli", "sandalye", "cop_kovasi" });
                Put(key, centre + Jitter(1.0f), R.Range(0f, 360f), 1f, PropDef.Drift);
            }
            if (R.Chance(0.4f))
            {
                Put("dosya_dolabi", centre + Jitter(0.6f), R.Range(0f, 360f));
            }
            Use(cell.x, cell.y, 4);
        }

        void Lounge(List<Vector2Int> cells)
        {
            Vector3Int? wall = FindWall(cells);
            if (wall == null)
            {
                return;
            }
            Vector3 pos = PutAtWall("kanepe", wall.Value.x, wall.Value.y, wall.Value.z);
            Vector3 room = -LevelBlueprint.DirVector(wall.Value.z);
            Put("sehpa", pos + room * 1.05f, FacingRoom(wall.Value.z) + R.Range(-6f, 6f));
        }

        EntityDef KeyCabinet(int[] distance, EntityDef door)
        {
            var boxes = new List<EntityDef>();
            foreach (EntityDef entity in L.entities)
            {
                if (entity.kind == EntityKind.Container && distance[entity.x + entity.z * L.W] > 4
                    && Mathf.Abs(entity.x - door.x) + Mathf.Abs(entity.z - door.z) > 8)
                {
                    boxes.Add(entity);
                }
            }
            EntityDef box;
            if (boxes.Count == 0)
            {
                Vector3Int wall = NeedWall(OpenCells((x, z) => distance[x + z * L.W] > 6 && !L.C(x, z).Has(CellFlags.NoSpawn)), "key");
                box = Container("dosya_dolabi", wall, Item.Key);
                box.text = "cabinet";
            }
            else
            {
                box = R.Pick(boxes);
            }
            box.item = Item.Key;
            box.a = 1;
            // a trail for attentive players: the drawer with the key has been used by dirty hands
            MarkWall(Hands, box.x, box.z, box.dir, 0.9f, 1.2f, 0.5f, 0.6f);
            return box;
        }

        void Papers(int[] distance, Vector2Int start, Vector2Int hidden)
        {
            string rule = L.vars["codeMinutes"] == 1 ? "l1.clocks.minute" : "l1.clocks.hour";
            rule += L.vars["codeBackwards"] == 1 ? ".back" : ".forward";
            string[] texts = { "l1.arrival", rule, "l1.listener", "l1.walls", "l1.memo" };
            for (int i = 0; i < texts.Length; i++)
            {
                int near = i == 0 ? 1 : i == 1 ? 5 : 8;
                int far = i == 0 ? 4 : 1000;
                Vector3Int wall = NeedWall(OpenCells((x, z) => distance[x + z * L.W] >= near && distance[x + z * L.W] <= far
                    && !L.C(x, z).Has(CellFlags.NoSpawn) && !L.C(x, z).Has(CellFlags.Hazard)), "paper");
                Use(wall.x, wall.y, wall.z);
                bool pinned = R.Chance(0.55f);
                Vector3 pos = pinned ? OnWall(wall.x, wall.y, wall.z, R.Range(-0.4f, 0.4f), 1.45f, 0.01f)
                    : OnWall(wall.x, wall.y, wall.z, R.Range(-0.4f, 0.4f), 0.01f, 0.45f);
                EntityDef paper = Document(texts[i], pos, pinned ? FacingRoom(wall.z) : R.Range(0f, 360f), pinned ? 1 : 0);
                paper.dir = wall.z;
            }
            Vector3Int spot = NeedWall(OpenCells((x, z) => distance[x + z * L.W] >= 9 && !L.C(x, z).Has(CellFlags.NoSpawn)), "tape");
            Vector3 table = PutAtWall("masa", spot.x, spot.y, spot.z);
            EntityDef tape = Add(EntityKind.Tape, "kasetcalar", table + Vector3.up * 0.632f, FacingRoom(spot.z) + 12f);
            tape.text = "l1.tape";
            Document("l1.team8", L.Center(hidden.x, hidden.y) + new Vector3(0.1f, 0.01f, 0.8f), 80f);
        }

        void Supplies(int[] distance, Vector2Int start)
        {
            int count = SupplyCount(1.15f);
            List<Vector2Int> cells = OpenCells((x, z) => distance[x + z * L.W] >= 3 && !L.C(x, z).Has(CellFlags.NoSpawn)
                && !L.C(x, z).Has(CellFlags.Hazard));
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                Vector3Int w = wall.Value;
                Item item = Supply();
                Vector3 pos = OnWall(w.x, w.y, w.z, R.Range(-0.8f, 0.8f), 0.01f, 0.22f);
                if (R.Chance(0.4f))
                {
                    PropInfo box = PropTable.Get("koli");
                    Put("koli", new Vector3(pos.x, 0f, pos.z), FacingRoom(w.z) + R.Range(-15f, 15f));
                    pos.y = box.size.y + 0.005f;
                }
                Pickup(item, pos, R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
                Use(w.x, w.y, w.z);
            }
            // everyone starts with a chance to find the first battery close by
            Vector3Int first = NeedWall(OpenCells((x, z) => distance[x + z * L.W] >= 1 && distance[x + z * L.W] <= 5
                && !L.C(x, z).Has(CellFlags.NoSpawn)), "first battery");
            Pickup(Item.Battery, OnWall(first.x, first.y, first.z, 0.2f, 0.01f, 0.25f), 40f, 2);
        }

        void Signs(int[] distance, Vector2Int start)
        {
            // painted arrows: most of them are honest
            int lift = L.vars["liftCell"];
            int[] toLift = Distances(new Vector2Int(lift % L.W, lift / L.W));
            var cells = OpenCells((x, z) => distance[x + z * L.W] > 3 && !L.C(x, z).Has(CellFlags.NoSpawn));
            for (int i = 0; i < 10; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                Vector3Int w = wall.Value;
                int best = -1;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (dir != w.z && Walkable(L.Kind(w.x, w.y, dir)) && L.Kind(w.x, w.y, dir) != EdgeKind.Shift
                        && toLift[w.x + DX[dir] + (w.y + DZ[dir]) * L.W] < toLift[w.x + w.y * L.W]
                        && toLift[w.x + DX[dir] + (w.y + DZ[dir]) * L.W] >= 0)
                    {
                        best = dir;
                    }
                }
                if (best < 0 || best == LevelBlueprint.Opposite(w.z))
                {
                    continue;
                }
                // arrow points right as seen from the room when the roll is zero
                bool right = best == ((w.z + 3) & 3);
                bool lie = R.Chance(0.22f + difficulty * 0.05f);
                MarkWall(Arrow, w.x, w.y, w.z, R.Range(-0.3f, 0.3f), 1.45f, 0.62f, 0.95f, new Color(0.45f, 0.9f, 1f), right != lie ? 0f : 180f);
                Use(w.x, w.y, w.z);
            }
        }

        void Decay()
        {
            foreach (Vector2Int cell in OpenCells())
            {
                Cell c = L.C(cell.x, cell.y);
                if (c.Has(CellFlags.NoSpawn))
                {
                    continue;
                }
                for (int dir = 0; dir < 4; dir++)
                {
                    if (!SolidWall(cell.x, cell.y, dir))
                    {
                        continue;
                    }
                    float roll = R.Value;
                    if (roll < 0.10f)
                    {
                        MarkWall(Drip, cell.x, cell.y, dir, R.Range(-0.7f, 0.7f), c.ceil - 0.72f, 1.4f, R.Range(0.45f, 0.95f));
                    }
                    else if (roll < 0.15f)
                    {
                        MarkWall(Mould, cell.x, cell.y, dir, R.Range(-0.7f, 0.7f), R.Range(0.45f, 1.0f), R.Range(0.8f, 1.6f), R.Range(0.4f, 0.9f), null, R.Range(0f, 360f));
                    }
                    else if (roll < 0.19f)
                    {
                        MarkWall(Crack, cell.x, cell.y, dir, R.Range(-0.7f, 0.7f), R.Range(1.0f, 1.9f), R.Range(0.7f, 1.3f), 0.8f, null, R.Range(0f, 360f));
                    }
                    else if (roll < 0.205f)
                    {
                        MarkWall(Tally, cell.x, cell.y, dir, R.Range(-0.6f, 0.6f), 1.35f, 0.7f, 0.9f);
                    }
                    else if (roll < 0.22f)
                    {
                        MarkWall(Claw, cell.x, cell.y, dir, R.Range(-0.6f, 0.6f), 1.3f, 0.8f, 0.9f);
                    }
                }
                if (R.Chance(0.10f) && c.ceil < 3f)
                {
                    MarkCeiling(R.Chance(0.6f) ? Ring : Coffee, cell.x, cell.y, Jitter(0.9f), R.Range(0.7f, 1.7f), R.Range(0.5f, 0.95f));
                }
                if (R.Chance(0.12f))
                {
                    MarkFloor(R.Chance(0.7f) ? Dark : Coffee, L.Center(cell.x, cell.y) + Jitter(1.0f), R.Range(0.8f, 2.2f), R.Range(0.35f, 0.8f));
                }
                if (R.Chance(0.03f))
                {
                    MarkFloor(Debris, L.Center(cell.x, cell.y) + Jitter(0.8f), R.Range(0.7f, 1.3f), 0.9f);
                }
            }
        }

    }
}
