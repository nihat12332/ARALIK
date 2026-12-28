using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 7, the lost metro. Two stations, two tubes between them, three substations and one train that still knows the way.</summary>
    public sealed class GenMetro : SharedGenerator
    {
        public const int StationA = 1, StationB = 2, Tunnel = 3;
        const float Bed = -1.1f, Hall = 3.6f, Vault = 4.2f, Tube1 = 2.9f;
        const int T1 = 3, P0 = 4, P1 = 5, T2 = 6;

        static readonly Color Neon = new Color(0.86f, 1f, 0.92f);
        static readonly Color Sodium = new Color(1f, 0.66f, 0.32f);
        static readonly Color Red = new Color(1f, 0.22f, 0.14f);

        int hall, platform, tunnel;             // sizes in cells
        int a0, a1, b0, b1, end, mid;           // first cells of the parts from west to east
        bool mirrored;
        Room hallA, hallB, stationA, stationB, trafoA, trafoB, office, staff, bay, cabin;
        readonly List<Vector2Int> closets = new List<Vector2Int>();
        Vector2Int hidden;
        float TrackZ => (T1 + 1) * L.cs - 0.12f - Wagon.HalfWidth;

        protected override void Build()
        {
            hall = endless ? 5 : 6;
            platform = endless ? 8 : 9;
            tunnel = endless ? 7 : 9 + Mathf.Min(2, difficulty / 2 + players / 5);
            a0 = 1 + hall;
            a1 = a0 + platform;
            b0 = a1 + tunnel;
            b1 = b0 + platform;
            end = b1 + hall;
            mid = a1 + tunnel / 2;
            Begin(end + 1, 10, 4f);
            ceilLimit = 4f;
            Look();
            mirrored = R.Chance(0.5f);

            Tracks();
            hallA = Concourse(1, "salon_a");
            hallB = Concourse(b1, "salon_b");
            Middle();
            trafoA = Closed("trafo", new RectInt(1, P0, 2, 2), Surf.ConcreteDirty, Surf.ConcreteWall, hallA);
            trafoB = Closed("trafo", new RectInt(end - 2, P0, 2, 2), Surf.ConcreteDirty, Surf.ConcreteWall, hallB);
            office = Closed("gise", new RectInt(1, 7, 2, 2), Surf.TileDirty, Surf.Plaster, hallA);
            staff = Closed("personel", new RectInt(end - 2, 7, 2, 2), Surf.TileDirty, Surf.Tile, hallB);
            Door(2, P0 + R.Range(0, 2), 0, "kapi_celik", 0, false);
            Door(end - 2, P0 + R.Range(0, 2), 2, "kapi_celik", 0, false);
            Door(2, 8, 0, "kapi_ofis", 0, false);
            Edge(2, 7, 0, EdgeKind.Window);
            Use(2, 7, 0);
            Use(3, 7, 2);
            Door(end - 2, 8, 2, "kapi_metal", 0, false);
            int place = R.Range(0, 3);
            EntityDef passage = Behind(place);

            Vector2Int startCell = new Vector2Int(3 + R.Range(0, hall - 3), 8);
            Arrival(startCell);
            int[] distance = Distances(startCell);

            // power
            EntityDef boxA = FuseBox(trafoA.cells, StationA);
            EntityDef boxB = FuseBox(trafoB.cells, StationB);
            EntityDef boxMid = FuseBox(bay.cells, Tunnel);
            EntityDef rail = Add(EntityKind.Machine, "", new Vector3((a0 + 1) * L.cs, Bed, TrackZ), 90f);
            rail.a = HazardView.Rail;
            // seen along the track the live rail is on the side away from the platform
            rail.b = 147;
            rail.init = 1;
            rail.text = "rail";
            EntityDef lever = Cabin();

            // the train is the way out
            float stop = (a0 + platform * 0.5f) * L.cs;
            EntityDef exit = Add(EntityKind.Exit, "", new Vector3(stop, 0f, (P0 + 0.5f) * L.cs), 0f);
            exit.a = 2;
            exit.x = Mathf.FloorToInt(stop / L.cs);
            exit.z = P0;
            exit.dir = 3;

            Wreck(out Vector3 inside);
            var fuses = new List<EntityDef>
            {
                FuseInOffice(),
                Pickup(Item.Fuse, inside + new Vector3(R.Range(-1.4f, 1.4f), 0.01f, R.Range(-0.2f, 0.2f)), R.Range(0f, 360f)),
                FuseInStaff(),
            };
            Vector3Int spare = NeedWall(OpenCells((x, z) => Calm(x, z) && distance[x + z * L.W] > 6), "spare fuse");
            Pickup(Item.Fuse, OnWall(spare.x, spare.y, spare.z, 0.3f, 0.01f, 0.3f), R.Range(0f, 360f));
            Use(spare.x, spare.y, spare.z);

            Vector3Int stairs = NeedWall(hallB.cells, "stairs", (x, z, dir) => dir == 1);
            bool chained = R.Chance(0.5f);
            EntityDef way = SpareExit(stairs, "kapi_yangin", chained, out EntityDef barrier);
            Sign("levha_merdiven", stairs.x, stairs.y, 1, 1.25f, 1.9f, new Vector2(1.1f, 0.3f));
            Vector3Int toolWall = NeedWall(bay.cells, "tool", (x, z, dir) => !(x == mid && z == 2));
            EntityDef tool = Pickup(chained ? Item.Cutters : Item.Crowbar, OnWall(toolWall.x, toolWall.y, toolWall.z, -0.6f, 0f, 0.4f), FacingRoom(toolWall.z) + 70f);
            Use(toolWall.x, toolWall.y, toolWall.z);

            Papers(startCell);
            Supplies(distance, 2.6f, "koli", (x, z) => !Special(x, z));
            OnBenches(2 + players / 2);
            Furnish();
            Stations();
            Tubes();
            Lights();
            List<Vector2Int> floor = OpenCells((x, z) => Calm(x, z) && L.C(x, z).floor > -0.2f && !Special(x, z));
            Hides(floor, "dolap_tek", 2 + players / 3);
            Scatter(floor, "yangin_tupu", 4, 0.45f, 1f, PropDef.NoCollide);
            Scatter(floor, "guvenlik_kamerasi", 5, 2.6f, 1.1f, PropDef.NoCollide);
            Scatter(floor, "cop_kovasi", 3);
            Scatter(floor, "cop_torbasi", 3);
            Decay(new Wear { drip = 0.14f, rust = 0.07f, mould = 0.09f, crack = 0.08f, writing = 0.03f, floor = 0.20f, ceiling = 0.10f, debris = 0.08f },
                (x, z) => L.C(x, z).pit <= 0f);

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = 180f;

            Step(fuses[0].id, "plan.fuse", Item.None, Item.Fuse);
            Step(boxA.id, "plan.fuse.put", Item.Fuse);
            Step(fuses[1].id, "plan.fuse", Item.None, Item.Fuse);
            Step(fuses[2].id, "plan.fuse", Item.None, Item.Fuse);
            Step(boxB.id, "plan.fuse.put", Item.Fuse);
            Step(boxMid.id, "plan.fuse.put", Item.Fuse, Item.None, 0, 1f);
            Step(lever.id, "plan.lever");
            Step(exit.id, "plan.train");
            Step(tool.id, "plan.tool", Item.None, tool.item, 0, 0f, true);
            Step(barrier.id, "plan.barrier", tool.item, Item.None, 0, 0f, true);
            Step(way.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            Vector2Int nest = new Vector2Int(b0 + R.Range(2, platform - 1), P0);
            L.spawns.Add(new SpawnDef { creature = "yolcu", pos = L.Center(nest.x, nest.y), yaw = 270f });
            if (difficulty >= 2 || players >= 5)
            {
                L.spawns.Add(new SpawnDef { creature = "yolcu", pos = L.Center(end - 4, 6), yaw = 180f, a = 1 });
            }

            if (mirrored)
            {
                Mirror();
                rail.b = -rail.b;
            }
            L.vars["lever"] = lever.id;
            L.vars["rail"] = rail.id;
            L.vars["train"] = exit.id;
            L.vars["mirrored"] = mirrored ? 1 : 0;
            L.vars["trackZ"] = Mathf.RoundToInt(TrackZ * 100f);
            L.vars["trackY"] = Mathf.RoundToInt(Bed * 100f);
            L.vars["trackStop"] = Mathf.RoundToInt(stop * 100f);
            L.vars["trackLeave"] = Mathf.RoundToInt((L.W * L.cs - Wagon.Length - 3f) * 100f);
            L.vars["farPlatform"] = Mathf.RoundToInt((b0 + platform * 0.5f) * L.cs * 100f);
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.None;
            style.casing = Surf.MetalOld;
            style.casingWidth = 0.08f;
            style.fogColor = new Color(0.34f, 0.38f, 0.38f);
            style.fogDensity = 0.024f;
            style.ambient = new Color(0.0055f, 0.0065f, 0.0075f);
            style.shadowsTint = new Color(0.93f, 0.99f, 1.04f);
            style.highlightsTint = new Color(1.02f, 1f, 0.95f);
            style.saturation = -12f;
            style.contrast = 16f;
            style.viewDistance = 58f;
            style.wetness = 0.24f;
            style.stain = 0.95f;
            style.reverbRoom = 0.82f;
            style.bounce = 1.25f;
            style.bounceTint = new Color(0.97f, 1f, 0.98f);
            style.exposure = 1.65f;
        }

        // ------------------------------------------------------------------ shape

        void Tracks()
        {
            const CellFlags live = CellFlags.Track;
            const CellFlags dead = CellFlags.NoSpawn;
            foreach (int x in new[] { a0, b0 })
            {
                Carve("ray", new RectInt(x, T1, platform, 1), Surf.Ballast, Surf.MetroTile, Surf.ConcreteDark, Bed, Vault, live);
                Room room = Carve(x == a0 ? "peron_a" : "peron_b", new RectInt(x, P0, platform, 2), Surf.Mosaic, Surf.MetroTile, Surf.Plaster, 0f, Vault);
                if (x == a0)
                {
                    stationA = room;
                }
                else
                {
                    stationB = room;
                }
                Carve("ray", new RectInt(x, T2, platform, 1), Surf.Ballast, Surf.MetroTile, Surf.ConcreteDark, Bed, Vault, dead);
            }
            Carve("tup", new RectInt(1, T1, hall, 1), Surf.Ballast, Surf.ConcreteDark, Surf.ConcreteDark, Bed, Tube1, live | CellFlags.NoSpawn);
            Carve("tup", new RectInt(a1, T1, tunnel, 1), Surf.Ballast, Surf.ConcreteWall, Surf.ConcreteDark, Bed, Tube1, live);
            Carve("tup", new RectInt(b1, T1, hall, 1), Surf.Ballast, Surf.ConcreteDark, Surf.ConcreteDark, Bed, Tube1, live | CellFlags.NoSpawn);
            Carve("tup", new RectInt(a1, T2, tunnel, 1), Surf.Ballast, Surf.ConcreteDirty, Surf.ConcreteDark, Bed, Tube1, dead);
        }

        Room Concourse(int x, string type)
        {
            var rect = new RectInt(x, P0, hall, 5);
            Room room = Carve(type, rect, Surf.Mosaic, Surf.MetroTile, Surf.Plaster, 0f, Hall);
            Border(rect);
            bool west = x < a0;
            int side = west ? rect.xMax - 1 : rect.xMin;
            int dir = west ? 0 : 2;
            Edge(side, P0, dir, EdgeKind.Open);
            Edge(side, P1, dir, EdgeKind.Open);
            Edge(side, T2, dir, EdgeKind.Wall);
            for (int z = P0; z <= P1; z++)
            {
                L.C(side, z).flags |= CellFlags.Path;
            }
            return room;
        }

        /// <summary>Room cut out of a concourse, closed on all sides.</summary>
        Room Closed(string type, RectInt rect, Surf floor, Surf wall, Room from)
        {
            foreach (Vector2Int cell in rect.allPositionsWithin)
            {
                from.cells.Remove(cell);
            }
            Room room = Carve(type, rect, floor, wall, Surf.ConcreteDark, 0f, 2.75f, CellFlags.Corridor);
            Border(rect);
            return room;
        }

        /// <summary>What stands between the two tubes: ramps, cross passages, closets and the signal cabin. On the other side the bay and the niches.</summary>
        void Middle()
        {
            for (int x = a1; x < b0; x++)
            {
                Edge(x, T1, 1, EdgeKind.Wall);
                Edge(x, T1, 3, EdgeKind.Wall);
                Edge(x, P1, 1, EdgeKind.Wall);
            }
            foreach (bool west in new[] { true, false })
            {
                int x = west ? a1 : b0 - 1;
                int inner = west ? a1 + 1 : b0 - 2;
                int outward = west ? 2 : 0;
                int inward = LevelBlueprint.Opposite(outward);
                Carve("rampa", new RectInt(x, P1, 1, 1), Surf.ConcreteDirty, Surf.ConcreteWall, Surf.ConcreteDark, Bed, Tube1, CellFlags.Path | CellFlags.NoSpawn);
                ref Cell ramp = ref L.C(x, P1);
                ramp.rise = -Bed;
                ramp.ramp = (byte)(1 + outward);
                Border(new RectInt(x, P1, 1, 1));
                Edge(x, P1, outward, EdgeKind.Open);
                Edge(x, P1, inward, EdgeKind.Open);
                L.C(x + DX[outward], P1).flags |= CellFlags.Path;

                Carve("gecit", new RectInt(inner, P0, 1, 2), Surf.ConcreteDirty, Surf.ConcreteWall, Surf.ConcreteDark, Bed, 1.75f, CellFlags.Path | CellFlags.NoSpawn);
                Border(new RectInt(inner, P0, 1, 2));
                Edge(inner, P1, outward, EdgeKind.Open);
                Edge(inner, P0, 3, EdgeKind.Arch);
                Edge(inner, P1, 1, EdgeKind.Arch);

                var closet = new Vector2Int(x, P0);
                Carve("dolap", new RectInt(x, P0, 1, 1), Surf.ConcreteDirty, Surf.PlasterBroken, Surf.ConcreteDark, 0f, 2.6f, CellFlags.NoSpawn);
                Border(new RectInt(x, P0, 1, 1));
                Door(x, P0, outward, "kapi_metal", 0, R.Chance(0.3f));
                closets.Add(closet);

                Carve("nis", new RectInt(inner, 2, 1, 1), Surf.ConcreteDirty, Surf.ConcreteWall, Surf.ConcreteDark, Bed, 1.5f, CellFlags.NoSpawn | CellFlags.Path);
                Border(new RectInt(inner, 2, 1, 1));
                Edge(inner, 2, 1, EdgeKind.Arch);
            }
            var box = new RectInt(mid - 1, 1, 3, 2);
            bay = Carve("bakim", box, Surf.ConcreteDirty, Surf.ConcretePanel, Surf.ConcreteDark, Bed, 1.9f);
            Border(box);
            Edge(mid, 2, 1, EdgeKind.Arch);
            L.C(mid, 2).flags |= CellFlags.Path;
            Sign("levha_bakim", mid, T1, 3, 0f, 2.75f, new Vector2(1.2f, 0.3f));

            int first = a1 + 3;
            int width = Mathf.Max(1, tunnel - 6);
            var room = new RectInt(first, P0, width, 2);
            cabin = Carve("makas", room, Surf.DiamondPlate, Surf.ConcretePanel, Surf.ConcreteDark, Bed, 1.7f);
            Border(room);
        }

        /// <summary>The anchor stands behind one of the substations.</summary>
        EntityDef Behind(int place)
        {
            int dir;
            float floor = 0f;
            Room from = null;
            switch (place)
            {
                case 0:
                    hidden = new Vector2Int(1, 6);
                    dir = 3;
                    from = hallA;
                    break;
                case 1:
                    hidden = new Vector2Int(end - 1, 6);
                    dir = 3;
                    from = hallB;
                    break;
                default:
                    bool west = R.Chance(0.5f);
                    hidden = new Vector2Int(west ? mid - 2 : mid + 2, 1);
                    dir = west ? 0 : 2;
                    floor = Bed;
                    break;
            }
            from?.cells.Remove(hidden);
            Carve("gizli", new RectInt(hidden.x, hidden.y, 1, 1), Surf.ConcreteDirty, Surf.PlasterBroken, Surf.ConcreteDark, floor, floor + 2.6f,
                CellFlags.NoSpawn | CellFlags.Secret);
            Border(new RectInt(hidden.x, hidden.y, 1, 1));
            return FalseWall(hidden, dir);
        }

        bool Special(int x, int z) => z == T1 || z == T2 || (x >= a1 && x < b0);

        void Arrival(Vector2Int cell)
        {
            L.C(cell.x, cell.y).flags |= CellFlags.Path;
            // the door they came through has forgotten them
            Put("kapi_yangin", OnWall(cell.x, cell.y, 1, 0f, 0f, 0.02f), FacingRoom(1), 1f, PropDef.NoCollide);
            Use(cell.x, cell.y, 1);
            Sign("levha_kapali", cell.x, cell.y, 1, 0f, 1.45f, new Vector2(0.5f, 0.2f));
            byte light = Zone(Sodium, 0.9f, Flicker.Steady, 0, L.Center(cell.x, cell.y));
            WallLamp(cell.x, cell.y, 1, 0.95f, 2.05f, light, 1.7f, 11f);
        }

        // ------------------------------------------------------------------ things with a purpose

        EntityDef FuseBox(List<Vector2Int> cells, int circuit)
        {
            Vector3Int wall = NeedWall(cells, "fuse box");
            EntityDef box = AddAtWall(EntityKind.FuseBox, "salter_kutusu", wall, 0f, 0.75f, 1f, 0.02f);
            box.a = 1;
            box.b = circuit;
            box.reach = 2.7f;
            Sign("levha_trafo", wall.x, wall.y, wall.z, 0f, 2.05f, new Vector2(1.1f, 0.275f));
            byte light = Zone(Red, 0.7f, Flicker.Pulse, 0, box.pos);
            Lamp(LampKind.Bulb, OnWall(wall.x, wall.y, wall.z, 0.55f, 1.75f, 0.25f), 0f, new Vector2(0.08f, 0.08f), 0.55f, 6f, light);
            byte after = Zone(Neon, 0.9f, Flicker.Nervous, circuit, box.pos);
            Vector3 top = L.Center(wall.x, wall.y);
            top.y = L.C(wall.x, wall.y).ceil;
            Tube(top, (wall.z & 1) == 1, after, 2.6f, 10f);
            // fat cables to the machines beside it
            foreach (string key in new[] { "bilgisayar_dolabi", "elektrik_panosu" })
            {
                Vector3Int? found = FindWall(cells, (x, z, dir) => !L.C(x, z).Has(CellFlags.Path));
                if (found != null)
                {
                    PutAtWall(key, found.Value.x, found.Value.y, found.Value.z, 0f, key == "elektrik_panosu" ? 0.5f : 0f, 1f, 0.03f, key == "elektrik_panosu" ? PropDef.NoCollide : 0);
                }
            }
            Vector3 box0 = OnWall(wall.x, wall.y, wall.z, 0f, 1.75f, 0.12f);
            Vector3 along = (wall.z & 1) == 0 ? Vector3.forward : Vector3.right;
            for (int i = -1; i <= 1; i++)
            {
                Vector3 from = box0 + along * (i * 0.16f);
                Pipe(0.035f, Surf.MetalOld, new Color(0.5f, 0.5f, 0.52f), false, from, new Vector3(from.x, L.C(wall.x, wall.y).ceil, from.z));
            }
            return box;
        }

        EntityDef Cabin()
        {
            Vector2Int first = cabin.cells[0];
            int x = first.x + cabin.rect.width / 2;
            EntityDef door = Door(x, P1, 1, "kapi_celik", 0, R.Chance(0.4f));
            Sign("levha_makas", x, T2, 3, 0f, 2.42f, new Vector2(0.95f, 0.24f));
            Edge(x, P0, 3, EdgeKind.Window);
            Use(x, P0, 3);
            Use(x, T1, 1);
            L.C(x, P1).flags |= CellFlags.Path;
            EntityDef lever = Add(EntityKind.Switch, "makas_kolu", L.Center(x, P0) + new Vector3(0.9f, 0f, -0.6f), 200f, 1.05f);
            lever.text = "lever";
            lever.reach = 2.6f;
            byte light = Zone(Sodium, 0.9f, Flicker.Steady, 0, L.Center(x, P0));
            Vector3Int? lamp = FindWall(cabin.cells);
            if (lamp != null)
            {
                WallLamp(lamp.Value.x, lamp.Value.y, lamp.Value.z, 0f, 1.95f, light, 1.3f, 9f);
                Use(lamp.Value.x, lamp.Value.y, lamp.Value.z);
            }
            Vector3Int wall = NeedWall(cabin.cells, "tape");
            TapeOn("l7.tape", wall, "masa", 0.632f);
            Put("plastik_sandalye", L.Center(x, P0) + new Vector3(-0.8f, 0f, 0.2f), R.Range(0f, 360f), 1f, PropDef.Drift);
            return lever;
        }

        EntityDef FuseInOffice()
        {
            Vector3Int wall = NeedWall(office.cells, "office desk", (x, z, dir) => dir == 2);
            Vector3 table = PutAtWall("masa", wall.x, wall.y, wall.z);
            Use(wall.x, wall.y, 4);
            float yaw = FacingRoom(wall.z);
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Put("telefon", table + turn * new Vector3(0.5f, 0.632f, 0f), yaw, 1f, PropDef.NoCollide | PropDef.NoShadow);
            Put("yazarkasa", table + turn * new Vector3(-0.45f, 0.632f, 0f), yaw, 0.9f, PropDef.NoCollide);
            byte light = Zone(Sodium, 0.8f, Flicker.Nervous, 0, table);
            Put("abajur", table + turn * new Vector3(0.12f, 0.632f, -0.18f), yaw, 0.7f, PropDef.NoCollide | PropDef.NoShadow, light);
            Lamp(LampKind.Bulb, table + turn * new Vector3(0.12f, 1.05f, 0f), 0f, new Vector2(0.15f, 0.15f), 1.3f, 8f, light);
            Vector3Int? cabinet = FindWall(office.cells);
            if (cabinet != null)
            {
                Container("dosya_dolabi", cabinet.Value, Supply()).text = "cabinet";
            }
            return Pickup(Item.Fuse, table + turn * new Vector3(0.1f, 0.636f, 0.2f), R.Range(0f, 360f));
        }

        EntityDef FuseInStaff()
        {
            foreach (string key in new[] { "dolap_sira", "lavabo", "su_sebili" })
            {
                Vector3Int? found = FindWall(staff.cells);
                if (found != null)
                {
                    PutAtWall(key, found.Value.x, found.Value.y, found.Value.z, R.Range(-0.4f, 0.4f), 0f, 1f, 0.03f, 0, key == "dolap_sira" ? 90f : 0f);
                }
            }
            byte light = Zone(Neon, 0.7f, Flicker.Dying, 0, L.Center(staff.rect.xMin, staff.rect.yMin));
            Vector3 top = new Vector3((staff.rect.xMin + 1f) * L.cs, 2.75f, (staff.rect.yMin + 1f) * L.cs);
            Tube(top, true, light, 2.0f, 9f);
            Hides(staff.cells, "dolap_tek", 1);
            EntityDef box = Container("takim_dolabi", NeedWall(staff.cells, "tool chest"), Item.Fuse);
            box.text = "cabinet";
            return box;
        }

        /// <summary>A wagon that has stopped at the far platform with its doors open. One can walk right in.</summary>
        void Wreck(out Vector3 inside)
        {
            int x = b0 + R.Range(1, platform - 4);
            float cx = (x + 2) * L.cs;
            float cz = T2 * L.cs + 0.12f + Wagon.HalfWidth;
            byte light = Zone(Neon, 0.6f, Flicker.Dying, 0, new Vector3(cx, 0f, cz));
            EntityDef wagon = Add(EntityKind.Train, "vagon", new Vector3(cx, Bed, cz), 0f);
            wagon.a = 1;
            wagon.b = light;
            wagon.c = 0;
            for (int i = 0; i < 4; i++)
            {
                ref Cell cell = ref L.C(x + i, T2);
                cell.floor = 0f;
                cell.pit = -Bed;
                cell.floorSurf = Surf.DiamondPlate;
                cell.flags |= CellFlags.NoSpawn;
                UseAll(x + i, T2);
            }
            // what the walk grid has to know: sides, seats, ends and the gap behind the wagon
            float from = -Wagon.Length * 0.5f;
            for (int part = 0; part <= Wagon.DoorsAt.Length; part++)
            {
                float to = part < Wagon.DoorsAt.Length ? Wagon.DoorsAt[part] - Wagon.DoorHalf : Wagon.Length * 0.5f;
                Block(cx + from, cx + to, T2 * L.cs + 0.02f, T2 * L.cs + 0.26f);
                from = part < Wagon.DoorsAt.Length ? Wagon.DoorsAt[part] + Wagon.DoorHalf : 0f;
            }
            foreach (float side in new[] { -2.3f, 2.3f })
            {
                Block(cx + side - 1.45f, cx + side + 1.45f, cz - 1.25f, cz - 0.70f);
                Block(cx + side - 1.45f, cx + side + 1.45f, cz + 0.70f, cz + 1.25f);
            }
            Block(cx - 8f, cx + 8f, cz + 1.22f, (T2 + 1) * L.cs);
            Block(cx - 8f, cx - 7.2f, T2 * L.cs, (T2 + 1) * L.cs);
            Block(cx + 7.2f, cx + 8f, T2 * L.cs, (T2 + 1) * L.cs);
            for (int i = -1; i <= 1; i++)
            {
                Lamp(LampKind.Bulb, new Vector3(cx + i * 4.6f, 1.72f, cz), 0f, new Vector2(1.2f, 0.12f), 0.75f, 6f, light);
            }
            inside = new Vector3(cx - 6.1f, 0.01f, cz);
            Document("l7.driver", new Vector3(cx + 6.2f, 0.012f, cz + R.Range(-0.4f, 0.4f)), R.Range(0f, 360f));
            Item item = Supply();
            Pickup(item, new Vector3(cx + 2.3f + R.Range(-1f, 1f), 0.42f, cz + 0.95f), R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
            Put("bavul", new Vector3(cx - 2.4f, 0.41f, cz + 0.95f), 90f, 1f, PropDef.NoCollide);
            MarkFloorAt(Hands, new Vector3(cx, 0f, (P1 + 1) * L.cs - 0.9f), 0.8f);
        }

        void Block(float x0, float x1, float z0, float z1)
        {
            if (x1 - x0 > 0.01f)
            {
                L.blocks.Add(new BlockDef { pos = new Vector3((x0 + x1) * 0.5f, 0f, (z0 + z1) * 0.5f), half = new Vector3((x1 - x0) * 0.5f, 1f, (z1 - z0) * 0.5f) });
            }
        }

        void MarkFloorAt(int stain, Vector3 pos, float size) => Mark(stain, pos, Vector3.up, new Vector2(size, size), R.Range(0f, 360f), 0.9f);

        void Papers(Vector2Int start)
        {
            Vector3Int board = NeedWall(hallA.cells, "notice", (x, z, dir) => Mathf.Abs(x - start.x) + Mathf.Abs(z - start.y) < 4);
            Document("l7.rails", OnWall(board.x, board.y, board.z, 0f, 1.5f, 0.01f), FacingRoom(board.z), 1).dir = board.z;
            Use(board.x, board.y, board.z);
            Paper("l7.passenger", trafoA.cells, 1f);
            // the timetable hangs on a pillar of the platform
            var pillar = new Vector3((a0 + 2) * L.cs, 1.5f, P1 * L.cs - 0.37f);
            Document("l7.timetable", pillar, 180f, 1).dir = 1;
            Document("l7.team8", L.Center(hidden.x, hidden.y) + new Vector3(0.9f, 0.01f, -0.7f), 80f);
            AnchorIn(hidden, new Vector3(-0.6f, 0f, 0.5f));
        }

        /// <summary>Somebody has left things on the benches of the platforms.</summary>
        void OnBenches(int count)
        {
            for (int i = 0; i < count; i++)
            {
                int x0 = i % 2 == 0 ? b0 : a0;
                int at = 1 + 2 * R.Range(0, platform / 2);
                Item item = Supply();
                Pickup(item, new Vector3((x0 + at) * L.cs + R.Range(-0.6f, 0.6f), 0.47f, P1 * L.cs + (R.Chance(0.5f) ? 0.26f : -0.26f)), R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
            }
        }

        // ------------------------------------------------------------------ furniture

        void Furnish()
        {
            foreach (Room room in new[] { hallA, hallB })
            {
                bool first = room == hallA;
                int side = first ? a0 - 1 : b1;
                float gate = (first ? a0 : b1) * L.cs;
                // turnstiles between hall and platform
                for (int i = 0; i < 7; i++)
                {
                    float z = P0 * L.cs + 0.65f + i * 1.12f;
                    if (i == 3)
                    {
                        continue;
                    }
                    Put("turnike", new Vector3(gate + (first ? -0.6f : 0.6f), 0f, z), first ? 90f : 270f);
                }
                Sign(first ? "levha_peron" : "levha_peron2", side, P1, first ? 0 : 2, 0f, 3.15f, new Vector2(2.2f, 0.6f));
                L.signs.RemoveAt(L.signs.Count - 1);
                Hanging(first ? "levha_peron" : "levha_peron2", new Vector3(gate + (first ? -1.6f : 1.6f), 2.9f, (P0 + 1) * L.cs), first ? 0 : 2, 2.4f, 0.65f, Hall);
                // shops that will not open again
                for (int k = 0; k < 2; k++)
                {
                    Vector3Int? shop = FindWall(room.cells);
                    if (shop != null)
                    {
                        PutAtWall("kepenk", shop.Value.x, shop.Value.y, shop.Value.z, 0f, 0f, 1f, 0.02f);
                    }
                }
                for (int z = P0 + 2; z <= 7; z += 2)
                {
                    float px = (room.rect.xMin + (first ? hall - 1 : 1)) * L.cs;
                    L.columns.Add(new ColumnDef { pos = new Vector3(px, 0f, z * L.cs), size = new Vector3(0.72f, Hall, 0.72f), surf = Surf.MetroTile, baseSurf = Surf.ConcreteDark, round = true });
                }
                foreach (string key in new[] { "bilet_kiosku", "otomat", "bilet_kiosku", "ankesor", "ankesor", "bank_metal", "bank_metal", "afis_1", "afis_2", "metro_hat" })
                {
                    Vector3Int? found = FindWall(room.cells);
                    if (found == null)
                    {
                        break;
                    }
                    Vector3Int w = found.Value;
                    if (key.StartsWith("afis") || key == "metro_hat")
                    {
                        Sign(key, w.x, w.y, w.z, 0f, 1.75f, key == "metro_hat" ? new Vector2(3.2f, 0.4f) : new Vector2(2.6f, 1.3f));
                        Use(w.x, w.y, w.z);
                        continue;
                    }
                    PutAtWall(key, w.x, w.y, w.z, R.Range(-0.6f, 0.6f), key == "ankesor" ? 1.0f : 0f, 1f, key == "bank_metal" ? 0.2f : 0.04f, key == "ankesor" ? PropDef.NoCollide : 0);
                }
                var middle = new Vector3((room.rect.xMin + (first ? hall - 1.5f : 1.5f)) * L.cs, 0f, 7.2f * L.cs);
                Put("bank_metal", middle + new Vector3(first ? -2f : 2f, 0f, 0f), 0f);
                Put("bank_metal", middle + new Vector3(first ? -2f : 2f, 0f, 0.5f), 180f);
                Put("bavul", middle + new Vector3(1.1f, 0f, 0.3f), R.Range(0f, 360f), 1f, PropDef.Drift);
            }
            foreach (Vector2Int closet in closets)
            {
                Vector3Int? found = FindWall(new List<Vector2Int> { closet });
                if (found != null)
                {
                    Container("saha_dolabi", found.Value, Supply()).text = "cabinet";
                }
                found = FindWall(new List<Vector2Int> { closet });
                if (found != null)
                {
                    AddAtWall(EntityKind.Hide, "dolap_tek", found.Value);
                }
                Put("cop_torbasi", L.Center(closet.x, closet.y) + new Vector3(0.9f, 0f, 1.1f), R.Range(0f, 360f));
            }
            // tools in the bay
            foreach (string key in new[] { "arac_gerec", "takim_dolabi", "varil", "merdiven" })
            {
                Vector3Int? found = FindWall(bay.cells);
                if (found != null)
                {
                    PutAtWall(key, found.Value.x, found.Value.y, found.Value.z, R.Range(-0.8f, 0.8f));
                }
            }
        }

        /// <summary>Two sided board on rods below the ceiling, across the way (dir 0 or 2).</summary>
        void Hanging(string image, Vector3 middle, int dir, float width, float height, float ceiling)
        {
            bool alongZ = (dir & 1) == 0;
            L.columns.Add(new ColumnDef { pos = middle - Vector3.up * (height * 0.5f + 0.02f), size = alongZ ? new Vector3(0.05f, height + 0.04f, width + 0.04f) : new Vector3(width + 0.04f, height + 0.04f, 0.05f), surf = Surf.MetalOld });
            foreach (int way in new[] { dir, LevelBlueprint.Opposite(dir) })
            {
                Vector3 normal = LevelBlueprint.DirVector(way);
                L.signs.Add(new SignDef { image = image, pos = middle + normal * 0.028f, normal = normal, size = new Vector2(width, height), tint = Color.white });
            }
            foreach (float at in new[] { -0.36f, 0.36f })
            {
                Vector3 shift = alongZ ? new Vector3(0f, 0f, at * width) : new Vector3(at * width, 0f, 0f);
                Pipe(0.014f, Surf.MetalOld, Color.white, false, middle + shift + Vector3.up * height * 0.5f, new Vector3(middle.x + shift.x, ceiling, middle.z + shift.z));
            }
        }

        void Stations()
        {
            foreach (int x0 in new[] { a0, b0 })
            {
                bool first = x0 == a0;
                // pillars along the middle of the platform
                for (int i = 1; i < platform; i++)
                {
                    float x = (x0 + i) * L.cs;
                    if (i % 2 == 0)
                    {
                        L.columns.Add(new ColumnDef { pos = new Vector3(x, 0f, P1 * L.cs), size = new Vector3(0.72f, Vault, 0.72f), surf = Surf.MetroTile, baseSurf = Surf.ConcreteDark, round = true });
                    }
                    else
                    {
                        Put("bank_metal", new Vector3(x, 0f, P1 * L.cs - 0.26f), 180f);
                        Put("bank_metal", new Vector3(x, 0f, P1 * L.cs + 0.26f), 0f);
                    }
                    // cross beams carry the vault
                    L.columns.Add(new ColumnDef { pos = new Vector3(x, Vault - 0.36f, P1 * L.cs), size = new Vector3(0.3f, 0.36f, 4f * L.cs - 0.2f), surf = Surf.ConcreteDark });
                }
                for (int i = 0; i < platform; i++)
                {
                    float x = (x0 + i + 0.5f) * L.cs;
                    foreach (float z in new[] { P0 * L.cs + 0.42f, (P1 + 1) * L.cs - 0.42f })
                    {
                        L.signs.Add(new SignDef { image = "serit_sari", pos = new Vector3(x, 0.002f, z), normal = Vector3.up, size = new Vector2(L.cs, 0.5f), tint = Color.white });
                    }
                    // the far walls behind both tracks
                    foreach (int row in new[] { T1, T2 })
                    {
                        int dir = row == T1 ? 3 : 1;
                        if (i % 3 == 1)
                        {
                            Sign(first ? "levha_liman" : "levha_enstitu", x0 + i, row, dir, 0f, 3.0f, new Vector2(3.4f, 0.53f));
                        }
                        else if (R.Chance(0.62f))
                        {
                            Sign(R.Chance(0.5f) ? "afis_1" : "afis_2", x0 + i, row, dir, 0f, 2.5f, new Vector2(3f, 1.5f));
                        }
                        Use(x0 + i, row, dir);
                    }
                }
                if (first)
                {
                    // the dead track ends at a barrier
                    for (int k = 0; k < 2; k++)
                    {
                        Put("bariyer", new Vector3(a0 * L.cs + 1.6f + k * 0.5f, Bed, (T2 + 0.5f) * L.cs), 90f);
                    }
                }
                Sign("levha_ray", first ? a1 - 1 : b0, P0, first ? 0 : 2, -1.35f, 1.6f, new Vector2(0.8f, 0.26f));
            }
            Hanging("levha_enstitu", new Vector3((a0 + platform * 0.5f) * L.cs + 2f, 3.2f, P0 * L.cs + 1.2f), 1, 3f, 0.47f, Vault);
        }

        void Tubes()
        {
            for (int x = 1; x < L.W - 1; x++)
            {
                Put("ray", new Vector3((x + 0.5f) * L.cs, Bed - 0.13f, TrackZ), 0f, 1f, PropDef.NoCollide | PropDef.NoShadow);
                Put("ray_akim", new Vector3((x + 0.5f) * L.cs, Bed, TrackZ - 1.47f), 0f, 1f, PropDef.NoCollide | PropDef.NoShadow);
            }
            float dead = T2 * L.cs + 0.12f + Wagon.HalfWidth;
            for (int x = a0; x < b1; x++)
            {
                Put("ray", new Vector3((x + 0.5f) * L.cs, Bed - 0.13f, dead), 0f, 1f, PropDef.NoCollide | PropDef.NoShadow);
            }
            // a second wagon has been left in the dead tube; there is just enough room to squeeze past
            float cx = (mid + 0.5f) * L.cs;
            float cz = (T2 + 1) * L.cs - 0.14f - Wagon.HalfWidth;
            EntityDef wagon = Add(EntityKind.Train, "vagon", new Vector3(cx, Bed, cz), R.Chance(0.5f) ? 0f : 180f);
            wagon.a = 2;
            wagon.b = 255;
            Block(cx - Wagon.Length * 0.5f, cx + Wagon.Length * 0.5f, cz - Wagon.HalfWidth, (T2 + 1) * L.cs);
            for (int x = mid - 2; x <= mid + 2; x++)
            {
                Use(x, T2, 1);
                Use(x, T2, 4);
            }
            // cables and pipes along the walls of the tubes
            foreach (float y in new[] { 1.15f, 1.32f, 1.49f })
            {
                Along(T1 * L.cs + 0.14f, y, 0.035f, new Color(0.35f, 0.35f, 0.37f));
                Along((T2 + 1) * L.cs - 0.14f, y, 0.035f, new Color(0.35f, 0.35f, 0.37f));
            }
            Along(T1 * L.cs + 0.24f, 2.1f, 0.11f, new Color(0.6f, 0.2f, 0.12f));
            Along((T2 + 1) * L.cs - 0.26f, 2.2f, 0.09f, new Color(0.55f, 0.58f, 0.6f));
            foreach (int x in new[] { a1 + 1, b0 - 2 })
            {
                Sign("levha_ray", x, T1, 1, 1.72f, 1.9f, new Vector2(0.5f, 0.16f));
            }
        }

        void Along(float z, float y, float radius, Color tint)
        {
            var points = new List<Vector3>();
            for (int x = a1; x <= b0; x += 2)
            {
                points.Add(new Vector3(Mathf.Min(x, b0) * L.cs, y, z));
            }
            if (points.Count > 0 && points[points.Count - 1].x < b0 * L.cs)
            {
                points.Add(new Vector3(b0 * L.cs, y, z));
            }
            Pipe(radius, Surf.MetalPainted, tint, false, points.ToArray());
        }

        // ------------------------------------------------------------------ light

        void Lights()
        {
            foreach (int x0 in new[] { a0, b0 })
            {
                int circuit = x0 == a0 ? StationA : StationB;
                byte steady = Zone(Neon, 0.98f, Flicker.Steady, circuit, L.Center(x0 + platform / 2, P0));
                byte nervous = Zone(Neon, 0.9f, Flicker.Nervous, circuit, L.Center(x0 + platform / 2, P0));
                for (int i = 0; i < platform; i++)
                {
                    foreach (float z in new[] { P0 * L.cs + 0.95f, (P1 + 1) * L.cs - 0.95f })
                    {
                        bool off = R.Chance(0.22f);
                        var top = new Vector3((x0 + i + 0.5f) * L.cs, Vault, z);
                        Tube(top, true, off ? DeadZone() : R.Chance(0.75f) ? steady : nervous, off || i % 2 == 1 ? 0f : 3.6f, 13f);
                    }
                }
                // a battery lamp at each end never went out
                byte emergency = Zone(Sodium, 0.75f, x0 == a0 ? Flicker.Steady : Flicker.Nervous, 0, L.Center(x0, P0));
                foreach (int i in new[] { 2, platform - 3 })
                {
                    WallLamp(x0 + i, T1, 3, 0f, 3.75f, emergency, 1.5f, 12f);
                }
                byte lamp = Zone(Neon, 0.9f, Flicker.Nervous, circuit, L.Center(x0 == a0 ? 3 : b1 + 2, 6));
                byte weak = Zone(Sodium, 0.7f, Flicker.Steady, 0, L.Center(x0 == a0 ? 3 : b1 + 2, 6));
                int h0 = x0 == a0 ? 3 : b1;
                for (int x = h0; x < h0 + hall - 2; x += 1)
                {
                    for (int z = P0; z <= 8; z += 2)
                    {
                        if (!L.Open(x, z) || L.C(x, z).ceil < Hall - 0.1f)
                        {
                            continue;
                        }
                        bool off = R.Chance(0.25f);
                        Tube(new Vector3((x + 0.5f) * L.cs, Hall, (z + 0.5f) * L.cs), true, off ? DeadZone() : lamp, off || (x - h0) % 2 == 1 ? 0f : 3.2f, 12f);
                    }
                }
                Vector3Int? wall = FindWall((x0 == a0 ? hallA : hallB).cells);
                if (wall != null)
                {
                    WallLamp(wall.Value.x, wall.Value.y, wall.Value.z, 0f, 2.35f, weak, 1.5f, 12f);
                    Use(wall.Value.x, wall.Value.y, wall.Value.z);
                }
            }
            byte tube = Zone(Neon, 0.85f, Flicker.Nervous, Tunnel, L.Center(mid, T1));
            byte red = Zone(Red, 0.65f, Flicker.Steady, 0, L.Center(mid, T2));
            for (int x = a1; x < b0; x++)
            {
                if ((x - a1) % 2 == 0)
                {
                    WallLamp(x, T1, 3, 0f, 3.0f, tube, 2.0f, 11f);
                    WallLamp(x, T2, 1, 0f, 3.3f, tube, 2.0f, 11f);
                }
            }
            WallLamp(a1, P1, 3, 0f, 2.6f, red, 0.8f, 8f);
            WallLamp(b0 - 1, P1, 3, 0f, 2.6f, red, 0.8f, 8f);
            WallLamp(mid - 3, T2, 1, 0f, 3.2f, red, 0.9f, 9f);
            WallLamp(mid + 3, T2, 1, 0f, 3.2f, red, 0.9f, 9f);
            byte work = Zone(Sodium, 0.9f, Flicker.Steady, 0, L.Center(mid, 2));
            Vector3Int? wallBay = FindWall(bay.cells);
            if (wallBay != null)
            {
                WallLamp(wallBay.Value.x, wallBay.Value.y, wallBay.Value.z, 0f, 2.1f, work, 1.3f, 10f);
            }
        }
    }
}
