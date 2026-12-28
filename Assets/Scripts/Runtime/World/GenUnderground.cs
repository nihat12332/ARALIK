using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 2, the car park. Two decks joined by ramps, a generator, and never enough power for everything at once.</summary>
    public sealed class GenUnderground : SharedGenerator
    {
        public const int LightsA = 1, LightsB = 2, Motor = 3, LiftPower = 4, Vent = 5;
        const float High = 3.15f, Drop = 1.6f;

        RectInt upper, lower, bay, depot, gas;
        Room upperRoom, lowerRoom;
        int split;

        static readonly Color Cool = new Color(0.84f, 0.94f, 1f);
        static readonly Color Greenish = new Color(0.82f, 1f, 0.86f);
        static readonly Color Sodium = new Color(1f, 0.70f, 0.36f);

        protected override void Build()
        {
            int width = (endless ? 17 : 21) + difficulty + Mathf.Min(players, 6) / 2;
            int depth = endless ? 17 : 20;
            Begin(width, depth, 4f);
            ceilLimit = 4f;
            Look();

            split = R.Range(8, Mathf.Max(9, depth - 9));
            upper = new RectInt(1, 1, width - 2, split - 1);
            lower = new RectInt(1, split + 2, width - 2, depth - split - 3);
            upperRoom = Carve("otopark_a", upper, Surf.GarageFloor, Surf.ConcreteWall, Surf.ConcreteDark, 0f, High);
            lowerRoom = Carve("otopark_b", lower, Surf.GarageFloor, Surf.ConcretePanel, Surf.ConcreteDark, -Drop, High - Drop);
            Border(upper);
            Border(lower);

            bool bayAbove = R.Chance(0.5f);
            bool bayWest = R.Chance(0.5f);
            bay = EndRoom(bayAbove, bayWest, 5, "yukleme", Surf.ConcretePanel);
            bool depotWest = R.Chance(0.5f);
            depot = EndRoom(!bayAbove, depotWest, 5, "depo", Surf.ConcreteWall);

            int first = R.Range(3, 6);
            int second = R.Range(width - 8, width - 5);
            Ramp(first);
            Ramp(second);

            Gate(bayWest, out EntityDef gate);
            DepotDoors(depotWest);

            // rooms between the decks
            var middle = new RectInt(first + 2, split, second - first - 2, 2);
            var west = new RectInt(1, split, first - 1, 2);
            var east = new RectInt(second + 2, split, width - 2 - (second + 1), 2);
            bool flip = R.Chance(0.5f);
            RectInt engineRect = flip ? new RectInt(middle.x, split, 3, 2) : new RectInt(middle.xMax - 3, split, 3, 2);
            RectInt guardRect = flip ? new RectInt(middle.xMax - 2, split, 2, 2) : new RectInt(middle.x, split, 2, 2);
            Room engine = StripRoom("jenerator", engineRect, true, "levha_jenerator", out _);
            Room guard = StripRoom("bekci", guardRect, R.Chance(0.6f), "", out Vector3Int guardDoor);
            RectInt side = R.Chance(0.5f) ? west : east;
            RectInt other = side.Equals(west) ? east : west;
            Room switches = StripRoom("pano", new RectInt(side.x, split, Mathf.Min(2, side.width), 2), false, "levha_pano", out _);
            var hidden = new Vector2Int(other.x + R.Range(0, other.width), R.Chance(0.5f) ? split : split + 1);
            EntityDef passage = Hidden(hidden);

            Vector2Int startCell = StartCell(bayAbove);
            int[] distance = Distances(startCell);
            Gassy(distance);

            // machines
            EntityDef generator = AddAtWall(EntityKind.Generator, "jenerator", NeedWall(engine.cells, "generator"), 0f, 0f, 1.15f);
            generator.a = 2;
            EntityDef breakers = AddAtWall(EntityKind.Breakers, "elektrik_panosu", NeedWall(switches.cells, "breakers"), 0f, 0.55f);
            breakers.b = 9;
            int[] loads = { 3, 3, 4, 5, 4 };
            for (int i = 0; i < loads.Length; i++)
            {
                L.vars["load" + i] = loads[i];
            }
            gate.b = breakers.id;
            var liftCorner = new Vector2Int(bayWest ? bay.xMin : bay.xMax - 1, R.Chance(0.5f) ? bay.yMin : bay.yMax - 1);
            EntityDef lift = LiftIn(liftCorner, bayWest ? 0 : 2, 2.75f, LiftPower, "levha_yuk", out Vector2Int liftFront);
            EntityDef spare = SpareExit(NeedWall(Cells(bay), "spare exit", (x, z, dir) => dir != (bayWest ? 0 : 2)), "kapi_celik", true, out EntityDef chain);

            L.vars["generator"] = generator.id;
            L.vars["breakers"] = breakers.id;
            L.vars["gate"] = gate.id;
            L.vars["lift"] = lift.id;

            Structure();
            Partitions(startCell);
            distance = Distances(startCell);
            FurnishEngine(engine);
            FurnishGuard(guard);
            FurnishSwitches(switches);
            FurnishBay(liftFront);
            EntityDef can = FurnishDepot(out EntityDef cutters);
            Vector2Int trap = R.Pick(Cells(gas));
            EntityDef secondCan = Pickup(Item.FuelCan, L.Center(trap.x, trap.y) + Jitter(0.8f), R.Range(0f, 360f));
            if (players > 3)
            {
                Pickup(Item.Mask, L.Center(trap.x, trap.y) + new Vector3(1.2f, 0f, 0f), R.Range(0f, 360f));
            }

            Paper("l2.power", engine.cells, 1f);
            Paper("l2.shift", guard.cells, 1f);
            Paper("l2.gas", OpenCells((x, z) => Calm(x, z) && NearRect(gas, x, z, 2) && distance[x + z * L.W] >= 0), 1f);
            Papers(distance, 5, "l2.dimmed");
            Document("l2.team8", L.Center(hidden.x, hidden.y) + new Vector3(0.5f, 0.01f, 0.9f), 80f);
            AnchorIn(hidden, new Vector3(-0.5f, 0f, -0.4f));
            TapeOn("l2.tape", NeedWall(guard.cells, "tape"), "masa", 0.632f);

            Cars(distance);
            Lights();
            Overhead();
            List<Vector2Int> decks = OpenCells((x, z) => Calm(x, z) && (upper.Contains(new Vector2Int(x, z)) || lower.Contains(new Vector2Int(x, z))));
            Hides(decks, "dolap_tek", 3 + players / 3);
            Clutter(decks);
            Supplies(distance, 2.1f, "ahsap_kasa");
            Arrows(liftFront, distance, 5, new Color(0.35f, 0.75f, 1f));
            Decay(new Wear { drip = 0.13f, rust = 0.05f, mould = 0.05f, crack = 0.10f, writing = 0.02f, floor = 0.34f, ceiling = 0.12f, debris = 0.06f });

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = StartYaw(startCell);

            Step(can.id, "plan.fuel", Item.None, Item.FuelCan);
            Step(generator.id, "plan.fill", Item.FuelCan);
            Step(secondCan.id, "plan.fuel", Item.None, Item.FuelCan);
            Step(generator.id, "plan.fill", Item.FuelCan);
            Step(generator.id, "plan.generator", Item.None, Item.None, 0, 2f);
            Step(breakers.id, "plan.gate", Item.None, Item.None, 3, 5f);
            Step(breakers.id, "plan.motor.off", Item.None, Item.None, 3, 0.5f);
            Step(breakers.id, "plan.lift", Item.None, Item.None, 4, 1f);
            Step(lift.id, "plan.leave");
            Step(cutters.id, "plan.cutters", Item.None, Item.Cutters, 0, 0f, true);
            Step(chain.id, "plan.chain", Item.Cutters, Item.None, 0, 0f, true);
            Step(spare.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            Vector2Int nest = FarCell(distance, startCell, 0.5f);
            L.spawns.Add(new SpawnDef { creature = "sonuk", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f) });
            if (difficulty >= 2 || players >= 5)
            {
                Vector2Int next = FarCell(distance, startCell, 0.35f);
                L.spawns.Add(new SpawnDef { creature = "sonuk", pos = L.Center(next.x, next.y), yaw = R.Range(0f, 360f), a = 1 });
            }
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.None;
            style.casing = Surf.MetalOld;
            style.casingWidth = 0.08f;
            style.fogColor = new Color(0.33f, 0.38f, 0.42f);
            style.fogDensity = 0.026f;
            style.ambient = new Color(0.0065f, 0.0075f, 0.0095f);
            style.shadowsTint = new Color(0.93f, 0.98f, 1.06f);
            style.highlightsTint = new Color(1.02f, 1f, 0.95f);
            style.saturation = -16f;
            style.contrast = 16f;
            style.viewDistance = 56f;
            style.wetness = 0.42f;
            style.stain = 0.9f;
            style.reverbRoom = 0.72f;
            style.bounce = 1.3f;
            style.bounceTint = new Color(0.95f, 0.98f, 1f);
            style.exposure = 1.7f;
        }

        // ------------------------------------------------------------------ plan of the decks

        List<Vector2Int> Cells(RectInt rect)
        {
            var list = new List<Vector2Int>();
            foreach (Vector2Int cell in rect.allPositionsWithin)
            {
                if (L.Open(cell.x, cell.y) && !L.C(cell.x, cell.y).Has(CellFlags.NoSpawn))
                {
                    list.Add(cell);
                }
            }
            return list;
        }

        static bool NearRect(RectInt rect, int x, int z, int reach) => x >= rect.xMin - reach && x < rect.xMax + reach
            && z >= rect.yMin - reach && z < rect.yMax + reach;

        /// <summary>Walled off part at one end of a deck, away from the ramps.</summary>
        RectInt EndRoom(bool above, bool atWest, int wide, string type, Surf wall)
        {
            RectInt deck = above ? upper : lower;
            Room room = above ? upperRoom : lowerRoom;
            int tall = Mathf.Min(R.Range(5, 7), deck.height);
            var rect = new RectInt(atWest ? deck.xMin : deck.xMax - wide, above ? deck.yMin : deck.yMax - tall, wide, tall);
            foreach (Vector2Int cell in rect.allPositionsWithin)
            {
                room.cells.Remove(cell);
            }
            float y = above ? 0f : -Drop;
            Carve(type, rect, Surf.ConcreteDirty, wall, Surf.ConcreteDark, y, y + High);
            Border(rect);
            return rect;
        }

        void Ramp(int x)
        {
            Carve("rampa", new RectInt(x, split, 2, 2), Surf.GarageFloor, Surf.ConcreteWall, Surf.ConcreteDark, 0f, High, CellFlags.Path | CellFlags.Corridor);
            for (int i = 0; i < 2; i++)
            {
                ref Cell top = ref L.C(x + i, split);
                top.floor = -Drop * 0.5f;
                top.rise = Drop * 0.5f;
                top.ramp = 4;
                ref Cell bottom = ref L.C(x + i, split + 1);
                bottom.floor = -Drop;
                bottom.rise = Drop * 0.5f;
                bottom.ramp = 4;
                bottom.ceil = High - Drop * 0.5f;
                Edge(x + i, split, 3, EdgeKind.Open);
                Edge(x + i, split + 1, 1, EdgeKind.Open);
                L.C(x + i, split - 1).flags |= CellFlags.Path;
                L.C(x + i, split + 2).flags |= CellFlags.Path;
            }
            for (int z = split; z < split + 2; z++)
            {
                Edge(x, z, 2, EdgeKind.Wall);
                Edge(x + 1, z, 0, EdgeKind.Wall);
            }
        }

        void Gate(bool west, out EntityDef gate)
        {
            int x = west ? bay.xMax - 1 : bay.xMin;
            int z = bay.yMin + bay.height / 2;
            int dir = west ? 0 : 2;
            Edge(x, z, dir, EdgeKind.Gate);
            gate = Add(EntityKind.Gate, "kepenk_kanat", EdgePoint(x, z, dir), LevelBlueprint.YawOf(dir));
            gate.x = x;
            gate.z = z;
            gate.dir = dir;
            gate.a = 2;
            Use(x, z, dir);
            Use(x + DX[dir], z, LevelBlueprint.Opposite(dir));
            L.C(x, z).flags |= CellFlags.Path;
            L.C(x + DX[dir], z).flags |= CellFlags.Path;
            Sign("levha_yuk", x + DX[dir], z, LevelBlueprint.Opposite(dir), 0f, 2.86f, new Vector2(1.1f, 0.26f));
        }

        void DepotDoors(bool west)
        {
            int x = west ? depot.xMax - 1 : depot.xMin;
            int dir = west ? 0 : 2;
            int z = R.Range(depot.yMin, depot.yMax);
            Edge(x, z, dir, EdgeKind.Arch, 0);
            L.C(x, z).flags |= CellFlags.Path;
            L.C(x + DX[dir], z).flags |= CellFlags.Path;
            int back = LevelBlueprint.Opposite(dir);
            Sign("levha_depo", x + DX[dir], z, back, 0f, 2.75f, new Vector2(0.95f, 0.24f));
            Use(x + DX[dir], z, back);
            // a second way in, so nobody can be cornered between the shelves
            bool above = depot.yMin == upper.yMin && upper.Contains(new Vector2Int(depot.xMin, depot.yMin));
            int row = above ? depot.yMax - 1 : depot.yMin;
            int out1 = above ? 1 : 3;
            int column = R.Range(depot.xMin, depot.xMax);
            if (L.Open(column, row + DZ[out1]) && L.C(column, row + DZ[out1]).ramp == 0)
            {
                Door(column, row, out1, "kapi_metal", 0, R.Chance(0.5f));
            }
        }

        Room StripRoom(string type, RectInt rect, bool above, string sign, out Vector3Int door)
        {
            float y = above ? 0f : -Drop;
            Room room = Carve(type, rect, Surf.ConcreteDirty, Surf.Plaster, Surf.ConcreteDark, y, y + 2.75f, CellFlags.Corridor);
            Border(rect);
            int x = rect.xMin + R.Range(0, rect.width);
            int z = above ? rect.yMin : rect.yMax - 1;
            int dir = above ? 3 : 1;
            door = new Vector3Int(x, z, dir);
            Door(x, z, dir, "kapi_celik", 0, R.Chance(0.4f));
            L.C(x, z + DZ[dir]).flags |= CellFlags.Path;
            int back = LevelBlueprint.Opposite(dir);
            if (sign.Length > 0)
            {
                Sign(sign, x, z + DZ[dir], back, 0f, 2.32f, new Vector2(0.8f, 0.22f));
            }
            return room;
        }

        EntityDef Hidden(Vector2Int cell)
        {
            bool above = cell.y == split;
            float y = above ? 0f : -Drop;
            Carve("gizli", new RectInt(cell.x, cell.y, 1, 1), Surf.ConcreteDirty, Surf.PlasterBroken, Surf.ConcreteDark, y, y + 2.6f,
                CellFlags.NoSpawn | CellFlags.Secret);
            for (int dir = 0; dir < 4; dir++)
            {
                Edge(cell.x, cell.y, dir, EdgeKind.Wall);
            }
            EntityDef passage = FalseWall(cell, above ? 3 : 1);
            MarkWall(Symbol, cell.x, cell.y, above ? 1 : 3, 0f, 1.35f, 1.1f, 1f);
            return passage;
        }

        Vector2Int StartCell(bool bayAbove)
        {
            Room room = bayAbove ? lowerRoom : upperRoom;
            var options = new List<Vector2Int>();
            foreach (Vector2Int cell in room.cells)
            {
                if (!L.C(cell.x, cell.y).Has(CellFlags.Path) && !NearRect(depot, cell.x, cell.y, 2) && cell.x > 3 && cell.x < L.W - 4)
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

        /// <summary>Exhaust collects on the lower deck, in a corner far from the start.</summary>
        void Gassy(int[] distance)
        {
            var options = new List<RectInt>();
            for (int z = lower.yMin; z + 3 <= lower.yMax; z++)
            {
                for (int x = lower.xMin; x + 4 <= lower.xMax; x++)
                {
                    var rect = new RectInt(x, z, 4, 3);
                    if (NearRect(bay, x, z, 0) || rect.Overlaps(bay) || rect.Overlaps(depot))
                    {
                        continue;
                    }
                    bool fine = z == lower.yMin || z + 3 == lower.yMax || x == lower.xMin || x + 4 == lower.xMax;
                    foreach (Vector2Int cell in rect.allPositionsWithin)
                    {
                        fine &= !L.C(cell.x, cell.y).Has(CellFlags.Path) && distance[cell.x + cell.y * L.W] > 4;
                    }
                    if (fine)
                    {
                        options.Add(rect);
                    }
                }
            }
            if (options.Count == 0)
            {
                throw new GenerationException("no place for the gas");
            }
            gas = R.Pick(options);
            foreach (Vector2Int cell in gas.allPositionsWithin)
            {
                L.C(cell.x, cell.y).flags |= CellFlags.Hazard;
            }
            Vector3 centre = L.Center(gas.x + 1, gas.y + 1);
            EntityDef machine = Add(EntityKind.Machine, "", centre, 0f);
            machine.a = 3;
            machine.b = Vent;
            machine.text = "gas";
            L.vars["gas"] = machine.id;
        }

        // ------------------------------------------------------------------ structure

        void Structure()
        {
            foreach (RectInt deck in new[] { upper, lower })
            {
                float y = deck.Equals(upper) ? 0f : -Drop;
                char row = deck.Equals(upper) ? 'a' : 'd';
                for (int z = deck.yMin + 2; z < deck.yMax; z += 2)
                {
                    for (int x = deck.xMin + 2; x < deck.xMax; x += 2)
                    {
                        if (Touches(bay, x, z) || Touches(depot, x, z))
                        {
                            continue;
                        }
                        var foot = new Vector3(x * L.cs, y, z * L.cs);
                        L.columns.Add(new ColumnDef { pos = foot, size = new Vector3(0.55f, High, 0.55f), surf = Surf.ConcretePanel, baseSurf = Surf.None });
                        ColumnSign(foot, "kolon_" + (char)(row + (z - deck.yMin) / 2 - 1), (x - deck.xMin) / 2);
                    }
                    for (int x = deck.xMin; x < deck.xMax; x += 2)
                    {
                        int end = Mathf.Min(deck.xMax, x + 2);
                        if (Touches(bay, x, z) || Touches(bay, end, z) || Touches(depot, x, z) || Touches(depot, end, z))
                        {
                            continue;
                        }
                        var from = new Vector3((x + end) * 0.5f * L.cs, y + High - 0.40f, z * L.cs);
                        L.columns.Add(new ColumnDef { pos = from, size = new Vector3((end - x) * L.cs, 0.40f, 0.36f), surf = Surf.ConcreteDark, baseSurf = Surf.None });
                    }
                }
            }
        }

        static bool Touches(RectInt rect, int nodeX, int nodeZ) => nodeX >= rect.xMin && nodeX <= rect.xMax && nodeZ >= rect.yMin && nodeZ <= rect.yMax;

        void ColumnSign(Vector3 foot, string image, int number)
        {
            for (int side = 0; side < 4; side += 1)
            {
                Vector3 normal = LevelBlueprint.DirVector(side);
                L.signs.Add(new SignDef
                {
                    image = image, pos = foot + Vector3.up * 1.72f + normal * 0.279f, normal = normal, size = new Vector2(0.55f, 0.66f), tint = Color.white,
                });
            }
        }

        /// <summary>Fire walls between the columns: something to lose a pursuer behind.</summary>
        void Partitions(Vector2Int start)
        {
            int made = 0;
            for (int i = 0; i < 40 && made < 7; i++)
            {
                RectInt deck = R.Chance(0.5f) ? upper : lower;
                bool alongX = R.Chance(0.5f);
                int x = deck.xMin + 2 * R.Range(1, Mathf.Max(2, deck.width / 2));
                int z = deck.yMin + 2 * R.Range(1, Mathf.Max(2, deck.height / 2));
                int length = R.Range(1, 3) * 2;
                var placed = new List<Vector3Int>();
                for (int k = 0; k < length; k++)
                {
                    int cx = alongX ? x + k : x - 1;
                    int cz = alongX ? z - 1 : z + k;
                    int dir = alongX ? 1 : 0;
                    int nx = cx + DX[dir];
                    int nz = cz + DZ[dir];
                    if (!L.Open(cx, cz) || !L.Open(nx, nz) || L.Kind(cx, cz, dir) != EdgeKind.Open || Reserved(cx, cz) || Reserved(nx, nz))
                    {
                        break;
                    }
                    Edge(cx, cz, dir, EdgeKind.Wall);
                    placed.Add(new Vector3Int(cx, cz, dir));
                }
                if (placed.Count < 2 || !Whole(start))
                {
                    foreach (Vector3Int edge in placed)
                    {
                        Edge(edge.x, edge.y, edge.z, EdgeKind.Open);
                    }
                    continue;
                }
                made++;
            }
        }

        bool Reserved(int x, int z) => L.C(x, z).Has(CellFlags.Path) || L.C(x, z).Has(CellFlags.NoSpawn) || L.C(x, z).ramp != 0;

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

        // ------------------------------------------------------------------ cars

        void Cars(int[] distance)
        {
            int moving = 0;
            foreach (RectInt deck in new[] { upper, lower })
            {
                bool above = deck.Equals(upper);
                int outer = above ? deck.yMin : deck.yMax - 1;
                int outward = above ? 3 : 1;
                float y = above ? 0f : -Drop;
                for (int x = deck.xMin; x < deck.xMax; x++)
                {
                    var cell = new Vector2Int(x, outer);
                    if (!SolidWall(x, outer, outward) || bay.Contains(cell) || depot.Contains(cell) || L.C(x, outer).Has(CellFlags.Path)
                        || L.C(x, outer).Has(CellFlags.NoSpawn) || !Free(x, outer, outward))
                    {
                        continue;
                    }
                    Slot(OnWall(x, outer, outward, 0f, 0f, 2.55f), FacingRoom(outward));
                    if (R.Chance(0.46f))
                    {
                        Park(OnWall(x, outer, outward, R.Range(-0.15f, 0.15f), 0f, R.Range(2.4f, 2.8f)), FacingRoom(outward), ref moving);
                        Use(x, outer, outward);
                        Use(x, outer, 4);
                    }
                }
                // two rows nose to nose along the columns in the middle
                int node = deck.yMin + 2 * Mathf.Max(1, deck.height / 4);
                for (int x = deck.xMin + 1; x < deck.xMax - 1; x++)
                {
                    for (int row = -1; row <= 0; row++)
                    {
                        int z = node + row;
                        if (!L.Open(x, z) || bay.Contains(new Vector2Int(x, z)) || depot.Contains(new Vector2Int(x, z)) || L.C(x, z).Has(CellFlags.Path)
                            || NearRect(bay, x, z, 1) || NearRect(depot, x, z, 1) || Crossed(x, z))
                        {
                            continue;
                        }
                        float side = row < 0 ? -1f : 1f;
                        var spot = new Vector3((x + 0.5f) * L.cs, y, node * L.cs + side * 2.75f);
                        Slot(spot, side < 0f ? 180f : 0f);
                        if (R.Chance(0.34f))
                        {
                            Park(spot + new Vector3(R.Range(-0.15f, 0.15f), 0f, side * R.Range(0f, 0.3f)), side < 0f ? 180f : 0f, ref moving);
                            Use(x, z, 4);
                        }
                    }
                }
                // direction arrows in the lanes
                for (int i = 0; i < 4; i++)
                {
                    int x = R.Range(deck.xMin + 1, deck.xMax - 1);
                    int z = above ? deck.yMin + 1 + R.Range(0, 2) : deck.yMax - 2 - R.Range(0, 2);
                    if (L.Open(x, z) && !bay.Contains(new Vector2Int(x, z)) && !depot.Contains(new Vector2Int(x, z)))
                    {
                        Paint("yer_ok", L.Center(x, z) + new Vector3(0f, 0f, above ? 1.6f : -1.6f), above ? 90f : 270f, new Vector2(0.9f, 2.4f));
                    }
                }
            }
        }

        /// <summary>True when a wall crosses the cell towards one of its sides, a car would stick through it.</summary>
        bool Crossed(int x, int z)
        {
            int walls = 0;
            for (int dir = 0; dir < 4; dir++)
            {
                walls += L.Kind(x, z, dir) != EdgeKind.Open ? 1 : 0;
            }
            return walls > 0;
        }

        void Slot(Vector3 centre, float yaw) => Paint("park_yeri", centre, yaw, new Vector2(2.75f, 5.1f));

        void Paint(string image, Vector3 centre, float yaw, Vector2 size)
        {
            L.signs.Add(new SignDef { image = image, pos = centre + Vector3.up * 0.002f, normal = Vector3.up, size = size, roll = yaw, tint = Color.white, flags = 4 });
        }

        void Park(Vector3 pos, float yaw, ref int moving)
        {
            float roll = R.Value;
            bool backwards = R.Chance(0.4f);
            yaw += (backwards ? 180f : 0f) + R.Range(-3.5f, 3.5f);
            if (roll < 0.34f)
            {
                if (moving < 2 && R.Chance(0.4f))
                {
                    // one of the covered cars can be slept in, something else may have had the same idea
                    EntityDef hide = Add(EntityKind.Hide, "ortulu_araba", pos, yaw);
                    hide.c = 105;
                    hide.reach = 3.2f;
                    moving++;
                    return;
                }
                Put("ortulu_araba", pos, yaw, 1f, PropDef.Drift);
            }
            else if (roll < 0.82f)
            {
                Put("sedan", pos, yaw);
            }
            else
            {
                Put("minibus", pos, yaw);
            }
            if (R.Chance(0.5f))
            {
                MarkFloor(Oil, pos, R.Range(0.9f, 1.7f), 0.8f);
            }
        }

        // ------------------------------------------------------------------ light

        void Lights()
        {
            foreach (RectInt deck in new[] { upper, lower })
            {
                bool above = deck.Equals(upper);
                int circuit = above ? LightsA : LightsB;
                const int parts = 3;
                var zones = new byte[parts];
                for (int i = 0; i < parts; i++)
                {
                    float roll = R.Value;
                    Flicker flicker = roll < 0.55f ? Flicker.Steady : roll < 0.8f ? Flicker.Nervous : roll < 0.92f ? Flicker.Broken : Flicker.Dying;
                    var middle = L.Center(deck.xMin + deck.width * (i * 2 + 1) / (parts * 2), deck.yMin + deck.height / 2);
                    zones[i] = Zone(Color.Lerp(Cool, Greenish, R.Value), R.Range(0.8f, 1.05f), flicker, circuit, middle);
                }
                for (int z = deck.yMin; z < deck.yMax; z += 2)
                {
                    for (int x = deck.xMin; x < deck.xMax; x += 2)
                    {
                        if (!L.Open(x, z) || L.C(x, z).Has(CellFlags.NoSpawn))
                        {
                            continue;
                        }
                        bool inBay = bay.Contains(new Vector2Int(x, z));
                        byte zone = inBay ? BayZone() : zones[Mathf.Clamp((x - deck.xMin) * parts / deck.width, 0, parts - 1)];
                        bool dead = R.Chance(0.22f) || gas.Contains(new Vector2Int(x, z));
                        Vector3 top = L.Center(x, z);
                        top.y = L.C(x, z).ceil;
                        Tube(top, true, dead ? DeadZone() : zone, dead ? 0f : 3.4f, 12.5f);
                    }
                }
            }
            // a handful of battery lamps never went out
            byte emergency = Zone(Sodium, 0.62f, Flicker.Nervous, 0, L.Center(L.W / 2, split));
            byte steady = Zone(Sodium, 0.62f, Flicker.Steady, 0, L.Center(L.W / 2, split));
            List<Vector2Int> decks = OpenCells((x, z) => Calm(x, z) && !bay.Contains(new Vector2Int(x, z)) && L.C(x, z).ceil - L.C(x, z).floor > 2.8f);
            for (int i = 0; i < 9; i++)
            {
                Vector3Int? wall = FindWall(decks);
                if (wall != null)
                {
                    WallLamp(wall.Value.x, wall.Value.y, wall.Value.z, 0f, 2.35f, i % 3 == 0 ? emergency : steady, 1.0f, 9.5f);
                    Use(wall.Value.x, wall.Value.y, wall.Value.z);
                }
            }
            foreach (Room room in L.rooms)
            {
                if (room.type == "rampa")
                {
                    WallLamp(room.rect.xMin, room.rect.yMin, 2, 1.2f, 2.0f, steady, 0.9f, 9f);
                }
            }
        }

        byte bayZone;

        byte BayZone()
        {
            if (bayZone == 0)
            {
                bayZone = Zone(Cool, 0.95f, Flicker.Nervous, LiftPower, L.Center(bay.x + 2, bay.y + 2));
            }
            return bayZone;
        }

        /// <summary>Sprinkler lines, cable trays and ducts under the ceiling.</summary>
        void Overhead()
        {
            var red = new Color(0.62f, 0.13f, 0.09f);
            var grey = new Color(0.62f, 0.64f, 0.66f);
            foreach (RectInt deck in new[] { upper, lower })
            {
                float top = (deck.Equals(upper) ? 0f : -Drop) + High;
                for (int run = 0; run < 3; run++)
                {
                    float z = (deck.yMin + 1 + run * (deck.height - 2) / 2f + 0.28f) * L.cs;
                    int row = Mathf.Clamp(Mathf.FloorToInt(z / L.cs), deck.yMin, deck.yMax - 1);
                    var points = new List<Vector3>();
                    for (int x = deck.xMin; x <= deck.xMax; x += 2)
                    {
                        bool open = L.Open(Mathf.Min(x, deck.xMax - 1), row) && !Touches(bay, x, row) && !Touches(depot, x, row);
                        if (open)
                        {
                            points.Add(new Vector3(x * L.cs + (x == deck.xMin ? 0.12f : x == deck.xMax ? -0.12f : 0f), top - 0.52f, z));
                        }
                    }
                    if (points.Count > 1)
                    {
                        Pipe(run == 1 ? 0.13f : 0.045f, Surf.MetalPainted, run == 1 ? grey : red, false, points.ToArray());
                    }
                }
            }
        }

        // ------------------------------------------------------------------ rooms

        void FurnishEngine(Room room)
        {
            byte light = Zone(Sodium, 0.8f, Flicker.Steady, 0, L.Center(room.Middle.x, room.Middle.y));
            Vector3Int lamp = NeedWall(room.cells, "engine lamp");
            WallLamp(lamp.x, lamp.y, lamp.z, 0f, 2.0f, light, 1.1f, 9f);
            PutBarrels(room.cells, 4);
            Vector3Int? wall = FindWall(room.cells);
            if (wall != null)
            {
                PutAtWall("kompresor", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 0f, 1f, 0.1f, 0, 90f);
            }
            wall = FindWall(room.cells);
            if (wall != null)
            {
                EntityDef tools = Container("takim_dolabi", wall.Value, Item.Battery, 2);
                tools.text = "cabinet";
            }
            Vector2Int cell = R.Pick(room.cells);
            MarkFloor(Oil, L.Center(cell.x, cell.y), 2.4f, 0.9f);
            Vector3 top = L.Center(room.rect.xMin, room.rect.yMin);
            Pipe(0.11f, Surf.Rust, new Color(0.7f, 0.62f, 0.55f), false, top + new Vector3(-1.6f, 2.35f, -1.7f), top + new Vector3(4f, 2.35f, -1.7f),
                top + new Vector3(4f, 2.35f, 5.6f));
        }

        void FurnishGuard(Room room)
        {
            byte light = Zone(new Color(1f, 0.86f, 0.62f), 0.8f, Flicker.Nervous, 0, L.Center(room.Middle.x, room.Middle.y));
            Vector2Int cell = room.cells[0];
            Vector3 top = L.Center(cell.x, cell.y) + new Vector3(1.4f, 0f, 1.6f);
            top.y = L.C(cell.x, cell.y).ceil;
            Tube(top, true, light, 1.5f, 8f);
            Vector3Int? wall = FindWall(room.cells);
            if (wall != null)
            {
                Vector3 desk = PutAtWall("masa", wall.Value.x, wall.Value.y, wall.Value.z);
                float yaw = FacingRoom(wall.Value.z);
                Vector3 inward = -LevelBlueprint.DirVector(wall.Value.z);
                Put("televizyon", desk + new Vector3(0f, 0.632f, 0f) - inward * 0.08f, yaw + 8f, 0.8f, PropDef.NoCollide);
                Put("sandalye", desk + inward * 0.85f, yaw + 200f, 1f, PropDef.Drift);
            }
            wall = FindWall(room.cells);
            if (wall != null)
            {
                Container("dosya_dolabi", wall.Value, Supply()).text = "cabinet";
            }
            wall = FindWall(room.cells);
            if (wall != null)
            {
                PutAtWall("su_sebili", wall.Value.x, wall.Value.y, wall.Value.z, 0.8f);
            }
        }

        void FurnishSwitches(Room room)
        {
            byte light = Zone(Sodium, 0.75f, Flicker.Nervous, 0, L.Center(room.Middle.x, room.Middle.y));
            Vector3Int lamp = NeedWall(room.cells, "switch lamp");
            WallLamp(lamp.x, lamp.y, lamp.z, 0f, 2.0f, light, 1.0f, 8f);
            Vector3Int? wall = FindWall(room.cells);
            if (wall != null)
            {
                PutAtWall("salter_kutusu", wall.Value.x, wall.Value.y, wall.Value.z);
            }
            wall = FindWall(room.cells);
            if (wall != null)
            {
                PutAtWall("pano_gri", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 1.25f, 1f, 0.01f, PropDef.NoCollide);
            }
        }

        void FurnishBay(Vector2Int front)
        {
            var cells = Cells(bay);
            cells.Remove(front);
            for (int i = 0; i < 5; i++)
            {
                Vector2Int cell = R.Pick(cells);
                if (L.C(cell.x, cell.y).Has(CellFlags.Path) || !Free(cell.x, cell.y, 4))
                {
                    continue;
                }
                Crates(L.Center(cell.x, cell.y) + Jitter(0.6f));
                Use(cell.x, cell.y, 4);
            }
            PutBarrels(cells, 3);
        }

        EntityDef FurnishDepot(out EntityDef cutters)
        {
            // rows of shelves with walkways in between
            var cells = Cells(depot);
            bool alongX = depot.width >= depot.height;
            for (int row = 1; row < (alongX ? depot.height : depot.width); row += 2)
            {
                for (int k = 0; k < (alongX ? depot.width : depot.height) - 1; k++)
                {
                    int x = alongX ? depot.xMin + k : depot.xMin + row;
                    int z = alongX ? depot.yMin + row : depot.yMin + k;
                    if (L.C(x, z).Has(CellFlags.Path) || R.Chance(0.18f))
                    {
                        continue;
                    }
                    Vector3 centre = L.Center(x, z);
                    float yaw = alongX ? 0f : 90f;
                    Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                    Put("celik_raf2", centre + turn * new Vector3(-0.75f, 0f, 0.35f), yaw);
                    Put(R.Chance(0.5f) ? "celik_raf2" : "celik_raf", centre + turn * new Vector3(1.1f, 0f, 0.35f), yaw + (R.Chance(0.5f) ? 180f : 0f));
                    Use(x, z, 4);
                }
            }
            byte light = Zone(Cool, 0.8f, Flicker.Nervous, depot.yMin >= lower.yMin ? LightsB : LightsA, L.Center(depot.x + 2, depot.y + 2));
            Vector3Int lampWall = NeedWall(cells, "depot lamp");
            WallLamp(lampWall.x, lampWall.y, lampWall.z, 0f, 2.3f, Zone(Sodium, 0.6f, Flicker.Steady, 0, L.Center(depot.x, depot.y)), 1f, 9f);
            Vector3 top = L.Center(depot.xMin + 2, depot.yMin + 1);
            top.y += High;
            Tube(top, true, light, 2.6f);
            Vector3Int canWall = NeedWall(cells, "fuel can");
            EntityDef can = Pickup(Item.FuelCan, OnWall(canWall.x, canWall.y, canWall.z, 0f, 0f, 0.35f), FacingRoom(canWall.z) + 20f);
            Use(canWall.x, canWall.y, canWall.z);
            Vector3Int maskWall = NeedWall(cells, "mask");
            Vector3 box = PutAtWall("askeri_kasa", maskWall.x, maskWall.y, maskWall.z);
            Pickup(Item.Mask, box + Vector3.up * 0.17f, FacingRoom(maskWall.z));
            Vector3Int toolWall = NeedWall(cells, "cutters");
            Vector3 bench = PutAtWall("arac_gerec", toolWall.x, toolWall.y, toolWall.z);
            cutters = Pickup(Item.Cutters, OnWall(toolWall.x, toolWall.y, toolWall.z, 0.95f, 0f, 0.4f), FacingRoom(toolWall.z) + 70f);
            for (int i = 0; i < 2; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall != null)
                {
                    Container(R.Chance(0.5f) ? "takim_dolabi" : "saha_dolabi", wall.Value, Supply()).text = "cabinet";
                }
            }
            Hides(cells, "dolap_tek", 1);
            return can;
        }

        void Crates(Vector3 pos)
        {
            float yaw = R.Range(-12f, 12f) + (R.Chance(0.5f) ? 90f : 0f);
            Put("palet", pos, yaw);
            int count = R.Range(2, 5);
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < count; i++)
            {
                Vector3 at = pos + turn * new Vector3((i % 2 - 0.5f) * 0.44f, 0.148f + (i / 2) * 0.36f, R.Range(-0.06f, 0.06f));
                Put("ahsap_kasa", at, yaw + R.Range(-4f, 4f), 1f, i < 2 ? 0 : PropDef.NoCollide);
            }
        }

        void PutBarrels(List<Vector2Int> cells, int count)
        {
            Vector3Int? wall = FindWall(cells);
            if (wall == null)
            {
                return;
            }
            for (int i = 0; i < count; i++)
            {
                Put(R.Chance(0.5f) ? "varil" : "varil_mavi", OnWall(wall.Value.x, wall.Value.y, wall.Value.z, -1.1f + i * 0.68f, 0f, R.Range(0.36f, 0.5f)),
                    R.Range(0f, 360f));
            }
            Use(wall.Value.x, wall.Value.y, wall.Value.z);
        }

        void Clutter(List<Vector2Int> cells)
        {
            Scatter(cells, "yangin_tupu", 5, 0.5f, 1f, PropDef.NoCollide);
            Scatter(cells, "yangin_alarmi", 4, 1.45f, 1f, PropDef.NoCollide);
            Scatter(cells, "guvenlik_kamerasi", 5, 2.4f, 1f, PropDef.NoCollide);
            Scatter(cells, "el_arabasi", 2);
            Scatter(cells, "pano_gri", 5, 1.2f, 1f, PropDef.NoCollide);
            Scatter(cells, "merdiven", 1);
            for (int i = 0; i < 9; i++)
            {
                Vector2Int cell = R.Pick(cells);
                if (!Free(cell.x, cell.y, 4) || L.C(cell.x, cell.y).Has(CellFlags.Path) || Crossed(cell.x, cell.y))
                {
                    continue;
                }
                Vector3 pos = L.Center(cell.x, cell.y) + Jitter(0.8f);
                float roll = R.Value;
                if (roll < 0.35f)
                {
                    for (int k = 0; k < R.Range(2, 5); k++)
                    {
                        Put("koni", pos + Jitter(1.1f), R.Range(0f, 360f), 1f, PropDef.Drift);
                    }
                }
                else if (roll < 0.55f)
                {
                    Put("bariyer", pos, R.Range(0f, 360f));
                }
                else if (roll < 0.75f)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        Put("cop_torbasi", pos + Jitter(0.7f), R.Range(0f, 360f), R.Range(0.8f, 1.1f));
                    }
                }
                else
                {
                    Vector3 stack = pos;
                    Put("arac_gerec", stack, R.Range(0f, 360f));
                }
                Use(cell.x, cell.y, 4);
            }
            // cones in front of the ramps
            foreach (Room room in L.rooms)
            {
                if (room.type != "rampa")
                {
                    continue;
                }
                Vector3 edge = L.Center(room.rect.xMin, room.rect.yMin - 1);
                Put("koni", new Vector3(room.rect.xMin * L.cs - 0.4f, edge.y, edge.z + 1.2f), 0f);
                Put("koni", new Vector3(room.rect.xMax * L.cs + 0.4f, edge.y, edge.z + 1.2f), 40f);
            }
        }
    }
}
