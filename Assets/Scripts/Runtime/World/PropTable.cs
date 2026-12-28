using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Aralik
{
    public sealed class PropInfo
    {
        public string key;
        public Vector3 size;        // x width, y height, z depth
        public float opacity = 1f;
        public ushort index;
        public bool collide = true;
    }

    /// <summary>Real sizes of the processed models. Pure data, so generators can run without loading prefabs.</summary>
    public static class PropTable
    {
        static readonly Dictionary<string, PropInfo> byKey = new Dictionary<string, PropInfo>();
        static readonly List<PropInfo> list = new List<PropInfo>();

        public static int Count => list.Count;

        public static void Load(string source)
        {
            byKey.Clear();
            list.Clear();
            Add(new PropInfo { key = "", size = Vector3.zero });
            foreach (string line in source.Split('\n'))
            {
                string[] parts = line.Trim().Split(' ');
                if (parts.Length < 5)
                {
                    continue;
                }
                float F(int i) => float.Parse(parts[i], CultureInfo.InvariantCulture);
                Add(new PropInfo
                {
                    key = parts[0],
                    size = new Vector3(F(1), F(2), F(3)),
                    opacity = F(4),
                    collide = parts.Length < 6 || parts[5] != "0",
                });
            }
        }

        static void Add(PropInfo info)
        {
            info.index = (ushort)list.Count;
            byKey[info.key] = info;
            list.Add(info);
        }

        public static bool Has(string key) => byKey.ContainsKey(key);

        public static PropInfo Get(string key)
        {
            if (key != null && byKey.TryGetValue(key, out PropInfo info))
            {
                return info;
            }
            return list.Count > 0 ? list[0] : new PropInfo { key = "" };
        }

        public static PropInfo Get(int index) => list[Mathf.Clamp(index, 0, list.Count - 1)];

        public static void EnsureLoaded()
        {
            if (list.Count == 0)
            {
                TextAsset asset = Resources.Load<TextAsset>("props");
                Load(asset != null ? asset.text : "");
            }
        }
    }
}
