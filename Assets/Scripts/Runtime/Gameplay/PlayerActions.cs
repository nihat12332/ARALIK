using System;
using UnityEngine;

namespace Aralik
{
    /// <summary>Hands of the local player: pointing at things, using items, giving, throwing and marking.</summary>
    public sealed partial class LocalPlayer
    {
        public EntityView lookEntity;
        public LooseView lookLoose;
        public PlayerInfo lookPlayer;
        float hold;
        bool holdDone;
        float useTime;
        Item using_;
        const int Reachable = (1 << 8) | (1 << 9) | (1 << 10) | (1 << 11) | (1 << 13);

        void Actions(float delta)
        {
            if (vitals.status == PlayerStatus.Down)
            {
                Game.I.ui.Prompt(bag.Has(Item.MedKit) || bag.Has(Item.Bandage) ? Loc.T("prompt.selfaid") : "", true);
                return;
            }
            Point();
            Reach(delta);
            if (bot != null)
            {
                return;
            }
            if (Controls.Torch.WasPressedThisFrame())
            {
                torchOn = !torchOn;
                Sfx.Flat("torch", 0.7f);
                Game.I.Stats.torchUsed |= torchOn;
            }
            if (Controls.Reload.WasPressedThisFrame())
            {
                Reload();
            }
            for (int i = 0; i < Controls.Slots.Length; i++)
            {
                if (Controls.Slots[i].WasPressedThisFrame())
                {
                    bag.Select(i);
                }
            }
            if (Controls.NextSlot.WasPressedThisFrame())
            {
                bag.Select(bag.selected + 1);
            }
            if (Controls.PreviousSlot.WasPressedThisFrame())
            {
                bag.Select(bag.selected - 1);
            }
            if (Controls.Drop.WasPressedThisFrame())
            {
                DropHeld();
            }
            if (Controls.Throw.WasPressedThisFrame())
            {
                ThrowHeld();
            }
            if (Controls.Mark.WasPressedThisFrame())
            {
                Ping();
            }
            UseHeld(delta);
        }

        // ------------------------------------------------------------------ interaction

        void Point()
        {
            lookEntity = null;
            lookLoose = null;
            lookPlayer = null;
            if (hiding != null)
            {
                return;
            }
            Ray ray = new Ray(Eye, Aim);
            if (!Probe(ray, 0f))
            {
                Probe(ray, 0.13f);
            }
        }

        static readonly RaycastHit[] hits = new RaycastHit[16];

        bool Probe(Ray ray, float radius)
        {
            const float far = 3.6f;
            int count = radius > 0f
                ? Physics.SphereCastNonAlloc(ray, radius, hits, far, Reachable, QueryTriggerInteraction.Collide)
                : Physics.RaycastNonAlloc(ray, hits, far, Reachable, QueryTriggerInteraction.Collide);
            Array.Sort(hits, 0, count, Order.Instance);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider.transform.IsChildOf(transform))
                {
                    continue;
                }
                var entity = hit.collider.GetComponentInParent<EntityView>();
                if (radius > 0f && Behind(ray.origin, hit, entity))
                {
                    continue;
                }
                if (entity != null && hit.distance <= entity.Reach && entity.Usable)
                {
                    lookEntity = entity;
                    return true;
                }
                var thing = hit.collider.GetComponentInParent<LooseView>();
                if (thing != null && hit.distance < 2.6f)
                {
                    lookLoose = thing;
                    return true;
                }
                var avatar = hit.collider.GetComponentInParent<PlayerAvatar>();
                if (avatar != null && hit.distance < 2.6f)
                {
                    lookPlayer = avatar.info;
                    return true;
                }
                if (!hit.collider.isTrigger && radius <= 0f && hit.distance > 0f)
                {
                    return false;       // something solid is in the way
                }
            }
            return false;
        }

        /// <summary>The wide probe must not reach through walls.</summary>
        static bool Behind(Vector3 eye, RaycastHit hit, EntityView entity)
        {
            Vector3 spot = hit.distance > 0f ? hit.point : entity != null ? entity.transform.position + Vector3.up * 0.2f : hit.collider.bounds.center;
            return Physics.Linecast(eye, spot, out RaycastHit wall, 1 << 8, QueryTriggerInteraction.Ignore)
                && wall.collider != hit.collider && wall.distance < Vector3.Distance(eye, spot) - 0.3f;
        }

        sealed class Order : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly Order Instance = new Order();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        void Reach(float delta)
        {
            string prompt = "";
            bool possible = true;
            float need = 0f;
            Action act = null;
            if (hiding != null)
            {
                prompt = Loc.T("prompt.leave");
                act = LeaveHiding;
            }
            else if (lookPlayer != null)
            {
                if (lookPlayer.status == PlayerStatus.Down)
                {
                    prompt = Loc.T("prompt.revive", lookPlayer.name);
                    need = bag.Has(Item.MedKit) ? 2.6f : 5f;
                    byte target = lookPlayer.id;
                    act = () =>
                    {
                        Net.Revive(target);
                        Save.Data.revives++;
                        Save.Achieve("medic");
                    };
                }
                else if (bag.Held != Item.None && lookPlayer.status == PlayerStatus.Alive)
                {
                    prompt = Loc.T("prompt.give", Controls.Name(Controls.Drop), Loc.T(ItemTable.Of(bag.Held).key), lookPlayer.name);
                    possible = false;
                }
            }
            else if (lookEntity != null)
            {
                prompt = lookEntity.Prompt(this, out possible, out need);
                EntityView entity = lookEntity;
                act = () => entity.Use(this);
            }
            else if (lookLoose != null)
            {
                prompt = Loc.T("prompt.take", lookLoose.Label);
                int id = lookLoose.data.id;
                bool room = Fits(lookLoose.data.item);
                possible = room;
                if (!room)
                {
                    prompt = Loc.T("prompt.full");
                }
                act = () => Net.TakeLoose(id);
            }
            Game.I.ui?.Prompt(prompt, possible);
            bool key = bot == null ? Controls.Interact.IsPressed() : botUse;
            bool fresh = bot == null ? Controls.Interact.WasPressedThisFrame() : botUse && !botHeld;
            botHeld = botUse;
            if (!key || act == null || !possible)
            {
                hold = 0f;
                holdDone = false;
                helping = false;
                if (useTime <= 0f)
                {
                    Game.I.ui?.Progress(0f);
                }
                return;
            }
            if (need <= 0.01f)
            {
                if (fresh)
                {
                    act();
                }
                return;
            }
            if (holdDone)
            {
                return;
            }
            helping = true;
            hold += delta / need;
            Game.I.ui?.Progress(hold);
            if (hold >= 1f)
            {
                hold = 0f;
                holdDone = true;
                helping = false;
                Game.I.ui?.Progress(0f);
                act();
            }
        }

        public bool botUse;
        bool botHeld;

        bool Fits(Item item)
        {
            foreach (Bag.Slot slot in bag.slots)
            {
                if (slot.count == 0 || (slot.item == item && slot.count < ItemTable.Of(item).stack))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Items handed out by the host. What does not fit falls to the ground.</summary>
        public void Receive(Item item, int amount)
        {
            int left = bag.Add(item, amount);
            if (left < amount)
            {
                Sfx.Flat("pickup", 0.8f);
                Game.I.ui?.Toast("toast.got", "@" + ItemTable.Of(item).key, amount - left > 1 ? "x" + (amount - left) : "");
            }
            if (left > 0)
            {
                Net.DropItem(item, left, GroundBelow(transform.position + transform.forward * 0.5f + Vector3.up * 0.5f), 0f, 0);
                Game.I.ui?.Toast("toast.full");
            }
        }

        // ------------------------------------------------------------------ items

        public void Reload()
        {
            if (vitals.battery > 92f)
            {
                return;
            }
            if (bag.Remove(Item.Battery))
            {
                vitals.battery = Mathf.Min(100f, vitals.battery + 70f);
                Sfx.Flat("battery", 0.8f);
                Net?.MakeNoise(transform.position, 3f, NoiseKind.Item);
            }
            else
            {
                Game.I.ui?.Toast("toast.nobattery");
            }
        }

        float UseLength(Item item)
        {
            switch (item)
            {
                case Item.MedKit: return 3.2f;
                case Item.Bandage: return 1.8f;
                case Item.Pills: return 0.9f;
                case Item.Thermos: return 1.6f;
                default: return 0f;
            }
        }

        void UseHeld(float delta)
        {
            Item item = bag.Held;
            if (!Controls.Use.IsPressed() || item == Item.None || !ItemTable.Of(item).usable)
            {
                if (useTime > 0f)
                {
                    useTime = 0f;
                    Game.I.ui?.Progress(0f);
                }
                return;
            }
            float length = UseLength(item);
            if (length <= 0f)
            {
                if (Controls.Use.WasPressedThisFrame())
                {
                    Instant(item);
                }
                return;
            }
            if (using_ != item)
            {
                using_ = item;
                useTime = 0f;
            }
            if (Controls.Use.WasPressedThisFrame())
            {
                Sfx.Flat(item == Item.Pills ? "pills" : item == Item.Thermos ? "drink" : "cloth", 0.7f);
                useTime = 0.0001f;
            }
            if (useTime <= 0f)
            {
                return;
            }
            useTime += delta;
            Game.I.ui?.Progress(useTime / length);
            if (useTime >= length)
            {
                useTime = 0f;
                Game.I.ui?.Progress(0f);
                Consume(item);
            }
        }

        public void Consume(Item item)
        {
            if (!bag.Remove(item))
            {
                return;
            }
            switch (item)
            {
                case Item.MedKit: vitals.hp = Mathf.Min(100f, vitals.hp + 75f); break;
                case Item.Bandage: vitals.hp = Mathf.Min(100f, vitals.hp + 32f); break;
                case Item.Pills: vitals.sanity = Mathf.Min(100f, vitals.sanity + 42f); break;
                case Item.Thermos:
                    vitals.stamina = 100f;
                    vitals.exhausted = false;
                    vitals.sanity = Mathf.Min(100f, vitals.sanity + 16f);
                    vitals.hp = Mathf.Min(100f, vitals.hp + 8f);
                    break;
            }
        }

        void Instant(Item item)
        {
            switch (item)
            {
                case Item.Battery: Reload(); break;
                case Item.Spray: Spray(); break;
                case Item.GlowStick:
                case Item.AlarmClock: ThrowHeld(); break;
                case Item.Mask:
                    masked = !masked && maskLeft > 1f;
                    Sfx.Flat("cloth", 0.7f);
                    break;
                case Item.LifeVest:
                    vested = !vested;
                    Sfx.Flat("cloth", 0.7f);
                    break;
                case Item.Lighter:
                    lighter = !lighter;
                    Sfx.Flat("lighter", 0.8f);
                    hands.Refresh();
                    break;
            }
        }

        void Spray()
        {
            if (Physics.Raycast(Eye, Aim, out RaycastHit hit, 2.8f, 1 << 8, QueryTriggerInteraction.Ignore))
            {
                Sfx.At("spray", hit.point, 0.8f, 14f);
                Net.PlaceMark(hit.point, hit.normal, 1);
                Net.MakeNoise(transform.position, 4f, NoiseKind.Item);
            }
        }

        /// <summary>Short lived pointer everybody in the team can see.</summary>
        void Ping()
        {
            if (Physics.Raycast(Eye, Aim, out RaycastHit hit, 40f, Solid, QueryTriggerInteraction.Ignore))
            {
                Net.PlaceMark(hit.point, hit.normal, 0);
            }
        }

        /// <summary>Bag screen: use or drop the selected item without the key.</summary>
        public void UseNow()
        {
            Item item = bag.Held;
            if (UseLength(item) > 0f)
            {
                Consume(item);
            }
            else if (ItemTable.Of(item).usable)
            {
                Instant(item);
            }
        }

        public void DropOne()
        {
            lookPlayer = null;
            DropHeld();
        }

        void DropHeld()
        {
            Item item = bag.Held;
            if (item == Item.None)
            {
                return;
            }
            if (lookPlayer != null && lookPlayer.status == PlayerStatus.Alive)
            {
                if (bag.Remove(item))
                {
                    Net.HandOver(lookPlayer.id, item, 1);
                    Sfx.Flat("cloth", 0.6f);
                }
                return;
            }
            if (bag.Remove(item))
            {
                Vector3 front = Eye + Vector3.ProjectOnPlane(Aim, Vector3.up).normalized * 0.7f;
                if (Physics.Linecast(Eye, front, out RaycastHit wall, 1 << 8))
                {
                    front = wall.point + wall.normal * 0.2f;
                }
                Net.DropItem(item, 1, GroundBelow(front), UnityEngine.Random.value * 360f, 0);
                Sfx.Flat("drop", 0.6f);
            }
        }

        void ThrowHeld()
        {
            Item item = bag.Held;
            if (item == Item.None || !bag.Remove(item))
            {
                return;
            }
            Vector3 landing = Trajectory(Eye + Aim * 0.3f, Aim * 11f + Vector3.up * 2.2f, out float time);
            byte mode = item == Item.AlarmClock || item == Item.GlowStick ? (byte)1 : (byte)0;
            Net.DropItem(item, 1, landing, UnityEngine.Random.value * 360f, mode);
            Sfx.Flat("throw", 0.7f);
            Game.I.Later(time, () =>
            {
                Sfx.At("impact", landing, 0.9f, 22f);
                Net?.MakeNoise(landing, item == Item.GlowStick ? 5f : 13f, item == Item.AlarmClock ? NoiseKind.Item : NoiseKind.Decoy);
            });
        }

        Vector3 Trajectory(Vector3 position, Vector3 speed, out float time)
        {
            time = 0f;
            const float step = 0.03f;
            int bounces = 0;
            for (int i = 0; i < 160; i++)
            {
                Vector3 next = position + speed * step;
                speed += Vector3.down * (13f * step);
                time += step;
                if (Physics.Linecast(position, next, out RaycastHit hit, (1 << 8) | (1 << 9), QueryTriggerInteraction.Ignore))
                {
                    if (hit.normal.y > 0.6f)
                    {
                        return hit.point + Vector3.up * 0.01f;
                    }
                    position = hit.point + hit.normal * 0.06f;
                    speed = Vector3.Reflect(speed, hit.normal) * 0.32f;
                    if (++bounces > 5)
                    {
                        break;
                    }
                    continue;
                }
                position = next;
            }
            return GroundBelow(position);
        }
    }
}
