using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 5, the lost hotel. A ledger names three rooms, their bells have to be rung in the order the guests arrived.</summary>
    public sealed class GenHotel : SharedGenerator
    {
        const float Height = 2.95f;

        sealed class Suite
        {
            public RectInt rect;
            public Vector3Int door;         // cell inside and direction to the corridor
            public Room room;
            public int number;
            public EntityDef leaf;
        }

        readonly List<Suite> suites = new List<Suite>();
        readonly List<Vector2Int> halls = new List<Vector2Int>();
        readonly List<int> rows = new List<int>();
        readonly List<int> columns = new List<int>();
        RectInt lobby, dining, library;
        Room lobbyRoom, diningRoom, libraryRoom;
        int nextNumber = 301;
        int portrait;

        static readonly Color Lamp1 = new Color(1f, 0.70f, 0.40f);
        static readonly Color Lamp2 = new Color(1f, 0.60f, 0.30f);
        static readonly Color Night = new Color(0.45f, 0.62f, 1f);

        protected override void Build()
        {
            int blocks = endless ? 4 : 5;
            int width = endless ? 25 : 28 + difficulty + Mathf.Min(players, 6) / 2;
            int depth = blocks * 5 + 2;
            Begin(width, depth, 3f);
            ceilLimit = 3.2f;
            Look();
            portrait = R.Range(0, 19);

            for (int i = 0; i < blocks; i++)
            {
                rows.Add(3 + i * 5);
            }
            int step = (width - 4) / 3;
            for (int i = 0; i < 3; i++)
            {
                columns.Add(Mathf.Clamp(2 + step / 2 + i * step + R.Range(-1, 2), 2, width - 3));
            }
            foreach (int z in rows)
            {
                Hall(new RectInt(1, z, width - 2, 1));
            }
            foreach (int x in columns)
            {
                Hall(new RectInt(x, rows[0], 1, rows[rows.Count - 1] - rows[0] + 1));
            }
            PublicRooms();
            Rooms();
            CloseWalls();

            Vector2Int startCell = StartHall();
            Interrupt(startCell);
            int[] distance = Distances(startCell);
            if (distance[lobby.x + 1 + (lobby.y + 1) * L.W] < 0)
            {
                throw new GenerationException("lobby is cut off");
            }

            List<Suite> guests = Guests(distance);
            List<EntityDef> bells = Bells(guests);
            EntityDef lift = Reception(out EntityDef ledger, out List<EntityDef> keys);
            EntityDef shelf = Library(out Vector2Int hidden);
            Dining();
            foreach (Suite suite in suites)
            {
                Furnish(suite, guests.Contains(suite));
            }
            List<EntityDef> pairs = Portals(startCell);
            Shifting(startCell);
            distance = Distances(startCell, true);

            Vector3Int spareWall = NeedWall(HallCells((x, z) => distance[x + z * L.W] > 8), "spare exit");
            EntityDef spare = SpareExit(spareWall, "kapi_yangin", false, out EntityDef boards);
            Suite den = suites[R.Range(0, suites.Count)];
            for (int i = 0; i < 40 && (guests.Contains(den) || den.leaf.a != 0); i++)
            {
                den = suites[R.Range(0, suites.Count)];
            }
            Vector3Int crowbarWall = NeedWall(den.room.cells, "crowbar");
            EntityDef crowbar = Pickup(Item.Crowbar, OnWall(crowbarWall.x, crowbarWall.y, crowbarWall.z, 0f, 0.03f, 0.4f), R.Range(0f, 360f));

            Corridors(startCell, distance);
            Whispering(distance, guests);
            Paper("l5.bells", HallCells((x, z) => distance[x + z * L.W] > 2), 1f);
            Paper("l5.guest", HallCells((x, z) => distance[x + z * L.W] > 5), 1f);
            Paper("l5.doors", HallCells((x, z) => distance[x + z * L.W] > 5), 0.6f);
            Document("l5.team8", L.Center(hidden.x, hidden.y) + new Vector3(0.6f, 0.01f, 0.5f), 80f);
            AnchorIn(hidden, new Vector3(-0.5f, 0f, -0.3f));
            Supplies(distance, 1.2f, "bavul");
            Decay(new Wear { drip = 0.10f, mould = 0.10f, crack = 0.07f, writing = 0.015f, floor = 0.10f, ceiling = 0.16f, debris = 0.03f });

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = StartYaw(startCell);
            L.vars["lift"] = lift.id;
            for (int i = 0; i < 3; i++)
            {
                L.vars["room" + i] = guests[i].number;
                L.vars["bell" + i] = bells[i].id;
            }

            Step(ledger.id, "plan.ledger");
            foreach (EntityDef key in keys)
            {
                Step(key.id, "plan.key", Item.None, Item.Key);
            }
            for (int i = 0; i < 3; i++)
            {
                Step(guests[i].leaf.id, "plan.unlock", Item.Key);
                Step(bells[i].id, "plan.bell", Item.None, Item.None, 0, 1f);
            }
            Step(lift.id, "plan.leave");
            Step(shelf.id, "plan.bookcase", Item.None, Item.None, 0, 2f, true);
            Step(crowbar.id, "plan.crowbar", Item.None, Item.Crowbar, 0, 0f, true);
            Step(boards.id, "plan.boards", Item.Crowbar, Item.None, 0, 0f, true);
            Step(spare.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            Vector2Int nest = HallFar(distance, 0.55f);
            L.spawns.Add(new SpawnDef { creature = "konuk", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f) });
            if (difficulty >= 2 || players >= 5)
            {
                Vector2Int next = HallFar(distance, 0.4f);
                L.spawns.Add(new SpawnDef { creature = "konuk", pos = L.Center(next.x, next.y), yaw = R.Range(0f, 360f), a = 1 });
            }
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.DarkWood;
            style.baseboardHeight = 0.16f;
            style.casing = Surf.DarkWood;
            style.casingWidth = 0.10f;
            style.wainscot = Surf.DarkWood;
            style.wainscotHeight = 0.96f;
            style.rail = Surf.DarkWood;
            style.crown = Surf.DarkWood;
            style.fogColor = new Color(0.42f, 0.28f, 0.20f);
            style.fogDensity = 0.022f;
            style.ambient = new Color(0.013f, 0.0098f, 0.0090f);
            style.shadowsTint = new Color(1.02f, 0.97f, 0.97f);
            style.highlightsTint = new Color(1.05f, 1f, 0.92f);
            style.saturation = 2f;
            style.contrast = 14f;
            style.viewDistance = 44f;
            style.wetness = 0.03f;
            style.stain = 0.55f;
            style.reverbRoom = 0.18f;
            style.bounce = 1.6f;
            style.bounceTint = new Color(1f, 0.86f, 0.74f);
            style.exposure = 1.85f;
        }

        // ------------------------------------------------------------------ plan

        void Hall(RectInt rect)
        {
            foreach (Vector2Int cell in rect.allPositionsWithin)
            {
                if (!L.Open(cell.x, cell.y))
                {
                    Carve("koridor", new RectInt(cell.x, cell.y, 1, 1), Surf.HotelCarpet, Surf.HotelWall, Surf.Plaster, 0f, Height, CellFlags.Corridor);
                    halls.Add(cell);
                }
            }
        }

        /// <summary>The areas between two corridors and two cross corridors, four cells deep.</summary>
        List<RectInt> Blocks()
        {
            var list = new List<RectInt>();
            var edges = new List<int> { 0 };
            edges.AddRange(columns);
            edges.Add(L.W - 1);
            for (int r = 0; r + 1 < rows.Count; r++)
            {
                for (int c = 0; c + 1 < edges.Count; c++)
                {
                    int x0 = edges[c] + 1;
                    int x1 = edges[c + 1];
                    if (x1 - x0 >= 3)
                    {
                        list.Add(new RectInt(x0, rows[r] + 1, x1 - x0, 4));
                    }
                }
            }
            return list;
        }

        readonly HashSet<Vector2Int> publicCells = new HashSet<Vector2Int>();

        void PublicRooms()
        {
            List<RectInt> blocks = Blocks();
            R.Shuffle(blocks);
            RectInt Take(int least)
            {
                for (int i = 0; i < blocks.Count; i++)
                {
                    if (blocks[i].width >= least)
                    {
                        RectInt b = blocks[i];
                        blocks.RemoveAt(i);
                        int wide = Mathf.Min(b.width, 7);
                        return new RectInt(b.x + (b.width - wide) / 2, b.y, wide, b.height);
                    }
                }
                throw new GenerationException("no space for the public rooms");
            }
            lobby = Take(6);
            dining = Take(5);
            library = Take(5);
            lobbyRoom = Carve("lobi", lobby, Surf.Parquet, Surf.HotelWall, Surf.Plaster, 0f, 4.4f);
            diningRoom = Carve("restoran", dining, Surf.ParquetLight, Surf.HotelWall, Surf.Plaster, 0f, 3.8f);
            libraryRoom = Carve("kutuphane", library, Surf.HotelCarpet, Surf.HotelWall, Surf.Plaster, 0f, 3.5f);
            foreach (RectInt rect in new[] { lobby, dining, library })
            {
                foreach (Vector2Int cell in rect.allPositionsWithin)
                {
                    publicCells.Add(cell);
                }
                Border(rect);
                int below = R.Range(rect.xMin + 1, rect.xMax - 1);
                int above = R.Range(rect.xMin + 1, rect.xMax - 1);
                Edge(below, rect.yMin, 3, EdgeKind.Arch);
                Edge(above, rect.yMax - 1, 1, EdgeKind.Arch);
                L.C(below, rect.yMin).flags |= CellFlags.Path;
                L.C(above, rect.yMax - 1).flags |= CellFlags.Path;
            }
        }

        void Rooms()
        {
            foreach (int z in rows)
            {
                foreach (int side in new[] { 1, -1 })
                {
                    int x = 1;
                    while (x < L.W - 1)
                    {
                        int wide = R.Range(2, 4);
                        bool free = true;
                        for (int k = 0; k < wide && free; k++)
                        {
                            for (int d = 1; d <= 2 && free; d++)
                            {
                                int cz = z + side * d;
                                free = x + k < L.W - 1 && cz >= 1 && cz < L.H - 1 && !L.Open(x + k, cz);
                            }
                        }
                        if (!free)
                        {
                            x++;
                            continue;
                        }
                        var rect = new RectInt(x, side > 0 ? z + 1 : z - 2, wide, 2);
                        var suite = new Suite
                        {
                            rect = rect, number = nextNumber++, door = new Vector3Int(x + R.Range(0, wide), z + side, side > 0 ? 3 : 1),
                        };
                        if (R.Chance(0.36f))
                        {
                            // nothing but a door that never opens
                            FakeDoor(suite);
                        }
                        else
                        {
                            suite.room = Carve("oda", rect, R.Chance(0.35f) ? Surf.Parquet : Surf.HotelCarpet, Surf.HotelWall, Surf.Plaster, 0f, 2.8f);
                            suites.Add(suite);
                        }
                        x += wide;
                    }
                }
            }
            if (suites.Count < 8)
            {
                throw new GenerationException("too few rooms");
            }
        }

        readonly List<Suite> fakes = new List<Suite>();

        void FakeDoor(Suite suite) => fakes.Add(suite);

        void CloseWalls()
        {
            var roomOf = new Dictionary<Vector2Int, Suite>();
            foreach (Suite suite in suites)
            {
                foreach (Vector2Int cell in suite.rect.allPositionsWithin)
                {
                    roomOf[cell] = suite;
                }
            }
            for (int z = 0; z < L.H; z++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    for (int dir = 0; dir < 2; dir++)
                    {
                        var a = new Vector2Int(x, z);
                        var b = new Vector2Int(x + DX[dir], z + DZ[dir]);
                        if (!L.Open(a.x, a.y) || !L.Open(b.x, b.y) || publicCells.Contains(a) || publicCells.Contains(b))
                        {
                            continue;
                        }
                        roomOf.TryGetValue(a, out Suite first);
                        roomOf.TryGetValue(b, out Suite second);
                        if (first != second)
                        {
                            Edge(x, z, dir, EdgeKind.Wall);
                        }
                    }
                }
            }
            foreach (Suite suite in suites)
            {
                suite.leaf = Door(suite.door.x, suite.door.y, suite.door.z, "kapi_otel", 0, R.Chance(0.12f));
                Number(suite);
            }
            foreach (Suite suite in fakes)
            {
                int hx = suite.door.x + DX[suite.door.z];
                int hz = suite.door.y + DZ[suite.door.z];
                int back = LevelBlueprint.Opposite(suite.door.z);
                if (L.Open(hx, hz) && L.Kind(hx, hz, back) == EdgeKind.Wall)
                {
                    Put("kapi_otel", OnWall(hx, hz, back, 0f, 0f, 0.02f), FacingRoom(back), 1f, PropDef.NoCollide);
                    Use(hx, hz, back);
                    Number(suite);
                }
            }
        }

        void Number(Suite suite)
        {
            int hx = suite.door.x + DX[suite.door.z];
            int hz = suite.door.y + DZ[suite.door.z];
            int back = LevelBlueprint.Opposite(suite.door.z);
            string digits = suite.number.ToString();
            // read from left to right by somebody who looks at the wall
            float sign = back == 0 || back == 3 ? -1f : 1f;
            for (int i = 0; i < digits.Length; i++)
            {
                Sign("pirinc_" + digits[i], hx, hz, back, sign * (0.68f + i * 0.088f), 1.62f, new Vector2(0.082f, 0.11f));
            }
        }

        Vector2Int StartHall()
        {
            var options = new List<Vector2Int>();
            foreach (Vector2Int cell in halls)
            {
                float toLobby = (new Vector2(cell.x, cell.y) - lobby.center).magnitude;
                if (toLobby > 9f && Degree(cell.x, cell.y) >= 2)
                {
                    options.Add(cell);
                }
            }
            if (options.Count == 0)
            {
                throw new GenerationException("no start");
            }
            Vector2Int start = R.Pick(options);
            L.C(start.x, start.y).flags |= CellFlags.Path;
            return start;
        }

        /// <summary>Some corridors end at a wall that does not belong there.</summary>
        void Interrupt(Vector2Int start)
        {
            int wanted = 3 + difficulty;
            for (int i = 0; i < 60 && wanted > 0; i++)
            {
                Vector2Int cell = R.Pick(halls);
                int dir = R.Range(0, 2);
                int nx = cell.x + DX[dir];
                int nz = cell.y + DZ[dir];
                if (!L.Open(nx, nz) || L.Kind(cell.x, cell.y, dir) != EdgeKind.Open || !L.C(nx, nz).Has(CellFlags.Corridor))
                {
                    continue;
                }
                Edge(cell.x, cell.y, dir, EdgeKind.Wall);
                if (!Whole(start))
                {
                    Edge(cell.x, cell.y, dir, EdgeKind.Open);
                    continue;
                }
                wanted--;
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

        List<Vector2Int> HallCells(System.Func<int, int, bool> test = null)
        {
            var list = new List<Vector2Int>();
            foreach (Vector2Int cell in halls)
            {
                if (!L.C(cell.x, cell.y).Has(CellFlags.Path) && (test == null || test(cell.x, cell.y)))
                {
                    list.Add(cell);
                }
            }
            return list;
        }

        Vector2Int HallFar(int[] distance, float share)
        {
            int longest = 1;
            foreach (Vector2Int cell in halls)
            {
                longest = Mathf.Max(longest, distance[cell.x + cell.y * L.W]);
            }
            List<Vector2Int> cells = HallCells((x, z) => distance[x + z * L.W] >= longest * share);
            if (cells.Count == 0)
            {
                throw new GenerationException("no place for the guest");
            }
            return R.Pick(cells);
        }

        // ------------------------------------------------------------------ the puzzle

        List<Suite> Guests(int[] distance)
        {
            var options = new List<Suite>();
            foreach (Suite suite in suites)
            {
                if (distance[suite.door.x + suite.door.y * L.W] > 5)
                {
                    options.Add(suite);
                }
            }
            R.Shuffle(options);
            var chosen = new List<Suite>();
            foreach (Suite suite in options)
            {
                bool far = true;
                foreach (Suite other in chosen)
                {
                    far &= (suite.rect.center - other.rect.center).magnitude > 7f;
                }
                if (far)
                {
                    chosen.Add(suite);
                }
                if (chosen.Count == 3)
                {
                    break;
                }
            }
            if (chosen.Count < 3)
            {
                throw new GenerationException("guest rooms too close");
            }
            foreach (Suite suite in chosen)
            {
                suite.leaf.a = 1;
                suite.leaf.init = 2;
                int hx = suite.door.x + DX[suite.door.z];
                int hz = suite.door.y + DZ[suite.door.z];
                Sign("levha_rahatsiz", hx, hz, LevelBlueprint.Opposite(suite.door.z), 0.30f, 1.05f, new Vector2(0.11f, 0.165f));
            }
            return chosen;
        }

        List<EntityDef> Bells(List<Suite> guests)
        {
            var bells = new List<EntityDef>();
            for (int i = 0; i < guests.Count; i++)
            {
                Vector3Int wall = NeedWall(guests[i].room.cells, "bell", (x, z, dir) => !(x == guests[i].door.x && z == guests[i].door.y));
                Vector3 table = PutAtWall("yuvarlak_masa", wall.x, wall.y, wall.z, 0f, 0f, 0.9f, 0.06f);
                EntityDef bell = Add(EntityKind.Bell, "resepsiyon_zili", table + Vector3.up * 0.614f, FacingRoom(wall.z), 1.5f);
                bell.c = i + 1;
                bell.reach = 2.6f;
                byte light = Zone(Lamp1, 0.8f, Flicker.Candle, 0, table);
                Lamp(LampKind.Bulb, table + new Vector3(0.24f, 1.0f, 0.1f), 0f, new Vector2(0.05f, 0.05f), 0.6f, 6f, light);
                Put("samdan", table + new Vector3(0.24f, 0.614f, 0.1f), 0f, 1f, PropDef.NoCollide | PropDef.NoShadow, light);
                bells.Add(bell);
            }
            return bells;
        }

        EntityDef Reception(out EntityDef ledger, out List<EntityDef> keys)
        {
            // the desk stands in front of a side wall, the lift opposite of it
            bool west = R.Chance(0.5f);
            int back = west ? 2 : 0;
            int x = west ? lobby.xMin : lobby.xMax - 1;
            int z = lobby.yMin + 1 + R.Range(0, 2);
            Vector3 d = LevelBlueprint.DirVector(back);
            Vector3 along = Vector3.forward;
            Vector3 board = OnWall(x, z, back, 0f, 1.15f, 0.031f);
            Put("anahtarlik", board, FacingRoom(back), 1f, PropDef.NoCollide | PropDef.NoShadow);
            Use(x, z, back);
            Use(x, z, 4);
            keys = new List<EntityDef>();
            for (int i = 0; i < 3; i++)
            {
                EntityDef key = Pickup(Item.Key, board - d * 0.06f + along * (-0.35f + i * 0.35f) + Vector3.up * (0.24f + (i % 2) * 0.2f), FacingRoom(back) + 90f);
                keys.Add(key);
            }
            Vector3 desk = L.Center(x, z) - d * 0.55f;
            float yaw = FacingRoom(back);
            Put("kasa_bankosu", desk + along * 0.0f, yaw + 90f, 0.55f, PropDef.NoCollide);
            L.props.RemoveAt(L.props.Count - 1);
            for (int i = -1; i <= 1; i++)
            {
                Put("konsol", desk + along * (i * 1.2f), yaw, 1.25f);
            }
            float top = 0.738f * 1.25f;
            ledger = Add(EntityKind.Ledger, "defter", desk + Vector3.up * top + along * 0.3f, yaw + 180f);
            ledger.text = "l5.ledger";
            ledger.reach = 2.8f;
            Put("eski_telefon", desk + Vector3.up * top - along * 0.6f, yaw, 1f, PropDef.NoCollide | PropDef.NoShadow);
            Put("resepsiyon_zili", desk + Vector3.up * top + along * 0.95f, yaw, 1.2f, PropDef.NoCollide | PropDef.NoShadow);
            byte deskLight = Zone(Lamp1, 0.95f, Flicker.Steady, 0, desk);
            Put("abajur", desk + Vector3.up * top + along * 1.45f, yaw, 0.85f, PropDef.NoCollide | PropDef.NoShadow, deskLight);
            Lamp(LampKind.Bulb, desk + Vector3.up * (top + 0.42f) + along * 1.45f, 0f, new Vector2(0.2f, 0.2f), 1.1f, 8f, deskLight);
            Sign("levha_resepsiyon", x, z, back, 0f, 2.3f, new Vector2(1.4f, 0.32f));

            int front = LevelBlueprint.Opposite(back);
            int lx = west ? lobby.xMax - 1 : lobby.xMin;
            int lz = lobby.yMax - 2;
            lobbyRoom.cells.Remove(new Vector2Int(lx, lz));
            EntityDef lift = LiftIn(new Vector2Int(lx, lz), LevelBlueprint.Opposite(front), 2.75f, 1, "levha_asansorotel", out Vector2Int outside);
            publicCells.Add(new Vector2Int(lx, lz));

            Vector3 middle = (L.Center(lobby.xMin, lobby.yMin) + L.Center(lobby.xMax - 1, lobby.yMax - 1)) * 0.5f;
            byte chandelier = Zone(Lamp1, 1f, Flicker.Nervous, 0, middle);
            Put("avize", middle + Vector3.up * (4.4f - 1.25f), 20f, 1.25f, PropDef.NoCollide | PropDef.NoShadow, chandelier);
            Lamp(LampKind.Bulb, middle + Vector3.up * 3.35f, 0f, new Vector2(0.7f, 0.7f), 7.5f, 17f, chandelier);
            Put("kanepe", middle + new Vector3(0f, 0f, -1.4f), 0f);
            Put("koltuk", middle + new Vector3(-1.7f, 0f, 0.2f), 80f, 1f, PropDef.Drift);
            Put("koltuk", middle + new Vector3(1.7f, 0f, 0.1f), 285f, 1f, PropDef.Drift);
            Put("sehpa", middle + new Vector3(0f, 0f, 0.1f), 4f);
            Put("vazo", middle + new Vector3(0.2f, 0.41f, 0.1f), 0f, 0.8f, PropDef.NoCollide | PropDef.NoShadow);
            Put("bagaj_arabasi", L.Center(outside.x, outside.y) + new Vector3(0f, 0f, -1.9f), 25f, 1f, PropDef.Drift);
            foreach (string key in new[] { "sarkacli_saat", "konsol", "piyano", "saksi", "saksi" })
            {
                Vector3Int? wall = FindWall(lobbyRoom.cells);
                if (wall != null)
                {
                    PutAtWall(key, wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.3f, 0.3f), 0f, 1f, 0.04f);
                }
            }
            Paintings(lobbyRoom.cells, 4);
            return lift;
        }

        /// <summary>Rows of bookcases. One of them can be pushed aside.</summary>
        EntityDef Library(out Vector2Int hidden)
        {
            EntityDef shelf = null;
            hidden = Vector2Int.zero;
            // a corner of the library is walled off behind the case that moves
            for (int attempt = 0; attempt < 30 && shelf == null; attempt++)
            {
                int cx = R.Chance(0.5f) ? library.xMin : library.xMax - 1;
                int cz = R.Chance(0.5f) ? library.yMin : library.yMax - 1;
                if (L.C(cx, cz).Has(CellFlags.Path))
                {
                    continue;
                }
                int dir = cx == library.xMin ? 0 : 2;
                int side = cz == library.yMin ? 1 : 3;
                if (L.C(cx + DX[dir], cz).Has(CellFlags.Path))
                {
                    continue;
                }
                hidden = new Vector2Int(cx, cz);
                libraryRoom.cells.Remove(hidden);
                Enclose(hidden, dir, "gizli", Surf.ConcreteDirty, Surf.PlasterBroken, Surf.ConcreteDark, 2.7f, EdgeKind.Arch, 1);
                L.C(cx, cz).flags |= CellFlags.Secret;
                Edge(cx, cz, side, EdgeKind.Wall);
                Vector3 front = EdgePoint(cx, cz, dir) + LevelBlueprint.DirVector(dir) * 0.42f;
                shelf = Add(EntityKind.Switch, "kitaplik", front, LevelBlueprint.YawOf(dir));
                shelf.text = "bookcase";
                shelf.x = cx;
                shelf.z = cz;
                shelf.dir = dir;
                shelf.a = side == 1 ? 1 : -1;               // the way that is free to slide
                shelf.reach = 2.7f;
                Use(cx + DX[dir], cz, LevelBlueprint.Opposite(dir));
                Use(cx + DX[dir], cz + DZ[side], LevelBlueprint.Opposite(dir));
                MarkFloor(Claw, front + new Vector3(0f, 0f, side == 1 ? 1.2f : -1.2f), 1.3f, 0.8f, 0f);
            }
            if (shelf == null)
            {
                throw new GenerationException("no place for the bookcase");
            }
            for (int i = 0; i < 7; i++)
            {
                Vector3Int? wall = FindWall(libraryRoom.cells);
                if (wall != null)
                {
                    Vector3 pos = PutAtWall("kitaplik", wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.5f, 0.5f), 0f, 1f, 0.03f);
                    Put("kitaplar", pos + Vector3.up * 1.22f, FacingRoom(wall.Value.z), 1f, PropDef.NoCollide | PropDef.NoShadow);
                }
            }
            Vector3 centre = (L.Center(library.xMin, library.yMin) + L.Center(library.xMax - 1, library.yMax - 1)) * 0.5f;
            Put("yemek_masasi", centre, 0f);
            byte light = Zone(Lamp1, 0.9f, Flicker.Steady, 0, centre);
            Put("abajur", centre + Vector3.up * 0.7f, 30f, 0.9f, PropDef.NoCollide | PropDef.NoShadow, light);
            Lamp(LampKind.Bulb, centre + Vector3.up * 1.18f, 0f, new Vector2(0.2f, 0.2f), 3.6f, 13f, light);
            EntityDef tape = Add(EntityKind.Tape, "kasetcalar", centre + new Vector3(-0.5f, 0.7f, 0f), 200f);
            tape.text = "l5.tape";
            Put("koltuk", centre + new Vector3(0f, 0f, 1.6f), 185f, 1f, PropDef.Drift);
            Put("sallanan", centre + new Vector3(-1.9f, 0f, -1.1f), 40f, 1f, PropDef.Drift);
            Paintings(libraryRoom.cells, 2);
            return shelf;
        }

        void Dining()
        {
            Vector3 centre = (L.Center(dining.xMin, dining.yMin) + L.Center(dining.xMax - 1, dining.yMax - 1)) * 0.5f;
            byte chandelier = Zone(Lamp2, 0.8f, Flicker.Dying, 0, centre);
            Put("avize2", centre + Vector3.up * (3.8f - 1.05f), 0f, 1.15f, PropDef.NoCollide | PropDef.NoShadow, chandelier);
            Lamp(LampKind.Bulb, centre + Vector3.up * 2.95f, 0f, new Vector2(0.5f, 0.5f), 4.6f, 14f, chandelier);
            byte candles = Zone(Lamp2, 0.9f, Flicker.Candle, 0, centre);
            for (int z = dining.yMin; z < dining.yMax; z++)
            {
                for (int x = dining.xMin; x < dining.xMax; x++)
                {
                    if ((x + z) % 2 != 0 || L.C(x, z).Has(CellFlags.Path) || !R.Chance(0.75f))
                    {
                        continue;
                    }
                    Vector3 table = L.Center(x, z) + Jitter(0.3f);
                    Put("yuvarlak_masa", table, R.Range(0f, 360f));
                    int seats = R.Range(2, 5);
                    for (int i = 0; i < seats; i++)
                    {
                        float angle = i * 360f / seats + R.Range(-15f, 15f);
                        Vector3 out1 = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                        Put("yemek_sandalyesi", table + out1 * R.Range(0.75f, 1.0f), angle + 180f + R.Range(-20f, 20f), 1f, PropDef.Drift);
                    }
                    if (R.Chance(0.5f))
                    {
                        Put("samdan", table + Vector3.up * 0.682f, R.Range(0f, 360f), 1f, PropDef.NoCollide | PropDef.NoShadow, candles);
                        Lamp(LampKind.Bulb, table + Vector3.up * 1.12f, 0f, new Vector2(0.05f, 0.05f), 0.5f, 5.5f, candles);
                    }
                    Use(x, z, 4);
                }
            }
            Vector3Int? wall = FindWall(diningRoom.cells);
            if (wall != null)
            {
                PutAtWall("boyali_dolap", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 0f, 1f, 0.04f);
            }
            wall = FindWall(diningRoom.cells);
            if (wall != null)
            {
                PutAtWall("somine_saati", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 1.4f, 1f, 0.02f, PropDef.NoCollide);
            }
            Paintings(diningRoom.cells, 3);
        }

        // ------------------------------------------------------------------ rooms of the guests

        void Furnish(Suite suite, bool guest)
        {
            List<Vector2Int> cells = suite.room.cells;
            Vector2Int entry = new Vector2Int(suite.door.x, suite.door.y);
            L.C(entry.x, entry.y).flags |= CellFlags.Path;
            int far = LevelBlueprint.Opposite(suite.door.z);
            bool dark = !guest && R.Chance(0.28f);
            byte lamp = Zone(Lamp1, 0.85f, R.Chance(0.25f) ? Flicker.Nervous : Flicker.Steady, 0, L.Center(entry.x, entry.y));
            // the bed stands with its head against the outer wall
            Vector3Int? bedWall = FindWall(cells, (x, z, dir) => dir == far);
            if (bedWall != null)
            {
                string bed = R.Chance(0.55f) ? "gotik_yatak" : "eski_yatak";
                Vector3Int w = bedWall.Value;
                PutAtWall(bed, w.x, w.y, w.z, 0f, 0f, 1f, 0.04f);
                Use(w.x, w.y, 4);
                float side = PropTable.Get(bed).size.x * 0.5f + 0.32f;
                Vector3 stand = OnWall(w.x, w.y, w.z, side, 0f, 0.27f);
                Put(R.Chance(0.5f) ? "komodin" : "komodin2", stand, FacingRoom(w.z));
                if (!dark)
                {
                    Put("abajur", stand + Vector3.up * 0.65f, R.Range(0f, 360f), 0.8f, PropDef.NoCollide | PropDef.NoShadow, lamp);
                    Lamp(LampKind.Bulb, stand + Vector3.up * 1.05f, 0f, new Vector2(0.2f, 0.2f), 2.3f, 10f, lamp);
                }
            }
            Vector3Int? windowWall = FindWall(cells, (x, z, dir) => dir == far);
            if (windowWall != null)
            {
                Vector3Int w = windowWall.Value;
                byte night = Zone(Night, 0.8f, Flicker.Steady, 0, L.Center(w.x, w.y));
                Sign("pencere_gece", w.x, w.y, w.z, 0f, 1.5f, new Vector2(1.5f, 1.7f), 1, 0f, "", night);
                Put("perde", OnWall(w.x, w.y, w.z, 0f, 0.34f, 0.1f), FacingRoom(w.z), 1f, PropDef.NoCollide | PropDef.NoShadow);
                Lamp(LampKind.Bulb, OnWall(w.x, w.y, w.z, 0f, 1.5f, 0.35f), 0f, new Vector2(0.8f, 0.8f), 0.7f, 8f, night);
                Use(w.x, w.y, w.z);
            }
            Vector3Int? closet = FindWall(cells);
            if (closet != null)
            {
                EntityDef hide = AddAtWall(EntityKind.Hide, "gardirop", closet.Value, 0f);
                hide.reach = 2.6f;
            }
            string[] extra = { "koltuk", "ayna", "bavul", "konsol", "radyator", "tekerlekli_sandalye", "vazo", "boyali_dolap" };
            int count = R.Range(1, 4);
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    break;
                }
                string key = R.Pick(extra);
                PutAtWall(key, wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.4f, 0.4f), key == "ayna" ? 0.75f : 0f, 1f, 0.03f, key == "ayna" ? PropDef.NoCollide : 0);
            }
            if (R.Chance(0.55f))
            {
                Vector3Int? wall = FindWall(cells);
                if (wall != null)
                {
                    EntityDef box = Container("komodin2", wall.Value, R.Chance(0.6f) ? Supply() : Item.None);
                    box.text = "cabinet";
                }
            }
            Paintings(cells, 1);
        }

        void Paintings(List<Vector2Int> cells, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                Portrait(wall.Value, R.Range(-0.2f, 0.2f), 1.34f, R.Range(-2.5f, 2.5f));
                Use(wall.Value.x, wall.Value.y, wall.Value.z);
            }
        }

        void Portrait(Vector3Int wall, float u, float y, float roll)
        {
            portrait = portrait % 19 + 1;
            Vector3 pos = OnWall(wall.x, wall.y, wall.z, u, y, 0.012f);
            Put("cerceve2", pos, FacingRoom(wall.z), 1.25f, PropDef.NoCollide | PropDef.NoShadow);
            L.signs.Add(new SignDef
            {
                image = "portre_" + portrait, pos = pos + Vector3.up * 0.4375f - LevelBlueprint.DirVector(wall.z) * 0.012f, normal = -LevelBlueprint.DirVector(wall.z),
                size = new Vector2(0.45f, 0.70f), tint = Color.white,
            });
        }

        // ------------------------------------------------------------------ corridors

        void Corridors(Vector2Int start, int[] distance)
        {
            var steady = Zone(Lamp1, 1f, Flicker.Steady, 0, Vector3.zero);
            var nervous = Zone(Lamp1, 0.95f, Flicker.Nervous, 0, Vector3.zero);
            var dying = Zone(Lamp2, 0.85f, Flicker.Dying, 0, Vector3.zero);
            foreach (Vector2Int cell in halls)
            {
                if ((cell.x + cell.y) % 2 != 0)
                {
                    continue;
                }
                for (int k = 0; k < 4; k++)
                {
                    int dir = (k + cell.x / 2 + cell.y) & 3;
                    if (!SolidWall(cell.x, cell.y, dir) || !Free(cell.x, cell.y, dir))
                    {
                        continue;
                    }
                    float roll = R.Value;
                    if (roll > 0.93f)
                    {
                        break;
                    }
                    byte zone = roll < 0.58f ? steady : roll < 0.76f ? nervous : dying;
                    WallLamp(cell.x, cell.y, dir, 0f, 1.72f, zone, 2.7f, 10.5f, "aplik");
                    Use(cell.x, cell.y, dir);
                    break;
                }
            }
            List<Vector2Int> free = HallCells();
            Paintings(free, 12);
            foreach (string key in new[] { "konsol", "konsol", "koltuk", "vazo", "bavul", "sarkacli_saat", "saksi", "tekerlekli_sandalye", "eski_telefon" })
            {
                Vector3Int? wall = FindWall(free);
                if (wall == null)
                {
                    continue;
                }
                Vector3Int w = wall.Value;
                if (key == "eski_telefon")
                {
                    Vector3 table = PutAtWall("konsol", w.x, w.y, w.z);
                    EntityDef phone = Add(EntityKind.Phone, "eski_telefon", table + Vector3.up * 0.738f, FacingRoom(w.z));
                    phone.text = "phone";
                    L.vars["phone"] = phone.id;
                    continue;
                }
                PutAtWall(key, w.x, w.y, w.z, R.Range(-0.3f, 0.3f), 0f, 1f, 0.03f, PropDef.Drift);
            }
            Scatter(free, "yangin_tupu", 3, 0.4f, 1f, PropDef.NoCollide);
        }

        /// <summary>Portraits that know the number of a room. Touching them has a price.</summary>
        void Whispering(int[] distance, List<Suite> guests)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector3Int? found = FindWall(HallCells((x, z) => distance[x + z * L.W] > 3));
                if (found == null)
                {
                    return;
                }
                Vector3Int wall = found.Value;
                Use(wall.x, wall.y, wall.z);
                EntityDef frame = Add(EntityKind.Portrait, "cerceve2", OnWall(wall.x, wall.y, wall.z, 0f, 1.3f, 0.012f), FacingRoom(wall.z), 1.25f);
                frame.text = "portrait";
                frame.a = 1 + R.Range(0, 19);
                frame.b = guests[i].number;
                frame.c = i + 1;
                frame.dir = wall.z;
                frame.reach = 2.6f;
            }
        }

        /// <summary>Pairs of identical closets. Whoever closes the door inside one of them opens it in the other.</summary>
        List<EntityDef> Portals(Vector2Int start)
        {
            var made = new List<EntityDef>();
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in halls)
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    if (nx > 0 && nz > 0 && nx < L.W - 1 && nz < L.H - 1 && !L.Open(nx, nz) && Free(cell.x, cell.y, dir))
                    {
                        options.Add(new Vector3Int(nx, nz, LevelBlueprint.Opposite(dir)));
                    }
                }
            }
            R.Shuffle(options);
            var taken = new List<Vector3Int>();
            foreach (Vector3Int option in options)
            {
                if (taken.Count >= 4)
                {
                    break;
                }
                bool far = !L.Open(option.x, option.y);
                foreach (Vector3Int other in taken)
                {
                    far &= Mathf.Abs(other.x - option.x) + Mathf.Abs(other.y - option.y) > 6;
                }
                if (far)
                {
                    taken.Add(option);
                }
            }
            for (int i = 0; i + 1 < taken.Count; i += 2)
            {
                EntityDef a = Closet(taken[i]);
                EntityDef b = Closet(taken[i + 1]);
                a.b = b.id;
                b.b = a.id;
                made.Add(a);
                made.Add(b);
            }
            return made;
        }

        EntityDef Closet(Vector3Int at)
        {
            Carve("dolap", new RectInt(at.x, at.y, 1, 1), Surf.HotelCarpet, Surf.HotelWall, Surf.Plaster, 0f, 2.6f, CellFlags.NoSpawn);
            for (int dir = 0; dir < 4; dir++)
            {
                Edge(at.x, at.y, dir, EdgeKind.Wall);
            }
            EntityDef door = Door(at.x, at.y, at.z, "kapi_otel");
            Suite plate = new Suite { door = at, number = nextNumber++ };
            Number(plate);
            Vector3 centre = L.Center(at.x, at.y);
            EntityDef portal = Add(EntityKind.Console, "", centre, LevelBlueprint.YawOf(at.z));
            portal.text = "portal";
            portal.c = door.id;
            portal.x = at.x;
            portal.z = at.y;
            portal.dir = at.z;
            // exactly the same furniture in every one of them
            int back = LevelBlueprint.Opposite(at.z);
            byte light = Zone(Lamp1, 0.8f, Flicker.Steady, 0, centre);
            WallLamp(at.x, at.y, back, 0f, 1.75f, light, 0.8f, 5f, "aplik");
            Sign("levha_kat", at.x, at.y, back, 0f, 1.35f, new Vector2(0.34f, 0.15f));
            UseAll(at.x, at.y);
            return portal;
        }

        void Shifting(Vector2Int start)
        {
            int wanted = endless ? 3 : 4 + difficulty * 2;
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in halls)
            {
                for (int dir = 0; dir < 2; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    if (L.Open(nx, nz) && L.C(nx, nz).Has(CellFlags.Corridor) && L.Kind(cell.x, cell.y, dir) == EdgeKind.Open
                        && L.Kind(cell.x, cell.y, (dir + 1) & 3) != EdgeKind.Open && L.Kind(cell.x, cell.y, (dir + 3) & 3) != EdgeKind.Open
                        && Mathf.Abs(cell.x - start.x) + Mathf.Abs(cell.y - start.y) > 3)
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
                    return;
                }
                Edge(o.x, o.y, o.z, EdgeKind.Shift);
                if (!Whole(start))
                {
                    Edge(o.x, o.y, o.z, EdgeKind.Open);
                    continue;
                }
                EntityDef shift = Add(EntityKind.Shift, "", EdgePoint(o.x, o.y, o.z), LevelBlueprint.YawOf(o.z));
                shift.x = o.x;
                shift.z = o.y;
                shift.dir = o.z;
                shift.init = R.Chance(0.35f) ? 1 : 0;
                wanted--;
            }
        }
    }
}
