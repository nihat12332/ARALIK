using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    /// <summary>Skinned character read from Resources/Characters/key.bytes: skeleton in bind pose and four levels of detail.</summary>
    public sealed class CharacterAsset
    {
        static readonly Dictionary<string, CharacterAsset> cache = new Dictionary<string, CharacterAsset>();

        public string key;
        public string[] names;
        public int[] parents;
        public Vector3[] positions;
        public Quaternion[] rotations;
        public Matrix4x4[] bind;
        public float height, pelvis;
        public Mesh[] lods;
        public Material material;
        public readonly Dictionary<string, int> index = new Dictionary<string, int>();

        public static CharacterAsset Get(string key)
        {
            if (cache.TryGetValue(key, out CharacterAsset asset) && asset.lods[0] != null)
            {
                return asset;
            }
            string file = key == "esik" ? "oyuncu" : key;
            var source = Resources.Load<TextAsset>("Characters/" + file);
            if (source == null)
            {
                Debug.LogError("character missing: " + key);
                return null;
            }
            asset = new CharacterAsset { key = key };
            asset.Read(source.bytes);
            Resources.UnloadAsset(source);
            asset.material = Resources.Load<Material>("Characters/" + key + "_mat");
            cache[key] = asset;
            return asset;
        }

        void Read(byte[] data)
        {
            using var reader = new BinaryReader(new MemoryStream(data));
            string magic = Encoding.ASCII.GetString(reader.ReadBytes(4));
            if (magic != "ARKR" || reader.ReadInt32() != 1)
            {
                throw new InvalidDataException("not a character file: " + key);
            }
            int count = reader.ReadInt32();
            names = new string[count];
            parents = new int[count];
            positions = new Vector3[count];
            rotations = new Quaternion[count];
            bind = new Matrix4x4[count];
            var model = new Matrix4x4[count];
            for (int i = 0; i < count; i++)
            {
                names[i] = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
                index[names[i]] = i;
                parents[i] = reader.ReadInt16();
                positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                rotations[i] = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                Matrix4x4 local = Matrix4x4.TRS(positions[i], rotations[i], Vector3.one);
                model[i] = parents[i] < 0 ? local : model[parents[i]] * local;
                bind[i] = model[i].inverse;
            }
            height = reader.ReadSingle();
            pelvis = reader.ReadSingle();
            int levels = reader.ReadInt32();
            lods = new Mesh[levels];
            for (int level = 0; level < levels; level++)
            {
                int vertices = reader.ReadInt32();
                int indices = reader.ReadInt32();
                var pos = new Vector3[vertices];
                var normal = new Vector3[vertices];
                var tangent = new Vector4[vertices];
                var uv = new Vector2[vertices];
                var weights = new BoneWeight[vertices];
                for (int i = 0; i < vertices; i++)
                {
                    pos[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                }
                for (int i = 0; i < vertices; i++)
                {
                    normal[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                }
                for (int i = 0; i < vertices; i++)
                {
                    tangent[i] = new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                }
                for (int i = 0; i < vertices; i++)
                {
                    uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                }
                byte[] bones = reader.ReadBytes(vertices * 4);
                for (int i = 0; i < vertices; i++)
                {
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = bones[i * 4], boneIndex1 = bones[i * 4 + 1], boneIndex2 = bones[i * 4 + 2], boneIndex3 = bones[i * 4 + 3],
                        weight0 = reader.ReadSingle(), weight1 = reader.ReadSingle(), weight2 = reader.ReadSingle(), weight3 = reader.ReadSingle(),
                    };
                }
                var triangles = new int[indices];
                for (int i = 0; i < indices; i++)
                {
                    triangles[i] = reader.ReadUInt16();
                }
                var mesh = new Mesh { name = key + " LOD" + level, hideFlags = HideFlags.DontUnloadUnusedAsset };
                mesh.vertices = pos;
                mesh.normals = normal;
                mesh.tangents = tangent;
                mesh.uv = uv;
                mesh.boneWeights = weights;
                mesh.bindposes = bind;
                mesh.triangles = triangles;
                mesh.RecalculateBounds();
                lods[level] = mesh;
            }
        }

        /// <summary>Copy of the first level that only keeps triangles bound to the given bones.</summary>
        public Mesh Part(System.Func<string, bool> keep, int level = 0)
        {
            Mesh source = lods[level];
            BoneWeight[] weights = source.boneWeights;
            int[] all = source.triangles;
            var kept = new List<int>();
            for (int i = 0; i < all.Length; i += 3)
            {
                if (keep(names[weights[all[i]].boneIndex0]) && keep(names[weights[all[i + 1]].boneIndex0])
                    && keep(names[weights[all[i + 2]].boneIndex0]))
                {
                    kept.Add(all[i]);
                    kept.Add(all[i + 1]);
                    kept.Add(all[i + 2]);
                }
            }
            Mesh part = Object.Instantiate(source);
            part.triangles = kept.ToArray();
            part.name = key + " part";
            return part;
        }

        public CharacterRig Spawn(Transform parent, bool instanceMaterial = false)
        {
            var root = new GameObject(key);
            root.transform.SetParent(parent, false);
            var rig = root.AddComponent<CharacterRig>();
            rig.asset = this;
            rig.bones = new Transform[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var bone = new GameObject(names[i]).transform;
                bone.SetParent(parents[i] < 0 ? root.transform : rig.bones[parents[i]], false);
                bone.localPosition = positions[i];
                bone.localRotation = rotations[i];
                rig.bones[i] = bone;
            }
            rig.material = instanceMaterial && material != null ? new Material(material) : material;
            rig.ownsMaterial = instanceMaterial;
            rig.renderers = new SkinnedMeshRenderer[lods.Length];
            float[] heights = { 0.45f, 0.2f, 0.08f, 0.012f };
            var levels = new LOD[lods.Length];
            for (int i = 0; i < lods.Length; i++)
            {
                var part = new GameObject("LOD" + i);
                part.transform.SetParent(root.transform, false);
                var renderer = part.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = lods[i];
                renderer.bones = rig.bones;
                renderer.rootBone = rig.bones[Mathf.Max(0, index.TryGetValue("pelvis", out int p) ? p : 0)];
                renderer.sharedMaterial = rig.material;
                renderer.localBounds = new Bounds(new Vector3(0f, 0f, 0.1f), Vector3.one * (height * 1.9f));
                renderer.updateWhenOffscreen = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.skinnedMotionVectors = false;
                rig.renderers[i] = renderer;
                levels[i] = new LOD(heights[Mathf.Min(i, 3)], new Renderer[] { renderer });
            }
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.localReferencePoint = new Vector3(0f, height * 0.5f, 0f);
            group.size = height;
            rig.animator = new RigAnimator(rig);
            return rig;
        }
    }

    public sealed class CharacterRig : MonoBehaviour
    {
        public CharacterAsset asset;
        public Transform[] bones;
        public SkinnedMeshRenderer[] renderers;
        public Material material;
        public bool ownsMaterial;
        public RigAnimator animator;

        public Transform Bone(string name) => asset.index.TryGetValue(name, out int i) ? bones[i] : transform;

        public void Show(bool visible)
        {
            foreach (SkinnedMeshRenderer renderer in renderers)
            {
                renderer.enabled = visible;
            }
        }

        public void Shadows(bool on)
        {
            foreach (SkinnedMeshRenderer renderer in renderers)
            {
                renderer.shadowCastingMode = on ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        void OnDestroy()
        {
            if (ownsMaterial && material != null)
            {
                Destroy(material);
            }
        }
    }
}
