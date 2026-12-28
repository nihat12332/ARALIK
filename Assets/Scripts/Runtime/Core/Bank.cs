using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Everything that is loaded from Resources goes through here, so a level change can let go of it again.</summary>
    public static class Bank
    {
        static readonly Dictionary<string, GameObject> props = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, Material> signs = new Dictionary<string, Material>();

        public static GameObject Prop(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }
            if (!props.TryGetValue(key, out GameObject prefab) || prefab == null)
            {
                prefab = Resources.Load<GameObject>("Props/" + key);
                props[key] = prefab;
            }
            return prefab;
        }

        public static ResourceRequest PropAsync(string key) => Resources.LoadAsync<GameObject>("Props/" + key);

        public static void Keep(string key, GameObject prefab) => props[key] = prefab;

        public static bool Has(string key) => props.TryGetValue(key, out GameObject prefab) && prefab != null;

        public static Material Surface(string name)
        {
            if (!materials.TryGetValue(name, out Material material) || material == null)
            {
                material = Resources.Load<Material>("Surfaces/" + name);
                if (material == null)
                {
                    Debug.LogWarning("material missing: " + name);
                }
                materials[name] = material;
            }
            return material;
        }

        public static Texture2D Texture(string path)
        {
            if (!textures.TryGetValue(path, out Texture2D texture) || texture == null)
            {
                texture = Resources.Load<Texture2D>(path);
                textures[path] = texture;
            }
            return texture;
        }

        /// <summary>Material of a printed sign. Variant: plain, emissive or cut out.</summary>
        public static Material Sign(string image, bool emissive, bool cut = false)
        {
            string name = image + (emissive ? "|e" : cut ? "|c" : "");
            if (!signs.TryGetValue(name, out Material material) || material == null)
            {
                Texture2D texture = Texture("Signs/" + image);
                material = new Material(Surface(emissive ? "sign_e" : cut ? "sign_c" : "sign")) { name = "sign " + image };
                material.SetTexture("_BaseMap", texture);
                if (emissive)
                {
                    material.SetTexture("_EmissionMap", texture);
                    material.SetColor("_EmissionColor", Color.white * 1.8f);
                }
                material.SetTexture("_MaskMap", SignMask);
                signs[name] = material;
            }
            return material;
        }

        static Texture2D signMask;

        static Texture2D SignMask
        {
            get
            {
                if (signMask == null)
                {
                    signMask = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = "Sign mask", hideFlags = HideFlags.HideAndDontSave };
                    signMask.SetPixel(0, 0, new Color(1f, 0.62f, 0f, 1f));
                    signMask.Apply();
                }
                return signMask;
            }
        }

        static readonly Dictionary<string, Material> plain = new Dictionary<string, Material>();

        /// <summary>Untextured material for small procedural parts such as clock hands or cables.</summary>
        public static Material Plain(Color color, float roughness = 0.6f, float metallic = 0f, float glow = 0f)
        {
            string name = $"{color} {roughness:F2} {metallic:F2} {glow:F2}";
            if (!plain.TryGetValue(name, out Material material) || material == null)
            {
                material = new Material(Surface(glow > 0f ? "sign_e" : "sign")) { name = "plain" };
                var mask = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                mask.SetPixel(0, 0, new Color(1f, roughness, metallic, 1f));
                mask.Apply();
                material.SetTexture("_BaseMap", Texture2D.whiteTexture);
                material.SetTexture("_MaskMap", mask);
                material.SetColor("_BaseColor", color);
                if (glow > 0f)
                {
                    material.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                    material.SetColor("_EmissionColor", color * glow);
                }
                plain[name] = material;
            }
            return material;
        }

        static Mesh quad;

        /// <summary>Unit quad that faces +Z.</summary>
        public static Mesh Quad
        {
            get
            {
                if (quad == null)
                {
                    quad = new Mesh { name = "Sign quad", hideFlags = HideFlags.HideAndDontSave };
                    quad.SetVertices(new[]
                    {
                        new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
                    });
                    quad.SetNormals(new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward });
                    quad.SetTangents(new[] { new Vector4(-1, 0, 0, -1), new Vector4(-1, 0, 0, -1), new Vector4(-1, 0, 0, -1), new Vector4(-1, 0, 0, -1) });
                    quad.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                    quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                    Vector3 n = Vector3.Cross(quad.vertices[2] - quad.vertices[0], quad.vertices[1] - quad.vertices[0]);
                    if (n.z < 0f)
                    {
                        quad.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
                    }
                    quad.RecalculateBounds();
                }
                return quad;
            }
        }

        public static void ReleaseLevel()
        {
            props.Clear();
            textures.Clear();
            foreach (Material material in signs.Values)
            {
                if (material != null)
                {
                    Object.Destroy(material);
                }
            }
            signs.Clear();
        }
    }
}
