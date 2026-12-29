using System;
using UnityEngine;

namespace Aralik
{
    public enum HurtKind : byte { Creature, Electric, Steam, Fall, Gas, Cold, Drown, Train, Void, Mind }

    public enum NoiseKind : byte { Step, Voice, Item, Door, Machine, Decoy, Impact }

    /// <summary>Eight pockets. Torch and radio are part of the equipment and take no room.</summary>
    public sealed class Bag
    {
        public struct Slot
        {
            public Item item;
            public int count;
        }

        public const int Size = 8;
        public readonly Slot[] slots = new Slot[Size];
        public int selected;
        public event Action Changed;

        public Item Held => slots[selected].item;

        public uint Mask
        {
            get
            {
                uint mask = 0;
                foreach (Slot slot in slots)
                {
                    if (slot.count > 0)
                    {
                        mask |= 1u << (int)slot.item;
                    }
                }
                return mask;
            }
        }

        public int Count(Item item)
        {
            int count = 0;
            foreach (Slot slot in slots)
            {
                count += slot.item == item ? slot.count : 0;
            }
            return count;
        }

        public bool Has(Item item) => Count(item) > 0;

        /// <summary>Returns what did not fit.</summary>
        public int Add(Item item, int amount)
        {
            int limit = Mathf.Max(1, ItemTable.Of(item).stack);
            for (int pass = 0; pass < 2 && amount > 0; pass++)
            {
                for (int i = 0; i < Size && amount > 0; i++)
                {
                    bool same = slots[i].item == item && slots[i].count > 0 && slots[i].count < limit;
                    bool empty = slots[i].count == 0;
                    if (pass == 0 ? !same : !empty)
                    {
                        continue;
                    }
                    int put = Mathf.Min(amount, limit - (empty ? 0 : slots[i].count));
                    slots[i] = new Slot { item = item, count = (empty ? 0 : slots[i].count) + put };
                    amount -= put;
                }
            }
            Changed?.Invoke();
            return amount;
        }

        public bool Remove(Item item, int amount = 1)
        {
            if (Count(item) < amount)
            {
                return false;
            }
            if (slots[selected].item == item)
            {
                amount = Reduce(selected, amount);
            }
            for (int i = 0; i < Size && amount > 0; i++)
            {
                if (slots[i].item == item)
                {
                    amount = Reduce(i, amount);
                }
            }
            Changed?.Invoke();
            return true;
        }

        int Reduce(int index, int amount)
        {
            int take = Mathf.Min(amount, slots[index].count);
            slots[index].count -= take;
            if (slots[index].count == 0)
            {
                slots[index] = default;
            }
            return amount - take;
        }

        public void Select(int index)
        {
            selected = (index % Size + Size) % Size;
            Changed?.Invoke();
        }

        public void Swap(int a, int b)
        {
            (slots[a], slots[b]) = (slots[b], slots[a]);
            Changed?.Invoke();
        }

        public void Clear()
        {
            Array.Clear(slots, 0, Size);
            Changed?.Invoke();
        }

        /// <summary>Things that only make sense inside one level are left behind.</summary>
        public void RemoveLevelItems()
        {
            foreach (Item item in new[] { Item.Key, Item.Keycard, Item.Fuse, Item.FuelCan, Item.Product, Item.Token })
            {
                int count = Count(item);
                if (count > 0)
                {
                    Remove(item, count);
                }
            }
        }

        public byte[] Pack()
        {
            var data = new byte[Size * 2 + 1];
            for (int i = 0; i < Size; i++)
            {
                data[i * 2] = (byte)slots[i].item;
                data[i * 2 + 1] = (byte)slots[i].count;
            }
            data[Size * 2] = (byte)selected;
            return data;
        }

        public void Unpack(byte[] data)
        {
            if (data == null || data.Length < Size * 2 + 1)
            {
                return;
            }
            for (int i = 0; i < Size; i++)
            {
                var item = (Item)Mathf.Clamp(data[i * 2], 0, ItemTable.Count - 1);
                slots[i] = data[i * 2 + 1] > 0 ? new Slot { item = item, count = data[i * 2 + 1] } : default;
            }
            selected = Mathf.Clamp(data[Size * 2], 0, Size - 1);
            Changed?.Invoke();
        }
    }

    /// <summary>Body and mind of the local player.</summary>
    public sealed class Vitals
    {
        public float hp = 100f;
        public float stamina = 100f;
        public float sanity = 100f;
        public float breath = 100f;
        public float battery = 100f;
        public float bleed;                 // seconds left while down
        public PlayerStatus status;
        public float lastHurt = -100f;
        public HurtKind lastKind;
        public bool exhausted;

        /// <summary>0 calm, 1 falling apart.</summary>
        public float Unease => Mathf.Clamp01((78f - sanity) / 78f);

        public void Reset()
        {
            hp = 100f;
            stamina = 100f;
            breath = 100f;
            sanity = Mathf.Max(sanity, 70f);
            status = PlayerStatus.Alive;
            exhausted = false;
        }
    }
}
