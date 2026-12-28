using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Bookcase in front of an opening. State 1 = pushed aside.</summary>
    public sealed class BookcaseView : EntityView
    {
        Transform shelf;
        float slide, target;

        protected override void Setup() => shelf = Model(def.prop)?.transform;

        protected override void Apply(bool instant)
        {
            target = state == 1 ? 1f : 0f;
            runtime.nav?.SetEdge(def.x, def.z, def.dir, state == 1 ? (byte)0 : (byte)2);
            if (instant)
            {
                slide = target;
                Place();
            }
            else
            {
                Sfx.At("passage", transform.position + Vector3.up, 1f, 26f);
            }
        }

        void Place()
        {
            if (shelf == null)
            {
                return;
            }
            Vector3 along = (def.dir & 1) == 0 ? Vector3.forward : Vector3.right;
            shelf.position = transform.position + along * (def.a * 1.46f * Mathf.SmoothStep(0f, 1f, slide));
            runtime.occlusion?.SetBlocked(def.x, def.z, def.dir, slide < 0.02f);
        }

        void Update()
        {
            if (Mathf.Abs(slide - target) > 0.001f)
            {
                slide = Mathf.MoveTowards(slide, target, Time.deltaTime * 0.55f);
                Place();
            }
        }

        public override bool Usable => state == 0;

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = true;
            hold = 1.6f;
            return Loc.T("use.bookcase");
        }
    }

    /// <summary>Inside of a closet that has a twin somewhere else. Once its door is shut, the two are the same place.</summary>
    public sealed class PortalView : EntityView
    {
        static int arrived = -1;
        float inside;

        protected override void Setup() { }

        void Update()
        {
            LocalPlayer player = LocalPlayer.I;
            if (player == null || Net == null || !player.Alive)
            {
                return;
            }
            Vector3 local = transform.InverseTransformPoint(player.transform.position);
            float half = Level.cs * 0.5f - 0.12f;
            bool here = Mathf.Abs(local.x) < half && Mathf.Abs(local.z) < half && Mathf.Abs(local.y) < 1f;
            if (!here)
            {
                inside = 0f;
                if (arrived == def.id)
                {
                    arrived = -1;
                }
                return;
            }
            inside = Net.Get(def.c) == DoorView.Closed && arrived != def.id ? inside + Time.deltaTime : 0f;
            if (inside < 0.9f)
            {
                return;
            }
            inside = 0f;
            EntityDef other = Level.Entity(def.b);
            if (other == null)
            {
                return;
            }
            arrived = other.id;
            float turn = other.yaw - def.yaw;
            Vector3 target = other.pos + Quaternion.Euler(0f, turn, 0f) * (player.transform.position - def.pos);
            player.Teleport(target, player.yaw + turn);
            Game.I.feelings?.Ripple(0.35f);
            Sfx.Flat("electric_drop", 0.25f);
            Save.Achieve("wrong_door");
        }

        public override bool Usable => false;
    }

    /// <summary>Portrait whose picture changes while nobody looks at it.</summary>
    public sealed class PortraitView : EntityView
    {
        MeshRenderer picture;
        int shownPicture;
        float next;

        protected override void Setup()
        {
            GameObject frame = Model(def.prop, null, false);
            if (frame != null)
            {
                frame.transform.localScale = Vector3.one * def.scale;
            }
            shownPicture = def.a;
            GameObject canvas = Part("Picture", Bank.Quad, Bank.Sign("portre_" + shownPicture, false));
            canvas.transform.localPosition = new Vector3(0f, 0.35f * def.scale, 0.02f);
            canvas.transform.localScale = new Vector3(0.36f * def.scale, 0.56f * def.scale, 1f);
            picture = canvas.GetComponent<MeshRenderer>();
            Trigger(new Vector3(0f, 0.35f * def.scale, 0.06f), new Vector3(0.6f, 0.9f, 0.2f));
            next = 6f + def.id % 5;
        }

        void Update()
        {
            next -= Time.deltaTime;
            if (next > 0f || LocalPlayer.I == null)
            {
                return;
            }
            Vector3 to = transform.position - LocalPlayer.I.Eye;
            if (to.magnitude < 14f && Vector3.Angle(LocalPlayer.I.Aim, to) < 58f)
            {
                return;
            }
            next = Random.Range(9f, 24f);
            shownPicture = shownPicture % 19 + 1;
            picture.sharedMaterial = Bank.Sign("portre_" + shownPicture, false);
        }

        public override string Prompt(LocalPlayer player, out bool possible, out float hold)
        {
            possible = true;
            hold = 0.8f;
            return Loc.T("use.portrait");
        }
    }

    /// <summary>Furniture that is only there some of the time. a: 0 a whole row of shelves between two aisles, 1 a cooler across one, 2 a hedge.</summary>
    public sealed class AisleView : EntityView
    {
        readonly List<GameObject> models = new List<GameObject>();
        bool placed;

        protected override void Setup()
        {
            for (int i = 0; i < (def.a == 1 ? 1 : 2); i++)
            {
                GameObject model = Model(def.prop);
                if (model == null)
                {
                    continue;
                }
                if (def.a == 0)
                {
                    model.transform.localPosition = new Vector3(0f, 0f, (i == 0 ? -1f : 1f) * (GenMarket.ShelfLength * 0.5f + 0.02f));
                }
                else if (def.a == 2)
                {
                    model.transform.localPosition = new Vector3((i == 0 ? -1f : 1f) * Level.cs * 0.255f, 0f, 0f);
                }
                models.Add(model);
            }
        }

        protected override void Apply(bool instant)
        {
            bool there = state == 1;
            foreach (GameObject model in models)
            {
                model.SetActive(there);
            }
            if (there == placed)
            {
                return;
            }
            placed = there;
            int reach = def.a == 0 ? 1 : 0;
            for (int k = -reach; k <= reach; k++)
            {
                int x = def.x + ((def.dir & 1) == 1 ? k : 0);
                int z = def.z + ((def.dir & 1) == 0 ? k : 0);
                runtime.nav?.SetEdge(x, z, def.dir, there ? (byte)2 : (byte)0);
                runtime.nav?.Strip(x, z, def.dir, there);
                runtime.occlusion?.SetLow(x, z, def.dir, there ? def.a == 0 ? 1.4f : def.a == 1 ? 2f : 1.1f : 0f);
            }
            if (!instant)
            {
                Sfx.At("wall_shift", transform.position + Vector3.up, 0.7f, 30f);
            }
        }

        public override bool VisibleIn(bool[] cells)
        {
            for (int k = -1; k <= 1; k++)
            {
                Vector3 along = (def.a == 0 ? Vector3.forward : Vector3.zero) * (k * Level.cs);
                Vector3 side = LevelBlueprint.DirVector(def.dir) * 0.3f;
                if (cells[Level.IndexOf(def.pos + along + side)] || cells[Level.IndexOf(def.pos + along - side)])
                {
                    return true;
                }
            }
            return false;
        }

        public override bool Usable => false;
    }
}
