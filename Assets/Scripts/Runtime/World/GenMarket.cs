using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 6, the endless market. Shelves one can look over but also crouch behind, aisles that rearrange themselves
    /// and a till that only accepts what is on the list.</summary>
    public sealed class GenMarket : SharedGenerator
    {
        public const float ShelfLength = 4.349f;
        const float High = 5f, Low = 3.3f;
        const int Cans = 1, Dry = 2, Drinks = 3, Cleaning = 4, Dairy = 5, Snacks = 6;

        /// <summary>The index is the number used in the shopping list. Model "mal_x", name "product.x".</summary>
        public static readonly string[] Goods = { "corba", "seftali", "misir", "gevrek", "sut", "deterjan", "su", "cips" };
        static readonly int[] SectionOf = { Cans, Cans, Cans, Dry, Dairy, Cleaning, Drinks, Snacks };
        const int Milk = 4;

        enum RowKind : byte { Shelf, Stocked, Wall, Gap, Moving, Rack, Freezer }

        sealed class Row
        {
            public int node, block, section;
            public RowKind kind;
        }

        static readonly Color White = new Color(0.90f, 1f, 0.95f);
        static readonly Color Frost = new Color(0.62f, 0.84f, 1f);
        static readonly Color Warm = new Color(1f, 0.80f, 0.55f);
        static readonly float[] Boards = { 0.08f, 0.44f, 0.80f, 1.07f };
        static readonly float[] Bays = { -1.62f, -0.54f, 0.54f, 1.62f };

        readonly List<Row> rows = new List<Row>();
        readonly HashSet<int> taken = new HashSet<int>();
        RectInt front, hall, cold, office, depot, staff;
        Room frontRoom, hallRoom, coldRoom, officeRoom, depotRoom, staffRoom;
        Vector2Int booth;
        int boothSide, blocks, gateX, startX;
        bool mirrored;
        int[] list;

        protected override void Build()
        {
            blocks = endless ? 2 : 3;
            int wide = (endless ? 18 : 22) + difficulty + Mathf.Min(players, 6) / 2;
            int deep = 2 + blocks * 4;
            Begin(wide + 4, 5 + deep + 5, 3f);
            ceilLimit = 3.4f;
            Look();
            mirrored = R.Chance(0.5f);
            front = new RectInt(2, 3, wide, 2);
            hall = new RectInt(2, 5, wide, deep);
            frontRoom = Carve("kasalar", front, Surf.MarketFloor, Surf.Plaster, Surf.OfficeCeiling, 0f, Low);
            hallRoom = Carve("salon", hall, Surf.MarketFloor, Surf.Plaster, Surf.OfficeCeiling, 0f, High);
            Border(new RectInt(2, 3, wide, deep + 2));

            BackRooms();
            EntityDef exit = WayOut(out EntityDef gate);
            Vector2Int startCell = WayIn();
            List<EntityDef> stores = HiddenStores();

            PlanRows();
            Fences();
            Blockers();
            if (!Whole(startCell))
            {
                throw new GenerationException("the hall falls apart");
            }

            EntityDef coldDoor = DoorTo(cold, 1 + R.Range(0, 2), "kapi_celik", 3, "levha_soguk", new Vector2(0.95f, 0.32f));
            coldDoor.c = 7;
            bool keyed = R.Chance(0.5f);
            EntityDef officeDoor = DoorTo(office, 1, "kapi_ofis", keyed ? 1 : 0, "levha_mudur", new Vector2(0.62f, 0.22f));
            DepotDoors();
            if (staffRoom != null)
            {
                DoorTo(staff, R.Range(0, 3), "kapi_metal", 0, "levha_personel", new Vector2(0.88f, 0.22f));
            }
            int[] distance = Distances(startCell);

            EntityDef register = Tills();
            gate.b = register.id;
            EntityDef key = LostProperty(keyed);
            Shop();
            Products();
            EntityDef card = FurnishOffice();
            EntityDef milk = FurnishCold();
            EntityDef spare = FurnishDepot(out EntityDef barrier, out EntityDef tool);
            FurnishStaff();
            FurnishBooth();
            FurnishHidden(stores);
            Entrance();
            Structure();
            Signs();
            Lights();
            Walls(distance);

            List<Vector2Int> floor = OpenCells((x, z) => Calm(x, z) && (hall.Contains(new Vector2Int(x, z)) || front.Contains(new Vector2Int(x, z))));
            Hides(floor, "dolap_tek", 3 + players / 3);
            Scatter(floor, "yangin_tupu", 4, 0.4f, 1f, PropDef.NoCollide);
            Scatter(floor, "guvenlik_kamerasi", 6, 2.7f, 1.2f, PropDef.NoCollide);
            Scatter(floor, "yangin_alarmi", 3, 1.45f, 1f, PropDef.NoCollide);
            Paper("l6.chime", staffRoom != null ? staffRoom.cells : depotRoom.cells, 1f);
            Paper("l6.announcer", officeRoom.cells, 1f);
            Vector2Int beside = new Vector2Int(coldDoor.x + (coldDoor.x == cold.xMin ? 1 : -1), hall.yMax - 1);
            Document("l6.cold", OnWall(beside.x, beside.y, 1, 0f, 1.45f, 0.01f), FacingRoom(1), 1).dir = 1;
            Supplies(distance, 1.15f, "koli");
            var gateCell = new Vector2Int(gateX, front.yMin);
            Arrows(gateCell, distance, 5, new Color(0.2f, 0.65f, 0.35f));
            Decay(new Wear { drip = 0.10f, rust = 0.03f, mould = 0.06f, crack = 0.05f, writing = 0.02f, floor = 0.13f, ceiling = 0.05f, debris = 0.05f });

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = 0f;
            L.vars["register"] = register.id;
            L.vars["gate"] = gate.id;
            L.vars["cold"] = coldDoor.id;
            L.vars["spotGate"] = gateX + front.yMin * L.W;
            L.vars["spotCold"] = coldDoor.x + (hall.yMax - 1) * L.W;
            L.vars["spotDesk"] = desk.x + desk.y * L.W;

            if (key != null)
            {
                Step(key.id, "plan.key", Item.None, Item.Key);
                Step(officeDoor.id, "plan.unlock", Item.Key);
            }
            Step(card.id, "plan.card", Item.None, Item.Keycard);
            Step(coldDoor.id, "plan.cold", Item.Keycard);
            foreach (int kind in list)
            {
                Step(kind == Milk ? milk.id : goods[kind][0].id, "plan.product");
            }
            Step(register.id, "plan.register", Item.None, Item.None, 0, 5f);
            Step(exit.id, "plan.leave");
            Step(tool.id, "plan.tool", Item.None, tool.item, 0, 0f, true);
            Step(barrier.id, "plan.barrier", tool.item, Item.None, 0, 0f, true);
            Step(spare.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            Vector2Int nest = FarCell(distance, startCell, 0.55f);
            L.spawns.Add(new SpawnDef { creature = "anonscu", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f) });
            if (difficulty >= 2 || players >= 5)
            {
                Vector2Int next = FarCell(distance, startCell, 0.4f);
                L.spawns.Add(new SpawnDef { creature = "anonscu", pos = L.Center(next.x, next.y), yaw = R.Range(0f, 360f), a = 1 });
            }
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.ConcreteDark;
            style.baseboardHeight = 0.17f;
            style.baseboardDepth = 0.02f;
            style.casing = Surf.MetalOld;
            style.casingWidth = 0.07f;
            style.fogColor = new Color(0.46f, 0.53f, 0.52f);
            style.fogDensity = 0.021f;
            style.ambient = new Color(0.010f, 0.012f, 0.012f);
            style.shadowsTint = new Color(0.94f, 1.01f, 1.02f);
            style.highlightsTint = new Color(1f, 1.01f, 0.97f);
            style.saturation = -8f;
            style.contrast = 13f;
            style.viewDistance = 48f;
            style.wetness = 0.10f;
            style.stain = 0.75f;
            style.reverbRoom = 0.62f;
            style.bounce = 1.15f;
            style.bounceTint = new Color(0.97f, 1f, 0.98f);
            style.exposure = 1.35f;
        }

        // ------------------------------------------------------------------ rooms

        /// <summary>First row of cells of a block of shelves.</summary>
        int First(int block) => hall.yMin + 2 + block * 4;
        float Middle(int block) => (First(block) + 1.5f) * L.cs;

        void BackRooms()
        {
            int at = 0;
            RectInt Place(int width, int depth)
            {
                int x = mirrored ? hall.xMax - at - width : hall.xMin + at;
                at += width;
                return new RectInt(x, hall.yMax, width, depth);
            }
            if (!endless)
            {
                staff = Place(3, 3);
            }
            cold = Place(4, 3);
            office = Place(3, 2);
            RectInt cabin = Place(1, 1);
            depot = Place(Mathf.Min(hall.width - at, 10), 4);
            booth = new Vector2Int(cabin.x, cabin.y);
            boothSide = mirrored ? 2 : 0;
            if (!endless)
            {
                staffRoom = Carve("personel", staff, Surf.TileDirty, Surf.Tile, Surf.OfficeCeiling, 0f, 2.8f);
                Border(staff);
            }
            coldRoom = Carve("soguk", cold, Surf.DiamondPlate, Surf.TileLarge, Surf.TileLarge, 0f, 3f, CellFlags.Cold | CellFlags.NoSpawn);
            Border(cold);
            officeRoom = Carve("mudur", office, Surf.OfficeCarpet, Surf.InnerWall, Surf.OfficeCeiling, 0f, 2.8f);
            Border(office);
            depotRoom = Carve("depo", depot, Surf.ConcreteDirty, Surf.ConcreteWall, Surf.ConcreteDark, 0f, 4.2f);
            Border(depot);
            Carve("kabin", cabin, Surf.OfficeCarpet, Surf.DarkWood, Surf.OfficeCeiling, 0f, 2.7f, CellFlags.NoSpawn | CellFlags.Secret);
            Border(cabin);
            // everybody can look into the booth, nobody can see a door
            Edge(booth.x, booth.y, 3, EdgeKind.Window);
            Use(booth.x, booth.y, 3);
            Use(booth.x, booth.y - 1, 1);
            FalseWall(booth, boothSide);
        }

        EntityDef DoorTo(RectInt room, int offset, string leaf, int lockKind, string sign, Vector2 size)
        {
            int x = room.xMin + offset;
            EntityDef door = Door(x, room.yMin, 3, leaf, lockKind, false);
            Sign(sign, x, room.yMin - 1, 1, 0f, 2.32f, size);
            L.C(x, room.yMin).flags |= CellFlags.Path;
            L.C(x, room.yMin - 1).flags |= CellFlags.Path;
            return door;
        }

        void DepotDoors()
        {
            int x = R.Range(depot.xMin + 1, depot.xMax - 1);
            Edge(x, depot.yMin, 3, EdgeKind.Arch);
            Use(x, depot.yMin, 3);
            Use(x, depot.yMin - 1, 1);
            L.C(x, depot.yMin).flags |= CellFlags.Path;
            L.C(x, depot.yMin - 1).flags |= CellFlags.Path;
            Sign("levha_deposu", x, depot.yMin - 1, 1, 0f, 2.8f, new Vector2(1.7f, 0.34f));
            // a second way in, so nobody can be cornered between the racks
            int other = x < depot.xMin + depot.width / 2 ? depot.xMax - 1 : depot.xMin;
            DoorTo(depot, other - depot.xMin, "kapi_metal", 0, "levha_personel", new Vector2(0.88f, 0.22f));
        }

        EntityDef WayOut(out EntityDef gate)
        {
            gateX = mirrored ? hall.xMax - 3 - R.Range(0, 3) : hall.xMin + 2 + R.Range(0, 3);
            var rect = new RectInt(gateX - 1, 1, 3, 2);
            Carve("cikis", rect, Surf.Mosaic, Surf.MetroTile, Surf.ConcretePanel, 0f, 2.95f, CellFlags.NoSpawn | CellFlags.Path);
            Border(rect);
            int z = front.yMin;
            Edge(gateX, z, 3, EdgeKind.Gate);
            gate = Add(EntityKind.Gate, "kepenk_kanat", EdgePoint(gateX, z, 3), LevelBlueprint.YawOf(3));
            gate.x = gateX;
            gate.z = z;
            gate.dir = 3;
            gate.a = 2;
            Use(gateX, z, 3);
            Use(gateX, z - 1, 1);
            L.C(gateX, z).flags |= CellFlags.Path;
            Sign("levha_cikiskepenk", gateX, z, 3, 0f, 2.98f, new Vector2(1.5f, 0.47f), 1);
            byte light = Zone(new Color(0.55f, 1f, 0.72f), 0.8f, Flicker.Steady, 0, L.Center(gateX, z));
            Lamp(LampKind.Bulb, OnWall(gateX, z, 3, 0f, 2.75f, 0.45f), 0f, new Vector2(0.8f, 0.2f), 0.55f, 8f, light);

            var wall = new Vector3Int(gateX + R.Range(-1, 2), 1, 3);
            EntityDef exit = Add(EntityKind.Exit, "kapi_yangin", OnWall(wall.x, wall.y, 3, 0f, 0f, 0f), FacingRoom(3));
            exit.x = wall.x;
            exit.z = wall.y;
            exit.dir = 3;
            exit.a = 1;
            Use(wall.x, wall.y, 3);
            Sign("levha_peron", wall.x, wall.y, 3, 0f, 2.5f, new Vector2(1.45f, 0.39f));
            byte tunnel = Zone(Warm, 0.8f, Flicker.Nervous, 0, exit.pos);
            WallLamp(wall.x, wall.y, 3, 1.05f, 2.05f, tunnel, 0.9f, 8f);
            int side = wall.x >= gateX ? 2 : 0;
            int column = side == 2 ? rect.xMin : rect.xMax - 1;
            PutAtWall("bilet_kiosku", column, 1, side, 0.3f);
            Sign("metro_hat", column, 2, side, 0f, 1.7f, new Vector2(2.2f, 0.275f));
            return exit;
        }

        Vector2Int WayIn()
        {
            startX = mirrored ? hall.xMin + 2 + R.Range(0, 3) : hall.xMax - 3 - R.Range(0, 3);
            var rect = new RectInt(startX - 1, 1, 3, 2);
            Carve("giris", rect, Surf.TileDirty, Surf.Plaster, Surf.OfficeCeiling, 0f, 3f, CellFlags.NoSpawn | CellFlags.Path);
            Border(rect);
            for (int i = -1; i <= 1; i++)
            {
                Edge(startX + i, 2, 1, i == 0 ? EdgeKind.Arch : EdgeKind.Window);
                Use(startX + i, 3, 3);
                Use(startX + i, 2, 1);
            }
            L.C(startX, 3).flags |= CellFlags.Path;
            return new Vector2Int(startX, 1);
        }

        void Entrance()
        {
            // the doors to the street are shut for good
            for (int i = -1; i <= 1; i++)
            {
                PutAtWall("kepenk", startX + i, 1, 3, 0f, 0f, 1f, 0.02f);
            }
            Vector3 shutter = OnWall(startX, 1, 3, 0f, 1.62f, 0.34f);
            L.signs.Add(new SignDef { image = "levha_kapali", pos = shutter, normal = Vector3.forward, size = new Vector2(0.75f, 0.3f), roll = R.Range(-3f, 3f), tint = Color.white });
            int far = mirrored ? 2 : 0;
            int column = mirrored ? startX - 1 : startX + 1;
            for (int k = 0; k < 6; k++)
            {
                Put("market_arabasi", OnWall(column, 1, far, -0.9f + k * 0.29f, 0f, 0.42f), 0f, 1f, k > 0 && k < 5 ? PropDef.NoShadow : 0);
            }
            Use(column, 1, far);
            int near = LevelBlueprint.Opposite(far);
            int other = mirrored ? startX + 1 : startX - 1;
            Vector3 stack = OnWall(other, 1, near, 0.6f, 0f, 0.32f);
            for (int k = 0; k < 6; k++)
            {
                Put("sepet", stack + Vector3.up * (k * 0.062f), 90f + R.Range(-3f, 3f), 1f, k > 0 ? PropDef.NoCollide : 0);
            }
            EntityDef paper = Document("l6.list", OnWall(other, 2, near, 0f, 1.5f, 0.01f), FacingRoom(near), 1);
            paper.dir = near;
            Use(other, 2, near);
            byte light = Zone(White, 0.9f, Flicker.Nervous, 0, L.Center(startX, 1));
            Panel(startX, 1, light, 2.2f, true);
            Panel(startX - 1, 2, light, 1.4f, true);
            Panel(startX + 1, 2, DeadZone(), 0f, true);
            Put("turnike", L.Center(startX, 2) + new Vector3(-1.05f, 0f, 1.35f), 0f);
            Put("turnike", L.Center(startX, 2) + new Vector3(1.05f, 0f, 1.35f), 180f);
        }

        /// <summary>Small stock rooms behind walls that are not there.</summary>
        List<EntityDef> HiddenStores()
        {
            var made = new List<EntityDef>();
            int count = endless ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                bool west = i == 0 ? R.Chance(0.5f) : made[0].x > L.W / 2;
                int x = west ? 1 : L.W - 2;
                int z = First(R.Range(0, blocks)) + R.Range(0, 3);
                Carve("gizli", new RectInt(x, z, 1, 1), Surf.ConcreteDirty, Surf.ConcretePanel, Surf.ConcreteDark, 0f, 2.7f, CellFlags.NoSpawn | CellFlags.Secret);
                for (int dir = 0; dir < 4; dir++)
                {
                    Edge(x, z, dir, EdgeKind.Wall);
                }
                made.Add(FalseWall(new Vector2Int(x, z), west ? 0 : 2));
            }
            return made;
        }

        void FurnishHidden(List<EntityDef> doors)
        {
            foreach (EntityDef door in doors)
            {
                int back = LevelBlueprint.Opposite(door.dir);
                Vector3 rack = PutAtWall("celik_raf2", door.x, door.z, back, 0f, 0f, 1f, 0.03f);
                float yaw = FacingRoom(back);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                for (int i = 0; i < 3 + players / 3; i++)
                {
                    Item item = Supply();
                    Pickup(item, rack + turn * new Vector3(RackSpots[i % 7].x, RackSpots[i % 7].y, 0.05f), R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
                }
                PutAtWall("palet", door.x, door.z, (back + 1) & 3, 0f, 0f, 1f, 0.05f);
                byte light = Zone(Warm, 0.55f, Flicker.Candle, 0, L.Center(door.x, door.z));
                Lamp(LampKind.Bulb, L.Center(door.x, door.z) + Vector3.up * 2.2f, 0f, new Vector2(0.1f, 0.1f), 0.5f, 5f, light);
                MarkWall(Tally, door.x, door.z, (back + 3) & 3, 0f, 1.4f, 1.1f, 0.95f);
            }
        }

        // ------------------------------------------------------------------ rows of shelves

        void PlanRows()
        {
            int[][] plan = endless
                ? new[] { new[] { Cans, Snacks, Drinks }, new[] { Dry, Cleaning, Dairy } }
                : new[] { new[] { Cans, Snacks }, new[] { Dry, Drinks }, new[] { Cleaning, Dairy } };
            for (int b = 0; b < blocks; b++)
            {
                R.Shuffle(plan[b]);
                var line = new List<Row>();
                for (int i = 1; i < hall.width; i++)
                {
                    int section = plan[b][(i - 1) * plan[b].Length / (hall.width - 1)];
                    RowKind kind = section == Dairy && R.Chance(0.62f) ? RowKind.Freezer : R.Chance(0.5f) ? RowKind.Stocked : RowKind.Shelf;
                    line.Add(new Row { node = hall.xMin + i, block = b, section = section, kind = kind });
                }
                Assign(line, RowKind.Wall, 2, 6);
                Assign(line, RowKind.Gap, endless ? 1 : 2, 4);
                Assign(line, RowKind.Rack, 2, 2);
                Assign(line, RowKind.Moving, 1 + (difficulty + 1) / 2 + R.Range(0, 2), 2);
                rows.AddRange(line);
            }
        }

        void Assign(List<Row> line, RowKind kind, int count, int apart)
        {
            for (int tries = 0; tries < 80 && count > 0; tries++)
            {
                int i = R.Range(1, line.Count - 1);
                bool fine = true;
                for (int k = -1; k <= 1; k++)
                {
                    RowKind there = line[i + k].kind;
                    fine &= there == RowKind.Shelf || there == RowKind.Stocked || (k != 0 && there == RowKind.Freezer);
                }
                for (int k = Mathf.Max(0, i - apart); k <= Mathf.Min(line.Count - 1, i + apart); k++)
                {
                    fine &= line[k].kind != kind;
                }
                if (fine)
                {
                    line[i].kind = kind;
                    count--;
                }
            }
        }

        void Fences()
        {
            foreach (Row row in rows)
            {
                for (int k = 0; k < 3; k++)
                {
                    int z = First(row.block) + k;
                    switch (row.kind)
                    {
                        case RowKind.Wall: Edge(row.node - 1, z, 0, EdgeKind.Wall); break;
                        case RowKind.Moving: Edge(row.node - 1, z, 0, EdgeKind.Shift, 2); break;
                        case RowKind.Rack: Edge(row.node - 1, z, 0, EdgeKind.Fence, 20); break;
                        case RowKind.Freezer: Edge(row.node - 1, z, 0, EdgeKind.Fence, 8); break;
                        case RowKind.Gap: break;
                        default: Edge(row.node - 1, z, 0, EdgeKind.Fence, 14); break;
                    }
                }
                if (row.kind == RowKind.Moving)
                {
                    EntityDef shift = Add(EntityKind.Shift, "market_rafi", new Vector3(row.node * L.cs, 0f, Middle(row.block)), 0f);
                    shift.text = "aisle";
                    shift.x = row.node - 1;
                    shift.z = First(row.block) + 1;
                    shift.dir = 0;
                    shift.init = R.Chance(0.65f) ? 1 : 0;
                }
            }
        }

        /// <summary>Coolers that stand across an aisle, or do not.</summary>
        void Blockers()
        {
            int wanted = endless ? 3 : 3 + difficulty * 2;
            for (int tries = 0; tries < 120 && wanted > 0; tries++)
            {
                Row left = R.Pick(rows);
                Row right = rows.Find(row => row.block == left.block && row.node == left.node + 1);
                if (right == null || !Solid(left) || !Solid(right))
                {
                    continue;
                }
                int z = First(left.block) + R.Range(0, 2);
                if (L.Kind(left.node, First(left.block), 1) == EdgeKind.Shift || L.Kind(left.node, First(left.block) + 1, 1) == EdgeKind.Shift)
                {
                    continue;
                }
                Edge(left.node, z, 1, EdgeKind.Shift, 2);
                EntityDef shift = Add(EntityKind.Shift, "sogutucu", EdgePoint(left.node, z, 1), R.Chance(0.5f) ? 0f : 180f);
                shift.text = "aisle";
                shift.a = 1;
                shift.x = left.node;
                shift.z = z;
                shift.dir = 1;
                shift.init = R.Chance(0.4f) ? 1 : 0;
                wanted--;
            }
        }

        static bool Solid(Row row) => row.kind == RowKind.Shelf || row.kind == RowKind.Stocked || row.kind == RowKind.Rack || row.kind == RowKind.Freezer;

        bool Whole(Vector2Int start)
        {
            int[] reach = Distances(start);
            for (int i = 0; i < reach.Length; i++)
            {
                var cell = new Vector2Int(i % L.W, i / L.W);
                if (hall.Contains(cell) && reach[i] < 0)
                {
                    return false;
                }
            }
            return true;
        }

        static int Slot(Row row, int half, int bay, int side, int board) => ((row.node * 8 + row.block) * 2 + half) * 64 + bay * 8 + (side > 0 ? 4 : 0) + board;

        Vector3 OnBoard(Row row, int half, int bay, int side, int board, float shift = 0f) =>
            new Vector3(row.node * L.cs + side * 0.25f, Boards[board], Middle(row.block) + (half == 0 ? -1f : 1f) * (ShelfLength * 0.5f + 0.02f) + Bays[bay] + shift);

        void Shop()
        {
            foreach (Row row in rows)
            {
                float x = row.node * L.cs;
                float middle = Middle(row.block);
                switch (row.kind)
                {
                    case RowKind.Shelf:
                    case RowKind.Stocked:
                        for (int half = 0; half < 2; half++)
                        {
                            Put("market_rafi", new Vector3(x, 0f, middle + (half == 0 ? -1f : 1f) * (ShelfLength * 0.5f + 0.02f)), R.Chance(0.5f) ? 0f : 180f);
                        }
                        if (row.kind == RowKind.Stocked)
                        {
                            Stock(row);
                        }
                        break;
                    case RowKind.Rack:
                        for (int i = 0; i < 4; i++)
                        {
                            Vector3 foot = new Vector3(x, 0f, middle + (i - 1.5f) * 2.08f);
                            float yaw = R.Chance(0.5f) ? 90f : 270f;
                            Put("celik_raf2", foot, yaw);
                            Boxes(foot, yaw, 0.45f);
                        }
                        break;
                    case RowKind.Freezer:
                        for (int i = 0; i < 4; i++)
                        {
                            Put("dondurucu", new Vector3(x, 0f, middle + (i - 1.5f) * 1.92f), R.Chance(0.5f) ? 90f : 270f);
                        }
                        break;
                    case RowKind.Gap:
                        Island(x, middle);
                        break;
                }
                if (row.kind != RowKind.Gap && row.kind != RowKind.Moving)
                {
                    EndCap(x, First(row.block) * L.cs, -1f, row);
                    EndCap(x, (First(row.block) + 3) * L.cs, 1f, row);
                }
            }
        }

        /// <summary>Forgotten goods on a shelf that is empty otherwise.</summary>
        void Stock(Row row)
        {
            string goodsOf = row.section == Cans ? "sira_konserve" : row.section == Drinks || row.section == Cleaning ? "sira_sise" : "sira_kutu";
            int count = R.Range(3, 9);
            for (int i = 0; i < count; i++)
            {
                int half = R.Range(0, 2);
                int bay = R.Range(0, 4);
                int side = R.Chance(0.5f) ? 1 : -1;
                int board = goodsOf == "sira_kutu" ? R.Range(0, 3) == 0 ? 0 : 1 : R.Range(0, 4);
                if (!taken.Add(Slot(row, half, bay, side, board)))
                {
                    continue;
                }
                Vector3 pos = OnBoard(row, half, bay, side, board, R.Range(-0.05f, 0.05f));
                Put(goodsOf, pos, side > 0 ? 90f : 270f, 1f, PropDef.NoCollide | PropDef.NoShadow);
            }
        }

        /// <summary>Places on the steel rack: its boards are at different heights left and right of the middle post.</summary>
        static readonly Vector2[] RackSpots =
        {
            new Vector2(0.56f, 1.125f), new Vector2(-0.72f, 0.925f), new Vector2(-0.24f, 0.925f), new Vector2(-0.6f, 1.505f), new Vector2(0.6f, 0.565f),
            new Vector2(-0.2f, 0.565f), new Vector2(-0.72f, 0.565f), new Vector2(-0.66f, 1.965f), new Vector2(0f, 1.965f), new Vector2(0.66f, 1.965f),
        };

        void Boxes(Vector3 foot, float yaw, float share)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            foreach (Vector2 spot in RackSpots)
            {
                if (R.Chance(share * 0.8f))
                {
                    Vector3 at = foot + turn * new Vector3(spot.x + R.Range(-0.04f, 0.04f), spot.y, R.Range(-0.04f, 0.04f));
                    Put("koli", at, yaw + R.Range(-9f, 9f), R.Range(0.82f, 1f), PropDef.NoCollide);
                }
            }
        }

        void Island(float x, float middle)
        {
            if (R.Chance(0.45f))
            {
                // customers
                float yaw = R.Range(0f, 360f);
                int count = R.Range(4, 8);
                for (int i = 0; i < count; i++)
                {
                    Put("manken", new Vector3(x + R.Range(-0.7f, 0.7f), 0f, middle - 3.3f + i * 6.6f / (count - 1)), yaw + R.Range(-8f, 8f), 1f, PropDef.Drift);
                }
                return;
            }
            for (int i = -1; i <= 1; i++)
            {
                Vector3 foot = new Vector3(x + R.Range(-0.15f, 0.15f), 0f, middle + i * 2.6f);
                float yaw = R.Range(-7f, 7f);
                Put("palet", foot, yaw);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                int boxes = R.Range(2, 8);
                for (int k = 0; k < boxes; k++)
                {
                    Vector3 at = foot + turn * new Vector3(k % 2 * 0.42f - 0.21f, 0.148f + k / 4 * 0.318f, k / 2 % 2 * 0.52f - 0.26f);
                    Put("koli", at, yaw + R.Range(-4f, 4f), 1f, k > 3 ? PropDef.NoCollide : 0);
                }
            }
        }

        void EndCap(float x, float z, float way, Row row)
        {
            int node = row.node - hall.xMin;
            if (node % 6 == 0 || !R.Chance(0.3f))
            {
                return;
            }
            Vector3 foot = new Vector3(x + R.Range(-0.1f, 0.1f), 0f, z + way * 0.45f);
            float roll = R.Value;
            if (roll < 0.24f)
            {
                Put("manken", foot, way > 0f ? 0f : 180f, 1f, PropDef.Drift);
            }
            else if (roll < 0.44f)
            {
                Put("market_arabasi", foot + new Vector3(0f, 0f, way * 0.2f), R.Range(0f, 360f), 1f, PropDef.Drift);
            }
            else if (roll < 0.74f)
            {
                int high = R.Range(1, 4);
                for (int i = 0; i < high; i++)
                {
                    Put("plastik_kasa", foot + Vector3.up * (i * 0.385f), 90f + R.Range(-3f, 3f), 1f, i > 1 ? PropDef.NoCollide : 0);
                }
                if (high < 3)
                {
                    string fruit = R.Chance(0.5f) ? "elma" : "muz";
                    for (int i = 0; i < 7; i++)
                    {
                        Vector3 at = foot + new Vector3(R.Range(-0.2f, 0.2f), (high - 1) * 0.385f + 0.05f, R.Range(-0.12f, 0.12f));
                        Put(fruit, at, R.Range(0f, 360f), 1f, PropDef.NoCollide | PropDef.NoShadow);
                    }
                }
            }
            else if (roll < 0.88f)
            {
                Put("koli", foot, R.Range(0f, 360f), 1f, PropDef.Drift);
                Put("koli", foot + new Vector3(0.02f, 0.318f, 0f), R.Range(0f, 360f), 0.9f, PropDef.NoCollide);
            }
            else
            {
                Put("kaygan_zemin", foot, R.Range(0f, 360f), 1f, PropDef.Drift);
            }
        }

        // ------------------------------------------------------------------ products

        readonly List<EntityDef>[] goods = new List<EntityDef>[Goods.Length];

        void Products()
        {
            var others = new List<int> { 3, 5, 6, 7 };
            R.Shuffle(others);
            var rest = new List<int> { Milk, others[0], others[1] };
            R.Shuffle(rest);
            list = new[] { R.Range(0, 3), rest[0], rest[1], rest[2] };
            for (int i = 0; i < list.Length; i++)
            {
                L.vars["p" + i] = list[i];
            }
            for (int kind = 0; kind < Goods.Length; kind++)
            {
                goods[kind] = new List<EntityDef>();
                if (kind == Milk)
                {
                    continue;
                }
                List<Row> homes = rows.FindAll(row => row.section == SectionOf[kind] && (row.kind == RowKind.Shelf || row.kind == RowKind.Stocked));
                if (homes.Count < 2)
                {
                    throw new GenerationException("no shelves for " + Goods[kind]);
                }
                R.Shuffle(homes);
                int count = (System.Array.IndexOf(list, kind) >= 0 ? 3 : 2) + players / 4;
                for (int i = 0; i < count; i++)
                {
                    goods[kind].Add(Good(kind, homes[i % homes.Count]));
                }
            }
        }

        EntityDef Good(int kind, Row row)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                int half = R.Range(0, 2);
                int bay = R.Range(0, 4);
                int side = R.Chance(0.5f) ? 1 : -1;
                int board = PropTable.Get("mal_" + Goods[kind]).size.y > 0.24f ? R.Range(1, 3) : R.Range(1, 4);
                if (board == 2 && PropTable.Get("mal_" + Goods[kind]).size.y > 0.265f)
                {
                    board = 1;
                }
                if (!taken.Add(Slot(row, half, bay, side, board)))
                {
                    continue;
                }
                return Product(kind, OnBoard(row, half, bay, side, board, R.Range(-0.3f, 0.3f)) + new Vector3(side * 0.05f, 0f, 0f), side > 0 ? 90f : 270f);
            }
            throw new GenerationException("the shelves are full");
        }

        EntityDef Product(int kind, Vector3 pos, float yaw)
        {
            EntityDef entity = Pickup(Item.Product, pos, yaw + R.Range(-14f, 14f));
            entity.prop = "mal_" + Goods[kind];
            entity.text = "product." + Goods[kind];
            entity.scale = 1f;
            entity.b = kind;
            entity.reach = 2.6f;
            return entity;
        }

        // ------------------------------------------------------------------ front of the shop

        Vector2Int desk;

        EntityDef Tills()
        {
            EntityDef register = null;
            int way = mirrored ? -1 : 1;
            int active = R.Range(1, 5);
            float z = (front.yMin + 1) * L.cs + 0.55f;
            for (int k = -1; k < 7; k++)
            {
                int node = gateX + (mirrored ? 1 : 0) + way * k;
                if (node <= hall.xMin || node >= hall.xMax || Mathf.Abs(node - startX - 0.5f) < 3f)
                {
                    continue;
                }
                var foot = new Vector3(node * L.cs, 0f, z);
                Put("kasa_bankosu", foot, 180f);
                Vector3 top = foot + new Vector3(0f, 1.275f, 0.35f);
                if (k == active)
                {
                    register = Add(EntityKind.Register, "yazarkasa", top, 0f);
                    register.text = "register";
                    register.reach = 3f;
                    Put("manken", foot + new Vector3(way * 0.98f, 0f, -0.35f), way > 0 ? 270f : 90f, 1f, PropDef.NoCollide);
                    byte light = Zone(Warm, 1f, Flicker.Steady, 0, top);
                    Put("asma_lamba", new Vector3(foot.x, Low - 1.355f, foot.z + 0.3f), 0f, 1f, PropDef.NoCollide | PropDef.NoShadow, light);
                    Lamp(LampKind.Bulb, new Vector3(foot.x, Low - 1.25f, foot.z + 0.3f), 0f, new Vector2(0.18f, 0.18f), 1.9f, 9f, light);
                    Number(foot.x, k + 2);
                    continue;
                }
                if (R.Chance(0.6f))
                {
                    Put("yazarkasa", top, R.Range(-14f, 14f), 1f, PropDef.NoCollide);
                }
                Number(foot.x, k + 2);
            }
            if (register == null)
            {
                throw new GenerationException("no till");
            }
            return register;
        }

        /// <summary>Number of a till on the edge of the lower ceiling, seen from the aisles.</summary>
        void Number(float x, int number)
        {
            L.signs.Add(new SignDef
            {
                image = "rakam_" + Mathf.Clamp(number, 0, 9), pos = new Vector3(x, 3.72f, front.yMax * L.cs + 0.012f), normal = Vector3.forward,
                size = new Vector2(0.42f, 0.56f), tint = Color.white,
            });
        }

        /// <summary>Lost property. Sometimes the key of the manager has ended up there.</summary>
        EntityDef LostProperty(bool keyed)
        {
            var options = new List<Vector2Int>();
            foreach (Vector2Int cell in frontRoom.cells)
            {
                if (cell.y == front.yMin && SolidWall(cell.x, cell.y, 3) && Free(cell.x, cell.y, 3) && !L.C(cell.x, cell.y).Has(CellFlags.Path)
                    && Mathf.Abs(cell.x - gateX) > 4)
                {
                    options.Add(cell);
                }
            }
            if (options.Count == 0)
            {
                throw new GenerationException("no place for the desk");
            }
            desk = R.Pick(options);
            Vector3 table = PutAtWall("masa", desk.x, desk.y, 3, 0f, 0f, 1f, 0.05f);
            Sign("reyon_7", desk.x, desk.y, 3, 0f, 2.35f, new Vector2(1.5f, 0.75f));
            float top = 0.633f;
            Put("bavul", table + new Vector3(-0.45f, top, 0f), 12f, 1f, PropDef.NoCollide | PropDef.NoShadow);
            Put("ordek", table + new Vector3(0.62f, top, 0.18f), 160f, 1.2f, PropDef.NoCollide | PropDef.NoShadow);
            Put("telefon", table + new Vector3(0.45f, top, -0.12f), 185f, 1f, PropDef.NoCollide | PropDef.NoShadow);
            byte light = Zone(Warm, 0.9f, Flicker.Nervous, 0, table);
            Put("abajur", table + new Vector3(0.05f, top, -0.2f), 0f, 0.75f, PropDef.NoCollide | PropDef.NoShadow, light);
            Lamp(LampKind.Bulb, table + new Vector3(0.05f, top + 0.42f, -0.05f), 0f, new Vector2(0.16f, 0.16f), 1.1f, 7f, light);
            if (!keyed)
            {
                Pickup(Supply(), table + new Vector3(0.12f, top + 0.004f, 0.2f), 30f);
                return null;
            }
            return Pickup(Item.Key, table + new Vector3(0.12f, top + 0.004f, 0.2f), 30f);
        }

        // ------------------------------------------------------------------ back rooms

        EntityDef FurnishOffice()
        {
            Vector3Int wall = NeedWall(officeRoom.cells, "office desk", (x, z, dir) => dir == 1);
            Vector3 table = PutAtWall("masa", wall.x, wall.y, wall.z, 0f, 0f, 1f, 0.05f);
            Use(wall.x, wall.y, 4);
            Put("bilgisayar", table + new Vector3(-0.35f, 0.632f, 0.02f), 180f + 14f, 1f, PropDef.NoCollide);
            Put("telefon", table + new Vector3(0.6f, 0.632f, 0.1f), 160f, 1f, PropDef.NoCollide | PropDef.NoShadow);
            EntityDef card = Pickup(Item.Keycard, table + new Vector3(0.18f, 0.636f, -0.14f), 24f);
            Put("sandalye", table + new Vector3(0f, 0f, -0.95f), R.Range(-40f, 40f), 1f, PropDef.Drift);
            byte light = Zone(White, 0.85f, Flicker.Nervous, 0, table);
            Panel(office.xMin + 1, office.yMin, light, 1.9f, true);
            byte screens = Zone(new Color(0.55f, 0.8f, 1f), 0.9f, Flicker.Candle, 0, table);
            Vector3Int? found = FindWall(officeRoom.cells);
            if (found != null)
            {
                Vector3Int w = found.Value;
                Vector3 stand = PutAtWall("konsol", w.x, w.y, w.z);
                Quaternion turn = Quaternion.Euler(0f, FacingRoom(w.z), 0f);
                Put("televizyon", stand + turn * new Vector3(-0.3f, 0.74f, 0f), FacingRoom(w.z), 0.9f, PropDef.NoCollide, screens);
                Put("televizyon", stand + turn * new Vector3(0.3f, 0.74f, 0f), FacingRoom(w.z), 0.9f, PropDef.NoCollide, screens);
                Lamp(LampKind.Bulb, stand + turn * new Vector3(0f, 1.0f, 0.5f), 0f, new Vector2(0.4f, 0.3f), 0.5f, 5f, screens);
            }
            found = FindWall(officeRoom.cells);
            if (found != null)
            {
                Container("dosya_dolabi", found.Value, Supply()).text = "cabinet";
            }
            found = FindWall(officeRoom.cells);
            if (found != null)
            {
                Sign("afis_2", found.Value.x, found.Value.y, found.Value.z, 0f, 1.65f, new Vector2(1.5f, 0.75f));
                Use(found.Value.x, found.Value.y, found.Value.z);
            }
            return card;
        }

        EntityDef FurnishCold()
        {
            EntityDef first = null;
            Vector3 centre = (L.Center(cold.xMin, cold.yMin) + L.Center(cold.xMax - 1, cold.yMax - 1)) * 0.5f;
            EntityDef machine = Add(EntityKind.Machine, "", centre, 0f);
            machine.a = 4;
            machine.text = "cold";
            byte light = Zone(Frost, 0.9f, Flicker.Nervous, 0, centre);
            for (int x = cold.xMin; x < cold.xMax; x += 2)
            {
                Tube(new Vector3((x + 1f) * L.cs, 3f, centre.z), false, light, 1.8f, 9f);
            }
            int milks = 2 + players / 4;
            var cells = new List<Vector2Int>();
            for (int x = cold.xMin; x < cold.xMax; x++)
            {
                cells.Add(new Vector2Int(x, cold.yMax - 1));
            }
            R.Shuffle(cells);
            for (int i = 0; i < cells.Count; i++)
            {
                Vector2Int cell = cells[i];
                Vector3 rack = PutAtWall("celik_raf2", cell.x, cell.y, 1, 0f, 0f, 1f, 0.03f);
                Use(cell.x, cell.y, 4);
                // the rack faces the room, so its own x axis runs the other way
                for (int k = 7; k < 10; k++)
                {
                    if (R.Chance(0.55f))
                    {
                        Put("plastik_kasa", rack + new Vector3(-RackSpots[k].x, RackSpots[k].y, 0f), 90f + R.Range(-5f, 5f), 0.95f, PropDef.NoCollide);
                    }
                }
                if (R.Chance(0.6f))
                {
                    Put("sira_kutu", rack + new Vector3(0.45f, 0.565f, -0.06f), 180f, 1f, PropDef.NoCollide | PropDef.NoShadow);
                }
                if (milks-- > 0)
                {
                    EntityDef milk = Product(Milk, rack + new Vector3(-RackSpots[0].x + R.Range(-0.2f, 0.2f), RackSpots[0].y, -0.1f), 180f);
                    first ??= milk;
                }
                MarkWall(Mould, cell.x, cell.y, 1, 0f, 2.3f, 1.6f, 0.5f);
            }
            foreach (int x in new[] { cold.xMin, cold.xMax - 1 })
            {
                int dir = x == cold.xMin ? 2 : 0;
                Vector3 stack = OnWall(x, cold.yMin + 1, dir, 0f, 0f, 0.4f);
                for (int k = 0; k < R.Range(2, 5); k++)
                {
                    Put("plastik_kasa", stack + Vector3.up * (k * 0.385f), R.Range(-4f, 4f), 1f, k > 1 ? PropDef.NoCollide : 0);
                }
            }
            if (R.Chance(0.6f))
            {
                // somebody has waited for a long time
                Put("manken", L.Center(cold.xMin + R.Range(0, 4), cold.yMin + 1) + Jitter(0.5f), 180f, 1f, PropDef.Drift);
            }
            return first;
        }

        EntityDef FurnishDepot(out EntityDef barrier, out EntityDef tool)
        {
            bool chained = R.Chance(0.5f);
            Vector3Int wall = NeedWall(depotRoom.cells, "spare exit", (x, z, dir) => dir == 1);
            EntityDef spare = SpareExit(wall, "kapi_celik", chained, out barrier);
            L.C(wall.x, wall.y).flags |= CellFlags.Path;
            for (int x = depot.xMin + 1; x < depot.xMax - 1; x += 2)
            {
                for (int z = depot.yMin + 1; z < depot.yMax - 1; z++)
                {
                    if (L.C(x, z).Has(CellFlags.Path) || L.C(x, z - 1).Has(CellFlags.Path) && z == depot.yMin + 1 && R.Chance(0.5f))
                    {
                        continue;
                    }
                    Vector3 foot = L.Center(x, z);
                    float yaw = 90f;
                    Put("celik_raf2", foot + new Vector3(0f, 0f, -0.52f), yaw);
                    Boxes(foot + new Vector3(0f, 0f, -0.52f), yaw, 0.5f);
                    Use(x, z, 4);
                }
            }
            byte light = Zone(White, 0.9f, Flicker.Nervous, 0, L.Center(depot.xMin + depot.width / 2, depot.yMin + 2));
            byte steady = Zone(Warm, 0.9f, Flicker.Steady, 0, L.Center(depot.xMin, depot.yMin + 2));
            for (int x = depot.xMin + 1; x < depot.xMax; x += 3)
            {
                Tube(new Vector3((x + 0.5f) * L.cs, 4.2f, (depot.yMin + 2) * L.cs), true, x % 2 == 0 ? light : steady, 4.6f, 13f);
            }
            Vector3Int toolWall = NeedWall(staffRoom != null ? staffRoom.cells : depotRoom.cells, "tool");
            tool = Pickup(chained ? Item.Cutters : Item.Crowbar, OnWall(toolWall.x, toolWall.y, toolWall.z, 0.2f, 0f, 0.4f), FacingRoom(toolWall.z) + 70f);
            Use(toolWall.x, toolWall.y, toolWall.z);
            List<Vector2Int> cells = depotRoom.cells;
            foreach (string key in new[] { "el_arabasi", "merdiven", "palet", "cop_torbasi" })
            {
                Vector3Int? found = FindWall(cells);
                if (found != null)
                {
                    PutAtWall(key, found.Value.x, found.Value.y, found.Value.z, R.Range(-0.5f, 0.5f));
                }
            }
            for (int i = 0; i < 2; i++)
            {
                Vector3Int? found = FindWall(cells);
                if (found != null)
                {
                    Container("saha_dolabi", found.Value, Supply()).text = "cabinet";
                }
            }
            Hides(cells, "dolap_tek", 1);
            return spare;
        }

        void FurnishStaff()
        {
            if (staffRoom == null)
            {
                return;
            }
            byte light = Zone(White, 0.8f, Flicker.Nervous, 0, L.Center(staff.xMin + 1, staff.yMin + 1));
            Panel(staff.xMin + 1, staff.yMin + 1, light, 2.4f, false);
            Hides(staffRoom.cells, "dolap_tek", 1);
            foreach (string key in new[] { "dolap_sira", "su_sebili", "lavabo" })
            {
                Vector3Int? found = FindWall(staffRoom.cells);
                if (found != null)
                {
                    PutAtWall(key, found.Value.x, found.Value.y, found.Value.z, 0f, 0f, 1f, 0.03f, 0, key == "dolap_sira" ? 90f : 0f);
                }
            }
            Put("bank_metal", L.Center(staff.xMin + 1, staff.yMin + 1), 0f);
            Put("cop_kovasi", L.Center(staff.xMin + 1, staff.yMin + 1) + new Vector3(1.1f, 0f, 0.9f), 20f, 1f, PropDef.Drift);
        }

        void FurnishBooth()
        {
            int back = LevelBlueprint.Opposite(boothSide);
            Vector3 centre = L.Center(booth.x, booth.y);
            // the microphone stands in the window
            Vector3 table = new Vector3(centre.x, 0f, booth.y * L.cs + 0.52f);
            Put("masa", table, 0f);
            Put("mikrofon", table + new Vector3(0f, 0.632f, 0f), 0f, 1.1f, PropDef.NoCollide);
            Put("hoparlor", table + new Vector3(0.62f, 0.632f, 0f), 200f, 0.8f, PropDef.NoCollide);
            EntityDef tape = Add(EntityKind.Tape, "kasetcalar", table + new Vector3(-0.5f, 0.632f, 0.05f), 20f);
            tape.text = "l6.tape";
            Put("plastik_sandalye", table + new Vector3(0.05f, 0f, 0.95f), 180f + R.Range(-20f, 20f));
            PutAtWall("makarali_teyp", booth.x, booth.y, back, 0.6f, 0f, 1.3f, 0.03f);
            Document("l6.team8", OnWall(booth.x, booth.y, 1, 0.4f, 1.45f, 0.01f), FacingRoom(1), 1).dir = 1;
            AnchorIn(booth, new Vector3((back == 0 ? 1f : -1f) * 0.85f, 0f, 0.85f));
            byte light = Zone(new Color(1f, 0.32f, 0.22f), 0.8f, Flicker.Pulse, 0, centre);
            WallLamp(booth.x, booth.y, 1, -0.6f, 2.1f, light, 0.9f, 6f);
        }

        // ------------------------------------------------------------------ building

        void Structure()
        {
            float x0 = hall.xMin * L.cs;
            for (int cross = 0; cross <= blocks; cross++)
            {
                float z = (hall.yMin + 1 + cross * 4 + 0.5f) * L.cs;
                for (int i = 0; i < hall.width; i += 2)
                {
                    int end = Mathf.Min(hall.width, i + 2);
                    L.columns.Add(new ColumnDef
                    {
                        pos = new Vector3(x0 + (i + end) * 0.5f * L.cs, High - 0.34f, z), size = new Vector3((end - i) * L.cs, 0.34f, 0.2f), surf = Surf.Plaster,
                    });
                }
                for (int i = 6; i < hall.width; i += 6)
                {
                    L.columns.Add(new ColumnDef { pos = new Vector3(x0 + i * L.cs, 0f, z), size = new Vector3(0.36f, High - 0.34f, 0.36f), surf = Surf.Plaster, baseSurf = Surf.ConcreteDark });
                    if (R.Chance(0.4f))
                    {
                        Put("hoparlor", new Vector3(x0 + i * L.cs, 3.35f, z + 0.36f), 0f, 1f, PropDef.NoCollide | PropDef.NoShadow);
                    }
                }
                if (cross < blocks)
                {
                    var duct = new List<Vector3>();
                    for (int i = 0; i <= hall.width; i += 2)
                    {
                        duct.Add(new Vector3(x0 + i * L.cs + (i == 0 ? 0.12f : i >= hall.width - 1 ? -0.12f : 0f), 4.42f, z + 1.7f));
                    }
                    Pipe(0.27f, Surf.MetalOld, new Color(1.0f, 1.02f, 1.03f), false, duct.ToArray());
                }
                var sprinkler = new List<Vector3>();
                for (int i = 0; i <= hall.width; i += 2)
                {
                    sprinkler.Add(new Vector3(x0 + i * L.cs + (i == 0 ? 0.12f : i >= hall.width - 1 ? -0.12f : 0f), 4.60f, z - 0.55f));
                }
                Pipe(0.032f, Surf.MetalPainted, new Color(0.62f, 0.12f, 0.08f), false, sprinkler.ToArray());
            }
        }

        void Signs()
        {
            foreach (Row row in rows)
            {
                int i = row.node - hall.xMin;
                if (i % 4 != 2)
                {
                    continue;
                }
                float x = (row.node + 0.5f) * L.cs;
                Board(row.section, new Vector3(x, 3.55f, First(row.block) * L.cs - 0.5f));
                if (row.block == blocks - 1)
                {
                    Board(row.section, new Vector3(x, 3.55f, (First(row.block) + 3) * L.cs + 0.5f));
                }
            }
            // the shop calls itself what it is
            L.signs.Add(new SignDef
            {
                image = "levha_kasa", pos = new Vector3((gateX + 0.5f + (mirrored ? -6f : 6f)) * L.cs, 4.35f, front.yMax * L.cs + 0.012f), normal = Vector3.forward,
                size = new Vector2(3.4f, 0.85f), tint = Color.white,
            });
        }

        void Board(int section, Vector3 middle)
        {
            string image = "reyon_" + (R.Chance(0.05f) ? 8 : section);
            L.columns.Add(new ColumnDef { pos = middle - Vector3.up * 0.42f, size = new Vector3(1.64f, 0.84f, 0.035f), surf = Surf.MetalOld });
            foreach (float way in new[] { 1f, -1f })
            {
                L.signs.Add(new SignDef { image = image, pos = middle + new Vector3(0f, 0f, way * 0.02f), normal = new Vector3(0f, 0f, way), size = new Vector2(1.6f, 0.8f), tint = Color.white });
            }
            foreach (float side in new[] { -0.6f, 0.6f })
            {
                Pipe(0.009f, Surf.MetalOld, Color.white, false, middle + new Vector3(side, 0.42f, 0f), new Vector3(middle.x + side, High, middle.z));
            }
        }

        void Lights()
        {
            const int parts = 4;
            var zones = new byte[blocks, parts];
            var dead = new bool[blocks, parts];
            int dark = 0;
            for (int b = 0; b < blocks; b++)
            {
                for (int p = 0; p < parts; p++)
                {
                    float roll = R.Value;
                    Flicker flicker = roll < 0.55f ? Flicker.Steady : roll < 0.75f ? Flicker.Nervous : roll < 0.87f ? Flicker.Dying : Flicker.Broken;
                    zones[b, p] = Zone(White, R.Range(0.82f, 1.05f), flicker, 0, L.Center(hall.xMin + (p * 2 + 1) * hall.width / (parts * 2), First(b) + 1));
                    dead[b, p] = dark < blocks && R.Chance(0.28f);
                    dark += dead[b, p] ? 1 : 0;
                }
            }
            for (int x = hall.xMin; x < hall.xMax; x += 2)
            {
                float px = (x + 0.5f) * L.cs;
                for (int z = hall.yMin; z < hall.yMax; z++)
                {
                    int b = Mathf.Clamp((z - hall.yMin - 1) / 4, 0, blocks - 1);
                    int p = Mathf.Clamp((x - hall.xMin) * parts / hall.width, 0, parts - 1);
                    bool off = dead[b, p] || R.Chance(0.10f);
                    byte zone = off ? DeadZone() : zones[b, p];
                    var at = new Vector3(px, 4.02f, (z + 0.5f) * L.cs);
                    Put("armatur", at, 90f, 1.35f, PropDef.NoCollide | PropDef.NoShadow, zone);
                    if (!off && (z - hall.yMin) % 2 == 0)
                    {
                        Lamp(LampKind.Tube, at - Vector3.up * 0.06f, 0f, new Vector2(0.09f, 1.6f), 5.2f, 15f, zone);
                    }
                }
                Pipe(0.022f, Surf.MetalPainted, new Color(0.7f, 0.72f, 0.72f), false, new Vector3(px, 4.19f, hall.yMin * L.cs + 0.2f), new Vector3(px, 4.19f, hall.yMax * L.cs - 0.2f));
            }
            byte tills = Zone(White, 0.9f, Flicker.Steady, 0, L.Center(gateX, front.yMin));
            byte worn = Zone(White, 0.8f, Flicker.Dying, 0, L.Center(startX, front.yMin));
            for (int x = front.xMin; x < front.xMax; x += 2)
            {
                bool off = R.Chance(0.3f);
                Panel(x, front.yMin + 1, off ? DeadZone() : Mathf.Abs(x - startX) < 5 ? worn : tills, off ? 0f : 1.25f, true);
            }
        }

        /// <summary>Coolers, posters and racks along everything that is a wall in the hall.</summary>
        void Walls(int[] distance)
        {
            byte cooler = Zone(Frost, 0.85f, Flicker.Nervous, 0, L.Center(hall.xMin, hall.yMin + 4));
            byte broken = Zone(Frost, 0.8f, Flicker.Broken, 0, L.Center(hall.xMax - 1, hall.yMin + 4));
            var drinks = new HashSet<int>();
            foreach (Row row in rows)
            {
                if (row.section == Dairy || row.section == Drinks)
                {
                    drinks.Add(row.node + row.block * 100);
                }
            }
            for (int z = hall.yMin + 1; z < hall.yMax; z++)
            {
                for (int x = hall.xMin; x < hall.xMax; x++)
                {
                    if (L.C(x, z).Has(CellFlags.Path))
                    {
                        continue;
                    }
                    for (int dir = 0; dir < 4; dir++)
                    {
                        if (!SolidWall(x, z, dir) || !Free(x, z, dir))
                        {
                            continue;
                        }
                        int block = Mathf.Clamp((z - hall.yMin - 1) / 4, 0, blocks - 1);
                        bool wet = drinks.Contains(Mathf.Clamp(x, hall.xMin + 1, hall.xMax - 1) + block * 100);
                        float roll = R.Value;
                        if (roll < (wet ? 0.7f : 0.3f))
                        {
                            Vector3 at = PutAtWall("sogutucu", x, z, dir, 0f, 0f, 1f, 0.02f);
                            if (R.Chance(0.55f))
                            {
                                Lamp(LampKind.Bulb, OnWall(x, z, dir, 0f, 1.75f, 1.0f), 0f, new Vector2(0.9f, 0.1f), 0.42f, 5.5f, R.Chance(0.75f) ? cooler : broken);
                            }
                            if (R.Chance(0.35f))
                            {
                                Vector3 inside = -LevelBlueprint.DirVector(dir) * 0.05f;
                                Put(R.Chance(0.6f) ? "sira_sise" : "sira_kutu", at + inside + Vector3.up * (R.Chance(0.5f) ? 0.82f : 1.16f), FacingRoom(dir), 0.95f, PropDef.NoCollide | PropDef.NoShadow);
                            }
                        }
                        else if (roll < 0.86f && roll > 0.74f)
                        {
                            Sign(R.Chance(0.5f) ? "afis_1" : "afis_2", x, z, dir, 0f, 2.3f, new Vector2(2.3f, 1.15f));
                            Use(x, z, dir);
                        }
                        else if (roll > 0.93f)
                        {
                            PutAtWall("otomat", x, z, dir, 0f, 0f, 1f, 0.05f, 0, 0f, cooler);
                        }
                    }
                }
            }
            for (int x = front.xMin; x < front.xMax; x++)
            {
                if (L.C(x, front.yMin).Has(CellFlags.Path) || !SolidWall(x, front.yMin, 3) || !Free(x, front.yMin, 3))
                {
                    continue;
                }
                float roll = R.Value;
                if (roll < 0.22f)
                {
                    PutAtWall("bank_metal", x, front.yMin, 3, 0f, 0f, 1f, 0.12f);
                }
                else if (roll < 0.34f)
                {
                    PutAtWall("otomat", x, front.yMin, 3, 0f, 0f, 1f, 0.05f, 0, 0f, cooler);
                }
                else if (roll < 0.44f)
                {
                    PutAtWall("ankesor", x, front.yMin, 3, 0f, 1.05f, 1f, 0.02f, PropDef.NoCollide);
                }
                else if (roll < 0.62f)
                {
                    Sign(R.Chance(0.5f) ? "afis_1" : "afis_2", x, front.yMin, 3, 0f, 1.75f, new Vector2(2.2f, 1.1f));
                    Use(x, front.yMin, 3);
                }
            }
        }
    }
}
