using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Level 3, the pipe tunnels. Coloured lines lead from the boiler room to their valves through steam and sparks.</summary>
    public sealed class GenPipes : SharedGenerator
    {
        const float Low = 2.42f;

        sealed class Place
        {
            public string type;
            public RectInt rect;
            public Room room;
            public float height;
            public Surf floor = Surf.ConcreteDirty, wall = Surf.Brick;
        }

        readonly List<Place> places = new List<Place>();
        readonly HashSet<long> links = new HashSet<long>();
        readonly List<Vector2Int> tunnels = new List<Vector2Int>();
        float[] rough;
        int[] placeOf;

        static readonly Color Amber = new Color(1f, 0.72f, 0.42f);
        static readonly Color Red = new Color(1f, 0.22f, 0.12f);
        static readonly Color[] LineTint = { new Color(0.70f, 0.10f, 0.07f), new Color(0.10f, 0.26f, 0.62f), new Color(0.80f, 0.58f, 0.08f) };
        static readonly string[] LineSign = { "hat_kirmizi", "hat_mavi", "hat_sari" };

        protected override void Build()
        {
            int size = endless ? 24 : 29 + difficulty * 2 + Mathf.Min(players, 4) / 2;
            Begin(size, size, 2.5f);
            ceilLimit = 3f;
            Look();
            rough = new float[size * size];
            placeOf = new int[size * size];
            System.Array.Fill(placeOf, -1);
            for (int i = 0; i < rough.Length; i++)
            {
                rough[i] = 1f + R.Value * 3.2f;
            }

            Place boiler = Locate("kazan", 7, 6, 5.1f);
            Place hall = Locate("makine", 5, 5, 3.9f);
            Place entry = Locate("giris", 3, 3, 2.9f);
            var valves = new Place[3];
            for (int i = 0; i < 3; i++)
            {
                valves[i] = Locate("vana", 3, 3, 3.0f);
            }
            Place tools = Locate("alet", 3, 2, 2.75f);
            Place control = Locate("kontrol", 3, 3, 2.9f);
            Place store = Locate("depo", 3, 2, 2.75f);
            control.floor = Surf.TileDirty;
            control.wall = Surf.PlasterBroken;
            boiler.wall = Surf.ConcretePanel;
            boiler.floor = Surf.DiamondPlate;
            hall.wall = Surf.ConcreteWall;
            foreach (Place place in places)
            {
                place.room = Carve(place.type, place.rect, place.floor, place.wall, Surf.ConcreteDark, 0f, place.height);
                foreach (Vector2Int cell in place.room.cells)
                {
                    placeOf[cell.x + cell.y * L.W] = places.IndexOf(place);
                }
            }
            Vector3Int boilerDoor = Connect(boiler);
            Walls();

            Vector2Int startCell = entry.room.Middle;
            int[] distance = Distances(startCell);
            if (distance[boiler.room.Middle.x + boiler.room.Middle.y * L.W] < 8)
            {
                throw new GenerationException("boiler too close");
            }

            // the way to the boiler room and the three lines
            var outside = new Vector2Int(boilerDoor.x + DX[boilerDoor.z], boilerDoor.y + DZ[boilerDoor.z]);
            EntityDef door = Door(boilerDoor.x, boilerDoor.y, boilerDoor.z, "kapi_celik", 2);
            Sign("levha_kazan", outside.x, outside.y, LevelBlueprint.Opposite(boilerDoor.z), 0f, 2.2f, new Vector2(0.72f, 0.18f));
            var valveEntities = new EntityDef[3];
            for (int i = 0; i < 3; i++)
            {
                valveEntities[i] = Valve(valves[i], i, outside);
            }
            door.b = valveEntities[2].id;

            EntityDef[] release = Boiler(boiler, boilerDoor, out EntityDef hatch, out EntityDef passage, out Vector2Int hidden);
            EntityDef cupboard = Tools(tools);
            Hall(hall);
            Control(control);
            Store(store);
            Entry(entry);

            EntityDef spare = null, boards = null, crowbar = null;
            Vector3Int spareWall = NeedWall(OpenCells((x, z) => placeOf[x + z * L.W] < 0 && distance[x + z * L.W] > 12 && Calm(x, z)), "spare exit");
            spare = SpareExit(spareWall, "kapi_yangin", false, out boards);
            distance = Distances(startCell);
            Ducts(distance);
            distance = Distances(startCell);
            crowbar = Crowbar(distance);

            Dangers(startCell, distance);
            Vents(distance);
            Lamps();
            Plumbing();

            L.vars["door"] = door.id;
            L.vars["hatch"] = hatch.id;
            L.vars["release0"] = release[0].id;
            L.vars["release1"] = release[1].id;

            Papers(distance, 4, "l3.soot", "l3.steam");
            Paper("l3.pressure", control.room.cells, 1f);
            Document("l3.team8", L.Center(hidden.x, hidden.y) + new Vector3(0.35f, 0.01f, 0.5f), 80f);
            AnchorIn(hidden, new Vector3(-0.3f, 0f, -0.3f));
            Supplies(distance, 2.1f, "plastik_kasa");
            Hides(OpenCells((x, z) => Calm(x, z) && placeOf[x + z * L.W] >= 0 && distance[x + z * L.W] > 0), "dolap_tek", 6 + players / 3);
            Arrows(outside, distance, 6, new Color(0.35f, 0.85f, 1f));
            Decay(new Wear { drip = 0.10f, rust = 0.20f, mould = 0.07f, crack = 0.08f, writing = 0.03f, floor = 0.36f, ceiling = 0.08f, debris = 0.08f });

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = StartYaw(startCell);

            for (int i = 0; i < 3; i++)
            {
                for (int turn = 0; turn < L.vars["v" + i]; turn++)
                {
                    Step(valveEntities[i].id, "plan.valve", Item.None, Item.None, 0, 0.4f);
                }
            }
            Step(cupboard.id, "plan.wrench", Item.None, Item.Wrench);
            Step(release[0].id, "plan.release", Item.Wrench);
            Step(release[1].id, "plan.release", Item.None, Item.None, 0, 1f);
            Step(hatch.id, "plan.leave");
            Step(crowbar.id, "plan.crowbar", Item.None, Item.Crowbar, 0, 0f, true);
            Step(boards.id, "plan.boards", Item.Crowbar, Item.None, 0, 0f, true);
            Step(spare.id, "plan.stairs", Item.None, Item.None, 0, 0f, true);

            Vector2Int nest = FarCell(distance, startCell, 0.5f);
            L.spawns.Add(new SpawnDef { creature = "kurum", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f) });
            if (difficulty >= 2 || players >= 5)
            {
                Vector2Int next = FarCell(distance, startCell, 0.35f);
                L.spawns.Add(new SpawnDef { creature = "kurum", pos = L.Center(next.x, next.y), yaw = R.Range(0f, 360f), a = 1 });
            }
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.None;
            style.casing = Surf.Rust;
            style.casingWidth = 0.07f;
            style.fogColor = new Color(0.46f, 0.31f, 0.18f);
            style.fogDensity = 0.046f;
            style.ambient = new Color(0.010f, 0.0075f, 0.0055f);
            style.shadowsTint = new Color(1.02f, 0.98f, 0.94f);
            style.highlightsTint = new Color(1.05f, 1f, 0.92f);
            style.saturation = -16f;
            style.contrast = 18f;
            style.viewDistance = 38f;
            style.wetness = 0.5f;
            style.stain = 1f;
            style.reverbRoom = 0.5f;
            style.bounce = 1.4f;
            style.bounceTint = new Color(1f, 0.9f, 0.78f);
            style.exposure = 1.75f;
        }

        // ------------------------------------------------------------------ rooms and tunnels

        Place Locate(string type, int width, int height, float tall)
        {
            if (R.Chance(0.5f))
            {
                (width, height) = (height, width);
            }
            for (int attempt = 0; attempt < 260; attempt++)
            {
                var rect = new RectInt(R.Range(1, L.W - width), R.Range(1, L.H - height), width, height);
                bool fits = true;
                foreach (Place other in places)
                {
                    var wide = new RectInt(other.rect.x - 2, other.rect.y - 2, other.rect.width + 4, other.rect.height + 4);
                    fits &= !wide.Overlaps(rect);
                }
                if (fits)
                {
                    var place = new Place { type = type, rect = rect, height = tall };
                    places.Add(place);
                    return place;
                }
            }
            throw new GenerationException("no room for " + type);
        }

        long Link(int a, int b) => a < b ? a * 100000L + b : b * 100000L + a;

        /// <summary>Joins all places. The first one, the boiler room, gets a single entrance.</summary>
        Vector3Int Connect(Place boiler)
        {
            var joined = new List<Place> { places[1] };
            var left = new List<Place>(places);
            left.Remove(boiler);
            left.Remove(places[1]);
            while (left.Count > 0)
            {
                Place from = null, to = null;
                float best = float.MaxValue;
                foreach (Place a in joined)
                {
                    foreach (Place b in left)
                    {
                        float d = (a.rect.center - b.rect.center).magnitude * R.Range(0.8f, 1.25f);
                        if (d < best)
                        {
                            best = d;
                            from = a;
                            to = b;
                        }
                    }
                }
                Tunnel(from, to);
                joined.Add(to);
                left.Remove(to);
            }
            int extra = 5 + difficulty;
            for (int i = 0; i < extra; i++)
            {
                Place a = joined[R.Range(0, joined.Count)];
                Place b = joined[R.Range(0, joined.Count)];
                if (a != b)
                {
                    Tunnel(a, b);
                }
            }
            Place near = null;
            float shortest = float.MaxValue;
            foreach (Place other in joined)
            {
                float d = (other.rect.center - boiler.rect.center).magnitude;
                if (d < shortest && other.type != "giris")
                {
                    shortest = d;
                    near = other;
                }
            }
            List<int> path = Tunnel(boiler, near);
            for (int i = 0; i + 1 < path.Count; i++)
            {
                bool inside = placeOf[path[i]] == 0;
                bool after = placeOf[path[i + 1]] == 0;
                if (inside && !after)
                {
                    int dir = Direction(path[i], path[i + 1]);
                    return new Vector3Int(path[i] % L.W, path[i] / L.W, dir);
                }
            }
            throw new GenerationException("boiler room without entrance");
        }

        int Direction(int from, int to)
        {
            int dx = to % L.W - from % L.W;
            int dz = to / L.W - from / L.W;
            return dx == 1 ? 0 : dz == 1 ? 1 : dx == -1 ? 2 : 3;
        }

        /// <summary>Cheapest way through rough ground between two rooms. Other rooms are avoided, old tunnels are reused.</summary>
        List<int> Tunnel(Place a, Place b)
        {
            int count = L.W * L.H;
            var cost = new float[count];
            var parent = new int[count];
            System.Array.Fill(cost, float.MaxValue);
            System.Array.Fill(parent, -1);
            var open = new SortedSet<(float, int)>();
            int start = a.room == null ? 0 : a.room.Middle.x + a.room.Middle.y * L.W;
            int goal = b.room.Middle.x + b.room.Middle.y * L.W;
            int ia = places.IndexOf(a);
            int ib = places.IndexOf(b);
            cost[start] = 0f;
            open.Add((0f, start));
            while (open.Count > 0)
            {
                (float c, int at) = open.Min;
                open.Remove((c, at));
                if (at == goal)
                {
                    break;
                }
                for (int dir = 0; dir < 4; dir++)
                {
                    int x = at % L.W + DX[dir];
                    int z = at / L.W + DZ[dir];
                    if (x < 1 || z < 1 || x >= L.W - 1 || z >= L.H - 1)
                    {
                        continue;
                    }
                    int next = x + z * L.W;
                    int place = placeOf[next];
                    if (place >= 0 && place != ia && place != ib)
                    {
                        continue;
                    }
                    // the corners of a room make ugly entrances
                    float step = place >= 0 ? 0.4f : L.cells[next].open ? 0.75f : rough[next];
                    int before = parent[at];
                    if (before >= 0 && Direction(before, at) != dir)
                    {
                        step += 0.8f;
                    }
                    if (c + step < cost[next])
                    {
                        open.Remove((cost[next], next));
                        cost[next] = c + step;
                        parent[next] = at;
                        open.Add((cost[next], next));
                    }
                }
            }
            if (parent[goal] < 0)
            {
                throw new GenerationException("no tunnel");
            }
            var path = new List<int>();
            for (int at = goal; at >= 0; at = parent[at])
            {
                path.Add(at);
            }
            path.Reverse();
            for (int i = 0; i < path.Count; i++)
            {
                int at = path[i];
                if (!L.cells[at].open)
                {
                    var cell = new Vector2Int(at % L.W, at / L.W);
                    Surf wall = R.Pick(new[] { Surf.ConcreteDirty, Surf.ConcreteDirty, Surf.Brick, Surf.ConcreteDark, Surf.Rust });
                    if (i > 0 && L.cells[path[i - 1]].open && placeOf[path[i - 1]] < 0)
                    {
                        wall = R.Chance(0.86f) ? L.cells[path[i - 1]].wallSurf : wall;
                    }
                    Carve("tunel", new RectInt(cell.x, cell.y, 1, 1), R.Chance(0.24f) ? Surf.DiamondPlate : Surf.ConcreteDirty, wall, Surf.ConcreteDark, 0f, Low,
                        CellFlags.Corridor);
                    tunnels.Add(cell);
                }
                if (i > 0)
                {
                    links.Add(Link(path[i - 1], at));
                }
            }
            return path;
        }

        /// <summary>Everything that was not dug on purpose stays closed.</summary>
        void Walls()
        {
            for (int z = 0; z < L.H; z++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    for (int dir = 0; dir < 2; dir++)
                    {
                        int nx = x + DX[dir];
                        int nz = z + DZ[dir];
                        if (!L.Open(x, z) || !L.Open(nx, nz))
                        {
                            continue;
                        }
                        int a = x + z * L.W;
                        int b = nx + nz * L.W;
                        bool sameRoom = placeOf[a] >= 0 && placeOf[a] == placeOf[b];
                        if (sameRoom)
                        {
                            continue;
                        }
                        if (!links.Contains(Link(a, b)))
                        {
                            Edge(x, z, dir, EdgeKind.Wall);
                        }
                        else if (placeOf[a] >= 0 || placeOf[b] >= 0)
                        {
                            Edge(x, z, dir, EdgeKind.Arch, 1);
                        }
                    }
                }
            }
        }

        List<Vector2Int> Way(Vector2Int from, Vector2Int to)
        {
            int[] distance = Distances(to);
            var way = new List<Vector2Int> { from };
            Vector2Int at = from;
            int last = -1;
            while (at != to && way.Count < 400)
            {
                int here = distance[at.x + at.y * L.W];
                int pick = -1;
                for (int k = 0; k < 4; k++)
                {
                    int dir = last >= 0 ? (last + k) & 3 : k;
                    int nx = at.x + DX[dir];
                    int nz = at.y + DZ[dir];
                    if (L.Open(nx, nz) && Walkable(L.Kind(at.x, at.y, dir)) && distance[nx + nz * L.W] == here - 1)
                    {
                        pick = dir;
                        break;
                    }
                }
                if (pick < 0)
                {
                    throw new GenerationException("line is cut");
                }
                last = pick;
                at = new Vector2Int(at.x + DX[pick], at.y + DZ[pick]);
                way.Add(at);
            }
            return way;
        }

        // ------------------------------------------------------------------ the three lines

        EntityDef Valve(Place place, int line, Vector2Int boilerFront)
        {
            Vector3Int wall = NeedWall(place.room.cells, "valve");
            EntityDef valve = AddAtWall(EntityKind.Valve, "vana_govde", wall, 0f, 0.92f, 1f, 0.05f);
            valve.a = line;
            L.vars["valve" + line] = valve.id;
            L.vars["v" + line] = 1 + R.Range(0, 3);
            Sign(LineSign[line], wall.x, wall.y, wall.z, 0f, 1.92f, new Vector2(0.72f, 0.18f));
            Put("gosterge", OnWall(wall.x, wall.y, wall.z, 0.72f, 1.35f, 0.016f), FacingRoom(wall.z), 1f, PropDef.NoCollide | PropDef.NoShadow);

            // the coloured line follows the tunnels all the way from the boiler room
            float shift = 0.98f - line * 0.17f;
            const float level = Low - 0.17f;
            var points = new List<Vector3>();
            foreach (Vector2Int cell in Way(boilerFront, new Vector2Int(wall.x, wall.y)))
            {
                Vector3 p = L.Center(cell.x, cell.y) + new Vector3(shift, level, shift);
                points.Add(p);
            }
            Vector3 end = OnWall(wall.x, wall.y, wall.z, -0.34f, level, 0.12f);
            Vector3 lastPoint = points[points.Count - 1];
            points.Add((wall.z & 1) == 0 ? new Vector3(end.x, level, lastPoint.z) : new Vector3(lastPoint.x, level, end.z));
            points.Add(end);
            points.Add(new Vector3(end.x, 1.06f, end.z));
            Pipe(0.055f, Surf.MetalPainted, LineTint[line], false, Straighten(points).ToArray());
            byte glow = Zone(Color.Lerp(LineTint[line], Color.white, 0.25f), 0.9f, line == 1 ? Flicker.Nervous : Flicker.Steady, 0, L.Center(wall.x, wall.y));
            WallLamp(wall.x, wall.y, wall.z, 0f, 2.28f, glow, 1.1f, 7.5f, "boru_lambasi");
            Pipe(0.12f, Surf.Rust, new Color(0.72f, 0.62f, 0.54f), false, OnWall(wall.x, wall.y, wall.z, -0.8f, 0.05f, 0.2f), OnWall(wall.x, wall.y, wall.z, -0.8f, place.height - 0.05f, 0.2f));
            Pipe(0.12f, Surf.Rust, new Color(0.72f, 0.62f, 0.54f), false, OnWall(wall.x, wall.y, wall.z, 0.95f, 0.05f, 0.2f), OnWall(wall.x, wall.y, wall.z, 0.95f, place.height - 0.05f, 0.2f));
            Vector3Int? other = FindWall(place.room.cells);
            if (other != null)
            {
                PutAtWall(R.Pick(new[] { "tup", "pompa", "tanklar", "kompresor" }), other.Value.x, other.Value.y, other.Value.z, 0f, 0f, 1f, 0.12f);
            }
            return valve;
        }

        static List<Vector3> Straighten(List<Vector3> points)
        {
            var result = new List<Vector3> { points[0] };
            float run = 0f;
            for (int i = 1; i + 1 < points.Count; i++)
            {
                Vector3 a = points[i] - result[result.Count - 1];
                Vector3 b = points[i + 1] - points[i];
                run = a.magnitude;
                if (a.sqrMagnitude < 0.0001f)
                {
                    continue;
                }
                // long runs keep a joint every ten metres so that pieces can be hidden with their surroundings
                if (Vector3.Dot(a.normalized, b.normalized) < 0.999f || run > 10f)
                {
                    result.Add(points[i]);
                }
            }
            result.Add(points[points.Count - 1]);
            return result;
        }

        // ------------------------------------------------------------------ rooms

        EntityDef[] Boiler(Place place, Vector3Int door, out EntityDef hatch, out EntityDef passage, out Vector2Int hidden)
        {
            Room room = place.room;
            foreach (Vector2Int cell in room.cells)
            {
                L.C(cell.x, cell.y).flags |= CellFlags.NoSpawn;
            }
            L.C(door.x, door.y).flags |= CellFlags.Path;
            Vector3 centre = (L.Center(place.rect.xMin, place.rect.yMin) + L.Center(place.rect.xMax - 1, place.rect.yMax - 1)) * 0.5f;
            bool alongX = place.rect.width >= place.rect.height;
            float yaw = alongX ? 0f : 90f;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            // two boilers and their tank stand free in the middle
            Put("tanklar", centre + turn * new Vector3(0f, 0f, -0.9f), yaw, 1.25f);
            Put("kazan", centre + turn * new Vector3(-2.7f, 0f, 0.6f), yaw + 12f, 1.25f);
            Put("kazan", centre + turn * new Vector3(2.7f, 0f, 0.6f), yaw - 8f, 1.25f);
            foreach (Vector2Int cell in room.cells)
            {
                if ((L.Center(cell.x, cell.y) - centre).magnitude < 2.2f)
                {
                    Use(cell.x, cell.y, 4);
                }
            }
            var corner = new Color(0.72f, 0.60f, 0.50f);
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 foot = centre + turn * new Vector3(i * 2.7f, 2.7f, 0.6f);
                Pipe(0.18f, Surf.Rust, corner, false, foot, new Vector3(foot.x, place.height - 0.7f, foot.z), centre + turn * new Vector3(i * 7f, place.height - 0.7f, 0.6f));
                Vector3 side = centre + turn * new Vector3(i * 0.55f, 2.6f, -0.9f);
                Pipe(0.10f, Surf.MetalPainted, new Color(0.6f, 0.62f, 0.62f), false, side, new Vector3(side.x, place.height - 0.35f, side.z),
                    centre + turn * new Vector3(i * 0.55f, place.height - 0.35f, -6f));
            }

            // the two spring loaded release valves, as far apart as the room allows
            Vector3Int first = NeedWall(room.cells, "release valve", (x, z, dir) => x != door.x || z != door.y);
            Use(first.x, first.y, first.z);
            Vector3Int second = first;
            float widest = -1f;
            foreach (Vector2Int cell in room.cells)
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    if (!SolidWall(cell.x, cell.y, dir) || !Free(cell.x, cell.y, dir) || (cell.x == door.x && cell.y == door.y))
                    {
                        continue;
                    }
                    float d = (L.Center(cell.x, cell.y) - L.Center(first.x, first.y)).magnitude + R.Value;
                    if (d > widest)
                    {
                        widest = d;
                        second = new Vector3Int(cell.x, cell.y, dir);
                    }
                }
            }
            if (widest < 9f)
            {
                throw new GenerationException("release valves too close");
            }
            var release = new EntityDef[2];
            for (int i = 0; i < 2; i++)
            {
                Vector3Int wall = i == 0 ? first : second;
                release[i] = AddAtWall(EntityKind.Valve, "vana_govde", wall, 0f, 0.85f, 1.45f, 0.05f);
                release[i].a = 10 + i;
                Sign("levha_tahliye", wall.x, wall.y, wall.z, 0f, 2.15f, new Vector2(1.0f, 0.3f));
                byte lamp = Zone(Red, 0.9f, Flicker.Pulse, 0, L.Center(wall.x, wall.y));
                WallLamp(wall.x, wall.y, wall.z, 0f, 2.6f, lamp, 1.5f, 9f);
                Pipe(0.13f, Surf.Rust, corner, false, OnWall(wall.x, wall.y, wall.z, -0.7f, 0.05f, 0.24f), OnWall(wall.x, wall.y, wall.z, -0.7f, place.height - 0.1f, 0.24f));
            }

            Vector3Int out1 = NeedWall(room.cells, "service hatch", (x, z, dir) => x != door.x || z != door.y);
            hatch = Add(EntityKind.Exit, "kapak_su", OnWall(out1.x, out1.y, out1.z, 0f, 0f, 0.17f), FacingRoom(out1.z));
            hatch.x = out1.x;
            hatch.z = out1.y;
            hatch.dir = out1.z;
            hatch.a = 1;
            hatch.init = 2;
            hatch.reach = 2.8f;
            Use(out1.x, out1.y, out1.z);
            Sign("levha_servis", out1.x, out1.y, out1.z, 0f, 2.42f, new Vector2(0.95f, 0.22f));
            byte exitLamp = Zone(new Color(0.4f, 1f, 0.6f), 0.7f, Flicker.Steady, 0, hatch.pos);
            WallLamp(out1.x, out1.y, out1.z, 0f, 2.7f, exitLamp, 0.8f, 7f);

            // behind the boiler, behind the wall
            hidden = Vector2Int.zero;
            passage = null;
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in room.cells)
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    if (L.In(nx, nz) && nx > 0 && nz > 0 && nx < L.W - 1 && nz < L.H - 1 && !L.Open(nx, nz) && Free(cell.x, cell.y, dir))
                    {
                        options.Add(new Vector3Int(nx, nz, LevelBlueprint.Opposite(dir)));
                    }
                }
            }
            if (options.Count == 0)
            {
                throw new GenerationException("no hidden room");
            }
            Vector3Int pick = R.Pick(options);
            hidden = new Vector2Int(pick.x, pick.y);
            Carve("gizli", new RectInt(hidden.x, hidden.y, 1, 1), Surf.ConcreteDirty, Surf.Rust, Surf.ConcreteDark, 0f, 2.6f, CellFlags.NoSpawn | CellFlags.Secret);
            for (int dir = 0; dir < 4; dir++)
            {
                Edge(hidden.x, hidden.y, dir, EdgeKind.Wall);
            }
            passage = FalseWall(hidden, pick.z);

            byte ceiling = Zone(Amber, 1f, Flicker.Nervous, 0, centre);
            for (int i = -1; i <= 1; i++)
            {
                Vector3 hang = centre + turn * new Vector3(i * 4.6f, place.height - 1.4f, 2.6f);
                Put("asma_lamba", hang, 0f, 1f, PropDef.NoCollide | PropDef.NoShadow, ceiling);
                Lamp(LampKind.Bulb, hang + Vector3.up * 0.1f, 0f, new Vector2(0.2f, 0.2f), 3.2f, 13f, ceiling);
            }
            return release;
        }

        EntityDef Tools(Place place)
        {
            Vector3Int wall = NeedWall(place.room.cells, "tool cupboard");
            EntityDef cupboard = Container("takim_dolabi", wall, Item.Wrench);
            cupboard.text = "cabinet";
            Paper("l3.crew", place.room.cells, 1f);
            foreach (string key in new[] { "arac_gerec", "celik_raf", "matkap_tezgahi" })
            {
                Vector3Int? free = FindWall(place.room.cells);
                if (free != null)
                {
                    PutAtWall(key, free.Value.x, free.Value.y, free.Value.z, 0f, 0f, 1f, 0.05f);
                }
            }
            return cupboard;
        }

        void Hall(Place place)
        {
            Vector3 centre = (L.Center(place.rect.xMin, place.rect.yMin) + L.Center(place.rect.xMax - 1, place.rect.yMax - 1)) * 0.5f;
            Put("pompa", centre + new Vector3(-1.6f, 0f, 0.9f), 0f, 1.15f);
            Put("pompa", centre + new Vector3(0.6f, 0f, 0.9f), 0f, 1.15f);
            Put("kompresor", centre + new Vector3(2.4f, 0f, -1.4f), 60f);
            Vector2Int middle = place.room.Middle;
            Use(middle.x, middle.y, 4);
            Pipe(0.14f, Surf.MetalPainted, new Color(0.34f, 0.44f, 0.36f), false, centre + new Vector3(-1.6f, 1.0f, 1.6f), centre + new Vector3(-1.6f, place.height - 0.5f, 1.6f),
                centre + new Vector3(-1.6f, place.height - 0.5f, 8f));
            Pipe(0.14f, Surf.MetalPainted, new Color(0.34f, 0.44f, 0.36f), false, centre + new Vector3(0.6f, 1.0f, 1.6f), centre + new Vector3(0.6f, place.height - 0.9f, 1.6f),
                centre + new Vector3(8f, place.height - 0.9f, 1.6f));
            foreach (string key in new[] { "matkap_tezgahi", "salter_kutusu", "varil", "tup", "celik_raf2" })
            {
                Vector3Int? wall = FindWall(place.room.cells);
                if (wall != null)
                {
                    PutAtWall(key, wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.2f, 0.2f), 0f, 1f, 0.06f);
                }
            }
        }

        void Control(Place place)
        {
            Vector3Int wall = NeedWall(place.room.cells, "control desk");
            Vector3 desk = PutAtWall("masa", wall.x, wall.y, wall.z);
            EntityDef tape = Add(EntityKind.Tape, "kasetcalar", desk + Vector3.up * 0.632f, FacingRoom(wall.z) + 14f);
            tape.text = "l3.tape";
            Put("sandalye", desk - LevelBlueprint.DirVector(wall.z) * 0.9f, FacingRoom(wall.z) + 150f, 1f, PropDef.Drift);
            for (int i = 0; i < 3; i++)
            {
                Put("gosterge", OnWall(wall.x, wall.y, wall.z, -0.45f + i * 0.45f, 1.45f, 0.016f), FacingRoom(wall.z), 1f, PropDef.NoCollide | PropDef.NoShadow);
            }
            Vector3Int? box = FindWall(place.room.cells);
            if (box != null)
            {
                Container("dosya_dolabi", box.Value, Supply()).text = "cabinet";
            }
            box = FindWall(place.room.cells);
            if (box != null)
            {
                PutAtWall("pano_gri", box.Value.x, box.Value.y, box.Value.z, 0f, 1.2f, 1f, 0.01f, PropDef.NoCollide);
            }
        }

        void Store(Place place)
        {
            for (int i = 0; i < 2; i++)
            {
                Vector3Int? wall = FindWall(place.room.cells);
                if (wall != null)
                {
                    Container(R.Chance(0.5f) ? "saha_dolabi" : "eski_dolap", wall.Value, Supply()).text = "cabinet";
                }
            }
            Vector2Int cell = place.room.Middle;
            for (int i = 0; i < 4; i++)
            {
                Put(R.Chance(0.5f) ? "plastik_kasa" : "ahsap_kasa", L.Center(cell.x, cell.y) + Jitter(0.8f), R.Range(0f, 360f));
            }
        }

        void Entry(Place place)
        {
            Vector3Int? wall = FindWall(place.room.cells);
            if (wall != null)
            {
                PutAtWall("elektrik_panosu", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 0.6f, 1f, 0.02f);
            }
            wall = FindWall(place.room.cells);
            if (wall != null)
            {
                Sign("levha_buhar", wall.Value.x, wall.Value.y, wall.Value.z, 0f, 1.6f, new Vector2(0.84f, 0.36f));
                Use(wall.Value.x, wall.Value.y, wall.Value.z);
            }
        }

        // ------------------------------------------------------------------ short cuts, dangers, vents

        /// <summary>Crawl holes between tunnels that run side by side.</summary>
        void Ducts(int[] distance)
        {
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in tunnels)
            {
                for (int dir = 0; dir < 2; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    if (L.Open(nx, nz) && L.Kind(cell.x, cell.y, dir) == EdgeKind.Wall && placeOf[nx + nz * L.W] != 0 && !L.C(nx, nz).Has(CellFlags.NoSpawn)
                        && Clearance(cell.x, cell.y, dir) && Clearance(nx, nz, LevelBlueprint.Opposite(dir))
                        && Mathf.Abs(distance[cell.x + cell.y * L.W] - distance[nx + nz * L.W]) >= 6)
                    {
                        options.Add(new Vector3Int(cell.x, cell.y, dir));
                    }
                }
            }
            R.Shuffle(options);
            for (int i = 0; i < options.Count && i < 5; i++)
            {
                Vector3Int o = options[i];
                Edge(o.x, o.y, o.z, EdgeKind.Duct);
                UseAll(o.x, o.y);
                UseAll(o.x + DX[o.z], o.y + DZ[o.z]);
            }
        }

        /// <summary>Nothing may stand beside a crawl hole, or somebody gets stuck in it.</summary>
        bool Clearance(int x, int z, int dir) => Free(x, z, dir) && Free(x, z, (dir + 1) & 3) && Free(x, z, (dir + 3) & 3) && Free(x, z, 4);

        /// <summary>A niche that can only be crawled into.</summary>
        EntityDef Crowbar(int[] distance)
        {
            var options = new List<Vector3Int>();
            foreach (Vector2Int cell in tunnels)
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cell.x + DX[dir];
                    int nz = cell.y + DZ[dir];
                    if (nx > 0 && nz > 0 && nx < L.W - 1 && nz < L.H - 1 && !L.Open(nx, nz) && Clearance(cell.x, cell.y, dir) && distance[cell.x + cell.y * L.W] > 6)
                    {
                        options.Add(new Vector3Int(nx, nz, LevelBlueprint.Opposite(dir)));
                    }
                }
            }
            if (options.Count == 0)
            {
                throw new GenerationException("no crawl space");
            }
            Vector3Int pick = R.Pick(options);
            Carve("kovuk", new RectInt(pick.x, pick.y, 1, 1), Surf.ConcreteDirty, Surf.Brick, Surf.ConcreteDark, 0f, 1.9f, CellFlags.NoSpawn);
            for (int dir = 0; dir < 4; dir++)
            {
                Edge(pick.x, pick.y, dir, dir == pick.z ? EdgeKind.Duct : EdgeKind.Wall);
            }
            Use(pick.x + DX[pick.z], pick.y + DZ[pick.z], LevelBlueprint.Opposite(pick.z));
            Vector3 centre = L.Center(pick.x, pick.y);
            Pickup(Supply(), centre + new Vector3(0.6f, 0.01f, -0.5f), R.Range(0f, 360f));
            Pickup(Item.Battery, centre + new Vector3(-0.6f, 0.01f, 0.4f), R.Range(0f, 360f), 2);
            MarkFloor(Debris, centre, 1.4f, 1f);
            return Pickup(Item.Crowbar, centre + new Vector3(0.1f, 0.03f, 0.2f), 40f);
        }

        void Dangers(Vector2Int start, int[] distance)
        {
            var straight = new List<Vector3Int>();
            foreach (Vector2Int cell in tunnels)
            {
                if (distance[cell.x + cell.y * L.W] < 5)
                {
                    continue;
                }
                for (int dir = 0; dir < 2; dir++)
                {
                    int back = LevelBlueprint.Opposite(dir);
                    if (SolidWall(cell.x, cell.y, dir) && SolidWall(cell.x, cell.y, back) && Free(cell.x, cell.y, dir) && Free(cell.x, cell.y, back))
                    {
                        straight.Add(new Vector3Int(cell.x, cell.y, R.Chance(0.5f) ? dir : back));
                    }
                }
            }
            R.Shuffle(straight);
            var taken = new List<Vector2Int>();
            int steam = 0, arcs = 0;
            int steamWanted = 9 + difficulty * 2;
            int arcsWanted = 2 + difficulty;
            foreach (Vector3Int at in straight)
            {
                if (steam >= steamWanted && arcs >= arcsWanted)
                {
                    break;
                }
                bool near = false;
                foreach (Vector2Int other in taken)
                {
                    near |= Mathf.Abs(other.x - at.x) + Mathf.Abs(other.y - at.y) < 4;
                }
                if (near)
                {
                    continue;
                }
                taken.Add(new Vector2Int(at.x, at.y));
                L.C(at.x, at.y).flags |= CellFlags.Hazard;
                Use(at.x, at.y, at.z);
                Use(at.x, at.y, LevelBlueprint.Opposite(at.z));
                if (arcs < arcsWanted)
                {
                    // a torn cable spits between two boxes
                    EntityDef arc = Add(EntityKind.Machine, "", OnWall(at.x, at.y, at.z, 0f, 0f, 0.06f), FacingRoom(at.z));
                    arc.a = 5;
                    arc.b = 22;
                    arc.text = "arc";
                    Put("pano_gri", OnWall(at.x, at.y, at.z, 0f, 1.1f, 0.06f), FacingRoom(at.z), 1f, PropDef.NoCollide);
                    int other = LevelBlueprint.Opposite(at.z);
                    Put("salter_kutusu", OnWall(at.x, at.y, other, 0f, 0.5f, 0.3f), FacingRoom(other), 0.7f, PropDef.NoCollide);
                    MarkWall(Burn, at.x, at.y, at.z, 0f, 1.4f, 1.3f, 1f);
                    MarkFloor(Burn, L.Center(at.x, at.y), 1.5f, 0.9f);
                    arcs++;
                }
                else
                {
                    float height = R.Range(0.75f, 1.35f);
                    EntityDef jet = Add(EntityKind.Machine, "", OnWall(at.x, at.y, at.z, 0f, height, 0.22f), FacingRoom(at.z));
                    jet.a = 2;
                    jet.b = 21;
                    jet.c = R.Range(40, 62) - difficulty * 3;
                    // the first ones always leak, the others belong to one of the three lines
                    int line = steam < 3 ? -1 : (steam - 3) % 3;
                    jet.text = line < 0 ? "steam" : "line" + line;
                    jet.init = line < 0 ? 0 : 1;
                    Color tint = line < 0 ? new Color(0.7f, 0.6f, 0.52f) : LineTint[line];
                    Vector3 root = OnWall(at.x, at.y, at.z, 0f, 0f, 0.16f);
                    Pipe(0.09f, line < 0 ? Surf.Rust : Surf.MetalPainted, tint, false, root + Vector3.up * 0.02f, root + Vector3.up * (Low - 0.02f));
                    Sign("levha_buhar", at.x, at.y, at.z, 0.72f, 1.6f, new Vector2(0.46f, 0.2f));
                    steam++;
                }
            }
        }

        /// <summary>Openings through which the stoker comes and goes.</summary>
        void Vents(int[] distance)
        {
            var cells = OpenCells((x, z) => distance[x + z * L.W] >= 4 && Calm(x, z) && L.C(x, z).ceil < 3.2f);
            R.Shuffle(cells);
            var taken = new List<Vector2Int>();
            foreach (Vector2Int cell in cells)
            {
                if (taken.Count >= 9)
                {
                    break;
                }
                bool near = false;
                foreach (Vector2Int other in taken)
                {
                    near |= Mathf.Abs(other.x - cell.x) + Mathf.Abs(other.y - cell.y) < 7;
                }
                if (near)
                {
                    continue;
                }
                taken.Add(cell);
                Vector3 pos = L.Center(cell.x, cell.y);
                EntityDef vent = Add(EntityKind.Symbol, "", pos, 0f);
                vent.text = "vent";
                Put("izgara", new Vector3(pos.x, L.C(cell.x, cell.y).ceil - 0.1f, pos.z), 0f, 1f, PropDef.NoCollide | PropDef.NoShadow);
                MarkFloor(Burn, pos, 1.1f, 0.8f);
            }
            if (taken.Count < 3)
            {
                throw new GenerationException("too few vents");
            }
        }

        // ------------------------------------------------------------------ light and pipes

        void Lamps()
        {
            var zones = new[]
            {
                Zone(Amber, 1f, Flicker.Steady, 0, Vector3.zero), Zone(Amber, 0.95f, Flicker.Nervous, 0, Vector3.zero),
                Zone(new Color(1f, 0.78f, 0.5f), 0.9f, Flicker.Broken, 0, Vector3.zero), Zone(Red, 0.8f, Flicker.Steady, 0, Vector3.zero),
            };
            int since = 0;
            foreach (Vector2Int cell in tunnels)
            {
                since++;
                if (since < 3 || !R.Chance(0.6f) || L.C(cell.x, cell.y).Has(CellFlags.Hazard))
                {
                    continue;
                }
                for (int k = 0; k < 4; k++)
                {
                    int dir = (k + cell.x + cell.y) & 3;
                    if (!SolidWall(cell.x, cell.y, dir) || !Free(cell.x, cell.y, dir))
                    {
                        continue;
                    }
                    float roll = R.Value;
                    byte zone = zones[roll < 0.5f ? 0 : roll < 0.74f ? 1 : roll < 0.86f ? 2 : 3];
                    WallLamp(cell.x, cell.y, dir, R.Range(-0.4f, 0.4f), 1.86f, zone, 1.15f, 8f, R.Chance(0.5f) ? "kafes_aplik" : "boru_lambasi");
                    since = 0;
                    break;
                }
            }
            foreach (Place place in places)
            {
                if (place.type == "kazan" || place.type == "vana")
                {
                    continue;
                }
                byte zone = Zone(place.type == "kontrol" ? new Color(0.9f, 0.96f, 0.85f) : Amber, 1f, R.Chance(0.3f) ? Flicker.Nervous : Flicker.Steady, 0,
                    L.Center(place.room.Middle.x, place.room.Middle.y));
                Vector3 centre = (L.Center(place.rect.xMin, place.rect.yMin) + L.Center(place.rect.xMax - 1, place.rect.yMax - 1)) * 0.5f;
                if (place.height > 3.5f)
                {
                    Vector3 hang = centre + Vector3.up * (place.height - 1.37f);
                    Put("asma_lamba", hang, 0f, 1f, PropDef.NoCollide | PropDef.NoShadow, zone);
                    Lamp(LampKind.Bulb, hang + Vector3.up * 0.1f, 0f, new Vector2(0.2f, 0.2f), 3f, 13f, zone);
                }
                else
                {
                    Tube(centre + Vector3.up * place.height, place.rect.width >= place.rect.height, zone, 1.9f, 9f);
                }
            }
        }

        static readonly Color[] Old =
        {
            new Color(0.62f, 0.55f, 0.48f), new Color(0.36f, 0.42f, 0.40f), new Color(0.60f, 0.60f, 0.58f), new Color(0.42f, 0.30f, 0.24f), new Color(0.50f, 0.34f, 0.22f),
        };

        /// <summary>Bundles of old pipes along the straight stretches, on both walls and below the ceiling.</summary>
        void Plumbing()
        {
            for (int axis = 0; axis < 2; axis++)
            {
                var done = new HashSet<Vector2Int>();
                foreach (Vector2Int first in tunnels)
                {
                    if (done.Contains(first))
                    {
                        continue;
                    }
                    var run = new List<Vector2Int>();
                    Vector2Int at = first;
                    while (Passage(at, axis + 2))
                    {
                        at = new Vector2Int(at.x + DX[axis + 2], at.y + DZ[axis + 2]);
                    }
                    run.Add(at);
                    while (Passage(at, axis))
                    {
                        at = new Vector2Int(at.x + DX[axis], at.y + DZ[axis]);
                        run.Add(at);
                    }
                    foreach (Vector2Int cell in run)
                    {
                        done.Add(cell);
                    }
                    if (run.Count < 2)
                    {
                        continue;
                    }
                    Bundle(run, axis, -1, R.Range(2, 5), R.Range(1.95f, 2.2f));
                    if (R.Chance(0.62f))
                    {
                        Bundle(run, axis, 1, R.Range(1, 4), R.Range(1.35f, 1.7f));
                    }
                    if (run.Count >= 3 && R.Chance(0.45f))
                    {
                        Along(run, axis, -1, Low - 0.2f, 0.17f, 0.62f, R.Chance(0.5f) ? Surf.MetalOld : Surf.Rust, Old[2], true);
                    }
                }
            }
        }

        void Bundle(List<Vector2Int> run, int axis, int side, int count, float height)
        {
            for (int i = 0; i < count; i++)
            {
                float radius = R.Pick(new[] { 0.035f, 0.05f, 0.065f, 0.09f, 0.12f });
                height -= radius;
                if (height < 0.2f)
                {
                    return;
                }
                Along(run, axis, side, height, radius, 0f, R.Chance(0.6f) ? Surf.Rust : Surf.MetalPainted, R.Pick(Old), false);
                height -= radius + R.Range(0.03f, 0.16f);
            }
        }

        /// <summary>One pipe along a wall. It comes out of the wall and disappears into it again wherever the wall is interrupted.</summary>
        void Along(List<Vector2Int> run, int axis, int side, float height, float radius, float inset, Surf surf, Color tint, bool overhead)
        {
            float lateral = side * (L.cs * 0.5f - L.wall * 0.5f - radius - 0.035f - inset);
            Vector3 offset = axis == 0 ? new Vector3(0f, height, lateral) : new Vector3(lateral, height, 0f);
            Vector3 into = (axis == 0 ? new Vector3(0f, 0f, side) : new Vector3(side, 0f, 0f)) * (inset + radius + 0.12f);
            Vector3 forward = LevelBlueprint.DirVector(axis);
            int wall = axis == 0 ? (side > 0 ? 1 : 3) : (side > 0 ? 0 : 2);
            float reach = L.cs * 0.5f - 0.12f - radius;
            Vector3? from = null;
            Vector3 to = Vector3.zero;
            for (int i = 0; i <= run.Count; i++)
            {
                bool solid = i < run.Count && SolidWall(run[i].x, run[i].y, wall) && (overhead || Free(run[i].x, run[i].y, wall));
                if (solid)
                {
                    Vector3 c = L.Center(run[i].x, run[i].y) + offset;
                    if (from == null)
                    {
                        from = c - forward * reach;
                    }
                    to = c + forward * reach;
                    continue;
                }
                if (from != null)
                {
                    Vector3 a = from.Value;
                    var points = new List<Vector3> { a + into, a };
                    float length = (to - a).magnitude;
                    int parts = Mathf.CeilToInt(length / 10f);
                    for (int k = 1; k < parts; k++)
                    {
                        points.Add(Vector3.Lerp(a, to, k / (float)parts));
                    }
                    points.Add(to);
                    points.Add(to + into);
                    Pipe(radius, surf, tint, false, points.ToArray());
                    from = null;
                }
            }
        }

        bool Passage(Vector2Int cell, int dir)
        {
            int nx = cell.x + DX[dir];
            int nz = cell.y + DZ[dir];
            return L.Open(nx, nz) && placeOf[nx + nz * L.W] < 0 && L.Kind(cell.x, cell.y, dir) == EdgeKind.Open && !L.C(nx, nz).Has(CellFlags.NoSpawn);
        }
    }
}
