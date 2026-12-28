using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 8, the false world. One house plan, built over and over again. Three houses remember it wrongly.</summary>
    public sealed class GenSuburb : SharedGenerator
    {
        public const int Porch = 1, Device = 2;         // circuits: real door, devices follow as 2, 3, 4
        const float Ceiling = 2.65f;

        enum Mind : byte { Plain, Missing, Turned, Many, Home }

        /// <summary>A house in its own coordinates: u from left to right and d from the front door to the garden, seen from the street.</summary>
        sealed class House
        {
            public int x0, z0;          // south west cell
            public bool north;          // the front looks to +z
            public int number;
            public Mind mind;
            public bool lit;
            public Vector3 origin, right, back;
            public float yaw;           // facing the street
            public List<Vector2Int> cells = new List<Vector2Int>();

            public Vector3 At(float u, float d, float y = 0f) => origin + right * u + back * d + Vector3.up * y;
            public Vector2Int Cell(int column, bool front) => new Vector2Int(north ? x0 + 2 - column : x0 + column, (north == front) ? z0 + 1 : z0);
            public int Dir(int local) => north ? (local == 0 ? 2 : local == 2 ? 0 : local) : (local == 1 ? 3 : local == 3 ? 1 : local);
        }

        static readonly Color Lantern = new Color(1f, 0.74f, 0.42f);
        static readonly Color Sick = new Color(0.86f, 0.95f, 0.62f);
        static readonly Color Lamplight = new Color(1f, 0.70f, 0.40f);
        static readonly Color Moonlight = new Color(0.50f, 0.64f, 0.90f);

        int across, streets;
        readonly List<House> houses = new List<House>();
        readonly List<Vector2Int> gardens = new List<Vector2Int>();
        readonly List<Vector2Int> roads = new List<Vector2Int>();
        readonly List<Vector2Int> yards = new List<Vector2Int>();
        readonly List<EntityDef> devices = new List<EntityDef>();
        EntityDef fake;

        protected override void Build()
        {
            across = endless ? 3 : 4;
            streets = endless ? 1 : 2;
            int width = 6 + across * 5;
            int depth = 1 + streets * 11;
            Begin(width, depth, 4f);
            ceilLimit = 2.5f;
            Look();
            bool mirrored = R.Chance(0.5f);

            Ground();
            for (int s = 0; s < streets; s++)
            {
                for (int i = 0; i < across; i++)
                {
                    AddHouse(4 + i * 5, 2 + s * 11, true, s * 200 + i * 2 + 1);
                    AddHouse(4 + i * 5, 8 + s * 11, false, s * 200 + i * 2 + 2);
                }
            }
            var startCell = new Vector2Int(2, 5);
            L.C(startCell.x, startCell.y).flags |= CellFlags.Path;
            Minds(startCell);
            Fences();
            EntityDef passage = Sheds(out Vector2Int hidden, out Vector2Int tools);
            EntityDef exit = LastDoor();
            Shifting(startCell);
            int[] distance = Distances(startCell);
            foreach (House house in houses)
            {
                Furnish(house);
            }
            if (devices.Count != 3)
            {
                throw new GenerationException("devices");
            }
            Vector3Int hedge = NeedWall(OpenCells((x, z) => gardens.Contains(new Vector2Int(x, z)) && distance[x + z * L.W] > 8), "way through the hedge",
                (x, z, dir) => !L.Open(x + DX[dir], z + DZ[dir]));
            EntityDef spare = SpareExit(hedge, "kapi_ahsap", false, out EntityDef boards);
            EntityDef crowbar = Pickup(Item.Crowbar, L.Center(tools.x, tools.y) + new Vector3(0.4f, 0f, -0.5f), R.Range(0f, 360f));

            Rifts(startCell, distance);
            Streets();
            Gardens();
            Lights();
            Documents(startCell, distance);
            Document("l8.team8", L.Center(hidden.x, hidden.y) + new Vector3(0.8f, 0.01f, -0.6f), 80f);
            AnchorIn(hidden, new Vector3(-0.6f, 0f, 0.4f));
            Stock(distance);

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = 90f;

            foreach (EntityDef device in devices)
            {
                Step(device.id, "plan.stabiliser", Item.None, Item.None, 0, 1f);
            }
            Step(exit.id, "plan.leave");
            Step(crowbar.id, "plan.crowbar", Item.None, Item.Crowbar, 0, 0f, true);
            Step(boards.id, "plan.boards", Item.Crowbar, Item.None, 0, 0f, true);
            Step(spare.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            int far = streets > 1 ? 16 : 5;
            var nest = new Vector2Int(L.W - 5, far);
            L.spawns.Add(new SpawnDef { creature = "komsu_e", pos = L.Center(nest.x, nest.y), yaw = 270f });
            L.spawns.Add(new SpawnDef { creature = "komsu_k", pos = L.Center(nest.x - 1, nest.y + 1), yaw = 270f, a = 1 });
            if (difficulty >= 2 || players >= 5)
            {
                L.spawns.Add(new SpawnDef { creature = "komsu_e", pos = L.Center(L.W - 6, 5), yaw = 90f, a = 2 });
            }

            if (mirrored)
            {
                Mirror();
            }
            L.vars["exit"] = exit.id;
            L.vars["fake"] = fake.id;
            L.vars["skyZone"] = skyZone;
            L.vars["skyPower"] = 16;
            L.vars["moonYaw"] = mirrored ? -38 : 38;
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.DarkWood;
            style.baseboardHeight = 0.12f;
            style.casing = Surf.InnerWall;
            style.casingWidth = 0.1f;
            style.fogColor = new Color(0.50f, 0.56f, 0.66f);
            style.fogDensity = 0.046f;
            style.ambient = new Color(0.0085f, 0.0105f, 0.0145f);
            style.shadowsTint = new Color(0.92f, 0.98f, 1.10f);
            style.highlightsTint = new Color(1.04f, 1f, 0.93f);
            style.saturation = -14f;
            style.contrast = 13f;
            style.viewDistance = 50f;
            style.wetness = 0.22f;
            style.stain = 0.35f;
            style.reverbRoom = 0.05f;
            style.bounce = 1.1f;
            style.bounceTint = new Color(0.98f, 1f, 1f);
            style.exposure = 1.7f;
        }

        // ------------------------------------------------------------------ ground

        void Ground()
        {
            const CellFlags open = CellFlags.Outdoor;
            var all = new RectInt(1, 1, L.W - 2, L.H - 2);
            // hedges stand at the edge of the world, siding on everything that touches a house
            Carve("bahce", all, Surf.Grass, Surf.Siding, Surf.None, 0f, 6f, open);
            foreach (Vector2Int cell in all.allPositionsWithin)
            {
                bool road = cell.x <= 2 || cell.x >= L.W - 3 || StreetRow(cell.y) >= 0;
                ref Cell c = ref L.C(cell.x, cell.y);
                if (cell.x == 1 || cell.y == 1 || cell.x == L.W - 2 || cell.y == L.H - 2)
                {
                    c.wallSurf = Surf.Grass;
                }
                if (road)
                {
                    c.floorSurf = Surf.Asphalt;
                    c.flags |= CellFlags.Corridor;
                    roads.Add(cell);
                }
            }
        }

        /// <summary>Which street a row belongs to, or -1.</summary>
        int StreetRow(int z)
        {
            for (int s = 0; s < streets; s++)
            {
                if (z == 5 + s * 11 || z == 6 + s * 11)
                {
                    return s;
                }
            }
            return -1;
        }

        void AddHouse(int x0, int z0, bool north, int number)
        {
            var rect = new RectInt(x0, z0, 3, 2);
            Room room = Carve("ev", rect, Surf.ParquetLight, Surf.InnerWall, Surf.Plaster, 0f, Ceiling, CellFlags.NoSpawn);
            Border(rect);
            var house = new House
            {
                x0 = x0, z0 = z0, north = north, number = number, cells = room.cells, yaw = north ? 0f : 180f,
                right = north ? Vector3.left : Vector3.right, back = north ? Vector3.back : Vector3.forward,
                origin = new Vector3((north ? x0 + 3 : x0) * L.cs, 0f, (north ? z0 + 2 : z0) * L.cs),
            };
            houses.Add(house);
            // the kitchen is tiled, bedroom and hall have boards
            foreach (bool front in new[] { true, false })
            {
                Vector2Int kitchen = house.Cell(2, front);
                L.C(kitchen.x, kitchen.y).floorSurf = Surf.TileLarge;
            }
            Inner(house, 0, true, 0, EdgeKind.Open, 0);
            Inner(house, 1, true, 0, EdgeKind.Arch, 0);
            Inner(house, 0, true, 3, EdgeKind.Wall, 0);
            Inner(house, 1, true, 3, EdgeKind.Arch, 1);
            Inner(house, 2, true, 3, EdgeKind.Open, 0);
            Inner(house, 0, false, 0, EdgeKind.Arch, 1);
            Inner(house, 1, false, 0, EdgeKind.Wall, 0);
            Inner(house, 0, true, 1, EdgeKind.Window, 0);
            Inner(house, 2, true, 1, EdgeKind.Window, 0);
            Inner(house, 0, false, 3, EdgeKind.Window, 0);
            Inner(house, 2, false, 3, EdgeKind.Window, 0);
            Inner(house, 0, true, 2, EdgeKind.Window, 0);
            Vector2Int street = house.Cell(1, true);
            int way = house.Dir(1);
            L.C(street.x + DX[way], street.y + DZ[way]).flags |= CellFlags.Path;
        }

        void Inner(House house, int column, bool front, int local, EdgeKind kind, int style)
        {
            Vector2Int cell = house.Cell(column, front);
            int dir = house.Dir(local);
            Edge(cell.x, cell.y, dir, kind, style);
            Use(cell.x, cell.y, dir);
            Use(cell.x + DX[dir], cell.y + DZ[dir], LevelBlueprint.Opposite(dir));
        }

        /// <summary>Decides which houses are wrong and which one wants to be home.</summary>
        void Minds(Vector2Int start)
        {
            var options = new List<House>(houses);
            R.Shuffle(options);
            House home = options.Find(h => Mathf.Abs(h.x0 - start.x) + Mathf.Abs(h.z0 - start.y) > 8);
            home.mind = Mind.Home;
            home.lit = true;
            options.Remove(home);
            var kinds = new List<Mind> { Mind.Missing, Mind.Turned, Mind.Many };
            R.Shuffle(kinds);
            var chosen = new List<House>();
            foreach (House house in options)
            {
                if (chosen.Count == 3)
                {
                    break;
                }
                bool fine = Mathf.Abs(house.x0 - start.x) + Mathf.Abs(house.z0 - start.y) > 5;
                foreach (House other in chosen)
                {
                    fine &= Mathf.Abs(house.x0 - other.x0) + Mathf.Abs(house.z0 - other.z0) > (endless ? 4 : 6);
                }
                if (fine)
                {
                    house.mind = kinds[chosen.Count];
                    chosen.Add(house);
                }
            }
            if (chosen.Count < 3)
            {
                throw new GenerationException("wrong houses too close");
            }
            int lit = 0;
            foreach (House house in options)
            {
                house.lit = lit < 5 && R.Chance(0.4f);
                lit += house.lit ? 1 : 0;
            }
            foreach (House house in houses)
            {
                Vector2Int hall = house.Cell(1, true);
                Vector2Int rear = house.Cell(1, false);
                int front = house.Dir(1);
                int garden = house.Dir(3);
                if (house.mind == Mind.Home)
                {
                    // nobody gets in there without giving something up
                    foreach (Vector2Int cell in house.cells)
                    {
                        L.C(cell.x, cell.y).flags |= CellFlags.Secret;
                    }
                    Edge(hall.x, hall.y, front, EdgeKind.Wall);
                    Edge(rear.x, rear.y, garden, EdgeKind.Wall);
                    int back = LevelBlueprint.Opposite(front);
                    fake = Add(EntityKind.FakeExit, "kapi_ev", OnWall(hall.x + DX[front], hall.y + DZ[front], back, 0f, 0f, 0.03f), LevelBlueprint.YawOf(front));
                    fake.x = hall.x + DX[front];
                    fake.z = hall.y + DZ[front];
                    fake.dir = back;
                    fake.reach = 2.6f;
                    fake.a = 1;
                    continue;
                }
                Door(hall.x, hall.y, front, "kapi_ev", 0, R.Chance(house.mind == Mind.Plain ? 0.2f : 0.55f));
                Door(rear.x, rear.y, garden, "kapi_ev", 0, R.Chance(0.3f));
            }
        }

        /// <summary>Panels around the gardens, with gaps that move.</summary>
        void Fences()
        {
            foreach (House house in houses)
            {
                int gardenRow = house.north ? house.z0 - 1 : house.z0 + 2;
                for (int x = house.x0 - 1; x <= house.x0 + 3; x++)
                {
                    gardens.Add(new Vector2Int(x, gardenRow));
                }
                foreach (int z in new[] { house.z0, house.z0 + 1 })
                {
                    yards.Add(new Vector2Int(house.x0 - 1, z));
                    yards.Add(new Vector2Int(house.x0 + 3, z));
                }
                int frontRow = house.north ? house.z0 + 2 : house.z0 - 1;
                for (int x = house.x0 - 1; x <= house.x0 + 3; x++)
                {
                    yards.Add(new Vector2Int(x, frontRow));
                }
            }
            for (int s = 0; s < streets; s++)
            {
                for (int i = 0; i <= across; i++)
                {
                    int node = 3 + i * 5;
                    foreach (int z in new[] { 1 + s * 11, 2 + s * 11, 3 + s * 11, 8 + s * 11, 9 + s * 11, 10 + s * 11 })
                    {
                        if (z < L.H - 1 && R.Chance(0.82f))
                        {
                            Panel(node - 1, z, 0);
                        }
                    }
                }
            }
            if (streets > 1)
            {
                for (int x = 3; x < L.W - 3; x++)
                {
                    // a lane runs between the gardens of the two streets
                    if (R.Chance(0.84f))
                    {
                        Panel(x, 10, 1);
                    }
                    if (R.Chance(0.84f))
                    {
                        Panel(x, 11, 1);
                    }
                }
            }
        }

        void Panel(int x, int z, int dir)
        {
            if (!L.Open(x, z) || !L.Open(x + DX[dir], z + DZ[dir]) || L.Kind(x, z, dir) != EdgeKind.Open)
            {
                return;
            }
            Edge(x, z, dir, EdgeKind.Fence, 13);
        }

        /// <summary>Garden sheds. One keeps tools, the other one has forgotten where its door was.</summary>
        EntityDef Sheds(out Vector2Int hidden, out Vector2Int tools)
        {
            var options = new List<Vector2Int>();
            foreach (House house in houses)
            {
                int row = house.north ? house.z0 - 1 : house.z0 + 2;
                foreach (int x in new[] { house.x0 - 1, house.x0 + 3 })
                {
                    if (row > 1 || streets == 1)
                    {
                        options.Add(new Vector2Int(x, row));
                    }
                }
            }
            R.Shuffle(options);
            EntityDef passage = null;
            hidden = tools = Vector2Int.zero;
            int made = 0;
            foreach (Vector2Int cell in options)
            {
                if (made == 2)
                {
                    break;
                }
                int dir = -1;
                for (int k = 0; k < 4; k++)
                {
                    int d = (k + cell.x) & 3;
                    if (L.Open(cell.x + DX[d], cell.y + DZ[d]) && L.C(cell.x + DX[d], cell.y + DZ[d]).Has(CellFlags.Outdoor) && L.Kind(cell.x, cell.y, d) == EdgeKind.Open
                        && StillWhole(cell, d))
                    {
                        dir = d;
                    }
                }
                if (dir < 0 || !L.C(cell.x, cell.y).Has(CellFlags.Outdoor))
                {
                    continue;
                }
                gardens.RemoveAll(c => c == cell);
                yards.RemoveAll(c => c == cell);
                if (made == 0)
                {
                    Enclose(cell, dir, "kulube", Surf.ConcreteDirty, Surf.DarkWood, Surf.DarkWood, 2.35f, EdgeKind.Shift, 1);
                    L.C(cell.x, cell.y).flags |= CellFlags.Secret;
                    passage = FalseWall(cell, dir);
                    hidden = cell;
                }
                else
                {
                    Enclose(cell, dir, "kulube", Surf.ConcreteDirty, Surf.DarkWood, Surf.DarkWood, 2.35f, EdgeKind.Door, 0);
                    Door(cell.x, cell.y, dir, "kapi_ahsap", 0, R.Chance(0.4f));
                    tools = cell;
                }
                ShedRoof(cell);
                made++;
            }
            if (made < 2)
            {
                throw new GenerationException("no place for the sheds");
            }
            return passage;
        }

        void ShedRoof(Vector2Int cell)
        {
            Vector3 centre = L.Center(cell.x, cell.y);
            L.columns.Add(new ColumnDef { pos = centre + Vector3.up * 2.62f, size = new Vector3(L.cs + 0.35f, 0.1f, L.cs + 0.35f), surf = Surf.Roof });
        }

        /// <summary>The door at the end of the street. It leads nowhere until the street is right again.</summary>
        EntityDef LastDoor()
        {
            int z = 5 + (streets - 1) * 11 + R.Range(0, 2);
            int x = L.W - 2;
            EntityDef exit = Add(EntityKind.Exit, "kapi_ev", OnWall(x, z, 0, 0f, 0f, 0.05f), FacingRoom(0));
            exit.x = x;
            exit.z = z;
            exit.dir = 0;
            exit.a = 1;
            exit.init = 2;
            exit.reach = 2.7f;
            Use(x, z, 0);
            L.C(x, z).flags |= CellFlags.Path;
            Vector3 foot = OnWall(x, z, 0, 0f, 0f, 0.09f);
            foreach (float side in new[] { -0.56f, 0.56f })
            {
                L.columns.Add(new ColumnDef { pos = foot + new Vector3(0f, 0f, side), size = new Vector3(0.18f, 2.2f, 0.13f), surf = Surf.InnerWall });
            }
            L.columns.Add(new ColumnDef { pos = foot + Vector3.up * 2.1f, size = new Vector3(0.2f, 0.16f, 1.34f), surf = Surf.InnerWall });
            Put("kafes_aplik", OnWall(x, z, 0, 0f, 2.32f, 0.12f), FacingRoom(0), 1f, PropDef.NoCollide | PropDef.NoShadow, 0);
            byte light = Zone(new Color(0.80f, 0.92f, 1f), 1f, Flicker.Steady, Porch, exit.pos);
            Lamp(LampKind.Bulb, OnWall(x, z, 0, 0f, 2.5f, 0.45f), 0f, new Vector2(0.2f, 0.1f), 3.2f, 14f, light);
            Sign("levha_sokak", x, z, 0, 1.45f, 1.75f, new Vector2(1.2f, 0.24f));
            return exit;
        }

        /// <summary>Hedges that grow and vanish between the gardens.</summary>
        void Shifting(Vector2Int start)
        {
            int wanted = endless ? 3 : 5 + difficulty * 2;
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in OpenCells((x, z) => L.C(x, z).Has(CellFlags.Outdoor) && !L.C(x, z).Has(CellFlags.Path)))
            {
                for (int dir = 0; dir < 2; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    bool road = roads.Contains(cell) && roads.Contains(new Vector2Int(nx, nz));
                    if (L.Open(nx, nz) && L.C(nx, nz).Has(CellFlags.Outdoor) && !road && !L.C(nx, nz).Has(CellFlags.Path)
                        && (L.Kind(cell.x, cell.y, dir) == EdgeKind.Open || L.Kind(cell.x, cell.y, dir) == EdgeKind.Fence)
                        && Mathf.Abs(cell.x - start.x) + Mathf.Abs(cell.y - start.y) > 4)
                    {
                        options.Add(new Vector3Int(cell.x, cell.y, dir));
                    }
                }
            }
            R.Shuffle(options);
            foreach (Vector3Int o in options)
            {
                if (wanted == 0)
                {
                    break;
                }
                EdgeKind before = L.Kind(o.x, o.y, o.z);
                Edge(o.x, o.y, o.z, EdgeKind.Shift, 2);
                if (!Whole(start))
                {
                    Edge(o.x, o.y, o.z, before, before == EdgeKind.Fence ? 13 : 0);
                    continue;
                }
                EntityDef shift = Add(EntityKind.Shift, "calilik", EdgePoint(o.x, o.y, o.z), LevelBlueprint.YawOf(o.z));
                shift.text = "aisle";
                shift.a = 2;
                shift.x = o.x;
                shift.z = o.y;
                shift.dir = o.z;
                shift.init = R.Chance(0.5f) ? 1 : 0;
                wanted--;
            }
            if (!Whole(start))
            {
                throw new GenerationException("the gardens fall apart");
            }
        }

        bool Whole(Vector2Int start)
        {
            int[] reach = Distances(start);
            for (int i = 0; i < reach.Length; i++)
            {
                if (L.cells[i].open && reach[i] < 0 && !L.cells[i].Has(CellFlags.Secret))
                {
                    return false;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ inside

        void Furnish(House h)
        {
            Put("cati_ev", h.At(6f, 4f), h.yaw, 1f, PropDef.NoCollide | PropDef.NoShadow | PropDef.Tall);
            Put("veranda", h.At(6f, -1.0f), h.yaw, 1f, PropDef.NoCollide | PropDef.NoShadow);
            // painted posts of the porch stop people
            byte lamp = Zone(Lamplight, h.mind == Mind.Home ? 1.05f : 0.85f, h.mind == Mind.Home ? Flicker.Steady : R.Chance(0.35f) ? Flicker.Nervous : Flicker.Steady, 0, h.At(4f, 2f));
            bool many = h.mind == Mind.Many;
            bool missing = h.mind == Mind.Missing;
            float turn = h.mind == Mind.Turned ? 180f : 0f;
            void Thing(string key, float u, float d, float yaw, float y = 0f, int flags = 0, float scale = 1f, int zone = 0)
            {
                Put(key, h.At(u, d, y), h.yaw + yaw, scale, flags, zone);
            }

            const int small = PropDef.NoCollide | PropDef.NoShadow;
            // living room
            if (!missing)
            {
                Thing("modern_kanepe", 1.75f, 3.38f, turn);
                Thing("sehpa", 1.75f, 2.15f, 0f);
                Thing("konsol", 1.75f, 0.42f, 180f + turn);
                Thing("televizyon", 1.75f, 0.42f, 180f + turn, 0.74f, PropDef.NoCollide, 1f, h.lit ? 0 : DeadZone());
                Thing("vazo", 1.95f, 2.15f, 0f, 0.41f, small, 0.8f);
            }
            if (many)
            {
                Thing("modern_kanepe", 3.6f, 1.6f, 270f);
                Thing("modern_kanepe", 0.62f, 1.7f, 90f);
                Thing("televizyon", 4.45f, 0.40f, 180f, 0f, 0);
                Thing("televizyon", 5.08f, 0.40f, 176f, 0f, 0);
                Thing("televizyon", 4.75f, 0.40f, 184f, 0.457f, PropDef.NoCollide);
            }
            Picture(h, 1.75f, 3.9f, 1.42f, turn, missing ? 0 : many ? 3 : 1);
            // hall
            if (!missing)
            {
                Thing("konsol", 7.35f, 3.55f, 0f);
                Thing("ayna", 7.35f, 3.88f, 0f, 0.95f, small);
            }
            Thing("sallanan", 4.55f, 3.2f, 40f + turn, 0f, PropDef.Drift);
            // kitchen
            float[] units = { 4.4f, 5.05f, 5.7f };
            foreach (float d in units)
            {
                Thing("mutfak_dolabi", 11.54f, d, 270f);
            }
            Thing("ocak", 11.54f, 6.34f, 270f);
            Thing("buzdolabi", 11.46f, 7.38f, 270f);
            if (!missing)
            {
                Thing("yemek_masasi", 10f, 2.0f, 0f);
                foreach (float u in new[] { 9.45f, 10.55f })
                {
                    Thing("yemek_sandalyesi", u, 1.0f, 180f + turn + R.Range(-10f, 10f), 0f, PropDef.Drift);
                    Thing("yemek_sandalyesi", u, 3.0f, turn + R.Range(-10f, 10f), 0f, PropDef.Drift);
                }
            }
            if (many)
            {
                for (int i = 0; i < 7; i++)
                {
                    Thing("yemek_sandalyesi", 8.7f + i % 4 * 0.75f, 4.6f + i / 4 * 0.9f, R.Range(0f, 360f), 0f, PropDef.Drift);
                }
            }
            Thing("tavan_lambasi", 10f, 2.0f, 0f, Ceiling - 0.952f, small, 1f, h.lit ? lamp : DeadZone());
            // bedroom
            if (!missing)
            {
                Thing("eski_yatak", 1.15f, 6.88f, turn);
                Thing("komodin", 1.95f, 7.66f, 0f);
                Thing("abajur", 1.95f, 7.66f, 0f, 0.65f, small, 0.75f, h.lit ? lamp : DeadZone());
            }
            EntityDef hide = Add(EntityKind.Hide, "gardirop", h.At(1.1f, 4.68f), h.yaw + 180f);
            hide.reach = 2.6f;
            // back room
            Thing("kitaplik", 4.42f, 6.6f, 270f);
            Thing("kitaplar", 4.42f, 6.6f, 270f, 1.30f, small);
            if (!missing)
            {
                Thing("koltuk", 7.35f, 4.75f, 150f + turn, 0f, PropDef.Drift);
            }
            if (many)
            {
                Thing("koltuk", 4.95f, 4.8f, 170f, 0f, PropDef.Drift);
            }
            foreach (Vector2 window in new[] { new Vector2(2f, 0.13f), new Vector2(10f, 0.13f), new Vector2(2f, 7.87f) })
            {
                if (R.Chance(0.5f))
                {
                    Thing("perde", window.x, window.y, window.y < 4f ? 180f : 0f, 0.32f, small);
                }
            }
            if (h.lit)
            {
                float power = h.mind == Mind.Home ? 3.4f : 2.2f;
                Lamp(LampKind.Bulb, h.At(10f, 2.0f, 1.62f), 0f, new Vector2(0.3f, 0.3f), power, 11f, lamp);
                Lamp(LampKind.Bulb, h.At(2f, 7.4f, 1.1f), 0f, new Vector2(0.15f, 0.15f), 0.9f, 7f, lamp);
                byte blue = Zone(new Color(0.45f, 0.65f, 1f), 0.8f, Flicker.Candle, 0, h.At(1.75f, 1f));
                if (!missing)
                {
                    Lamp(LampKind.Bulb, h.At(1.75f, 1.0f, 1.0f), 0f, new Vector2(0.4f, 0.3f), 0.9f, 7f, h.mind == Mind.Home ? lamp : blue);
                }
            }
            if (h.mind == Mind.Home)
            {
                byte porch = Zone(Lamplight, 1.05f, Flicker.Steady, 0, h.At(6f, -1f));
                Put("kafes_aplik", h.At(6.85f, -0.16f, 1.95f), h.yaw, 1f, small, porch);
                Lamp(LampKind.Bulb, h.At(6f, -1.1f, 2.35f), 0f, new Vector2(0.3f, 0.3f), 2.6f, 12f, porch);
                return;
            }
            if (h.mind != Mind.Plain)
            {
                int index = devices.Count;
                EntityDef device = Add(EntityKind.Console, "sivi_tanki", h.At(7.2f, 6.25f), h.yaw + 24f, 0.82f);
                device.text = "stabiliser";
                device.b = Device + index;
                device.reach = 3f;
                byte glow = Zone(new Color(0.55f, 0.85f, 1f), 0.95f, Flicker.Pulse, Device + index, device.pos);
                Lamp(LampKind.Bulb, device.pos + Vector3.up * 1.3f, 0f, new Vector2(0.4f, 0.9f), 1.8f, 9f, glow);
                byte idle = Zone(new Color(1f, 0.45f, 0.2f), 0.5f, Flicker.Pulse, 0, device.pos);
                Lamp(LampKind.Bulb, h.At(6.4f, 6.4f, 0.5f), 0f, new Vector2(0.1f, 0.1f), 0.5f, 5f, idle);
                devices.Add(device);
            }
            // things worth taking
            if (R.Chance(0.6f))
            {
                Item item = Supply();
                Vector3 place = missing ? h.At(R.Range(8.8f, 10.5f), R.Range(1.5f, 3f), 0.01f) : R.Chance(0.5f) ? h.At(10f + R.Range(-0.6f, 0.6f), 2.0f, 0.705f) : h.At(7.35f + R.Range(-0.4f, 0.4f), 3.5f, 0.745f);
                Pickup(item, place, R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
            }
            if (R.Chance(0.45f))
            {
                EntityDef box = Add(EntityKind.Container, "komodin2", h.At(0.42f, 6.0f), h.yaw + 270f);
                box.item = R.Chance(0.7f) ? Supply() : Item.None;
                box.a = 1;
                box.text = "cabinet";
            }
        }

        void Picture(House h, float u, float d, float y, float turn, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float at = u + (count == 1 ? 0f : (i - 1) * 0.75f);
                Vector3 normal = -h.back;
                Vector3 pos = h.At(at, d - 0.012f, y);
                // everybody has the same painting
                L.signs.Add(new SignDef { image = "portre_7", pos = pos, normal = normal, size = new Vector2(0.52f, 0.78f), roll = turn, tint = Color.white });
            }
        }

        // ------------------------------------------------------------------ outside

        void Rifts(Vector2Int start, int[] distance)
        {
            int wanted = endless ? 2 : 4 + difficulty;
            var centres = new List<Vector2Int>();
            for (int tries = 0; tries < 200 && centres.Count < wanted; tries++)
            {
                Vector2Int cell = R.Chance(0.55f) ? R.Pick(roads) : R.Pick(gardens);
                Vector2Int side = cell + new Vector2Int(R.Chance(0.5f) ? 1 : 0, 0);
                bool fine = distance[cell.x + cell.y * L.W] > 5;
                foreach (Vector2Int c in new[] { cell, side })
                {
                    fine &= L.Open(c.x, c.y) && L.C(c.x, c.y).Has(CellFlags.Outdoor) && !L.C(c.x, c.y).Has(CellFlags.Path) && !L.C(c.x, c.y).Has(CellFlags.Hazard);
                }
                // there must be a way around it
                fine = fine && (!roads.Contains(cell) || StreetRow(cell.y) >= 0) && L.Kind(cell.x, cell.y, 0) == EdgeKind.Open;
                foreach (Vector2Int other in centres)
                {
                    fine &= Mathf.Abs(other.x - cell.x) + Mathf.Abs(other.y - cell.y) > 5;
                }
                if (!fine)
                {
                    continue;
                }
                centres.Add(cell);
                foreach (Vector2Int c in new[] { cell, side })
                {
                    L.C(c.x, c.y).flags |= CellFlags.Hazard;
                }
                EntityDef rift = Add(EntityKind.Machine, "", L.Center(cell.x, cell.y), R.Range(0f, 360f));
                rift.a = HazardView.Rift;
                rift.text = "rift";
                rift.c = side == cell ? 1 : 2;
            }
        }

        void Streets()
        {
            // pavements along the houses
            for (int s = 0; s < streets; s++)
            {
                float z0 = (5 + s * 11) * L.cs;
                for (int x = 3; x < L.W - 3; x += 2)
                {
                    float length = Mathf.Min(2, L.W - 3 - x) * L.cs;
                    foreach (float z in new[] { z0 + 0.75f, z0 + 2f * L.cs - 0.75f })
                    {
                        L.columns.Add(new ColumnDef { pos = new Vector3(x * L.cs + length * 0.5f, 0f, z), size = new Vector3(length, 0.11f, 1.5f), surf = Surf.Sidewalk });
                    }
                }
                for (int x = 3; x < L.W - 3; x++)
                {
                    L.signs.Add(new SignDef { image = "cizgi_beyaz", pos = new Vector3((x + 0.5f) * L.cs, 0.003f, z0 + L.cs), normal = Vector3.up, size = new Vector2(2.2f, 0.12f), tint = Color.white });
                }
                for (int i = 0; i < across; i++)
                {
                    foreach (bool north in new[] { false, true })
                    {
                        // drives with cars
                        float cz = north ? z0 + 2f * L.cs + 2.1f : z0 - 2.1f;
                        float cx = (3 + i * 5 + 0.55f) * L.cs;
                        if (R.Chance(0.4f))
                        {
                            Put(R.Chance(0.75f) ? "sedan" : "minibus", new Vector3(cx, 0f, cz), (north ? 180f : 0f) + R.Range(-4f, 4f) + (R.Chance(0.5f) ? 180f : 0f));
                        }
                    }
                }
                Put("yangin_muslugu", new Vector3((5 + R.Range(0, across * 5 - 4)) * L.cs, 0.11f, z0 + 0.35f), 0f);
            }
        }

        void Gardens()
        {
            foreach (House h in houses)
            {
                // the letter box on its post
                Vector3 post = h.At(8.6f, -3.55f);
                L.columns.Add(new ColumnDef { pos = post, size = new Vector3(0.09f, 1.02f, 0.09f), surf = Surf.DarkWood });
                Put("posta_kutusu", post + Vector3.up * 1.02f, h.yaw, 1f, PropDef.NoCollide);
                for (int i = 0; i < 2; i++)
                {
                    L.signs.Add(new SignDef
                    {
                        image = "rakam_" + (i == 0 ? h.number / 10 % 10 : h.number % 10), pos = post + Vector3.up * 0.8f + h.right * ((i - 0.5f) * 0.11f) - h.back * 0.052f, normal = -h.back,
                        size = new Vector2(0.1f, 0.14f), tint = Color.white,
                    });
                }
                foreach (float u in new[] { 1.3f, 3.5f, 9.1f, 11.2f })
                {
                    if (R.Chance(0.72f))
                    {
                        Put("calilik", h.At(u, -0.62f), h.yaw, R.Range(0.78f, 1f));
                    }
                }
                if (R.Chance(0.6f))
                {
                    Put("cuce", h.At(R.Range(2f, 4.5f), R.Range(-2.6f, -1.6f)), h.yaw + R.Range(-60f, 60f), R.Range(1f, 1.35f), PropDef.Drift);
                }
                if (R.Chance(0.22f))
                {
                    Vector3 board = h.At(2.4f, -3.3f);
                    L.columns.Add(new ColumnDef { pos = board, size = new Vector3(0.07f, 1.5f, 0.07f), surf = Surf.InnerWall });
                    foreach (float way in new[] { 1f, -1f })
                    {
                        L.signs.Add(new SignDef { image = "levha_satilik", pos = board + Vector3.up * 1.2f + h.back * (way * 0.045f), normal = h.back * way, size = new Vector2(0.8f, 0.5f), tint = Color.white });
                    }
                }
            }
            // panels of the fences
            for (int z = 1; z < L.H - 1; z++)
            {
                for (int x = 1; x < L.W - 1; x++)
                {
                    for (int dir = 0; dir < 2; dir++)
                    {
                        if (L.Kind(x, z, dir) != EdgeKind.Fence)
                        {
                            continue;
                        }
                        Vector3 middle = EdgePoint(x, z, dir);
                        Vector3 along = dir == 0 ? Vector3.forward : Vector3.right;
                        for (int k = -1; k <= 1; k++)
                        {
                            Put("cit", middle + along * (k * 1.333f), dir == 0 ? 90f : 0f, 0.884f, PropDef.NoShadow);
                        }
                    }
                }
            }
            foreach (Vector2Int cell in gardens)
            {
                if (!L.C(cell.x, cell.y).Has(CellFlags.Outdoor) || L.C(cell.x, cell.y).Has(CellFlags.Hazard) || !Free(cell.x, cell.y, 4))
                {
                    continue;
                }
                Use(cell.x, cell.y, 4);
                Vector3 centre = L.Center(cell.x, cell.y) + Jitter(0.7f);
                float roll = R.Value;
                if (roll < 0.26f)
                {
                    Put("agac", centre, R.Range(0f, 360f), R.Range(0.85f, 1.15f), PropDef.NoShadow);
                }
                else if (roll < 0.34f)
                {
                    Put("piknik_masasi", centre, R.Range(0f, 360f));
                }
                else if (roll < 0.42f)
                {
                    Put("plastik_sandalye", centre, R.Range(0f, 360f), 1f, PropDef.Drift);
                    Put("plastik_sandalye", centre + new Vector3(0.9f, 0f, 0.4f), R.Range(0f, 360f), 1f, PropDef.Drift);
                }
                else if (roll < 0.50f)
                {
                    Put("cuce", centre, R.Range(0f, 360f), 1.3f, PropDef.Drift);
                }
                else if (roll < 0.55f)
                {
                    Put("cop_torbasi", centre, R.Range(0f, 360f));
                }
                else if (roll < 0.59f)
                {
                    Put("el_arabasi", centre, R.Range(0f, 360f));
                }
            }
            // rows of hedges along the edge of the world hide that it is one
            foreach (Vector2Int cell in OpenCells((x, z) => L.C(x, z).Has(CellFlags.Outdoor)))
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    if (L.Open(cell.x + DX[dir], cell.y + DZ[dir]) || !Free(cell.x, cell.y, dir))
                    {
                        continue;
                    }
                    Put("calilik", OnWall(cell.x, cell.y, dir, R.Range(-0.12f, 0.12f), 0f, 0.28f), FacingRoom(dir) + R.Range(-2.5f, 2.5f), R.Range(1.95f, 2.15f), PropDef.NoShadow);
                    if (R.Chance(0.3f))
                    {
                        Vector3 at = OnWall(cell.x, cell.y, dir, R.Range(-1.2f, 1.2f), 0f, -0.75f);
                        Put("agac", at, R.Range(0f, 360f), R.Range(0.95f, 1.3f), PropDef.NoShadow | PropDef.NoCollide | PropDef.Tall);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ light, papers, supplies

        byte skyZone;

        void Lights()
        {
            skyZone = Zone(Moonlight, 1f, Flicker.Steady, 0, L.Center(L.W / 2, L.H / 2));
            Lamp(LampKind.Moon, Vector3.up * 50f, 38f, new Vector2(48f, 1f), 0.16f, 500f, skyZone);
            for (int s = 0; s < streets; s++)
            {
                float z0 = (5 + s * 11) * L.cs;
                for (int i = 0; i <= across * 5 / 4; i++)
                {
                    float x = (3.5f + i * 4) * L.cs;
                    if (x > (L.W - 3) * L.cs)
                    {
                        break;
                    }
                    bool near = i % 2 == 0;
                    Lantern1(new Vector3(x, 0.11f, near ? z0 + 0.28f : z0 + 2f * L.cs - 0.28f));
                }
            }
            for (int z = 3; z < L.H - 2; z += 7)
            {
                Lantern1(new Vector3(1.25f * L.cs, 0f, (z + 0.5f) * L.cs));
                Lantern1(new Vector3((L.W - 1.25f) * L.cs, 0f, (z + 0.5f) * L.cs));
            }
        }

        void Lantern1(Vector3 foot)
        {
            float roll = R.Value;
            bool off = roll < 0.2f;
            byte zone = off ? DeadZone() : Zone(roll < 0.35f ? Sick : Lantern, R.Range(0.8f, 1f), roll < 0.55f ? Flicker.Nervous : roll < 0.63f ? Flicker.Dying : Flicker.Steady, 0, foot);
            Put("sokak_lambasi", foot, 0f, 1f, PropDef.NoShadow, zone);
            if (!off)
            {
                Lamp(LampKind.Bulb, foot + Vector3.up * 3.55f, 0f, new Vector2(0.22f, 0.22f), 4.6f, 16f, zone);
            }
        }

        void Documents(Vector2Int start, int[] distance)
        {
            // notice board at the beginning of the street
            Vector3 board = L.Center(start.x + 1, start.y) + new Vector3(1.0f, 0f, -1.75f);
            foreach (float side in new[] { -0.62f, 0.62f })
            {
                L.columns.Add(new ColumnDef { pos = board + new Vector3(side, 0f, 0f), size = new Vector3(0.09f, 2.0f, 0.09f), surf = Surf.DarkWood });
            }
            L.columns.Add(new ColumnDef { pos = board + Vector3.up * 1.0f, size = new Vector3(1.15f, 0.92f, 0.05f), surf = Surf.DarkWood });
            Document("l8.welcome", board + new Vector3(-0.2f, 1.46f, 0.035f), 0f, 1).dir = 3;
            L.signs.Add(new SignDef { image = "levha_sokak", pos = board + new Vector3(0f, 2.15f, 0.03f), normal = Vector3.forward, size = new Vector2(1.5f, 0.3f), tint = Color.white });
            L.columns.Add(new ColumnDef { pos = board + Vector3.up * 1.99f, size = new Vector3(1.54f, 0.32f, 0.04f), surf = Surf.MetalOld });

            var plain = houses.FindAll(h => h.mind == Mind.Plain);
            R.Shuffle(plain);
            plain.Sort((a, b) => distance[a.x0 + 1 + a.z0 * L.W].CompareTo(distance[b.x0 + 1 + b.z0 * L.W]));
            Document("l8.neighbours", plain[0].At(1.6f, 2.1f, 0.412f), plain[0].yaw + 20f);
            Document("l8.wrong", plain[1].At(9.6f, 1.9f, 0.704f), plain[1].yaw + 190f);
            House wrong = houses.Find(h => h.mind == Mind.Turned);
            Document("l8.home", wrong.At(10.3f, 2.1f, 0.704f), wrong.yaw + 160f);
            House last = plain[plain.Count - 1];
            EntityDef tape = Add(EntityKind.Tape, "kasetcalar", last.At(7.2f, 3.5f, 0.74f), last.yaw + 12f);
            tape.text = "l8.tape";
        }

        void Stock(int[] distance)
        {
            int count = SupplyCount(0.9f);
            for (int i = 0; i < count; i++)
            {
                Vector2Int cell = R.Pick(i % 3 == 0 ? yards : gardens);
                if (!L.C(cell.x, cell.y).Has(CellFlags.Outdoor) || L.C(cell.x, cell.y).Has(CellFlags.Hazard))
                {
                    continue;
                }
                Item item = Supply();
                Pickup(item, L.Center(cell.x, cell.y) + Jitter(1.5f) + Vector3.up * 0.012f, R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
            }
            Pickup(Item.Battery, L.Center(4, 5) + new Vector3(0.6f, 0.122f, -1.4f), 40f, 2);
        }
    }
}
