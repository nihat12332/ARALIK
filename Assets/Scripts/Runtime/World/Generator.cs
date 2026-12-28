using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Shared tools of the level generators. Runs off the main thread and only depends on the seed.</summary>
    public abstract class Generator
    {
        protected LevelBlueprint L;
        protected Rng R;
        bool[] spots;           // five per cell: four wall sides and the middle

        protected static readonly int[] DX = LevelBlueprint.DX;
        protected static readonly int[] DZ = LevelBlueprint.DZ;

        // stain atlas
        protected const int Ring = 0, Coffee = 1, Drip = 2, Mould = 3, Crack = 4, Dark = 5, Hands = 6, Steps = 7, Arrow = 8,
            Tally = 9, Symbol = 10, RustDrip = 11, Oil = 12, Burn = 13, Claw = 14, Debris = 15;

        /// <summary>Filled with the reasons of all refused attempts. For the editor tools only.</summary>
        public static List<string> Journal;
        public static bool Lenient;

        public static LevelBlueprint Create(Biome biome, ulong seed, int difficulty, int players, bool endless)
        {
            string problem = "";
            for (int attempt = 0; attempt < 60; attempt++)
            {
                Generator generator = Make(biome);
                var random = new Rng(seed + (ulong)attempt * 7919UL);
                LevelBlueprint level;
                try
                {
                    level = generator.Run(random, difficulty, players, endless);
                    if (endless)
                    {
                        generator.FloorAnchors();
                    }
                }
                catch (GenerationException e)
                {
                    problem = e.Message;
                    Journal?.Add(problem);
                    continue;
                }
                level.biome = biome;
                level.seed = seed;
                level.difficulty = difficulty;
                level.players = players;
                level.endless = endless;
                level.vars["attempts"] = attempt + 1;
                problem = LevelValidator.Check(level) ?? LevelValidator.Passable(level);
                if (problem == null || Lenient)
                {
                    return level;
                }
                Journal?.Add(problem);
            }
            throw new InvalidOperationException($"{biome} seed {seed}: {problem}");
        }

        static Generator Make(Biome biome)
        {
            switch (biome)
            {
                case Biome.Underground: return new GenUnderground();
                case Biome.Pipes: return new GenPipes();
                case Biome.Pools: return new GenPools();
                case Biome.Hotel: return new GenHotel();
                case Biome.Market: return new GenMarket();
                case Biome.Metro: return new GenMetro();
                case Biome.Suburb: return new GenSuburb();
                case Biome.Threshold: return new GenThreshold();
                default: return new GenOffice();
            }
        }

        protected sealed class GenerationException : Exception
        {
            public GenerationException(string message) : base(message) { }
        }

        protected int difficulty, players;
        protected bool endless;

        LevelBlueprint Run(Rng random, int difficulty, int players, bool endless)
        {
            R = random;
            this.difficulty = difficulty;
            this.players = Mathf.Max(1, players);
            this.endless = endless;
            Build();
            return L;
        }

        protected abstract void Build();

        protected void Begin(int width, int height, float cellSize)
        {
            L = new LevelBlueprint(width, height, cellSize);
            spots = new bool[width * height * 5];
        }

        /// <summary>Mirrors the finished level and the notes about occupied places.</summary>
        protected void Mirror()
        {
            L.MirrorX();
            var turned = new bool[spots.Length];
            for (int z = 0; z < L.H; z++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    for (int slot = 0; slot < 5; slot++)
                    {
                        int other = slot == 0 ? 2 : slot == 2 ? 0 : slot;
                        turned[(L.W - 1 - x + z * L.W) * 5 + other] = spots[(x + z * L.W) * 5 + slot];
                    }
                }
            }
            spots = turned;
        }

        /// <summary>Endless mode: three small anchors in the part of the floor that is open from the beginning. Tuning them opens every way out.</summary>
        void FloorAnchors()
        {
            var closed = new HashSet<Vector3Int>();
            foreach (EntityDef entity in L.entities)
            {
                if ((entity.kind == EntityKind.Door && entity.init == 2) || (entity.kind == EntityKind.Gate && entity.init != 1))
                {
                    closed.Add(new Vector3Int(entity.x, entity.z, entity.dir));
                    closed.Add(new Vector3Int(entity.x + DX[entity.dir], entity.z + DZ[entity.dir], LevelBlueprint.Opposite(entity.dir)));
                }
            }
            Vector2Int start = L.CellOf(L.start);
            int[] distance = Distances(start, false, (x, z, dir) => !closed.Contains(new Vector3Int(x, z, dir)));
            List<Vector2Int> cells = OpenCells((x, z) =>
            {
                Cell c = L.C(x, z);
                return distance[x + z * L.W] >= 5 && c.ramp == 0 && c.pit <= 0f && !c.Has(CellFlags.NoSpawn) && !c.Has(CellFlags.Hazard) && !c.Has(CellFlags.Track)
                    && !(c.Has(CellFlags.Water) && c.floor < -0.3f) && !c.Has(CellFlags.Path) && !c.Has(CellFlags.Secret);
            });
            var chosen = new List<Vector2Int> { start };
            var single = new List<Vector2Int> { start };
            for (int i = 0; i < 3; i++)
            {
                float best = 0f;
                Vector3Int place = default;         // z = -1 means the middle of the cell
                for (int tries = 0; tries < 60 && cells.Count > 0; tries++)
                {
                    single[0] = R.Pick(cells);
                    Vector3Int? wall = FindWall(single, null, 6);
                    if (wall == null && !Free(single[0].x, single[0].y, 4))
                    {
                        continue;
                    }
                    float score = 100f;
                    foreach (Vector2Int other in chosen)
                    {
                        score = Mathf.Min(score, Mathf.Abs(other.x - single[0].x) + Mathf.Abs(other.y - single[0].y));
                    }
                    score += R.Value * 4f;
                    if (score > best)
                    {
                        best = score;
                        place = wall ?? new Vector3Int(single[0].x, single[0].y, -1);
                    }
                }
                if (best <= 0f)
                {
                    throw new GenerationException("no place for a floor anchor");
                }
                chosen.Add(new Vector2Int(place.x, place.y));
                bool wallSide = place.z >= 0;
                Vector3 foot = wallSide ? OnWall(place.x, place.y, place.z, 0f, 0f, 0.4f) : L.Center(place.x, place.y) + Jitter(L.cs * 0.2f);
                EntityDef anchor = Add(EntityKind.Anchor, "capa", foot, wallSide ? FacingRoom(place.z) : R.Range(0f, 360f), 0.85f);
                anchor.x = place.x;
                anchor.z = place.y;
                anchor.dir = Mathf.Max(0, place.z);
                anchor.text = "floor";
                Use(place.x, place.y, wallSide ? place.z : 4);
                byte light = Zone(new Color(0.55f, 0.75f, 1f), 0.6f, Flicker.Pulse, 0, anchor.pos);
                Lamp(LampKind.Bulb, anchor.pos + Vector3.up * 1.0f, 0f, new Vector2(0.2f, 0.2f), 0.45f, 6f, light);
                Step(anchor.id, "plan.floor", Item.None, Item.None, 0, 0f, true);
            }
        }

        // ------------------------------------------------------------------ cells and edges

        protected Room Carve(string type, RectInt rect, Surf floor, Surf wall, Surf ceil, float y0, float y1, CellFlags flags = 0)
        {
            var room = new Room { id = L.rooms.Count, type = type, rect = rect };
            for (int z = rect.yMin; z < rect.yMax; z++)
            {
                for (int x = rect.xMin; x < rect.xMax; x++)
                {
                    ref Cell c = ref L.C(x, z);
                    c.open = true;
                    c.room = (ushort)room.id;
                    c.floor = y0;
                    c.ceil = y1;
                    c.floorSurf = floor;
                    c.wallSurf = wall;
                    c.ceilSurf = ceil;
                    c.flags = flags;
                    room.cells.Add(new Vector2Int(x, z));
                }
            }
            L.rooms.Add(room);
            return room;
        }

        protected void Edge(int x, int z, int dir, EdgeKind kind, int style = 0)
        {
            L.E(x, z, dir) = new Edge(kind, (byte)style);
        }

        protected void Border(RectInt r, EdgeKind kind = EdgeKind.Wall)
        {
            for (int x = r.xMin; x < r.xMax; x++)
            {
                Edge(x, r.yMin, 3, kind);
                Edge(x, r.yMax - 1, 1, kind);
            }
            for (int z = r.yMin; z < r.yMax; z++)
            {
                Edge(r.xMin, z, 2, kind);
                Edge(r.xMax - 1, z, 0, kind);
            }
        }

        protected static bool Walkable(EdgeKind kind) => kind == EdgeKind.Open || kind == EdgeKind.Door || kind == EdgeKind.Arch
            || kind == EdgeKind.Gate || kind == EdgeKind.Duct || kind == EdgeKind.Shift;

        /// <summary>Steps to every cell. Shifting walls count as closed unless asked otherwise.</summary>
        protected int[] Distances(Vector2Int from, bool throughShift = false, Func<int, int, int, bool> allow = null)
        {
            var distance = new int[L.W * L.H];
            Array.Fill(distance, -1);
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(from);
            distance[from.x + from.y * L.W] = 0;
            while (queue.Count > 0)
            {
                Vector2Int at = queue.Dequeue();
                int next = distance[at.x + at.y * L.W] + 1;
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = at.x + DX[dir];
                    int nz = at.y + DZ[dir];
                    if (!L.Open(nx, nz) || distance[nx + nz * L.W] >= 0)
                    {
                        continue;
                    }
                    EdgeKind kind = L.Kind(at.x, at.y, dir);
                    if (!Walkable(kind) || (kind == EdgeKind.Shift && !throughShift))
                    {
                        continue;
                    }
                    if (allow != null && !allow(at.x, at.y, dir))
                    {
                        continue;
                    }
                    distance[nx + nz * L.W] = next;
                    queue.Enqueue(new Vector2Int(nx, nz));
                }
            }
            return distance;
        }

        /// <summary>Joins separated parts by opening walls between them.</summary>
        protected void ConnectAll(Vector2Int from, Func<int, int, int, bool> mayOpen = null, EdgeKind kind = EdgeKind.Open)
        {
            for (int guard = 0; guard < 400; guard++)
            {
                int[] distance = Distances(from);
                var candidates = new List<Vector3Int>();
                bool lost = false;
                for (int z = 0; z < L.H; z++)
                {
                    for (int x = 0; x < L.W; x++)
                    {
                        if (!L.Open(x, z) || distance[x + z * L.W] >= 0)
                        {
                            continue;
                        }
                        lost = true;
                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = x + DX[dir];
                            int nz = z + DZ[dir];
                            if (L.Open(nx, nz) && distance[nx + nz * L.W] >= 0 && (mayOpen == null || mayOpen(x, z, dir)))
                            {
                                candidates.Add(new Vector3Int(x, z, dir));
                            }
                        }
                    }
                }
                if (!lost)
                {
                    return;
                }
                if (candidates.Count == 0)
                {
                    throw new GenerationException("unreachable part");
                }
                Vector3Int pick = R.Pick(candidates);
                Edge(pick.x, pick.y, pick.z, kind);
            }
            throw new GenerationException("connect limit");
        }

        protected int Degree(int x, int z)
        {
            int count = 0;
            for (int dir = 0; dir < 4; dir++)
            {
                if (Walkable(L.Kind(x, z, dir)))
                {
                    count++;
                }
            }
            return count;
        }

        // ------------------------------------------------------------------ placement

        protected bool Free(int x, int z, int slot) => L.Open(x, z) && !spots[(x + z * L.W) * 5 + slot];

        protected void Use(int x, int z, int slot)
        {
            if (L.In(x, z))
            {
                spots[(x + z * L.W) * 5 + slot] = true;
            }
        }

        protected void UseAll(int x, int z)
        {
            for (int slot = 0; slot < 5; slot++)
            {
                Use(x, z, slot);
            }
        }

        protected bool SolidWall(int x, int z, int dir) => L.Open(x, z) && L.Kind(x, z, dir) == EdgeKind.Wall;

        /// <summary>Point on a wall: u runs along the wall in metres from its middle, off is the distance from the plaster.</summary>
        protected Vector3 OnWall(int x, int z, int dir, float u, float y, float off)
        {
            Vector3 d = LevelBlueprint.DirVector(dir);
            Vector3 along = (dir & 1) == 0 ? Vector3.forward : Vector3.right;
            Vector3 centre = L.Center(x, z);
            return centre + d * (L.cs * 0.5f - L.wall * 0.5f - off) + along * u + Vector3.up * y;
        }

        protected static float FacingRoom(int dir) => LevelBlueprint.YawOf(LevelBlueprint.Opposite(dir));

        /// <summary>Random free wall of a cell list. Null when nothing fits.</summary>
        protected Vector3Int? FindWall(IList<Vector2Int> cells, Func<int, int, int, bool> test = null, int tries = 60)
        {
            for (int i = 0; i < tries && cells.Count > 0; i++)
            {
                Vector2Int cell = R.Pick(cells);
                int dir = R.Range(0, 4);
                if (SolidWall(cell.x, cell.y, dir) && Free(cell.x, cell.y, dir) && !L.C(cell.x, cell.y).Has(CellFlags.Path)
                    && L.C(cell.x, cell.y).ramp == 0 && (test == null || test(cell.x, cell.y, dir)))
                {
                    return new Vector3Int(cell.x, cell.y, dir);
                }
            }
            foreach (Vector2Int cell in cells)
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    if (SolidWall(cell.x, cell.y, dir) && Free(cell.x, cell.y, dir) && !L.C(cell.x, cell.y).Has(CellFlags.Path)
                        && L.C(cell.x, cell.y).ramp == 0 && (test == null || test(cell.x, cell.y, dir)))
                    {
                        return new Vector3Int(cell.x, cell.y, dir);
                    }
                }
            }
            return null;
        }

        protected Vector3Int NeedWall(IList<Vector2Int> cells, string what, Func<int, int, int, bool> test = null)
        {
            Vector3Int? found = FindWall(cells, test);
            if (found == null)
            {
                throw new GenerationException("no wall for " + what);
            }
            return found.Value;
        }

        protected void Put(string key, Vector3 pos, float yaw, float scale = 1f, int flags = 0, int zone = 0)
        {
            PropInfo info = PropTable.Get(key);
            if (info.index == 0)
            {
                return;
            }
            L.props.Add(new PropDef
            {
                key = info.index, pos = pos, yaw = yaw, scale = scale,
                flags = (byte)(flags | (info.collide ? 0 : PropDef.NoCollide)), zone = (byte)zone,
            });
        }

        /// <summary>Stands a prop with its back against a wall and returns its base position.</summary>
        protected Vector3 PutAtWall(string key, int x, int z, int dir, float u = 0f, float lift = 0f, float scale = 1f, float gap = 0.03f,
            int flags = 0, float turn = 0f, int zone = 0)
        {
            Vector3 pos = WallPose(key, x, z, dir, u, lift, scale, gap, out float yaw, turn);
            Put(key, pos, yaw, scale, flags, zone);
            Use(x, z, dir);
            return pos;
        }

        protected Vector3 WallPose(string key, int x, int z, int dir, float u, float lift, float scale, float gap, out float yaw,
            float turn = 0f)
        {
            PropInfo info = PropTable.Get(key);
            float depth = info.size.z;
            if (Mathf.Abs(Mathf.Abs(turn) - 90f) < 1f)
            {
                depth = info.size.x;
            }
            yaw = FacingRoom(dir) + turn;
            return OnWall(x, z, dir, u, lift, depth * 0.5f * scale + gap);
        }

        protected Vector3 Jitter(float amount)
        {
            Vector2 c = R.InsideCircle() * amount;
            return new Vector3(c.x, 0f, c.y);
        }

        protected EntityDef Add(EntityKind kind, string prop, Vector3 pos, float yaw, float scale = 1f)
        {
            var entity = new EntityDef
            {
                id = (ushort)L.entities.Count, kind = kind, prop = prop, pos = pos, yaw = yaw, scale = scale,
            };
            Vector2Int cell = L.CellOf(pos);
            entity.x = cell.x;
            entity.z = cell.y;
            L.entities.Add(entity);
            return entity;
        }

        protected EntityDef AddAtWall(EntityKind kind, string prop, Vector3Int wall, float u = 0f, float lift = 0f, float scale = 1f,
            float gap = 0.02f, float turn = 0f)
        {
            Vector3 pos = WallPose(prop, wall.x, wall.y, wall.z, u, lift, scale, gap, out float yaw, turn);
            EntityDef entity = Add(kind, prop, pos, yaw, scale);
            entity.x = wall.x;
            entity.z = wall.y;
            entity.dir = wall.z;
            Use(wall.x, wall.y, wall.z);
            return entity;
        }

        protected Vector3 EdgePoint(int x, int z, int dir)
        {
            Vector3 centre = L.Center(x, z);
            int nx = x + DX[dir];
            int nz = z + DZ[dir];
            float y = L.SideFloor(x, z, dir);
            if (L.Open(nx, nz))
            {
                y = Mathf.Max(y, L.SideFloor(nx, nz, LevelBlueprint.Opposite(dir)));
            }
            Vector3 p = centre + LevelBlueprint.DirVector(dir) * (L.cs * 0.5f);
            p.y = y;
            return p;
        }

        /// <summary>Lock kinds: 0 none, 1 key, 2 opened by the level logic.</summary>
        protected EntityDef Door(int x, int z, int dir, string prop, int lockKind = 0, bool open = false)
        {
            Edge(x, z, dir, EdgeKind.Door);
            EntityDef door = Add(EntityKind.Door, prop, EdgePoint(x, z, dir), LevelBlueprint.YawOf(dir));
            door.x = x;
            door.z = z;
            door.dir = dir;
            door.a = lockKind;
            door.init = lockKind > 0 ? 2 : open ? 1 : 0;
            Use(x, z, dir);
            Use(x + DX[dir], z + DZ[dir], LevelBlueprint.Opposite(dir));
            return door;
        }

        protected PlanStep Step(int entity, string note, Item need = Item.None, Item gives = Item.None, int arg = 0, float wait = 0f,
            bool optional = false)
        {
            var step = new PlanStep
            {
                entity = entity, note = note, need = need, gives = gives, arg = arg, wait = wait, optional = optional,
            };
            L.plan.Add(step);
            return step;
        }

        // ------------------------------------------------------------------ lamps

        protected byte Zone(Color color, float level, Flicker flicker, int circuit, Vector3 centre) => L.AddZone(new ZoneDef
        {
            color = color, level = level, flicker = flicker, circuit = (byte)circuit, phase = R.Value * 100f, center = centre,
        });

        protected void Panel(int x, int z, byte zone, float power = 1f, bool rotate = false, float range = 10f)
        {
            Vector3 centre = L.Center(x, z);
            float shift = R.Chance(0.5f) ? -0.3f : 0.3f;
            float middle = L.cs * 0.5f;
            // stay on the 0.6 m ceiling grid
            float gridX = Mathf.Round((x * L.cs + middle - 0.3f) / 0.6f) * 0.6f + 0.3f;
            float gridZ = Mathf.Round((z * L.cs + middle - 0.3f) / 0.6f) * 0.6f + 0.3f;
            var pos = new Vector3(gridX + (rotate ? shift : 0f), L.C(x, z).ceil - 0.004f, gridZ + (rotate ? 0f : shift));
            L.lamps.Add(new LampDef
            {
                kind = LampKind.Panel, pos = pos, yaw = rotate ? 90f : 0f, size = new Vector2(0.56f, 1.16f), power = power, range = range,
                zone = zone,
            });
            centre.y = 0f;
        }

        protected LampDef Lamp(LampKind kind, Vector3 pos, float yaw, Vector2 size, float power, float range, byte zone)
        {
            var lamp = new LampDef
            {
                kind = kind, pos = pos, yaw = yaw, size = size, power = power, range = range, zone = zone, fixture = false,
            };
            L.lamps.Add(lamp);
            return lamp;
        }

        // ------------------------------------------------------------------ marks and signs

        protected void Mark(int stain, Vector3 pos, Vector3 normal, Vector2 size, float roll, float strength = 1f, Color? absorb = null)
        {
            Color tint = absorb ?? new Color(0.72f, 0.72f, 0.72f);
            tint.a = strength;
            L.signs.Add(new SignDef { image = "stain:" + stain, pos = pos, normal = normal, size = size, roll = roll, tint = tint, flags = 2 });
        }

        protected void MarkWall(int stain, int x, int z, int dir, float u, float y, float size, float strength = 1f, Color? absorb = null,
            float roll = 0f)
        {
            Vector3 pos = OnWall(x, z, dir, u, y, 0f);
            Mark(stain, pos, -LevelBlueprint.DirVector(dir), new Vector2(size, size), roll, strength, absorb);
        }

        protected void MarkFloor(int stain, Vector3 pos, float size, float strength = 1f, float roll = -1f, Color? absorb = null)
        {
            pos.y = L.FloorAt(pos);
            Mark(stain, pos, Vector3.up, new Vector2(size, size), roll < 0f ? R.Range(0f, 360f) : roll, strength, absorb);
        }

        protected void MarkCeiling(int stain, int x, int z, Vector3 offset, float size, float strength = 1f)
        {
            Vector3 pos = L.Center(x, z) + offset;
            pos.y = L.C(x, z).ceil;
            Mark(stain, pos, Vector3.down, new Vector2(size, size), R.Range(0f, 360f), strength);
        }

        protected void Sign(string image, int x, int z, int dir, float u, float y, Vector2 size, int flags = 0, float roll = 0f,
            string words = "", int zone = 0)
        {
            L.signs.Add(new SignDef
            {
                image = image, text = words, pos = OnWall(x, z, dir, u, y, 0.004f), normal = -LevelBlueprint.DirVector(dir), size = size,
                roll = roll, tint = Color.white, flags = (byte)flags, zone = (byte)zone,
            });
        }

        // ------------------------------------------------------------------ common content

        protected EntityDef Pickup(Item item, Vector3 pos, float yaw = 0f, int amount = 1)
        {
            EntityDef entity = Add(EntityKind.Pickup, ItemTable.Of(item).prop, pos, yaw, ItemTable.Of(item).scale);
            entity.item = item;
            entity.a = amount;
            return entity;
        }

        protected EntityDef Document(string text, Vector3 pos, float yaw, int look = 0)
        {
            EntityDef entity = Add(EntityKind.Document, "", pos, yaw);
            entity.text = text;
            entity.a = look;
            return entity;
        }

        /// <summary>Shelves, drawers and cabinets that may hold supplies.</summary>
        protected EntityDef Container(string prop, Vector3Int wall, Item item, int amount = 1, float u = 0f)
        {
            EntityDef entity = AddAtWall(EntityKind.Container, prop, wall, u);
            entity.item = item;
            entity.a = amount;
            return entity;
        }

        static readonly Item[] supplies =
        {
            Item.Battery, Item.Battery, Item.Battery, Item.Bandage, Item.Bandage, Item.Pills, Item.Thermos, Item.GlowStick,
            Item.GlowStick, Item.Spray, Item.AlarmClock, Item.MedKit,
        };

        protected Item Supply()
        {
            Item item = R.Pick(supplies);
            if (difficulty >= 2 && item == Item.MedKit && R.Chance(0.5f))
            {
                item = Item.Bandage;
            }
            return item;
        }

        /// <summary>Fewer supplies on higher difficulty, more with every extra player.</summary>
        protected int SupplyCount(float perHundredCells)
        {
            int open = 0;
            foreach (Cell cell in L.cells)
            {
                if (cell.open)
                {
                    open++;
                }
            }
            float scale = 1.25f - difficulty * 0.18f + (players - 1) * 0.28f;
            return Mathf.Max(3, Mathf.RoundToInt(open / 100f * perHundredCells * scale));
        }

        protected List<Vector2Int> OpenCells(Func<int, int, bool> test = null)
        {
            var list = new List<Vector2Int>();
            for (int z = 0; z < L.H; z++)
            {
                for (int x = 0; x < L.W; x++)
                {
                    if (L.Open(x, z) && (test == null || test(x, z)))
                    {
                        list.Add(new Vector2Int(x, z));
                    }
                }
            }
            return list;
        }

        protected List<Vector2Int> DeadEnds(int[] distance, int atLeast)
        {
            return OpenCells((x, z) => distance[x + z * L.W] >= atLeast && Degree(x, z) == 1 && !L.C(x, z).Has(CellFlags.NoSpawn));
        }
    }
}
