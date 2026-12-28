using UnityEngine;

namespace Aralik
{
    /// <summary>CPU copy of the baked light volume. Tells gameplay code how bright a place is.</summary>
    public sealed class LightField
    {
        readonly Color32[] data;
        readonly uint[] zones;
        readonly int width, height, layers, cellsX, cellsZ;
        readonly float cs, bottom, inverseHeight;

        public LightField(LevelBlueprint level, Color32[] data, int layers, Vector4 volume, uint[] zones)
        {
            this.data = data;
            this.zones = zones;
            this.layers = layers;
            cellsX = level.W;
            cellsZ = level.H;
            width = cellsX * 3;
            height = cellsZ * 3;
            cs = level.cs;
            bottom = volume.x;
            inverseHeight = volume.y;
        }

        /// <summary>Colour of the light arriving at a point with the current lamp states.</summary>
        public Vector3 Sample(Vector3 position, Vector4[] zoneLight)
        {
            int cx = Mathf.Clamp(Mathf.FloorToInt(position.x / cs), 0, cellsX - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt(position.z / cs), 0, cellsZ - 1);
            int x = Mathf.Clamp(Mathf.FloorToInt(position.x / cs * 3f), cx * 3, cx * 3 + 2);
            int z = Mathf.Clamp(Mathf.FloorToInt(position.z / cs * 3f), cz * 3, cz * 3 + 2);
            int y = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01((position.y - bottom) * inverseHeight) * (layers - 1)), 0, layers - 1);
            Color32 amount = data[x + z * width + y * width * height];
            uint packed = zones[cx + cz * cellsX];
            Vector4 sum = zoneLight[packed & 255] * Decode(amount.r)
                + zoneLight[(packed >> 8) & 255] * Decode(amount.g)
                + zoneLight[(packed >> 16) & 255] * Decode(amount.b)
                + zoneLight[(packed >> 24) & 255] * Decode(amount.a);
            return sum;
        }

        public float Brightness(Vector3 position, Vector4[] zoneLight)
        {
            Vector3 c = Sample(position, zoneLight);
            return c.x * 0.3f + c.y * 0.59f + c.z * 0.11f;
        }

        static float Decode(byte value)
        {
            float x = value / 255f;
            return x * x * 5f;
        }
    }
}
