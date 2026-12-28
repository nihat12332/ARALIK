using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Plays the intended solution on the blueprint: every step must be reachable with what has been collected so far.</summary>
    public static class LevelValidator
    {
        /// <summary>Null when the level can be finished, otherwise the reason why not.</summary>
        public static string Check(LevelBlueprint level)
        {
            if (level.plan.Count == 0)
            {
                return "no plan";
            }
            var opened = new HashSet<int>();
            var bag = new Dictionary<Item, int>();
            Vector2Int start = level.CellOf(level.start);
            if (!level.Open(start.x, start.y))
            {
                return "start is inside a wall";
            }
            // optional steps may use walls that move out of the way, required ones may not
            foreach (PlanStep step in level.plan)
            {
                EntityDef entity = level.Entity(step.entity);
                if (entity == null)
                {
                    return "plan points to a missing entity " + step.note;
                }
                bool[] reach = Reach(level, start, opened, step.optional);
                if (!Near(level, reach, entity))
                {
                    if (step.optional)
                    {
                        continue;
                    }
                    return $"{step.note} ({entity.kind}) cannot be reached";
                }
                if (step.need != Item.None)
                {
                    bag.TryGetValue(step.need, out int have);
                    if (have <= 0)
                    {
                        return $"{step.note} needs {step.need} which is not available";
                    }
                    if (!ItemTable.Of(step.need).hold)
                    {
                        bag[step.need] = have - 1;
                    }
                }
                if (step.gives != Item.None)
                {
                    bag.TryGetValue(step.gives, out int have);
                    bag[step.gives] = have + Mathf.Max(1, entity.a);
                }
                opened.Add(entity.id);
                foreach (EntityDef other in level.entities)
                {
                    // doors opened by a switch, keypad or generator name their opener
                    if (other.a == 2 && other.b == entity.id && (other.kind == EntityKind.Door || other.kind == EntityKind.Gate))
                    {
                        opened.Add(other.id);
                    }
                }
            }
            EntityDef last = null;
            foreach (PlanStep step in level.plan)
            {
                if (!step.optional)
                {
                    last = level.Entity(step.entity);
                }
            }
            return last != null && last.kind == EntityKind.Exit ? null : "the plan does not end at an exit";
        }

        /// <summary>Second check with a real body: furniture must not close the way to anything the solution needs.</summary>
        public static string Passable(LevelBlueprint level)
        {
            var nav = new NavGrid(level);
            var path = new List<Vector3>();
            const NavUse use = NavUse.OpenDoors | NavUse.Crawl | NavUse.Swim | NavUse.Climb;
            for (int pass = 0; pass < 2; pass++)
            {
                // required things have to be reachable while every wall that can move is in the way
                for (int z = 0; z < level.H; z++)
                {
                    for (int x = 0; x < level.W; x++)
                    {
                        for (int dir = 0; dir < 2; dir++)
                        {
                            if (level.Kind(x, z, dir) == EdgeKind.Shift)
                            {
                                nav.SetEdge(x, z, dir, pass == 0 ? (byte)2 : (byte)0);
                            }
                        }
                    }
                }
                foreach (PlanStep step in level.plan)
                {
                    if (step.optional != (pass == 1))
                    {
                        continue;
                    }
                    EntityDef entity = level.Entity(step.entity);
                    Vector3 goal = entity.pos + Quaternion.Euler(0f, entity.yaw, 0f) * Vector3.forward * 0.95f;
                    if (!nav.Snap(goal, out Vector3 free, use, 6) || !nav.FindPath(level.start, free, path, use))
                    {
                        return $"furniture blocks {step.note} {entity.kind} {entity.id} at {entity.pos}";
                    }
                }
            }
            return null;
        }

        static bool[] Reach(LevelBlueprint level, Vector2Int start, HashSet<int> opened, bool throughShift)
        {
            var blocked = new HashSet<long>();
            foreach (EntityDef entity in level.entities)
            {
                bool closed = (entity.kind == EntityKind.Door && entity.init == 2) || (entity.kind == EntityKind.Gate && entity.init != 1);
                if (closed && !opened.Contains(entity.id))
                {
                    blocked.Add(Key(level, entity.x, entity.z, entity.dir));
                    blocked.Add(Key(level, entity.x + LevelBlueprint.DX[entity.dir], entity.z + LevelBlueprint.DZ[entity.dir],
                        LevelBlueprint.Opposite(entity.dir)));
                }
            }
            var reach = new bool[level.W * level.H];
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            reach[start.x + start.y * level.W] = true;
            while (queue.Count > 0)
            {
                Vector2Int at = queue.Dequeue();
                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = at.x + LevelBlueprint.DX[dir];
                    int nz = at.y + LevelBlueprint.DZ[dir];
                    if (!level.Open(nx, nz) || reach[nx + nz * level.W])
                    {
                        continue;
                    }
                    EdgeKind kind = level.Kind(at.x, at.y, dir);
                    bool pass = kind == EdgeKind.Open || kind == EdgeKind.Arch || kind == EdgeKind.Door || kind == EdgeKind.Gate
                        || kind == EdgeKind.Duct || (kind == EdgeKind.Shift && throughShift);
                    if (!pass || blocked.Contains(Key(level, at.x, at.y, dir)) || !Climb(level, at.x, at.y, dir))
                    {
                        continue;
                    }
                    reach[nx + nz * level.W] = true;
                    queue.Enqueue(new Vector2Int(nx, nz));
                }
            }
            return reach;
        }

        /// <summary>Floors that differ by more than a step need a ramp, a ladder or water.</summary>
        static bool Climb(LevelBlueprint level, int x, int z, int dir)
        {
            float a = level.SideFloor(x, z, dir);
            float b = level.SideFloor(x + LevelBlueprint.DX[dir], z + LevelBlueprint.DZ[dir], LevelBlueprint.Opposite(dir));
            if (Mathf.Abs(a - b) < 0.55f)
            {
                return true;
            }
            return level.C(x, z).Has(CellFlags.Water) || level.C(x + LevelBlueprint.DX[dir], z + LevelBlueprint.DZ[dir]).Has(CellFlags.Water)
                || level.vars.ContainsKey("climb");
        }

        static long Key(LevelBlueprint level, int x, int z, int dir) => (x + z * (long)level.W) * 4 + dir;

        static bool Near(LevelBlueprint level, bool[] reach, EntityDef entity)
        {
            Vector2Int cell = level.CellOf(entity.pos);
            if (reach[cell.x + cell.y * level.W])
            {
                return true;
            }
            for (int dir = 0; dir < 4; dir++)
            {
                int nx = entity.x + LevelBlueprint.DX[dir];
                int nz = entity.z + LevelBlueprint.DZ[dir];
                bool attached = entity.kind == EntityKind.Door || entity.kind == EntityKind.Gate || entity.kind == EntityKind.Exit
                    || entity.kind == EntityKind.Boards || entity.kind == EntityKind.Passage;
                if (attached && dir == entity.dir && level.In(nx, nz) && reach[nx + nz * level.W])
                {
                    return true;
                }
            }
            return level.In(entity.x, entity.z) && reach[entity.x + entity.z * level.W];
        }
    }
}
