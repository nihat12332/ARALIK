using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    public enum Biome : byte
    {
        Office, Underground, Pipes, Pools, Hotel, Market, Metro, Suburb, Threshold
    }

    /// <summary>Surface order matches SurfaceTable.</summary>
    public enum Surf : byte
    {
        None,
        OfficeWall, OfficeCarpet, OfficeCeiling,
        ConcreteWall, ConcretePanel, GarageFloor, ConcreteDirty, ConcreteDark,
        Plaster, PlasterBroken, Asphalt, Rust, MetalPainted, MetalOld, DiamondPlate, Brick,
        Tile, TileDirty, TileLarge,
        HotelWall, DarkWood, HotelCarpet, Parquet, ParquetLight,
        MarketFloor, MetroTile, Mosaic, Ballast, Sidewalk, Grass, Siding, Roof, InnerWall,
        Leather, Burlap, Velvet
    }

    public enum StepSound : byte { Carpet, Concrete, Wood, Metal, Tile, Gravel, Grass, Water }

    public struct SurfaceInfo
    {
        public string key;
        public StepSound step;
        public float albedo;

        public SurfaceInfo(string key, StepSound step, float albedo)
        {
            this.key = key;
            this.step = step;
            this.albedo = albedo;
        }
    }

    public static class SurfaceTable
    {
        public static readonly SurfaceInfo[] Info =
        {
            new SurfaceInfo("", StepSound.Concrete, 0.4f),
            new SurfaceInfo("ofis_duvar", StepSound.Carpet, 0.62f),
            new SurfaceInfo("ofis_hali", StepSound.Carpet, 0.34f),
            new SurfaceInfo("ofis_tavan", StepSound.Carpet, 0.72f),
            new SurfaceInfo("beton_duvar", StepSound.Concrete, 0.42f),
            new SurfaceInfo("beton_panel", StepSound.Concrete, 0.45f),
            new SurfaceInfo("garaj_zemin", StepSound.Concrete, 0.34f),
            new SurfaceInfo("beton_kirli", StepSound.Concrete, 0.34f),
            new SurfaceInfo("beton_koyu", StepSound.Concrete, 0.22f),
            new SurfaceInfo("siva", StepSound.Concrete, 0.6f),
            new SurfaceInfo("siva_dokuk", StepSound.Concrete, 0.5f),
            new SurfaceInfo("asfalt", StepSound.Concrete, 0.16f),
            new SurfaceInfo("pas", StepSound.Metal, 0.22f),
            new SurfaceInfo("metal_boyali", StepSound.Metal, 0.4f),
            new SurfaceInfo("metal_eski", StepSound.Metal, 0.3f),
            new SurfaceInfo("baklava_sac", StepSound.Metal, 0.3f),
            new SurfaceInfo("tugla", StepSound.Concrete, 0.3f),
            new SurfaceInfo("fayans", StepSound.Tile, 0.74f),
            new SurfaceInfo("fayans_kirli", StepSound.Tile, 0.55f),
            new SurfaceInfo("fayans_buyuk", StepSound.Tile, 0.62f),
            new SurfaceInfo("otel_duvar", StepSound.Carpet, 0.3f),
            new SurfaceInfo("koyu_ahsap", StepSound.Wood, 0.14f),
            new SurfaceInfo("otel_hali", StepSound.Carpet, 0.16f),
            new SurfaceInfo("parke", StepSound.Wood, 0.24f),
            new SurfaceInfo("parke_acik", StepSound.Wood, 0.42f),
            new SurfaceInfo("market_zemin", StepSound.Tile, 0.6f),
            new SurfaceInfo("metro_fayans", StepSound.Tile, 0.6f),
            new SurfaceInfo("mozaik", StepSound.Tile, 0.45f),
            new SurfaceInfo("balast", StepSound.Gravel, 0.22f),
            new SurfaceInfo("kaldirim", StepSound.Concrete, 0.36f),
            new SurfaceInfo("cim", StepSound.Grass, 0.12f),
            new SurfaceInfo("cephe", StepSound.Wood, 0.6f),
            new SurfaceInfo("cati", StepSound.Wood, 0.14f),
            new SurfaceInfo("ic_duvar", StepSound.Wood, 0.62f),
            new SurfaceInfo("deri", StepSound.Carpet, 0.15f),
            new SurfaceInfo("cuval", StepSound.Carpet, 0.25f),
            new SurfaceInfo("kadife", StepSound.Carpet, 0.12f),
        };

        public static SurfaceInfo Of(Surf surf) => Info[(int)surf];
    }

    [Flags]
    public enum CellFlags : ushort
    {
        None = 0,
        Outdoor = 1,        // no ceiling mesh, open sky
        Water = 2,          // carries the global water surface
        Dark = 4,           // no light placed here on purpose
        Hazard = 8,         // electrified, gas, cold... meaning depends on the biome
        Path = 16,          // kept free of props
        Secret = 32,
        Track = 64,         // rails
        Platform = 128,
        Corridor = 256,
        NoSpawn = 512,
        Cold = 1024,
    }

    public struct Cell
    {
        public bool open;
        public ushort room;
        public float floor;
        public float ceil;
        public byte ramp;      // 0 none, otherwise 1 + direction that goes up
        public float rise;
        public float pit;          // the drawn floor lies this much lower: people walk on something else, for example a wagon
        public Surf floorSurf;
        public Surf wallSurf;
        public Surf ceilSurf;
        public CellFlags flags;

        public bool Has(CellFlags flag) => (flags & flag) != 0;
    }

    public enum EdgeKind : byte
    {
        Open,       // nothing in between
        Wall,
        Door,       // wall with a door sized opening; the leaf is an entity
        Arch,       // wall with a wide opening
        Half,       // low wall
        Window,     // wall with glazing
        Gate,       // wide opening closed by a shutter entity
        Shift,      // wall slab that can appear or disappear (dynamic object)
        Fence,      // outdoor fence, sight passes
        Duct,       // crouch sized opening
    }

    public struct Edge
    {
        public EdgeKind kind;
        public byte style;

        public Edge(EdgeKind kind, byte style = 0)
        {
            this.kind = kind;
            this.style = style;
        }

        public bool HasSlab => kind != EdgeKind.Open && kind != EdgeKind.Fence && kind != EdgeKind.Shift;
        public bool BlocksWalk => kind == EdgeKind.Wall || kind == EdgeKind.Half || kind == EdgeKind.Window
            || kind == EdgeKind.Fence;
        public bool BlocksSight => kind == EdgeKind.Wall;
    }

    public struct Opening
    {
        public float u0, u1, y0, y1;   // u along the edge in metres, y relative to the higher floor
    }

    public sealed class Room
    {
        public int id;
        public string type = "";
        public RectInt rect;
        public List<Vector2Int> cells = new List<Vector2Int>();
        public int depth;
        public bool used;
        public Vector2Int Middle => cells.Count > 0
            ? cells[cells.Count / 2]
            : new Vector2Int(rect.x + rect.width / 2, rect.y + rect.height / 2);
    }

    public enum LampKind : byte { Panel, Tube, Bulb, Spot, Moon }

    public sealed class LampDef
    {
        public LampKind kind;
        public Vector3 pos;
        public float yaw;
        public Vector2 size;       // panel: width/length, tube: length in y
        public float power = 1f;
        public float range = 10f;
        public byte zone;
        public bool fixture = true; // draw recessed panel geometry
    }

    public enum Flicker : byte { Steady, Nervous, Broken, Pulse, Dying, Candle, Strobe }

    public sealed class ZoneDef
    {
        public Color color = Color.white;
        public float level = 1f;
        public Flicker flicker = Flicker.Steady;
        public byte circuit;        // 0 = always powered
        public float phase;
        public Vector3 center;
    }

    public struct PropDef
    {
        public ushort key;
        public Vector3 pos;
        public float yaw;
        public float scale;
        public byte flags;          // 1 no collider, 2 no bake shadow, 4 may drift when unseen
        public byte zone;           // lamp zone that drives emission, 0 = constant

        public const byte NoCollide = 1;
        public const byte NoShadow = 2;
        public const byte Drift = 4;
        public const byte Tall = 8;     // seen from every cell around it: roofs, trees behind a hedge
    }

    public struct ColumnDef
    {
        public Vector3 pos;         // floor centre
        public Vector3 size;
        public Surf surf;
        public Surf baseSurf;
        public bool round;
    }

    /// <summary>Invisible obstacle for the walk grid only. The bodies of the real thing are made by its view.</summary>
    public struct BlockDef
    {
        public Vector3 pos;
        public Vector3 half;
    }

    public sealed class PipeDef
    {
        public List<Vector3> points = new List<Vector3>();
        public float radius = 0.08f;
        public Surf surf = Surf.MetalPainted;
        public Color tint = Color.white;
        public bool collide;
    }

    /// <summary>Flat printed quad on a wall, floor or ceiling: signs, stains, posters, arrows.</summary>
    public struct SignDef
    {
        public string image;        // Resources/Signs/<image>
        public string text;         // optional text (already localised key)
        public Vector3 pos;
        public Vector3 normal;
        public Vector2 size;
        public float roll;
        public Color tint;
        public byte flags;          // 1 emissive, 2 multiply (stain)
        public byte zone;
    }

    public enum EntityKind : byte
    {
        Door, Gate, Pickup, Document, Tape, Hide, Container, Switch, Keypad, FuseBox, Valve,
        Generator, Breakers, Pump, Clock, Exit, FakeExit, Console, Bell, Anchor, Shift, Boards,
        Train, Ledger, Register, Phone, Passage, Portrait, Station, Radio, Machine, Symbol, Speaker
    }

    public sealed class EntityDef
    {
        public ushort id;
        public EntityKind kind;
        public string prop = "";
        public Vector3 pos;
        public float yaw;
        public float scale = 1f;
        public int x, z, dir;       // edge attachment for doors, gates, shifting walls
        public int a, b, c;
        public Item item;
        public string text = "";
        public int init;
        public float reach = 2.3f;
    }

    public enum Item : byte
    {
        None,
        Flashlight, Battery, MedKit, Bandage, Pills, Thermos, Spray, GlowStick, AlarmClock,
        Crowbar, Cutters, Wrench, Fuse, FuelCan, Key, Keycard, Radio, Mask, Product, Token, LifeVest, Lighter
    }

    /// <summary>One interaction of the intended solution. Used by the validator, the hint system and the test bot.</summary>
    public sealed class PlanStep
    {
        public int entity = -1;
        public int arg;
        public Item need;
        public Item gives;
        public string note = "";
        public float wait;          // seconds the bot waits afterwards
        public bool optional;
    }

    public struct SpawnDef
    {
        public string creature;
        public Vector3 pos;
        public float yaw;
        public int a;
    }

    public sealed class LevelBlueprint
    {
        public Biome biome;
        public ulong seed;
        public int difficulty;
        public int players = 1;
        public bool endless;
        public int W, H;
        public float cs = 3f;
        public float wall = 0.2f;
        public Cell[] cells;
        public Edge[] vEdges;
        public Edge[] hEdges;
        public List<Room> rooms = new List<Room>();
        public List<LampDef> lamps = new List<LampDef>();
        public List<ZoneDef> zones = new List<ZoneDef>();
        public List<PropDef> props = new List<PropDef>();
        public List<ColumnDef> columns = new List<ColumnDef>();
        public List<PipeDef> pipes = new List<PipeDef>();
        public List<SignDef> signs = new List<SignDef>();
        public List<EntityDef> entities = new List<EntityDef>();
        public List<PlanStep> plan = new List<PlanStep>();
        public List<SpawnDef> spawns = new List<SpawnDef>();
        public Vector3 start;
        public float startYaw;
        public float[] waterLevels;
        public int waterInit;
        public Dictionary<string, int> vars = new Dictionary<string, int>();
        public List<BlockDef> blocks = new List<BlockDef>();
        public LevelStyle style = new LevelStyle();

        public static readonly int[] DX = { 1, 0, -1, 0 };
        public static readonly int[] DZ = { 0, 1, 0, -1 };

        public LevelBlueprint(int width, int height, float cellSize)
        {
            W = width;
            H = height;
            cs = cellSize;
            cells = new Cell[W * H];
            vEdges = new Edge[(W + 1) * H];
            hEdges = new Edge[W * (H + 1)];
            zones.Add(new ZoneDef { level = 0f });   // zone 0 is "no light"
        }

        public bool In(int x, int z) => x >= 0 && z >= 0 && x < W && z < H;
        public ref Cell C(int x, int z) => ref cells[x + z * W];
        public bool Open(int x, int z) => In(x, z) && cells[x + z * W].open;

        public ref Edge E(int x, int z, int dir)
        {
            switch (dir)
            {
                case 0: return ref vEdges[x + 1 + z * (W + 1)];
                case 1: return ref hEdges[x + (z + 1) * W];
                case 2: return ref vEdges[x + z * (W + 1)];
                default: return ref hEdges[x + z * W];
            }
        }

        /// <summary>Kind with solid neighbours resolved to walls.</summary>
        public EdgeKind Kind(int x, int z, int dir)
        {
            int nx = x + DX[dir];
            int nz = z + DZ[dir];
            if (!Open(nx, nz) || !Open(x, z))
            {
                return Open(nx, nz) || Open(x, z) ? EdgeKind.Wall : EdgeKind.Open;
            }
            return E(x, z, dir).kind;
        }

        public bool Slab(int x, int z, int dir)
        {
            EdgeKind kind = Kind(x, z, dir);
            return kind != EdgeKind.Open && kind != EdgeKind.Fence && kind != EdgeKind.Shift;
        }

        public Vector3 Center(int x, int z) => new Vector3((x + 0.5f) * cs, C(x, z).floor, (z + 0.5f) * cs);

        public Vector2Int CellOf(Vector3 position) => new Vector2Int(
            Mathf.Clamp(Mathf.FloorToInt(position.x / cs), 0, W - 1),
            Mathf.Clamp(Mathf.FloorToInt(position.z / cs), 0, H - 1));

        public int IndexOf(Vector3 position)
        {
            Vector2Int cell = CellOf(position);
            return cell.x + cell.y * W;
        }

        public float FloorAt(Vector3 position)
        {
            Vector2Int cell = CellOf(position);
            return FloorAt(cell.x, cell.y, position.x, position.z);
        }

        public float FloorAt(int x, int z, float px, float pz)
        {
            ref Cell cell = ref C(x, z);
            if (cell.ramp == 0)
            {
                return cell.floor;
            }
            float fx = Mathf.Clamp01(px / cs - x);
            float fz = Mathf.Clamp01(pz / cs - z);
            float k = cell.ramp == 1 ? fx : cell.ramp == 2 ? fz : cell.ramp == 3 ? 1f - fx : 1f - fz;
            return cell.floor + cell.rise * k;
        }

        /// <summary>Floor height of a cell at the middle of one of its sides.</summary>
        public float SideFloor(int x, int z, int dir) => FloorAt(x, z,
            (x + 0.5f + DX[dir] * 0.499f) * cs, (z + 0.5f + DZ[dir] * 0.499f) * cs);

        public Opening OpeningOf(EdgeKind kind, int style, float height)
        {
            float mid = cs * 0.5f;
            switch (kind)
            {
                case EdgeKind.Door:
                    return new Opening { u0 = mid - 0.5f, u1 = mid + 0.5f, y0 = 0f, y1 = 2.1f };
                case EdgeKind.Arch:
                {
                    float half = style == 1 ? 0.7f : mid - 0.35f;
                    return new Opening { u0 = mid - half, u1 = mid + half, y0 = 0f, y1 = Mathf.Min(height - 0.25f, 2.45f) };
                }
                case EdgeKind.Gate:
                    return new Opening { u0 = 0.3f, u1 = cs - 0.3f, y0 = 0f, y1 = Mathf.Min(height - 0.2f, 2.7f) };
                case EdgeKind.Window:
                {
                    float half = Mathf.Min(mid - 0.35f, 0.95f);
                    return new Opening { u0 = mid - half, u1 = mid + half, y0 = 0.85f, y1 = Mathf.Min(height - 0.3f, 2.15f) };
                }
                case EdgeKind.Half:
                    return new Opening { u0 = -1f, u1 = cs + 1f, y0 = 1.1f, y1 = 1000f };
                case EdgeKind.Duct:
                    return new Opening { u0 = mid - 0.55f, u1 = mid + 0.55f, y0 = 0f, y1 = 1.15f };
                default:
                    return new Opening { u0 = 0f, u1 = cs, y0 = 0f, y1 = 1000f };
            }
        }

        /// <summary>The level as it is drawn and lit: pits show their real bottom.</summary>
        public LevelBlueprint Drawn()
        {
            bool any = false;
            foreach (Cell cell in cells)
            {
                any |= cell.pit > 0f;
            }
            if (!any)
            {
                return this;
            }
            var copy = (LevelBlueprint)MemberwiseClone();
            copy.cells = (Cell[])cells.Clone();
            for (int i = 0; i < copy.cells.Length; i++)
            {
                if (copy.cells[i].pit > 0f)
                {
                    copy.cells[i].floor -= copy.cells[i].pit;
                    copy.cells[i].floorSurf = Surf.Ballast;
                }
            }
            return copy;
        }

        /// <summary>Turns everything into its mirror image along x. Numbers in vars that mean places have to be written afterwards.</summary>
        public void MirrorX()
        {
            float width = W * cs;
            var newCells = new Cell[cells.Length];
            var newV = new Edge[vEdges.Length];
            var newH = new Edge[hEdges.Length];
            for (int z = 0; z < H; z++)
            {
                for (int x = 0; x < W; x++)
                {
                    Cell cell = cells[W - 1 - x + z * W];
                    cell.ramp = cell.ramp == 1 ? (byte)3 : cell.ramp == 3 ? (byte)1 : cell.ramp;
                    newCells[x + z * W] = cell;
                }
                for (int x = 0; x <= W; x++)
                {
                    newV[x + z * (W + 1)] = vEdges[W - x + z * (W + 1)];
                }
            }
            for (int z = 0; z <= H; z++)
            {
                for (int x = 0; x < W; x++)
                {
                    newH[x + z * W] = hEdges[W - 1 - x + z * W];
                }
            }
            cells = newCells;
            vEdges = newV;
            hEdges = newH;
            Vector3 Flip(Vector3 p) => new Vector3(width - p.x, p.y, p.z);
            foreach (Room room in rooms)
            {
                room.rect.x = W - room.rect.xMax;
                for (int i = 0; i < room.cells.Count; i++)
                {
                    room.cells[i] = new Vector2Int(W - 1 - room.cells[i].x, room.cells[i].y);
                }
            }
            foreach (LampDef lamp in lamps)
            {
                lamp.pos = Flip(lamp.pos);
                lamp.yaw = -lamp.yaw;
            }
            foreach (ZoneDef zone in zones)
            {
                zone.center = Flip(zone.center);
            }
            for (int i = 0; i < props.Count; i++)
            {
                PropDef prop = props[i];
                prop.pos = Flip(prop.pos);
                prop.yaw = -prop.yaw;
                props[i] = prop;
            }
            for (int i = 0; i < columns.Count; i++)
            {
                ColumnDef column = columns[i];
                column.pos = Flip(column.pos);
                columns[i] = column;
            }
            for (int i = 0; i < blocks.Count; i++)
            {
                BlockDef block = blocks[i];
                block.pos = Flip(block.pos);
                blocks[i] = block;
            }
            foreach (PipeDef pipe in pipes)
            {
                for (int i = 0; i < pipe.points.Count; i++)
                {
                    pipe.points[i] = Flip(pipe.points[i]);
                }
            }
            for (int i = 0; i < signs.Count; i++)
            {
                SignDef sign = signs[i];
                sign.pos = Flip(sign.pos);
                sign.normal.x = -sign.normal.x;
                bool arrow = sign.image == "stain:8" && Mathf.Abs(sign.normal.y) < 0.5f;
                sign.roll = arrow ? 180f - sign.roll : -sign.roll;
                sign.image = sign.image == "levha_cikis_ok" ? "levha_cikis_sol" : sign.image == "levha_cikis_sol" ? "levha_cikis_ok" : sign.image;
                signs[i] = sign;
            }
            foreach (EntityDef entity in entities)
            {
                entity.pos = Flip(entity.pos);
                entity.yaw = -entity.yaw;
                entity.x = W - 1 - entity.x;
                entity.dir = (entity.dir & 1) == 0 ? Opposite(entity.dir) : entity.dir;
            }
            for (int i = 0; i < spawns.Count; i++)
            {
                SpawnDef spawn = spawns[i];
                spawn.pos = Flip(spawn.pos);
                spawn.yaw = -spawn.yaw;
                spawns[i] = spawn;
            }
            start = Flip(start);
            startYaw = -startYaw;
        }

        public EntityDef Entity(int id) => id >= 0 && id < entities.Count ? entities[id] : null;

        public byte AddZone(ZoneDef zone)
        {
            if (zones.Count >= 250)
            {
                return (byte)(1 + zones.Count % 200);
            }
            zones.Add(zone);
            return (byte)(zones.Count - 1);
        }

        public static float YawOf(int dir) => dir == 0 ? 90f : dir == 1 ? 0f : dir == 2 ? 270f : 180f;
        public static Vector3 DirVector(int dir) => new Vector3(DX[dir], 0f, DZ[dir]);
        public static int Opposite(int dir) => (dir + 2) & 3;
    }

    /// <summary>Biome wide architectural detailing and atmosphere.</summary>
    public sealed class LevelStyle
    {
        public Surf baseboard = Surf.None;
        public float baseboardHeight = 0.1f;
        public float baseboardDepth = 0.018f;
        public Surf casing = Surf.DarkWood;
        public float casingWidth = 0.09f;
        public Surf wainscot = Surf.None;
        public float wainscotHeight = 0.95f;
        public Surf rail = Surf.None;
        public Surf crown = Surf.None;
        public Color fogColor = new Color(0.5f, 0.45f, 0.3f);
        public float fogDensity = 0.02f;
        public Color ambient = new Color(0.02f, 0.02f, 0.02f);
        public float exposure = 1f;
        public Color shadowsTint = Color.white;
        public Color highlightsTint = Color.white;
        public float saturation;
        public float contrast = 8f;
        public float viewDistance = 60f;
        public float wetness;
        public float stain = 0.5f;
        public float caustics;
        public float reverbRoom = 0.4f;
        public float bounce = 1f;
        public Color bounceTint = Color.white;
    }
}
