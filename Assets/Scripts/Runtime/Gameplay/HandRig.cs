using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    public enum Grip : byte { Stick, Can, Palm, Handle }

    /// <summary>One forearm of the field suit with a posed hand, cut from the player model and wrapped around a held object.</summary>
    public sealed class HandRig
    {
        public const uint HeldFlag = 1u << 16;      // shader: seen from very close, lit by the surroundings only

        static readonly Dictionary<bool, Mesh> meshes = new Dictionary<bool, Mesh>();

        public Transform root;
        readonly CharacterAsset asset;
        readonly Transform[] bones;
        readonly string side;
        Quaternion[] fist, rest;

        HandRig(Transform parent, bool right)
        {
            asset = CharacterAsset.Get("oyuncu");
            side = right ? "_r" : "_l";
            root = new GameObject(right ? "Right arm" : "Left arm").transform;
            root.SetParent(parent, false);
            bones = new Transform[asset.names.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = new GameObject(asset.names[i]).transform;
                bones[i].SetParent(asset.parents[i] < 0 ? root : bones[asset.parents[i]], false);
                bones[i].localPosition = asset.positions[i];
                bones[i].localRotation = asset.rotations[i];
            }
            fist = Pose("idle-lantern");
            rest = Pose("rest-pose");
            if (!meshes.TryGetValue(right, out Mesh mesh) || mesh == null)
            {
                string end = side;
                mesh = asset.Part(name => name.EndsWith(end) && !name.StartsWith("clavicle") && !name.StartsWith("upperarm")
                    && !name.StartsWith("thigh") && !name.StartsWith("calf") && !name.StartsWith("foot") && !name.StartsWith("ball"));
                meshes[right] = mesh;
            }
            var go = new GameObject("Glove") { layer = 14 };
            go.transform.SetParent(root, false);
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = bones;
            renderer.rootBone = Bone("hand");
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * 1.2f);
            renderer.sharedMaterial = asset.material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.skinnedMotionVectors = false;
            renderer.SetShaderUserValue(HeldFlag);
        }

        public static HandRig Create(Transform parent, bool right) => CharacterAsset.Get("oyuncu") == null ? null : new HandRig(parent, right);

        Quaternion[] Pose(string clip)
        {
            ClipLibrary.Load();
            var sample = new Quaternion[ClipLibrary.joints.Length];
            ClipLibrary.Sample(ClipLibrary.Get(clip), 0f, sample, out _);
            var pose = new Quaternion[bones.Length];
            for (int i = 0; i < pose.Length; i++)
            {
                pose[i] = asset.rotations[i];
            }
            for (int i = 0; i < sample.Length; i++)
            {
                if (asset.index.TryGetValue(ClipLibrary.joints[i], out int bone))
                {
                    pose[bone] = sample[i];
                }
            }
            return pose;
        }

        Transform Bone(string name) => bones[asset.index[name + side]];

        /// <summary>Closes the hand (open 0) or relaxes it (open 1) and moves the arm so that the fingers sit around a point.</summary>
        public void Hold(Vector3 centre, Vector3 along, Vector3 elbow, float open, bool palmUp = false)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                string name = asset.names[i];
                bool finger = name.EndsWith(side) && (name.StartsWith("index") || name.StartsWith("middle") || name.StartsWith("ring")
                    || name.StartsWith("pinky") || name.StartsWith("thumb"));
                float k = name.StartsWith("thumb") ? open * 0.6f : open;
                bones[i].localRotation = finger ? Quaternion.Slerp(fist[i], rest[i], k) : fist[i];
            }
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            Vector3 Local(string name) => root.InverseTransformPoint(Bone(name).position);
            Vector3 middle = Vector3.zero;
            Vector3 knuckles = Vector3.zero;
            foreach (string finger in new[] { "index", "middle", "ring", "pinky" })
            {
                knuckles += Local(finger + "_01") * 0.25f;
                middle += (Local(finger + "_01") + Local(finger + "_02") + Local(finger + "_03")) / 12f;
            }
            Vector3 hand = Local("hand");
            Vector3 arm = (Local("lowerarm") - hand).normalized;
            Vector3 axis = (Local("index_01") - Local("pinky_01")).normalized;
            if (palmUp)
            {
                // the palm faces up and carries the object
                Vector3 fingers = (knuckles - hand).normalized;
                Vector3 normal = Vector3.Cross(axis, fingers).normalized;
                if (Vector3.Dot(normal, middle - knuckles) < 0f)
                {
                    normal = -normal;
                }
                Vector3 palm = (hand + knuckles) * 0.5f + normal * 0.03f;
                Quaternion turn = Quaternion.LookRotation(along, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(fingers, normal));
                root.localRotation = turn;
                root.localPosition = centre - turn * palm;
                return;
            }
            Quaternion rotation = Quaternion.LookRotation(along, elbow) * Quaternion.Inverse(Quaternion.LookRotation(axis, arm));
            root.localRotation = rotation;
            root.localPosition = centre - rotation * middle;
        }

        public static void Prepare(GameObject go)
        {
            foreach (Collider c in go.GetComponentsInChildren<Collider>())
            {
                c.enabled = false;
            }
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.gameObject.layer = 14;
                if (r is MeshRenderer mesh)
                {
                    mesh.SetShaderUserValue(HeldFlag);
                }
            }
            var lod = go.GetComponent<LODGroup>();
            if (lod != null)
            {
                lod.ForceLOD(0);
            }
        }

        /// <summary>Torch in the right fist. The beam leaves along the forward axis of the parent.</summary>
        public static GameObject Torch(Transform parent)
        {
            GameObject prefab = Bank.Prop("fener");
            if (prefab == null)
            {
                return null;
            }
            GameObject torch = Object.Instantiate(prefab, parent);
            torch.transform.localPosition = new Vector3(0f, -0.021f, 0.035f);
            torch.transform.localRotation = Quaternion.identity;
            torch.transform.localScale = Vector3.one * 1.12f;
            Prepare(torch);
            Create(parent, true)?.Hold(new Vector3(0f, 0f, 0f), Vector3.forward, new Vector3(0.5f, -0.86f, -0.55f), 0.05f);
            return torch;
        }

        /// <summary>Inventory item in the left hand.</summary>
        public static GameObject Thing(Transform parent, Item item)
        {
            ItemInfo info = ItemTable.Of(item);
            GameObject prefab = Bank.Prop(info.prop);
            if (prefab == null)
            {
                return null;
            }
            var holder = new GameObject("Held " + item);
            holder.transform.SetParent(parent, false);
            Vector3 size = PropTable.Get(info.prop).size;
            GameObject thing = Object.Instantiate(prefab, holder.transform);
            Transform t = thing.transform;
            t.localScale = Vector3.one * info.handScale;
            size *= info.handScale;
            var elbow = new Vector3(-0.45f, -0.85f, -0.5f);
            HandRig hand = Create(holder.transform, false);
            Quaternion turn = Quaternion.Euler(info.handAngles);
            switch (info.grip)
            {
                case Grip.Stick:
                {
                    // held low, the long axis points up and forward
                    Vector3 up = turn * Vector3.up;
                    float at = info.gripAt * size.y;
                    t.localRotation = turn;
                    t.localPosition = -up * at;
                    hand?.Hold(Vector3.zero, up, elbow, 0.02f);
                    break;
                }
                case Grip.Can:
                {
                    Vector3 up = turn * Vector3.up;
                    t.localRotation = turn;
                    t.localPosition = -up * (info.gripAt * size.y) + Vector3.right * (Mathf.Min(size.x, size.z) * 0.5f - 0.018f);
                    hand?.Hold(Vector3.zero, up, elbow, Mathf.Clamp01((Mathf.Min(size.x, size.z) - 0.03f) / 0.11f));
                    break;
                }
                case Grip.Handle:
                {
                    t.localRotation = turn;
                    t.localPosition = new Vector3(0f, -size.y * info.gripAt, 0f);
                    hand?.Hold(Vector3.zero, Vector3.right, new Vector3(-0.22f, 0.16f, -1f), 0.02f);
                    break;
                }
                default:
                {
                    t.localRotation = turn;
                    t.localPosition = new Vector3(0f, 0.012f, 0f);
                    hand?.Hold(Vector3.zero, new Vector3(0.5f, 0.12f, 1f).normalized, elbow, 0.72f, true);
                    break;
                }
            }
            Prepare(thing);
            return holder;
        }
    }
}
