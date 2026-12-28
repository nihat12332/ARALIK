using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>The hidden level: eight remembered rooms in a row, the laboratory of the institute and the core behind glass.</summary>
    public sealed class GenThreshold : SharedGenerator
    {
        public const int Consoles = 1, Core = 2;

        static readonly Color Cold = new Color(0.72f, 0.88f, 1f);
        static readonly Color Glow = new Color(0.42f, 0.85f, 1f);
        static readonly Color Warm = new Color(1f, 0.74f, 0.44f);

        sealed class Memory
        {
            public RectInt rect;
            public Room room;
            public int index;
        }

        readonly List<Memory> memories = new List<Memory>();
        RectInt hall = new RectInt(5, 10, 7, 6);
        RectInt west = new RectInt(2, 11, 3, 3);
        RectInt east = new RectInt(12, 11, 3, 3);
        RectInt south = new RectInt(7, 7, 3, 3);
        RectInt core = new RectInt(7, 16, 3, 3);
        Room hallRoom, westRoom, eastRoom, southRoom;

        protected override void Build()
        {
            Begin(17, 20, 4f);
            ceilLimit = 3f;
            Look();
            bool mirrored = R.Chance(0.5f);

            Memories();
            Institute(out EntityDef gate);
            var startCell = new Vector2Int(15, 1);
            L.C(startCell.x, startCell.y).flags |= CellFlags.Path;
            int[] distance = Distances(startCell);

            // the reader, three consoles and the ring
            Vector3 middle = new Vector3((hall.xMin + hall.width * 0.5f) * L.cs, 0f, (hall.yMin + 3.1f) * L.cs);
            EntityDef slots = Add(EntityKind.Station, "bant_yuvasi", middle, 180f, 1.15f);
            slots.text = "slots";
            slots.reach = 3f;
            var consoles = new List<EntityDef>();
            foreach (Room room in new[] { southRoom, westRoom, eastRoom })
            {
                Vector3Int wall = NeedWall(room.cells, "console");
                EntityDef console = AddAtWall(EntityKind.Console, "pompa_konsolu", wall);
                console.text = "balance";
                console.reach = 3f;
                Sign("levha_denge", wall.x, wall.y, wall.z, 0f, 2.15f, new Vector2(1.2f, 0.3f));
                byte light = Zone(Cold, 0.95f, Flicker.Steady, Consoles, console.pos);
                Lamp(LampKind.Bulb, OnWall(wall.x, wall.y, wall.z, 0f, 2.6f, 0.9f), 0f, new Vector2(0.8f, 0.1f), 2.4f, 10f, light);
                consoles.Add(console);
            }
            gate.b = consoles[2].id;
            Vector3 ring = new Vector3((core.xMin + 1.5f) * L.cs, 0f, (core.yMin + 1.6f) * L.cs);
            Put("cekirdek", ring, 180f, 1.25f, PropDef.NoCollide | PropDef.NoShadow);
            EntityDef exit = Add(EntityKind.Exit, "", ring + Vector3.up * 0.2f, 180f);
            exit.a = 1;
            exit.init = 2;
            exit.reach = 3.4f;
            // the sides of the ring stop people, its middle does not
            foreach (float side in new[] { -2.05f, 2.05f })
            {
                L.columns.Add(new ColumnDef { pos = ring + new Vector3(side, 0f, 0f), size = new Vector3(0.5f, 1.1f, 1.3f), surf = Surf.ConcreteDark });
            }

            Laboratory(middle);
            Lights(ring);
            for (int i = 0; i < memories.Count; i++)
            {
                Recorder(memories[i]);
            }
            Supplies(distance, 1.6f, "koli", (x, z) => z < 10 && !(x == startCell.x && z == startCell.y));
            for (int i = 0; i < memories.Count; i++)
            {
                Remember(memories[i]);
            }
            Paper("l9.project", southRoom.cells, 1f);
            Paper("l9.founder", westRoom.cells, 1f);
            Document("l9.tapes", middle + new Vector3(1.6f, 0.01f, -0.4f), 200f);
            Vector3Int last = NeedWall(hallRoom.cells, "last note", (x, z, dir) => dir == 1);
            Document("l9.last", OnWall(last.x, last.y, last.z, 0f, 1.5f, 0.01f), FacingRoom(last.z), 1).dir = last.z;
            Use(last.x, last.y, last.z);
            Hides(westRoom.cells, "dolap_tek", 1);
            Hides(eastRoom.cells, "dolap_tek", 1);
            Decay(new Wear { drip = 0.10f, mould = 0.05f, crack = 0.12f, writing = 0.05f, floor = 0.12f, ceiling = 0.06f, debris = 0.06f });

            L.start = L.Center(startCell.x, startCell.y);
            L.startYaw = 0f;

            Step(slots.id, "plan.slots", Item.None, Item.None, 0, 0.5f);
            Step(consoles[0].id, "plan.balance");
            Step(consoles[1].id, "plan.balance");
            Step(consoles[2].id, "plan.balance", Item.None, Item.None, 0, 5f);
            Step(exit.id, "plan.leave");

            int count = 1 + (difficulty >= 2 ? 1 : 0) + players / 4;
            for (int i = 0; i < count; i++)
            {
                Vector2Int nest = R.Pick(i % 2 == 0 ? eastRoom.cells : hallRoom.cells);
                L.spawns.Add(new SpawnDef { creature = "esik", pos = L.Center(nest.x, nest.y), yaw = R.Range(0f, 360f), a = i });
            }

            if (mirrored)
            {
                Mirror();
            }
            L.vars["slots"] = slots.id;
            L.vars["gate"] = gate.id;
            L.vars["exit"] = exit.id;
        }

        void Look()
        {
            LevelStyle style = L.style;
            style.baseboard = Surf.None;
            style.casing = Surf.ConcreteDark;
            style.casingWidth = 0.1f;
            style.fogColor = new Color(0.34f, 0.44f, 0.54f);
            style.fogDensity = 0.024f;
            style.ambient = new Color(0.0075f, 0.0095f, 0.0125f);
            style.shadowsTint = new Color(0.92f, 0.99f, 1.08f);
            style.highlightsTint = new Color(0.98f, 1.01f, 1.03f);
            style.saturation = -6f;
            style.contrast = 15f;
            style.viewDistance = 60f;
            style.wetness = 0.12f;
            style.stain = 0.6f;
            style.reverbRoom = 0.7f;
            style.bounce = 1.3f;
            style.exposure = 1.55f;
        }

        // ------------------------------------------------------------------ what the place remembers

        void Memories()
        {
            // office, car park, pipes and pools towards the west, then hotel, market, metro and street back to the east
            Memorise(new RectInt(13, 1, 3, 2), Surf.OfficeCarpet, Surf.OfficeWall, Surf.OfficeCeiling, 2.7f);
            Memorise(new RectInt(9, 1, 4, 2), Surf.GarageFloor, Surf.ConcreteWall, Surf.ConcreteDark, 3.1f);
            Memorise(new RectInt(5, 1, 4, 2), Surf.DiamondPlate, Surf.Rust, Surf.ConcreteDark, 2.8f);
            Memorise(new RectInt(1, 1, 4, 2), Surf.TileLarge, Surf.Tile, Surf.Tile, 3.4f);
            Memorise(new RectInt(1, 3, 4, 3), Surf.HotelCarpet, Surf.HotelWall, Surf.Plaster, 2.95f);
            Memorise(new RectInt(5, 3, 4, 3), Surf.MarketFloor, Surf.Plaster, Surf.OfficeCeiling, 4f);
            Memorise(new RectInt(9, 3, 4, 3), Surf.Mosaic, Surf.MetroTile, Surf.Plaster, 3.8f);
            Memorise(new RectInt(13, 3, 3, 3), Surf.Grass, Surf.Siding, Surf.ConcreteDark, 5.5f);
            foreach (Memory memory in memories)
            {
                Border(memory.rect);
            }
            Torn(13, 1 + R.Range(0, 2), 2);
            Torn(9, 1 + R.Range(0, 2), 2);
            Torn(5, 1 + R.Range(0, 2), 2);
            Torn(1 + R.Range(0, 4), 2, 1);
            Torn(4, 3 + R.Range(0, 3), 0);
            Torn(8, 3 + R.Range(0, 3), 0);
            Torn(12, 3 + R.Range(0, 3), 0);
        }

        void Memorise(RectInt rect, Surf floor, Surf wall, Surf ceil, float height)
        {
            Room room = Carve("ani" + (memories.Count + 1), rect, floor, wall, ceil, 0f, height);
            memories.Add(new Memory { rect = rect, room = room, index = memories.Count });
        }

        void Torn(int x, int z, int dir)
        {
            Edge(x, z, dir, EdgeKind.Arch);
            L.C(x, z).flags |= CellFlags.Path;
            L.C(x + DX[dir], z + DZ[dir]).flags |= CellFlags.Path;
            Use(x, z, dir);
            Use(x + DX[dir], z + DZ[dir], LevelBlueprint.Opposite(dir));
        }

        /// <summary>The professor kept copies of everything.</summary>
        void Recorder(Memory memory)
        {
            string[] tables = { "masa", "arac_gerec", "arac_gerec", "plastik_kasa", "konsol", "masa", "masa", "piknik_masasi" };
            Vector3Int place = NeedWall(memory.room.cells, "tape");
            EntityDef tape = TapeOn("l" + (memory.index + 1) + ".tape", place, tables[memory.index], PropTable.Get(tables[memory.index]).size.y + 0.002f);
            tape.b = memory.index + 1;
        }

        void Remember(Memory memory)
        {
            List<Vector2Int> cells = memory.room.cells;
            Vector3 centre = (L.Center(memory.rect.xMin, memory.rect.yMin) + L.Center(memory.rect.xMax - 1, memory.rect.yMax - 1)) * 0.5f;
            float height = L.C(memory.rect.xMin, memory.rect.yMin).ceil;
            Color light = memory.index == 0 || memory.index == 5 ? new Color(1f, 0.95f, 0.72f) : memory.index == 2 ? new Color(1f, 0.5f, 0.28f)
                : memory.index == 4 || memory.index == 7 ? Warm : new Color(0.85f, 0.98f, 1f);
            byte zone = Zone(light, 0.85f, R.Chance(0.5f) ? Flicker.Nervous : Flicker.Steady, 0, centre);
            string[] things = { };
            switch (memory.index)
            {
                case 0:
                    Panel(memory.rect.xMin + 1, memory.rect.yMin, zone, 1.6f);
                    Panel(memory.rect.xMin, memory.rect.yMin + 1, zone, 1.2f);
                    Put("masa", centre + new Vector3(0.4f, 0f, -0.6f), 90f);
                    Put("bilgisayar", centre + new Vector3(0.4f, 0.632f, -0.4f), 100f, 1f, PropDef.NoCollide);
                    Put("sandalye", centre + new Vector3(-0.6f, 0f, -0.5f), 70f, 1f, PropDef.Drift);
                    things = new[] { "dosya_dolabi", "fotokopi", "su_sebili", "duvar_saati", "dosya_dolabi", "koli" };
                    break;
                case 1:
                    Tube(new Vector3(centre.x, height, centre.z), true, zone, 3f);
                    Put("ortulu_araba", centre + new Vector3(3.4f, 0f, 0.6f), 90f);
                    Put("sedan", centre + new Vector3(-4.2f, 0f, 0.2f), 4f);
                    things = new[] { "koni", "varil", "yangin_tupu", "varil_mavi", "lastik", "pano_gri", "bariyer" };
                    break;
                case 2:
                    WallLampAt(cells, zone, 1.6f);
                    for (int i = 0; i < 4; i++)
                    {
                        float z = memory.rect.yMin * L.cs + 0.35f + i * 0.34f;
                        Pipe(0.06f + i % 2 * 0.06f, i % 2 == 0 ? Surf.Rust : Surf.MetalOld, Color.white, false, new Vector3(memory.rect.xMin * L.cs + 0.1f, height - 0.35f, z), new Vector3(memory.rect.xMax * L.cs - 0.1f, height - 0.35f, z));
                    }
                    things = new[] { "kazan", "kompresor", "gosterge", "tup", "tup", "kazan", "varil", "gosterge" };
                    break;
                case 3:
                    Tube(new Vector3(centre.x, height, centre.z), false, zone, 3.4f);
                    things = new[] { "can_simidi", "sezlong", "plastik_sandalye", "sezlong", "sezlong", "flamingo", "havuz_merdiveni", "bust" };
                    Put("ordek", centre + Jitter(1.5f), R.Range(0f, 360f), 2f, PropDef.NoCollide);
                    break;
                case 4:
                    Put("kanepe", centre + new Vector3(0f, 0f, 1.2f), 180f);
                    Put("avize", new Vector3(centre.x, height - 1f, centre.z - 0.8f), 10f, 1f, PropDef.NoCollide | PropDef.NoShadow, zone);
                    Lamp(LampKind.Bulb, new Vector3(centre.x, height - 0.7f, centre.z - 0.8f), 0f, new Vector2(0.5f, 0.5f), 3.2f, 12f, zone);
                    foreach (int number in new[] { 3, 8, 12, 17 })
                    {
                        Vector3Int? free = FindWall(cells);
                        if (free != null)
                        {
                            Vector3Int f = free.Value;
                            Put("cerceve2", OnWall(f.x, f.y, f.z, 0f, 1.34f, 0.012f), FacingRoom(f.z), 1.25f, PropDef.NoCollide | PropDef.NoShadow);
                            Sign("portre_" + number, f.x, f.y, f.z, 0f, 1.78f, new Vector2(0.45f, 0.70f));
                            L.signs[L.signs.Count - 1] = Forward(L.signs[L.signs.Count - 1], 0.02f);
                            Use(f.x, f.y, f.z);
                        }
                    }
                    things = new[] { "sarkacli_saat", "koltuk", "vazo", "bavul", "piyano", "saksi", "koltuk" };
                    break;
                case 5:
                    Tube(new Vector3(centre.x, height, centre.z - 2f), true, zone, 3.6f);
                    Put("market_rafi", centre + new Vector3(-2.2f, 0f, 0f), 0f);
                    Put("market_rafi", centre + new Vector3(2.2f, 0f, 0f), 0f);
                    Put("manken", centre + new Vector3(0f, 0f, 2.4f), 180f, 1f, PropDef.Drift);
                    for (int i = 0; i < 7; i++)
                    {
                        Put(i % 2 == 0 ? "sira_konserve" : "sira_kutu", centre + new Vector3((i % 2 == 0 ? -2.2f : 2.2f) + (i % 3 == 0 ? 0.25f : -0.25f), i < 4 ? 0.44f : 0.8f, -1.6f + i * 0.54f), i % 3 == 0 ? 90f : 270f, 1f, PropDef.NoCollide | PropDef.NoShadow);
                    }
                    things = new[] { "sogutucu", "market_arabasi", "sogutucu", "manken", "manken", "plastik_kasa", "palet" };
                    break;
                case 6:
                    Tube(new Vector3(centre.x - 2f, height, centre.z), true, zone, 3.6f);
                    Put("bank_metal", centre, 90f);
                    Sign("levha_enstitu", memory.rect.xMin + 1, memory.rect.yMax - 1, 1, 0f, 2.6f, new Vector2(3f, 0.47f));
                    Put("turnike", centre + new Vector3(3.2f, 0f, 1.4f), 90f);
                    Put("turnike", centre + new Vector3(3.2f, 0f, 0.1f), 90f);
                    L.columns.Add(new ColumnDef { pos = centre + new Vector3(-3.4f, 0f, 0f), size = new Vector3(0.72f, height, 0.72f), surf = Surf.MetroTile, baseSurf = Surf.ConcreteDark, round = true });
                    things = new[] { "bilet_kiosku", "otomat", "ankesor", "bank_metal", "cop_kovasi", "bank_metal" };
                    break;
                default:
                    Put("sokak_lambasi", centre, 0f, 1f, PropDef.NoShadow, zone);
                    Lamp(LampKind.Bulb, centre + Vector3.up * 3.45f, 0f, new Vector2(0.22f, 0.22f), 3.6f, 14f, zone);
                    Put("posta_kutusu", centre + new Vector3(2.4f, 0f, 1f), 200f);
                    Put("cuce", centre + new Vector3(-1.6f, 0f, -1.4f), 30f, 1.2f, PropDef.Drift);
                    Put("agac", centre + new Vector3(-3f, 0f, 2.6f), 40f, 0.75f, PropDef.NoShadow);
                    things = new[] { "calilik", "calilik", "cit", "calilik", "cit", "yangin_muslugu", "kapi_ev" };
                    break;
            }
            foreach (string key in things)
            {
                Vector3Int? wall = FindWall(cells);
                if (wall != null)
                {
                    Vector3Int w = wall.Value;
                    bool hung = key == "duvar_saati" || key == "gosterge" || key == "can_simidi" || key == "yangin_tupu" || key == "ankesor";
                    PutAtWall(key, w.x, w.y, w.z, R.Range(-0.7f, 0.7f), hung ? key == "duvar_saati" ? 1.9f : 1.05f : 0f, 1f, 0.03f, hung ? PropDef.NoCollide : 0);
                }
            }
        }

        static SignDef Forward(SignDef sign, float by)
        {
            sign.pos += sign.normal * by;
            return sign;
        }

        void WallLampAt(List<Vector2Int> cells, byte zone, float power)
        {
            Vector3Int? wall = FindWall(cells);
            if (wall != null)
            {
                WallLamp(wall.Value.x, wall.Value.y, wall.Value.z, 0f, 2.1f, zone, power, 10f);
                Use(wall.Value.x, wall.Value.y, wall.Value.z);
            }
        }

        // ------------------------------------------------------------------ the institute

        void Institute(out EntityDef gate)
        {
            var corridor = new RectInt(8, 6, 8, 1);
            Carve("koridor", corridor, Surf.ConcreteDirty, Surf.Plaster, Surf.OfficeCeiling, 0f, 2.8f, CellFlags.Corridor);
            Border(corridor);
            Torn(14, 5, 1);
            southRoom = Carve("on_oda", south, Surf.TileDirty, Surf.Plaster, Surf.OfficeCeiling, 0f, 3f);
            Border(south);
            Torn(8, 6, 1);
            hallRoom = Carve("laboratuvar", hall, Surf.TileDirty, Surf.ConcretePanel, Surf.ConcreteDark, 0f, 6.4f);
            Border(hall);
            Torn(8, 9, 1);
            westRoom = Carve("bati", west, Surf.TileDirty, Surf.Tile, Surf.OfficeCeiling, 0f, 3.2f);
            Border(west);
            Torn(4, 12, 0);
            eastRoom = Carve("dogu", east, Surf.TileDirty, Surf.Tile, Surf.OfficeCeiling, 0f, 3.2f);
            Border(east);
            Torn(12, 12, 2);
            Carve("cekirdek", core, Surf.DiamondPlate, Surf.ConcretePanel, Surf.ConcreteDark, 0f, 6.4f, CellFlags.NoSpawn | CellFlags.Path);
            Border(core);
            Edge(core.xMin, core.yMin, 3, EdgeKind.Window);
            Edge(core.xMax - 1, core.yMin, 3, EdgeKind.Window);
            int x = core.xMin + 1;
            Edge(x, core.yMin, 3, EdgeKind.Gate);
            gate = Add(EntityKind.Gate, "kepenk_kanat", EdgePoint(x, core.yMin, 3), LevelBlueprint.YawOf(3));
            gate.x = x;
            gate.z = core.yMin;
            gate.dir = 3;
            gate.a = 2;
            for (int i = 0; i < 3; i++)
            {
                Use(core.xMin + i, core.yMin, 3);
                Use(core.xMin + i, core.yMin - 1, 1);
            }
            L.C(x, core.yMin - 1).flags |= CellFlags.Path;
            Sign("levha_cekirdek", x, core.yMin - 1, 1, 0f, 3.05f, new Vector2(1.9f, 0.475f), 1);
            Sign("levha_lab", 8, 9, 3, -1.62f, 1.7f, new Vector2(0.62f, 0.2f));
            Sign("levha_enstitu", 13, 6, 3, 1.4f, 2.2f, new Vector2(1.9f, 0.3f));
        }

        void Laboratory(Vector3 reader)
        {
            // racks of computers and tanks along the walls, benches in rows
            foreach (string key in new[] { "bilgisayar_dolabi", "bilgisayar_dolabi", "bilgisayar_dolabi", "bilgisayar_dolabi", "sivi_tanki", "sivi_tanki", "sivi_tanki", "makarali_teyp", "elektrik_panosu" })
            {
                Vector3Int? wall = FindWall(hallRoom.cells, (x, z, dir) => dir != 1 || Mathf.Abs(x - 8) > 1);
                if (wall == null)
                {
                    break;
                }
                PutAtWall(key, wall.Value.x, wall.Value.y, wall.Value.z, R.Range(-0.5f, 0.5f), key == "elektrik_panosu" ? 0.6f : 0f, 1f, 0.06f, key == "elektrik_panosu" ? PropDef.NoCollide : 0);
            }
            foreach (int x in new[] { hall.xMin + 1, hall.xMax - 2 })
            {
                foreach (int z in new[] { hall.yMin + 1, hall.yMin + 4 })
                {
                    Vector3 table = L.Center(x, z);
                    Put("lab_masasi", table, 0f);
                    Put(R.Chance(0.5f) ? "mikroskop" : "kimya", table + new Vector3(R.Range(-0.4f, 0.4f), 0.632f, 0f), R.Range(0f, 360f), 1f, PropDef.NoCollide);
                    Put("bilgisayar", table + new Vector3(0.45f, 0.632f, 0.02f), 180f, 0.9f, PropDef.NoCollide);
                    Put("seminer_sandalye", table + new Vector3(0f, 0f, -0.9f), R.Range(-40f, 40f), 1f, PropDef.Drift);
                }
            }
            for (int i = 0; i < 2; i++)
            {
                Put("sedye", (i == 0 ? L.Center(west.xMin + 1, west.yMin + 1) : L.Center(east.xMin + 1, east.yMin + 1)) + Jitter(0.4f), R.Range(0f, 180f));
            }
            Vector3Int? board = FindWall(southRoom.cells);
            if (board != null)
            {
                PutAtWall("kara_tahta", board.Value.x, board.Value.y, board.Value.z, 0.4f, 0f, 1f, 0.1f);
            }
            // tanks along the way to the core: whatever is in them glows as soon as the consoles have power
            for (int i = 0; i < 4; i++)
            {
                foreach (float side in new[] { -5.6f, 5.6f })
                {
                    var foot = new Vector3(reader.x + side, 0f, hall.yMin * L.cs + 3.4f + i * 5.4f);
                    byte tank = Zone(Glow, 0.9f, Flicker.Pulse, i % 2 == 0 ? 0 : Consoles, foot);
                    Put("sivi_tanki", foot, side > 0f ? 270f : 90f, 1.15f, 0, tank);
                    Lamp(LampKind.Bulb, foot + new Vector3(side > 0f ? -0.9f : 0.9f, 1.5f, 0f), 0f, new Vector2(0.3f, 0.9f), 1.5f, 8f, tank);
                    Pipe(0.05f, Surf.MetalOld, new Color(0.3f, 0.3f, 0.33f), false, foot + new Vector3(0f, 0.05f, 0.7f), foot + new Vector3(-side * 0.5f, 0.05f, 1.2f), new Vector3(reader.x + side * 0.12f, 0.05f, foot.z + 1.6f));
                }
            }
            foreach (float side in new[] { -1f, 1f })
            {
                L.signs.Add(new SignDef { image = "cizgi_sari", pos = new Vector3(reader.x + side * 3.6f, 0.003f, (hall.yMin + 3f) * L.cs), normal = Vector3.up, size = new Vector2(22f, 0.12f), roll = 90f, tint = Color.white });
            }
            for (int i = 0; i < 10; i++)
            {
                Vector2Int cell = R.Pick(hallRoom.cells);
                Put(R.Chance(0.5f) ? "klips" : "klasor", L.Center(cell.x, cell.y) + Jitter(1.7f) + Vector3.up * 0.004f, R.Range(0f, 360f), 1f, PropDef.NoCollide | PropDef.NoShadow);
            }
            // cables from the reader to the core
            for (int i = -2; i <= 2; i++)
            {
                float x = reader.x + i * 0.22f;
                Pipe(0.045f, Surf.MetalOld, new Color(0.25f, 0.25f, 0.28f), false, new Vector3(x, 0.05f, reader.z + 0.3f), new Vector3(x + i * 0.1f, 0.05f, core.yMin * L.cs - 1.2f), new Vector3(x + i * 0.35f, 0.05f, core.yMin * L.cs + 3.6f));
            }
            for (int i = 0; i < hall.width; i += 2)
            {
                float x = (hall.xMin + i + 0.5f) * L.cs;
                L.columns.Add(new ColumnDef { pos = new Vector3(x, 5.9f, (hall.yMin + 3f) * L.cs), size = new Vector3(0.3f, 0.5f, hall.height * L.cs - 0.3f), surf = Surf.ConcreteDark });
            }
            foreach (float x in new[] { hall.xMin + 0.18f, hall.xMax - 0.18f })
            {
                Pipe(0.32f, Surf.MetalOld, Color.white, false, new Vector3(x * L.cs, 5.2f, hall.yMin * L.cs + 0.2f), new Vector3(x * L.cs, 5.2f, hall.yMax * L.cs - 0.2f));
            }
        }

        void Lights(Vector3 ring)
        {
            byte dim = Zone(Cold, 0.75f, Flicker.Nervous, 0, L.Center(8, 12));
            byte steady = Zone(Cold, 0.8f, Flicker.Steady, 0, L.Center(8, 12));
            for (int x = hall.xMin + 1; x < hall.xMax; x += 2)
            {
                for (int z = hall.yMin + 1; z < hall.yMax; z += 3)
                {
                    bool off = R.Chance(0.3f);
                    Vector3 at = new Vector3((x + 0.5f) * L.cs, 5.6f, (z + 0.5f) * L.cs);
                    Put("armatur", at, 90f, 1.4f, PropDef.NoCollide | PropDef.NoShadow, off ? DeadZone() : R.Chance(0.4f) ? dim : steady);
                    if (!off)
                    {
                        Lamp(LampKind.Tube, at - Vector3.up * 0.06f, 0f, new Vector2(0.09f, 1.6f), 4.6f, 16f, steady);
                    }
                }
            }
            Panel(8, 8, steady, 1.6f);
            Panel(10, 6, dim, 1.2f, true);
            Panel(13, 6, steady, 1.2f, true);
            Panel(west.xMin + 1, west.yMin + 1, dim, 1.8f);
            Panel(east.xMin + 1, east.yMin + 1, dim, 1.8f);
            // the core never goes out; once the tapes play it wakes up
            byte heart = Zone(Glow, 0.8f, Flicker.Pulse, 0, ring);
            Lamp(LampKind.Bulb, ring + new Vector3(0f, 2.1f, -0.7f), 0f, new Vector2(1.6f, 0.3f), 4.2f, 18f, heart);
            byte awake = Zone(Glow, 1f, Flicker.Steady, Core, ring);
            Lamp(LampKind.Bulb, ring + new Vector3(0f, 2.3f, -1.0f), 0f, new Vector2(1.8f, 0.4f), 9f, 24f, awake);
        }
    }
}
