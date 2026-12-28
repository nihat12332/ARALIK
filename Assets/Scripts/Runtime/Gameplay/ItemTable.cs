using UnityEngine;

namespace Aralik
{
    public struct ItemInfo
    {
        public Item item;
        public string prop;         // model
        public string key;          // localisation key
        public int stack;
        public float scale;         // slightly enlarged in the world so small things stay visible
        public bool usable;
        public bool hold;           // stays in the hand while used
        public Vector3 handAngles;
        public float handScale;
        public Grip grip;
        public float gripAt;        // share of the height where the fingers close
    }

    public static class ItemTable
    {
        static ItemInfo Make(Item item, string prop, int stack, float scale = 1f, bool usable = false, bool hold = false,
            Grip grip = Grip.Palm, float gripAt = 0.5f, float hand = 1f, float ax = 0f, float ay = 0f, float az = 0f) => new ItemInfo
        {
            item = item, prop = prop, key = "item." + item.ToString().ToLowerInvariant(), stack = stack, scale = scale,
            usable = usable, hold = hold, grip = grip, gripAt = gripAt, handScale = hand, handAngles = new Vector3(ax, ay, az),
        };

        static readonly ItemInfo[] table =
        {
            Make(Item.None, "", 0),
            Make(Item.Flashlight, "fener", 1, 1.25f),
            Make(Item.Battery, "pil", 6, 1.9f, true, false, Grip.Palm, 0f, 1.5f, 0f, 30f, 82f),
            Make(Item.MedKit, "ilkyardim", 2, 1f, true, false, Grip.Palm, 0f, 0.72f, -12f, 200f, 0f),
            Make(Item.Bandage, "bandaj", 4, 1.3f, true, false, Grip.Palm, 0f, 1.1f, 0f, 20f, 0f),
            Make(Item.Pills, "hap", 4, 1.35f, true, false, Grip.Can, 0.45f, 1f, 8f, 190f, 6f),
            Make(Item.Thermos, "termos", 2, 1f, true, false, Grip.Can, 0.42f, 0.8f, 6f, 200f, 8f),
            Make(Item.Spray, "sprey", 1, 1f, true, true, Grip.Can, 0.5f, 1f, 10f, 200f, 4f),
            Make(Item.GlowStick, "cubuk", 6, 1.35f, true, false, Grip.Stick, 0.25f, 1.15f, 10f, 0f, -34f),
            Make(Item.AlarmClock, "calar_saat", 3, 1f, true, false, Grip.Palm, 0f, 0.8f, -6f, 15f, 0f),
            Make(Item.Crowbar, "levye", 1, 1f, false, true, Grip.Stick, 0.24f, 1f, 34f, 80f, -10f),
            Make(Item.Cutters, "makas", 1, 1f, false, true, Grip.Stick, 0.2f, 0.9f, 12f, 8f, -30f),
            Make(Item.Wrench, "boru_anahtari", 1, 1f, false, true, Grip.Stick, 0.26f, 1f, 30f, 90f, -10f),
            Make(Item.Fuse, "sigorta", 6, 1.25f, false, false, Grip.Palm, 0f, 0.8f, 0f, 70f, 0f),
            Make(Item.FuelCan, "bidon", 1, 1f, false, true, Grip.Handle, 0.94f, 0.72f, 8f, 6f, 0f),
            Make(Item.Key, "anahtar", 3, 1.9f, false, false, Grip.Palm, 0f, 1.5f, -8f, 60f, 0f),
            Make(Item.Keycard, "kart", 3, 1.3f, false, false, Grip.Palm, 0f, 1f, -14f, 200f, 0f),
            Make(Item.Radio, "telsiz", 1, 1f, false, false, Grip.Can, 0.35f, 0.85f, 6f, 190f, 6f),
            Make(Item.Mask, "maske", 1, 1.6f, true, false, Grip.Palm, 0f, 0.8f, -62f, 180f, 0f),
            Make(Item.Product, "mal_corba", 8, 1f, false, false, Grip.Can, 0.5f, 1f, 6f, 200f, 6f),
            Make(Item.Token, "jeton", 9, 2.2f, false, false, Grip.Palm, 0f, 1.6f, -10f, 0f, 0f),
            Make(Item.LifeVest, "can_yelegi", 1, 1f, true, false, Grip.Handle, 0.95f, 0.62f, 12f, 186f, 0f),
            Make(Item.Lighter, "cakmak", 1, 1.4f, true, true, Grip.Can, -0.35f, 1.35f, 0f, 20f, 0f),
        };

        public static ItemInfo Of(Item item) => table[(int)item];
        public static int Count => table.Length;
    }
}
