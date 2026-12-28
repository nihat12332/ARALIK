using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    /// <summary>One flat surface for the whole level. Its height is a puzzle state shared by all players.</summary>
    public sealed class WaterSurface : MonoBehaviour
    {
        static readonly int WaterLevel = Shader.PropertyToID("_WaterLevel");
        static readonly int WaterTint = Shader.PropertyToID("_WaterTint");
        static readonly int RippleSpots = Shader.PropertyToID("_RippleSpots");

        public float height;
        public float target;
        public float speed = 0.35f;
        public float murk = 0.16f;
        public float ripple = 0.62f;
        public Color tint = new Color(0.20f, 0.46f, 0.44f);
        readonly Vector4[] spots = new Vector4[8];
        int nextSpot;
        Mesh mesh;
        LevelBlueprint level;

        public bool Moving => Mathf.Abs(height - target) > 0.01f;

        public void Build(LevelBlueprint level)
        {
            this.level = level;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int z = 0; z < level.H; z++)
            {
                for (int x = 0; x < level.W; x++)
                {
                    if (!level.Open(x, z) || !level.C(x, z).Has(CellFlags.Water))
                    {
                        continue;
                    }
                    int at = vertices.Count;
                    float cs = level.cs;
                    vertices.Add(new Vector3(x * cs, 0f, z * cs));
                    vertices.Add(new Vector3((x + 1) * cs, 0f, z * cs));
                    vertices.Add(new Vector3((x + 1) * cs, 0f, (z + 1) * cs));
                    vertices.Add(new Vector3(x * cs, 0f, (z + 1) * cs));
                    triangles.AddRange(new[] { at, at + 2, at + 1, at, at + 3, at + 2 });
                }
            }
            mesh = new Mesh { name = "Water", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Bank.Surface("water");
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            height = target = level.waterLevels[Mathf.Clamp(level.waterInit, 0, level.waterLevels.Length - 1)];
            Push();
        }

        public void SetLevel(int index, bool instant)
        {
            target = level.waterLevels[Mathf.Clamp(index, 0, level.waterLevels.Length - 1)];
            if (instant)
            {
                height = target;
                Push();
            }
        }

        public void Ripple(Vector3 position, float strength)
        {
            spots[nextSpot] = new Vector4(position.x, position.z, Time.timeSinceLevelLoad, strength);
            nextSpot = (nextSpot + 1) % spots.Length;
            Shader.SetGlobalVectorArray(RippleSpots, spots);
        }

        public void Tick(float delta)
        {
            if (Moving)
            {
                height = Mathf.MoveTowards(height, target, speed * delta);
                Push();
            }
        }

        void Push()
        {
            transform.localPosition = new Vector3(0f, height, 0f);
            Shader.SetGlobalVector(WaterLevel, new Vector4(height, 1f, murk, ripple));
            Shader.SetGlobalVector(WaterTint, tint);
        }

        /// <summary>Depth of a point below the surface, negative above it or in dry cells.</summary>
        public float Depth(Vector3 point)
        {
            Vector2Int cell = level.CellOf(point);
            return level.C(cell.x, cell.y).Has(CellFlags.Water) ? height - point.y : -10f;
        }

        void OnDestroy()
        {
            Shader.SetGlobalVector(WaterLevel, Vector4.zero);
            if (mesh != null)
            {
                DestroyImmediate(mesh);
            }
        }
    }
}
