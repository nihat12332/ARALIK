using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik.EditorServer
{
    /// <summary>Creates materials and prefabs from the imported art. Safe to run again at any time.</summary>
    public static class ContentBuilder
    {
        const string Materials = "Assets/Art/Materials";
        static readonly Dictionary<string, float> Tiles = new Dictionary<string, float>
        {
            { "ofis_duvar", 2.4f }, { "ofis_hali", 1.5f }, { "ofis_tavan", 3.6f }, { "beton_duvar", 3f },
            { "beton_panel", 3f }, { "garaj_zemin", 3f }, { "beton_kirli", 3f }, { "beton_koyu", 3f }, { "siva", 2.4f },
            { "siva_dokuk", 2.5f }, { "asfalt", 3f }, { "pas", 1.5f }, { "metal_boyali", 1.5f }, { "metal_eski", 1.5f },
            { "baklava_sac", 1.2f }, { "tugla", 2.1f }, { "fayans", 1.8f }, { "fayans_kirli", 1.8f },
            { "fayans_buyuk", 1.6f }, { "otel_duvar", 1.2f }, { "koyu_ahsap", 1.5f }, { "otel_hali", 1.6f },
            { "parke", 2.4f }, { "parke_acik", 2f }, { "market_zemin", 2.4f }, { "metro_fayans", 1.8f },
            { "mozaik", 1.5f }, { "balast", 2f }, { "kaldirim", 2.4f }, { "cim", 2.5f }, { "cephe", 1.92f },
            { "cati", 2f }, { "ic_duvar", 2f }, { "deri", 1f }, { "cuval", 1f }, { "kadife", 1f },
        };

        static readonly Dictionary<string, float> Metal = new Dictionary<string, float>
        {
            { "pas", 0.25f }, { "metal_boyali", 0.2f }, { "metal_eski", 0.45f }, { "baklava_sac", 0.5f },
        };

        static readonly HashSet<string> Soft = new HashSet<string>
        {
            "ofis_hali", "otel_hali", "kadife", "cuval", "cim", "balast",
        };

        public static string All()
        {
            var report = new StringBuilder();
            report.AppendLine(Surfaces());
            report.AppendLine(Globals());
            report.AppendLine(Props(false));
            report.AppendLine(Characters());
            return report.ToString();
        }

        static Texture2D Load(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        static Material Get(string path, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                throw new Exception("shader missing " + shaderName);
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            return material;
        }

        public static string Surfaces()
        {
            int count = 0;
            foreach (KeyValuePair<string, float> item in Tiles)
            {
                Texture2D color = Load($"Assets/Art/Surfaces/{item.Key}_B.png");
                Texture2D bump = Load($"Assets/Art/Surfaces/{item.Key}_N.png");
                if (color == null || bump == null)
                {
                    Debug.LogWarning("surface texture missing " + item.Key);
                    continue;
                }
                foreach (bool volume in new[] { false, true })
                {
                    Material material = Get($"Assets/Resources/Surfaces/{item.Key}{(volume ? "_v" : "")}.mat", "Aralik/Surface");
                    material.SetTexture("_BaseMap", color);
                    material.SetTexture("_BumpMap", bump);
                    material.SetFloat("_Tile", item.Value);
                    material.SetFloat("_Metallic", Metal.TryGetValue(item.Key, out float metal) ? metal : 0f);
                    material.SetFloat("_Soak", Soft.Contains(item.Key) ? 1f : 0f);
                    material.SetFloat("_Volume", volume ? 1f : 0f);
                    if (volume)
                    {
                        material.EnableKeyword("_VOLUME");
                    }
                    else
                    {
                        material.DisableKeyword("_VOLUME");
                    }
                    EditorUtility.SetDirty(material);
                }
                count++;
            }
            AssetDatabase.SaveAssets();
            return $"surfaces {count}";
        }

        public static string Globals()
        {
            Material glow = Get("Assets/Resources/Surfaces/glow.mat", "Aralik/Glow");
            EditorUtility.SetDirty(glow);
            Material stain = Get("Assets/Resources/Surfaces/stain.mat", "Aralik/Stain");
            stain.SetTexture("_BaseMap", Load("Assets/Resources/Global/stains.png"));
            EditorUtility.SetDirty(stain);
            Material glass = Get("Assets/Resources/Surfaces/glass.mat", "Aralik/Glass");
            EditorUtility.SetDirty(glass);
            Material water = Get("Assets/Resources/Surfaces/water.mat", "Aralik/Water");
            water.SetTexture("_BumpMap", Load("Assets/Resources/Global/water_n.png"));
            EditorUtility.SetDirty(water);
            Material smoke = Get("Assets/Resources/Surfaces/smoke.mat", "Aralik/Particle");
            smoke.SetTexture("_BaseMap", Load("Assets/Resources/Global/smoke.png"));
            EditorUtility.SetDirty(smoke);
            Material spark = Get("Assets/Resources/Surfaces/spark.mat", "Aralik/Particle");
            spark.SetTexture("_BaseMap", Load("Assets/Resources/Global/dot.png"));
            spark.SetFloat("_Lit", 0f);
            spark.SetFloat("_Soft", 0f);
            spark.SetFloat("_DstBlend", (float)BlendMode.One);
            EditorUtility.SetDirty(spark);
            Material dust = Get("Assets/Resources/Surfaces/dust.mat", "Aralik/Particle");
            dust.SetTexture("_BaseMap", Load("Assets/Resources/Global/dot.png"));
            dust.SetFloat("_Soft", 0.1f);
            EditorUtility.SetDirty(dust);
            Material sky = Get("Assets/Resources/Surfaces/sky.mat", "Aralik/Sky");
            EditorUtility.SetDirty(sky);
            Get("Assets/Resources/Surfaces/air.mat", "Hidden/Aralik/Atmosphere");
            Get("Assets/Resources/Surfaces/screen.mat", "Hidden/Aralik/Screen");
            Material sign = Get("Assets/Resources/Surfaces/sign.mat", "Aralik/Prop");
            sign.enableInstancing = true;
            EditorUtility.SetDirty(sign);
            Material signLit = Get("Assets/Resources/Surfaces/sign_e.mat", "Aralik/Prop");
            signLit.EnableKeyword("_EMISSION");
            signLit.SetFloat("_Emissive", 1f);
            EditorUtility.SetDirty(signLit);
            Material cut = Get("Assets/Resources/Surfaces/sign_c.mat", "Aralik/Prop");
            cut.EnableKeyword("_ALPHATEST_ON");
            cut.SetFloat("_AlphaClip", 1f);
            cut.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(cut);
            AssetDatabase.SaveAssets();
            return "globals ok";
        }

        static Material PropMaterial(string key, bool alpha)
        {
            string folder = $"Assets/Art/Props/{key}/{key}";
            Material material = Get($"{Materials}/Props/{key}.mat", "Aralik/Prop");
            material.SetTexture("_BaseMap", Load(folder + "_B.png"));
            material.SetTexture("_BumpMap", Load(folder + "_N.png"));
            material.SetTexture("_MaskMap", Load(folder + "_M.png"));
            Texture2D glow = Load(folder + "_E.png");
            material.SetTexture("_EmissionMap", glow);
            Toggle(material, "_EMISSION", "_Emissive", glow != null);
            Toggle(material, "_ALPHATEST_ON", "_AlphaClip", alpha);
            material.SetColor("_EmissionColor", Color.white * 2.6f);
            material.SetFloat("_Cull", alpha ? 0f : 2f);
            material.SetFloat("_Sway", key == "agac" ? 1f : key == "calilik" ? 0.5f : 0f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static void Toggle(Material material, string keyword, string property, bool on)
        {
            material.SetFloat(property, on ? 1f : 0f);
            if (on)
            {
                material.EnableKeyword(keyword);
            }
            else
            {
                material.DisableKeyword(keyword);
            }
        }

        /// <summary>One prefab with an LOD group per model folder.</summary>
        public static string Props(bool force)
        {
            var alphaKeys = new HashSet<string>(File.ReadAllLines("Assets/Art/Props/alpha.txt").Where(l => l.Length > 0));
            Material glass = Get("Assets/Resources/Surfaces/glass.mat", "Aralik/Glass");
            Directory.CreateDirectory("Assets/Resources/Props");
            int made = 0;
            int kept = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string directory in Directory.GetDirectories("Assets/Art/Props").OrderBy(d => d))
                {
                    string key = Path.GetFileName(directory);
                    string model = $"Assets/Art/Props/{key}/{key}.fbx";
                    string prefab = $"Assets/Resources/Props/{key}.prefab";
                    if (!File.Exists(model))
                    {
                        continue;
                    }
                    if (!force && File.Exists(prefab) && File.GetLastWriteTimeUtc(prefab) > File.GetLastWriteTimeUtc(model))
                    {
                        kept++;
                        continue;
                    }
                    try
                    {
                        MakeProp(key, model, prefab, alphaKeys.Contains(key), glass);
                        made++;
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"{key}: {e.Message}");
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.SaveAssets();
            return $"props made {made}, kept {kept}";
        }

        // CSV from the five-view silhouette check. The last good mesh remains visible down to the normal cull distance.
        static Dictionary<string, int> detailLimits;

        static int DetailLimit(string key)
        {
            if (detailLimits == null)
            {
                detailLimits = new Dictionary<string, int>();
                const string file = "Assets/Art/DetailLimits.csv";
                if (File.Exists(file))
                {
                    foreach (string line in File.ReadAllLines(file))
                    {
                        string[] cells = line.Split(',');
                        if (cells.Length == 2 && int.TryParse(cells[1], out int last))
                        {
                            detailLimits[cells[0]] = last;
                        }
                    }
                }
            }
            return detailLimits.TryGetValue(key, out int value) ? value : 3;
        }

        public static string RepairDetails()
        {
            detailLimits = null;
            DetailLimit("");
            var alpha = new HashSet<string>(File.ReadAllLines("Assets/Art/Props/alpha.txt"));
            Material glass = Get("Assets/Resources/Surfaces/glass.mat", "Aralik/Glass");
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string key in detailLimits.Keys)
                {
                    MakeProp(key, $"Assets/Art/Props/{key}/{key}.fbx", $"Assets/Resources/Props/{key}.prefab", alpha.Contains(key), glass);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            AssetDatabase.SaveAssets();
            return detailLimits.Count + " repaired LOD groups";
        }

        static void MakeProp(string key, string model, string prefab, bool alpha, Material glass)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(model);
            if (source == null)
            {
                throw new Exception("model not imported");
            }
            Material material = PropMaterial(key, alpha);
            var root = new GameObject(key);
            var levels = new SortedDictionary<int, List<Renderer>>();
            var bounds = new Bounds();
            bool any = false;
            int lastUsable = DetailLimit(key);
            foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                string name = filter.name;
                int at = name.LastIndexOf("_LOD", StringComparison.Ordinal);
                int level = at >= 0 ? int.Parse(name.Substring(at + 4, 1), CultureInfo.InvariantCulture) : 0;
                if (level > lastUsable)
                {
                    continue;
                }
                var part = new GameObject("LOD" + level);
                part.transform.SetParent(root.transform, false);
                Matrix4x4 matrix = source.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                part.transform.localPosition = matrix.GetColumn(3);
                part.transform.localRotation = matrix.rotation;
                part.transform.localScale = matrix.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = part.AddComponent<MeshRenderer>();
                var slots = new Material[filter.sharedMesh.subMeshCount];
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i] = i == 0 ? material : glass;
                }
                renderer.sharedMaterials = slots;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                if (!levels.TryGetValue(level, out List<Renderer> list))
                {
                    list = new List<Renderer>();
                    levels[level] = list;
                }
                list.Add(renderer);
                if (level == 0)
                {
                    Bounds b = Transformed(filter.sharedMesh.bounds, matrix);
                    if (any)
                    {
                        bounds.Encapsulate(b);
                    }
                    else
                    {
                        bounds = b;
                        any = true;
                    }
                }
            }
            float[] heights = { 0.42f, 0.17f, 0.065f, 0.014f };
            var lods = new List<LOD>();
            foreach (KeyValuePair<int, List<Renderer>> item in levels)
            {
                bool last = lods.Count == levels.Count - 1;
                lods.Add(new LOD(last ? heights[3] : heights[Mathf.Min(item.Key, 3)], item.Value.ToArray()));
            }
            var group = root.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(lods.ToArray());
            group.RecalculateBounds();
            var box = root.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            if (key == "agac")
            {
                // only the trunk is solid
                box.center = new Vector3(0f, 1.6f, 0f);
                box.size = new Vector3(0.42f, 3.2f, 0.42f);
            }
            PrefabUtility.SaveAsPrefabAsset(root, prefab);
            UnityEngine.Object.DestroyImmediate(root);
        }

        static Bounds Transformed(Bounds b, Matrix4x4 m)
        {
            var result = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z);
                result.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return result;
        }

        public static string Characters()
        {
            int count = 0;
            foreach (string directory in Directory.GetDirectories("Assets/Art/Characters"))
            {
                string key = Path.GetFileName(directory);
                string stem = $"Assets/Art/Characters/{key}/{key}";
                Material material = Get($"Assets/Resources/Characters/{key}_mat.mat", "Aralik/Prop");
                material.SetTexture("_BaseMap", Load(stem + "_B.png"));
                material.SetTexture("_BumpMap", Load(stem + "_N.png"));
                material.SetTexture("_MaskMap", Load(stem + "_M.png"));
                Texture2D glow = Load(stem + "_E.png");
                material.SetTexture("_EmissionMap", glow);
                Toggle(material, "_EMISSION", "_Emissive", glow != null);
                material.SetColor("_EmissionColor", Color.white * 3.0f);
                material.SetFloat("_Cull", 0f);
                EditorUtility.SetDirty(material);
                count++;
            }
            AssetDatabase.SaveAssets();
            return $"characters {count}";
        }

        /// <summary>Sizes and orientation of a few prefabs, used to check the axis conversion.</summary>
        public static string Inspect(string keys)
        {
            var text = new StringBuilder();
            foreach (string key in keys.Split(' '))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/Props/{key}.prefab");
                if (prefab == null)
                {
                    text.AppendLine(key + " missing");
                    continue;
                }
                var box = prefab.GetComponent<BoxCollider>();
                Transform part = prefab.transform.GetChild(0);
                text.AppendLine($"{key} size {box.size:F3} centre {box.center:F3} rot {part.localEulerAngles:F1} scale {part.localScale:F3} children {prefab.transform.childCount} subs {part.GetComponent<MeshFilter>().sharedMesh.subMeshCount}");
            }
            return text.ToString();
        }
    }
}
