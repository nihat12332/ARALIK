using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik.EditorTools
{
    /// <summary>Compares the outlines of all detail levels of every model, so that a reduced model with holes cannot slip through.</summary>
    public static class LodCheck
    {
        const int Size = 192;

        public static string Run(string folder, string keys)
        {
            Directory.CreateDirectory(folder);
            var report = new StringBuilder("key,lod,triangles,missing,extra,height\n");
            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var material = new Material(Shader.Find("Hidden/Internal-Colored"));
            material.SetInt("_Cull", (int)CullMode.Back);
            material.SetInt("_ZWrite", 1);
            material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.Zero);
            var wanted = new HashSet<string>(keys.Split('+'));
            int count = 0;
            foreach (GameObject prefab in Resources.LoadAll<GameObject>("Props"))
            {
                if (keys != "all" && !wanted.Contains(prefab.name))
                {
                    continue;
                }
                var group = prefab.GetComponent<LODGroup>();
                if (group == null)
                {
                    report.AppendLine(prefab.name + ",none,0,0,0,0");
                    continue;
                }
                LOD[] lods = group.GetLODs();
                Bounds bounds = default;
                bool any = false;
                foreach (Renderer renderer in lods[0].renderers)
                {
                    Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Matrix4x4 place = Place(prefab, renderer);
                    foreach (Vector3 vertex in mesh.vertices)
                    {
                        Vector3 p = place.MultiplyPoint3x4(vertex);
                        if (!any)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            any = true;
                        }
                        bounds.Encapsulate(p);
                    }
                }
                var full = new List<bool[]>();
                for (int level = 0; level < lods.Length; level++)
                {
                    int triangles = 0;
                    float missing = 0f;
                    float extra = 0f;
                    for (int view = 0; view < 5; view++)
                    {
                        Quaternion turn = view == 4 ? Quaternion.Euler(70f, 20f, 0f) : Quaternion.Euler(14f, 35f + view * 90f, 0f);
                        float reach = bounds.extents.magnitude;
                        Matrix4x4 look = Matrix4x4.TRS(bounds.center - turn * Vector3.forward * (reach * 3f), turn, new Vector3(1f, 1f, -1f)).inverse;
                        Matrix4x4 lens = Matrix4x4.Ortho(-reach, reach, -reach, reach, 0.01f, reach * 6f);
                        var commands = new CommandBuffer();
                        commands.SetRenderTarget(target);
                        commands.ClearRenderTarget(true, true, Color.clear);
                        commands.SetViewProjectionMatrices(look, lens);
                        triangles = 0;
                        foreach (Renderer renderer in lods[level].renderers)
                        {
                            Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                            for (int part = 0; part < mesh.subMeshCount; part++)
                            {
                                commands.DrawMesh(mesh, Place(prefab, renderer), material, part, 0);
                                triangles += (int)mesh.GetIndexCount(part) / 3;
                            }
                        }
                        Graphics.ExecuteCommandBuffer(commands);
                        commands.Release();
                        RenderTexture.active = target;
                        picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                        RenderTexture.active = null;
                        Color32[] pixels = picture.GetPixels32();
                        var mask = new bool[pixels.Length];
                        int covered = 0;
                        for (int i = 0; i < pixels.Length; i++)
                        {
                            mask[i] = pixels[i].a > 127;
                            covered += mask[i] ? 1 : 0;
                        }
                        if (level == 0)
                        {
                            full.Add(mask);
                            continue;
                        }
                        bool[] first = full[view];
                        int whole = 0;
                        int gone = 0;
                        int more = 0;
                        for (int i = 0; i < mask.Length; i++)
                        {
                            whole += first[i] ? 1 : 0;
                            gone += first[i] && !mask[i] ? 1 : 0;
                            more += !first[i] && mask[i] ? 1 : 0;
                        }
                        missing = Mathf.Max(missing, gone / (float)Mathf.Max(1, whole));
                        extra = Mathf.Max(extra, more / (float)Mathf.Max(1, whole));
                    }
                    report.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2},{3:F3},{4:F3},{5:F3}", prefab.name, level, triangles, missing, extra,
                        lods[level].screenRelativeTransitionHeight));
                }
                count++;
            }
            File.WriteAllText(Path.Combine(folder, "lods.csv"), report.ToString());
            target.Release();
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(picture);
            Object.DestroyImmediate(material);
            return count + " models";
        }

        static Matrix4x4 Place(GameObject prefab, Renderer renderer) => prefab.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
    }
}
// silhouettes of LOD1-3 against LOD0
