using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Building blocks that several biomes use: closed off rooms, hidden rooms, papers, supplies, lamps and decay.</summary>
    public abstract class SharedGenerator : Generator
    {
        protected float ceilLimit = 3f;     // higher places are not turned into small rooms

        // ------------------------------------------------------------------ rooms

        /// <summary>Turns a cell into a closed room that opens through one edge only.</summary>
        protected Room Enclose(Vector2Int cell, int dir, string type, Surf floor, Surf wall, Surf ceil, float height, EdgeKind kind, int style)
        {
            ref Cell c = ref L.C(cell.x, cell.y);
            float y = c.floor;
            L.rooms[c.room].cells.Remove(cell);
            for (int d = 0; d < 4; d++)
            {
                if (d != dir)
                {
                    Edge(cell.x, cell.y, d, EdgeKind.Wall);
                }
            }
            Edge(cell.x, cell.y, dir, kind, style);
            Room room = Carve(type, new RectInt(cell.x, cell.y, 1, 1), floor, wall, ceil, y, y + height, CellFlags.NoSpawn);
            L.columns.RemoveAll(column => Mathf.Abs(column.pos.x - (cell.x + 0.5f) * L.cs) < L.cs * 0.6f
                && Mathf.Abs(column.pos.z - (cell.y + 0.5f) * L.cs) < L.cs * 0.6f);
            return room;
        }


        /// <summary>Cells that can be closed off without cutting the floor in two.</summary>
        protected List<Vector3Int> Niches(int[] distance, float near, float far)
        {
            int longest = 0;
            foreach (int value in distance)
            {
                longest = Mathf.Max(longest, value);
            }
            var result = new List<Vector3Int>();
            foreach (Vector2Int cell in OpenCells((x, z) => distance[x + z * L.W] >= longest * near
                && distance[x + z * L.W] <= longest * far && !L.C(x, z).Has(CellFlags.NoSpawn)))
            {
                if (L.C(cell.x, cell.y).ceil - L.C(cell.x, cell.y).floor > ceilLimit)
                {
                    continue;
                }
                int walls = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    if (L.Kind(cell.x, cell.y, dir) == EdgeKind.Wall)
                    {
                        walls++;
                    }
                }
                if (walls < 2)
                {
                    continue;
                }
                for (int dir = 0; dir < 4; dir++)
                {
                    if (Walkable(L.Kind(cell.x, cell.y, dir)) && L.Kind(cell.x, cell.y, dir) != EdgeKind.Door
                        && !L.C(cell.x + DX[dir], cell.y + DZ[dir]).Has(CellFlags.NoSpawn) && StillWhole(cell, dir))
                    {
                        result.Add(new Vector3Int(cell.x, cell.y, dir));
                    }
                }
            }
            return result;
        }


        protected bool StillWhole(Vector2Int cell, int keep)
        {
            var inside = new Vector2Int(cell.x + DX[keep], cell.y + DZ[keep]);
            int[] reach = Distances(inside, false, (x, z, dir) =>
                x + DX[dir] != cell.x || z + DZ[dir] != cell.y);
            for (int i = 0; i < reach.Length; i++)
            {
                if (L.cells[i].open && reach[i] < 0 && i != cell.x + cell.y * L.W && !L.cells[i].Has(CellFlags.Secret))
                {
                    return false;
                }
            }
            return true;
        }


        protected Vector3Int PickNiche(int[] distance, float near, float far, string what)
        {
            List<Vector3Int> options = Niches(distance, near, far);
            if (options.Count == 0)
            {
                options = Niches(distance, near * 0.5f, 1f);
            }
            if (options.Count == 0)
            {
                throw new GenerationException("no niche for " + what);
            }
            return R.Pick(options);
        }


        protected byte DeadZone()
        {
            if (deadZone == 0)
            {
                deadZone = Zone(Color.black, 0f, Flicker.Steady, 0, Vector3.zero);
            }
            return deadZone;
        }


        protected void Scatter(List<Vector2Int> cells, string key, int count, float lift = 0f, float scale = 1f, int flags = 0, float floorGap = -1f)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                float y = floorGap >= 0f ? L.C(wall.Value.x, wall.Value.y).ceil - 0.72f * scale - floorGap : lift;
                PutAtWall(key, wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.6f, 0.6f), y, scale, 0.015f, flags);
            }
        }


        protected Vector2Int FarCell(int[] distance, Vector2Int start, float share)
        {
            int longest = 1;
            foreach (int value in distance)
            {
                longest = Mathf.Max(longest, value);
            }
            List<Vector2Int> cells = OpenCells((x, z) => distance[x + z * L.W] >= longest * share && !L.C(x, z).Has(CellFlags.NoSpawn)
                && !L.C(x, z).Has(CellFlags.Hazard));
            if (cells.Count == 0)
            {
                throw new GenerationException("no spawn cell");
            }
            return R.Pick(cells);
        }


        protected float StartYaw(Vector2Int cell)
        {
            float best = 0f;
            int longest = -1;
            for (int dir = 0; dir < 4; dir++)
            {
                int length = 0;
                Vector2Int at = cell;
                while (length < 12 && L.Kind(at.x, at.y, dir) == EdgeKind.Open && L.Open(at.x + DX[dir], at.y + DZ[dir]))
                {
                    at = new Vector2Int(at.x + DX[dir], at.y + DZ[dir]);
                    length++;
                }
                if (length > longest)
                {
                    longest = length;
                    best = LevelBlueprint.YawOf(dir);
                }
            }
            return best;
        }

        byte deadZone;

        /// <summary>A room behind a wall that is not really there. Holds the anchor and what the lost team left behind.</summary>
        protected EntityDef HiddenRoom(Vector2Int cell, int dir, Surf floor, Surf wall, Surf ceil, float height)
        {
            Enclose(cell, dir, "gizli", floor, wall, ceil, height, EdgeKind.Shift, 1);
            L.C(cell.x, cell.y).flags |= CellFlags.Secret;
            return FalseWall(cell, dir);
        }

        protected EntityDef FalseWall(Vector2Int cell, int dir)
        {
            Edge(cell.x, cell.y, dir, EdgeKind.Shift, 1);
            EntityDef passage = Add(EntityKind.Passage, "", EdgePoint(cell.x, cell.y, dir), LevelBlueprint.YawOf(dir));
            passage.x = cell.x;
            passage.z = cell.y;
            passage.dir = dir;
            int back = LevelBlueprint.Opposite(dir);
            Use(cell.x + DX[dir], cell.y + DZ[dir], back);
            Use(cell.x, cell.y, dir);
            // the hint: hands have been here before
            MarkWall(Hands, cell.x + DX[dir], cell.y + DZ[dir], back, 0.35f, 1.25f, 0.7f, 0.8f);
            return passage;
        }

        protected EntityDef AnchorIn(Vector2Int cell, Vector3 offset)
        {
            EntityDef anchor = Add(EntityKind.Anchor, "capa", L.Center(cell.x, cell.y) + offset, R.Range(0f, 360f));
            L.vars["anchor"] = anchor.id;
            byte light = Zone(new Color(0.55f, 0.75f, 1f), 0.55f, Flicker.Pulse, 0, anchor.pos);
            Lamp(LampKind.Bulb, anchor.pos + Vector3.up * 1.0f, 0f, new Vector2(0.2f, 0.2f), 0.3f, 5f, light);
            return anchor;
        }

        /// <summary>Second way out through a steel door that is boarded up (crowbar) or chained (cutters).</summary>
        protected EntityDef SpareExit(Vector3Int wall, string door, bool chained, out EntityDef barrier)
        {
            EntityDef exit = Add(EntityKind.Exit, door, OnWall(wall.x, wall.y, wall.z, 0f, 0f, 0f), FacingRoom(wall.z));
            exit.x = wall.x;
            exit.z = wall.y;
            exit.dir = wall.z;
            exit.a = 1;
            float depth = PropTable.Get(door).size.z * 0.5f;
            barrier = Add(EntityKind.Boards, chained ? "zincir" : "barikat",
                OnWall(wall.x, wall.y, wall.z, 0f, chained ? 0.55f : 0.12f, chained ? depth + 0.05f : 0.24f), FacingRoom(wall.z));
            barrier.x = wall.x;
            barrier.z = wall.y;
            barrier.dir = wall.z;
            barrier.b = exit.id;
            barrier.a = chained ? 1 : 0;
            exit.b = barrier.id;
            Use(wall.x, wall.y, wall.z);
            Put("cikis_kutusu", OnWall(wall.x, wall.y, wall.z, 0f, 2.2f, 0.05f), FacingRoom(wall.z), 1f, PropDef.NoCollide | PropDef.NoShadow);
            byte light = Zone(new Color(0.35f, 1f, 0.55f), 0.5f, Flicker.Nervous, 0, exit.pos);
            Lamp(LampKind.Bulb, OnWall(wall.x, wall.y, wall.z, 0f, 2.35f, 0.3f), 0f, new Vector2(0.4f, 0.1f), 0.22f, 5f, light);
            return exit;
        }

        /// <summary>Lift behind sliding doors in a closed off cell. The state of the exit opens it.</summary>
        protected EntityDef LiftIn(Vector2Int cell, int dir, float height, byte circuit, string sign, out Vector2Int outside)
        {
            Enclose(cell, dir, "asansor", Surf.MetalOld, Surf.MetalPainted, Surf.MetalPainted, height, EdgeKind.Door, 2);
            outside = new Vector2Int(cell.x + DX[dir], cell.y + DZ[dir]);
            Vector3 centre = L.Center(cell.x, cell.y);
            float yaw = LevelBlueprint.YawOf(dir);
            Vector3 forward = LevelBlueprint.DirVector(dir);
            Put("asansor_kabin", centre + forward * (L.cs * 0.5f - 1.14f), yaw, 1f, PropDef.NoShadow);
            UseAll(cell.x, cell.y);
            EntityDef lift = Add(EntityKind.Exit, "", EdgePoint(cell.x, cell.y, dir), yaw);
            lift.x = cell.x;
            lift.z = cell.y;
            lift.dir = dir;
            lift.reach = 2.6f;
            int back = LevelBlueprint.Opposite(dir);
            Use(outside.x, outside.y, back);
            L.C(outside.x, outside.y).flags |= CellFlags.Path;
            byte light = Zone(new Color(0.92f, 0.97f, 1f), 0.9f, Flicker.Steady, circuit, centre);
            Lamp(LampKind.Bulb, centre + forward * (L.cs * 0.5f - 1.2f) + Vector3.up * 2.2f, 0f, new Vector2(0.5f, 0.5f), 0.55f, 7f, light);
            Sign(sign, outside.x, outside.y, back, 0f, 2.34f, new Vector2(0.9f, 0.22f));
            return lift;
        }

        // ------------------------------------------------------------------ lamps

        /// <summary>Fluorescent batten below a ceiling point.</summary>
        protected void Tube(Vector3 ceiling, bool alongX, byte zone, float power, float range = 11f)
        {
            Put("floresan", ceiling - Vector3.up * 0.045f, alongX ? 0f : 90f, 1f, PropDef.NoCollide | PropDef.NoShadow, zone);
            if (power > 0.01f)
            {
                Lamp(LampKind.Tube, ceiling - Vector3.up * 0.09f, alongX ? 90f : 0f, new Vector2(0.05f, 1.15f), power, range, zone);
            }
        }

        /// <summary>Caged lamp on a wall.</summary>
        protected void WallLamp(int x, int z, int dir, float u, float y, byte zone, float power, float range, string prop = "kafes_aplik")
        {
            PropInfo info = PropTable.Get(prop);
            Put(prop, OnWall(x, z, dir, u, y, info.size.z * 0.5f), FacingRoom(dir), 1f, PropDef.NoCollide | PropDef.NoShadow, zone);
            if (power > 0.01f)
            {
                Lamp(LampKind.Bulb, OnWall(x, z, dir, u, y + info.size.y * 0.4f, info.size.z + 0.12f), 0f, new Vector2(0.1f, 0.1f), power, range, zone);
            }
        }

        // ------------------------------------------------------------------ pipes

        protected PipeDef Pipe(float radius, Surf surf, Color tint, bool collide, params Vector3[] points)
        {
            var pipe = new PipeDef { radius = radius, surf = surf, tint = tint, collide = collide };
            pipe.points.AddRange(points);
            L.pipes.Add(pipe);
            return pipe;
        }

        // ------------------------------------------------------------------ papers and supplies

        protected bool Calm(int x, int z) => !L.C(x, z).Has(CellFlags.NoSpawn) && !L.C(x, z).Has(CellFlags.Hazard)
            && !L.C(x, z).Has(CellFlags.Track) && !L.C(x, z).Has(CellFlags.Water) && L.C(x, z).ramp == 0;

        /// <summary>One document on a wall or on the ground beside it.</summary>
        protected EntityDef Paper(string text, IList<Vector2Int> cells, float pinnedChance = 0.55f)
        {
            Vector3Int wall = NeedWall(cells, "paper " + text);
            Use(wall.x, wall.y, wall.z);
            bool pinned = R.Chance(pinnedChance);
            float side = L.cs * 0.5f - 0.75f;
            Vector3 pos = pinned ? OnWall(wall.x, wall.y, wall.z, R.Range(-side, side) * 0.6f, 1.45f, 0.01f)
                : OnWall(wall.x, wall.y, wall.z, R.Range(-side, side) * 0.6f, 0.01f, 0.45f);
            EntityDef paper = Document(text, pos, pinned ? FacingRoom(wall.z) : R.Range(0f, 360f), pinned ? 1 : 0);
            paper.dir = wall.z;
            return paper;
        }

        protected void Papers(int[] distance, int near, params string[] texts)
        {
            foreach (string text in texts)
            {
                Paper(text, OpenCells((x, z) => distance[x + z * L.W] >= near && Calm(x, z)));
            }
        }

        /// <summary>Tape recorder on a piece of furniture that stands against a wall.</summary>
        protected EntityDef TapeOn(string text, Vector3Int wall, string table, float height)
        {
            Vector3 top = PutAtWall(table, wall.x, wall.y, wall.z);
            EntityDef tape = Add(EntityKind.Tape, "kasetcalar", top + Vector3.up * height, FacingRoom(wall.z) + 12f);
            tape.text = text;
            return tape;
        }

        /// <summary>Loose supplies along the walls, some of them on boxes, and the first batteries near the entrance.</summary>
        protected void Supplies(int[] distance, float perHundred, string box, Func<int, int, bool> test = null)
        {
            int count = SupplyCount(perHundred);
            List<Vector2Int> cells = OpenCells((x, z) => distance[x + z * L.W] >= 3 && Calm(x, z) && (test == null || test(x, z)));
            float side = L.cs * 0.5f - 0.7f;
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    break;
                }
                Vector3Int w = wall.Value;
                Item item = Supply();
                float u = R.Range(-side, side);
                Vector3 pos = OnWall(w.x, w.y, w.z, u, 0.01f, 0.24f);
                if (R.Chance(0.4f) && !string.IsNullOrEmpty(box))
                {
                    PropInfo info = PropTable.Get(box);
                    Vector3 stand = OnWall(w.x, w.y, w.z, u, 0f, info.size.z * 0.5f + 0.05f);
                    Put(box, stand, FacingRoom(w.z) + R.Range(-12f, 12f));
                    pos = stand + Vector3.up * (info.size.y + 0.005f);
                }
                Pickup(item, pos, R.Range(0f, 360f), item == Item.Battery ? 2 : 1);
                Use(w.x, w.y, w.z);
            }
            Vector3Int first = NeedWall(OpenCells((x, z) => distance[x + z * L.W] >= 1 && distance[x + z * L.W] <= 6 && Calm(x, z)), "first battery");
            Pickup(Item.Battery, OnWall(first.x, first.y, first.z, 0.2f, 0.01f, 0.25f), 40f, 2);
        }

        /// <summary>Places to hide along the walls.</summary>
        protected void Hides(List<Vector2Int> cells, string prop, int count, int eyeHeight = 0)
        {
            float room = L.cs * 0.5f - 0.6f;
            for (int i = 0; i < count; i++)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall == null)
                {
                    return;
                }
                EntityDef hide = AddAtWall(EntityKind.Hide, prop, wall.Value, R.Range(-room, room) * 0.6f);
                hide.c = eyeHeight;
            }
        }

        /// <summary>Painted arrows towards a goal. A few of them lie.</summary>
        protected void Arrows(Vector2Int goal, int[] distance, int count, Color paint)
        {
            int[] toGoal = Distances(goal);
            List<Vector2Int> cells = OpenCells((x, z) => distance[x + z * L.W] > 3 && Calm(x, z));
            for (int i = 0; i < count; i++)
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
                    if (dir != w.z && L.Open(w.x + DX[dir], w.y + DZ[dir]) && Walkable(L.Kind(w.x, w.y, dir)) && L.Kind(w.x, w.y, dir) != EdgeKind.Shift
                        && toGoal[w.x + DX[dir] + (w.y + DZ[dir]) * L.W] >= 0
                        && toGoal[w.x + DX[dir] + (w.y + DZ[dir]) * L.W] < toGoal[w.x + w.y * L.W])
                    {
                        best = dir;
                    }
                }
                if (best < 0 || best == LevelBlueprint.Opposite(w.z))
                {
                    continue;
                }
                bool right = best == ((w.z + 3) & 3);
                bool lie = R.Chance(0.2f + difficulty * 0.05f);
                MarkWall(Arrow, w.x, w.y, w.z, R.Range(-0.3f, 0.3f), 1.45f, 0.62f, 0.95f, paint, right != lie ? 0f : 180f);
                Use(w.x, w.y, w.z);
            }
        }

        // ------------------------------------------------------------------ decay

        protected struct Wear
        {
            public float drip, mould, crack, rust, writing, floor, ceiling, debris;
        }

        protected void Decay(Wear wear, Func<int, int, bool> test = null)
        {
            float side = L.cs * 0.5f - 0.8f;
            foreach (Vector2Int cell in OpenCells(test))
            {
                Cell c = L.C(cell.x, cell.y);
                float height = c.ceil - c.floor;
                for (int dir = 0; dir < 4 && c.ramp == 0; dir++)
                {
                    if (!SolidWall(cell.x, cell.y, dir) || c.Has(CellFlags.NoSpawn))
                    {
                        continue;
                    }
                    float roll = R.Value;
                    float at = R.Range(-side, side);
                    if ((roll -= wear.drip) < 0f)
                    {
                        MarkWall(Drip, cell.x, cell.y, dir, at, Mathf.Min(height, 4f) - 0.72f, 1.4f, R.Range(0.45f, 0.95f));
                    }
                    else if ((roll -= wear.rust) < 0f)
                    {
                        MarkWall(RustDrip, cell.x, cell.y, dir, at, R.Range(1.2f, Mathf.Min(height, 3.4f) - 0.7f), R.Range(0.8f, 1.5f), R.Range(0.5f, 1f));
                    }
                    else if ((roll -= wear.mould) < 0f)
                    {
                        MarkWall(Mould, cell.x, cell.y, dir, at, R.Range(0.45f, 1.1f), R.Range(0.8f, 1.8f), R.Range(0.4f, 0.9f), null, R.Range(0f, 360f));
                    }
                    else if ((roll -= wear.crack) < 0f)
                    {
                        MarkWall(Crack, cell.x, cell.y, dir, at, R.Range(1.0f, 1.9f), R.Range(0.7f, 1.4f), 0.8f, null, R.Range(0f, 360f));
                    }
                    else if ((roll -= wear.writing) < 0f)
                    {
                        MarkWall(R.Chance(0.5f) ? Tally : R.Chance(0.5f) ? Claw : Symbol, cell.x, cell.y, dir, at, 1.35f, 0.75f, 0.9f);
                    }
                }
                if (R.Chance(wear.ceiling) && !c.Has(CellFlags.Outdoor))
                {
                    MarkCeiling(R.Chance(0.6f) ? Ring : Coffee, cell.x, cell.y, Jitter(L.cs * 0.3f), R.Range(0.8f, 1.9f), R.Range(0.5f, 0.95f));
                }
                if (c.ramp != 0 || c.Has(CellFlags.Water))
                {
                    continue;
                }
                if (R.Chance(wear.floor))
                {
                    MarkFloor(R.Chance(0.55f) ? Oil : Dark, L.Center(cell.x, cell.y) + Jitter(L.cs * 0.32f), R.Range(0.7f, 2.2f), R.Range(0.4f, 0.9f));
                }
                if (R.Chance(wear.debris))
                {
                    MarkFloor(Debris, L.Center(cell.x, cell.y) + Jitter(L.cs * 0.3f), R.Range(0.7f, 1.4f), 0.9f);
                }
            }
        }
    }
}
