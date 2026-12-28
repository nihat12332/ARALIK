using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Deterministic generator shared by every peer. Level data must never use UnityEngine.Random.</summary>
    public sealed class Rng
    {
        ulong state;

        public Rng(ulong seed)
        {
            state = seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL;
            U64();
        }

        public ulong U64()
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public float Value => (U64() >> 40) * (1f / 16777216f);

        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                return minInclusive;
            }
            return minInclusive + (int)(U64() % (ulong)(maxExclusive - minInclusive));
        }

        public float Range(float min, float max) => min + (max - min) * Value;

        public bool Chance(float probability) => Value < probability;

        public T Pick<T>(IList<T> list) => list[Range(0, list.Count)];

        public T Take<T>(List<T> list)
        {
            int index = Range(0, list.Count);
            T value = list[index];
            list.RemoveAt(index);
            return value;
        }

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        public Vector2 InsideCircle()
        {
            float angle = Value * Mathf.PI * 2f;
            float radius = Mathf.Sqrt(Value);
            return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        public Rng Fork(ulong salt) => new Rng(U64() ^ (salt * 0x9E3779B97F4A7C15UL));
    }
}
