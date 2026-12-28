using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Aralik
{
    /// <summary>A generated level as it exists in the scene: chunks, light, furniture, interactive things.</summary>
    public sealed class LevelRuntime : MonoBehaviour
    {
        public static LevelRuntime Current;

        public LevelBlueprint level;
        public LightField field;
        public ZoneLights zones;
        public GridOcclusion occlusion;
        public PropStreamer props;
        public NavGrid nav;
        public LevelLook look;
        public readonly Dictionary<int, EntityView> entities = new Dictionary<int, EntityView>();
        public readonly List<EntityView> hazards = new List<EntityView>();
        public float progress;
        public string stage = "";
        public bool ready;
        public string failure;
        public string buildReport = "";

        sealed class Chunk
        {
            public GameObject go;
            public MeshRenderer renderer;
            public int x, z;
            public bool shown = true;
        }

        readonly List<Chunk> chunks = new List<Chunk>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        LightBaker baker;
        float viewRange = 60f;

        public static LevelRuntime Create(Transform parent = null)
        {
            var go = new GameObject("Level");
            go.transform.SetParent(parent, false);
            var runtime = go.AddComponent<LevelRuntime>();
            Current = runtime;
            return runtime;
        }

        // ------------------------------------------------------------------ building

        /// <summary>Builds over many frames. Yields tasks that have to finish before the next step.</summary>
        public IEnumerator BuildSteps(Biome biome, ulong seed, int difficulty, int players, bool endless, int rays, float density)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            PropTable.EnsureLoaded();
            stage = "load.shape";
            LevelBlueprint blueprint = null;
            LevelBlueprint drawn = null;
            LevelGeometry geometry = null;
            Task task = Task.Run(() =>
            {
                blueprint = Generator.Create(biome, seed, difficulty, players, endless);
                drawn = blueprint.Drawn();
                geometry = new LevelGeometry(drawn);
                geometry.BuildCharts(density);
            });
            yield return task;
            if (task.IsFaulted)
            {
                failure = task.Exception.GetBaseException().ToString();
                Debug.LogError(failure);
                yield break;
            }
            level = blueprint;
            float generated = watch.ElapsedMilliseconds;
            progress = 0.2f;

            stage = "load.light";
            baker = new LightBaker(drawn, geometry.charts, geometry.chartOf, geometry.atlasWidth, geometry.atlasHeight,
                level.vars.TryGetValue("skyPower", out int sky) ? sky / 100f : 0f);
            baker.Prepare();
            geometry.zonesOfCell = baker.zonesOfCell;
            baker.Schedule(rays);
            NavGrid grid = null;
            task = Task.Run(() =>
            {
                geometry.BuildMeshes();
                grid = new NavGrid(level);
            });
            yield return task;
            if (task.IsFaulted)
            {
                failure = task.Exception.GetBaseException().ToString();
                Debug.LogError(failure);
                yield break;
            }
            nav = grid;
            progress = 0.35f;
            float meshed = watch.ElapsedMilliseconds;

            stage = "load.rooms";
            var bakeTasks = new List<Task>();
            var colliders = new List<(MeshCollider, Mesh)>();
            int built = 0;
            foreach (ChunkData data in geometry.chunks)
            {
                if (!data.any)
                {
                    continue;
                }
                MakeChunk(data, bakeTasks, colliders);
                if (++built % 6 == 0)
                {
                    progress = 0.35f + 0.2f * built / geometry.chunks.Count;
                    yield return null;
                }
            }
            yield return Task.WhenAll(bakeTasks);
            foreach ((MeshCollider collider, Mesh mesh) in colliders)
            {
                collider.sharedMesh = mesh;
            }
            progress = 0.6f;

            stage = "load.things";
            var keys = new HashSet<string>();
            foreach (PropDef prop in level.props)
            {
                keys.Add(PropTable.Get(prop.key).key);
            }
            foreach (EntityDef entity in level.entities)
            {
                keys.Add(entity.prop);
                if (entity.kind == EntityKind.Train || (entity.kind == EntityKind.Exit && entity.a == 2))
                {
                    keys.UnionWith(Wagon.Parts);
                }
            }
            var requests = new List<(string, ResourceRequest)>();
            foreach (string key in keys)
            {
                if (!string.IsNullOrEmpty(key) && !Bank.Has(key))
                {
                    requests.Add((key, Bank.PropAsync(key)));
                }
            }
            for (int i = 0; i < requests.Count; i++)
            {
                (string key, ResourceRequest request) = requests[i];
                while (!request.isDone && !blocking)
                {
                    yield return null;
                }
                Bank.Keep(key, request.asset as GameObject);
                progress = 0.6f + 0.15f * i / requests.Count;
            }

            occlusion = new GridOcclusion(level);
            zones = new ZoneLights(level);
            var propRoot = new GameObject("Props");
            propRoot.transform.SetParent(transform, false);
            props = new PropStreamer(level, propRoot.transform);
            int made = 0;
            foreach (EntityDef entity in level.entities)
            {
                EntityView view = EntityViews.Create(entity, this);
                if (view != null)
                {
                    entities[entity.id] = view;
                }
                if (++made % 10 == 0)
                {
                    progress = 0.75f + 0.1f * made / level.entities.Count;
                    yield return null;
                }
            }
            MakeSigns();
            BuildWater();
            if (level.vars.ContainsKey("trackZ"))
            {
                TrainRuntime.Create(this);
            }
            progress = 0.86f;

            stage = "load.light";
            while (!baker.Done && !blocking)
            {
                progress = Mathf.Min(0.98f, progress + 0.002f);
                yield return null;
            }
            baker.Finish();
            field = baker.field;
            ApplyLight();
            look = new LevelLook(level, transform);
            buildReport = $"{level.biome} {level.W}x{level.H} attempts {level.vars["attempts"]} generate {generated:F0} ms, meshes {meshed:F0} ms, "
                + $"light {baker.bakeMilliseconds:F0} ms, total {watch.ElapsedMilliseconds} ms, props {level.props.Count}, entities {level.entities.Count}, "
                + $"lamps {level.lamps.Count}, zones {level.zones.Count}, atlas {geometry.atlasWidth}x{geometry.atlasHeight}, chunks {chunks.Count}";
            progress = 1f;
            ready = true;
        }

        bool blocking;

        /// <summary>Same as BuildSteps but finishes before returning. Used by tests and editor tools.</summary>
        public void BuildNow(Biome biome, ulong seed, int difficulty, int players, bool endless, int rays, float density)
        {
            blocking = true;
            IEnumerator steps = BuildSteps(biome, seed, difficulty, players, endless, rays, density);
            while (steps.MoveNext())
            {
                if (steps.Current is Task task)
                {
                    try
                    {
                        task.Wait();
                    }
                    catch (AggregateException)
                    {
                        // reported by the enumerator
                    }
                }
            }
            blocking = false;
        }

        void MakeChunk(ChunkData data, List<Task> tasks, List<(MeshCollider, Mesh)> colliders)
        {
            var go = new GameObject($"Chunk {data.x},{data.z}") { layer = 8 };
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = go.name };
            owned.Add(mesh);
            int count = data.vertices.Count;
            mesh.SetVertexBufferParams(count, LevelVertex.Layout);
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
                | MeshUpdateFlags.DontNotifyMeshUsers;
            mesh.SetVertexBufferData(data.vertices, 0, 0, count, 0, quiet);
            int total = 0;
            foreach (List<int> list in data.triangles.Values)
            {
                total += list.Count;
            }
            bool big = count > 65535;
            mesh.SetIndexBufferParams(total, big ? IndexFormat.UInt32 : IndexFormat.UInt16);
            var materials = new Material[data.triangles.Count];
            mesh.subMeshCount = data.triangles.Count;
            int at = 0;
            int slot = 0;
            var small = big ? null : new List<ushort>(total);
            var large = big ? new List<int>(total) : null;
            foreach (KeyValuePair<int, List<int>> item in data.triangles)
            {
                foreach (int index in item.Value)
                {
                    if (big)
                    {
                        large.Add(index);
                    }
                    else
                    {
                        small.Add((ushort)index);
                    }
                }
            }
            if (big)
            {
                mesh.SetIndexBufferData(large, 0, 0, total, quiet);
            }
            else
            {
                mesh.SetIndexBufferData(small, 0, 0, total, quiet);
            }
            foreach (KeyValuePair<int, List<int>> item in data.triangles)
            {
                mesh.SetSubMesh(slot, new SubMeshDescriptor(at, item.Value.Count) { bounds = data.bounds, vertexCount = count }, quiet);
                materials[slot] = MaterialOf(item.Key);
                at += item.Value.Count;
                slot++;
            }
            Bounds bounds = data.bounds;
            bounds.Expand(0.4f);
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            renderer.allowOcclusionWhenDynamic = false;
            chunks.Add(new Chunk { go = go, renderer = renderer, x = data.x, z = data.z });
            if (data.colliderTriangles.Count > 0)
            {
                var solid = new Mesh { name = go.name + " collider", indexFormat = IndexFormat.UInt32 };
                owned.Add(solid);
                solid.SetVertices(data.colliderVertices);
                solid.SetTriangles(data.colliderTriangles, 0);
                // on an object of its own: next to a mesh filter the collider would first try to use the visible mesh
                var body = new GameObject("Solid") { layer = 8 };
                body.transform.SetParent(go.transform, false);
                var collider = body.AddComponent<MeshCollider>();
                collider.cookingOptions = MeshColliderCookingOptions.UseFastMidphase | MeshColliderCookingOptions.EnableMeshCleaning
                    | MeshColliderCookingOptions.WeldColocatedVertices;
                colliders.Add((collider, solid));
                EntityId id = solid.GetEntityId();
                MeshColliderCookingOptions options = collider.cookingOptions;
                tasks.Add(Task.Run(() => Physics.BakeMesh(id, false, options)));
            }
        }

        static Material MaterialOf(int slot)
        {
            switch (slot)
            {
                case LevelGeometry.Glow: return Bank.Surface("glow");
                case LevelGeometry.Stain: return Bank.Surface("stain");
                case LevelGeometry.Glass: return Bank.Surface("glass");
            }
            bool volume = slot >= LevelGeometry.VolumeLit;
            string key = SurfaceTable.Info[volume ? slot - LevelGeometry.VolumeLit : slot].key;
            return Bank.Surface(volume ? key + "_v" : key);
        }

        void MakeSigns()
        {
            foreach (SignDef sign in level.signs)
            {
                if (string.IsNullOrEmpty(sign.image) || sign.image.StartsWith("stain:"))
                {
                    continue;
                }
                var go = new GameObject("Sign " + sign.image) { layer = 8 };
                go.transform.SetParent(transform, false);
                Vector3 up = Mathf.Abs(sign.normal.y) > 0.9f ? Vector3.forward : Vector3.up;
                go.transform.SetPositionAndRotation(sign.pos + sign.normal * 0.004f,
                    Quaternion.LookRotation(sign.normal, up) * Quaternion.Euler(0f, 0f, sign.roll));
                go.transform.localScale = new Vector3(sign.size.x, sign.size.y, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = Bank.Quad;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Bank.Sign(Loc.Image(sign.image), (sign.flags & 1) != 0, (sign.flags & 4) != 0);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.SetShaderUserValue(sign.zone);
                signs.Add((renderer, level.IndexOf(sign.pos + sign.normal * 0.05f)));
            }
        }

        readonly List<(MeshRenderer, int)> signs = new List<(MeshRenderer, int)>();

        // ------------------------------------------------------------------ water

        public WaterSurface water;

        void BuildWater()
        {
            if (level.waterLevels == null || level.waterLevels.Length == 0)
            {
                return;
            }
            var go = new GameObject("Water");
            go.transform.SetParent(transform, false);
            water = go.AddComponent<WaterSurface>();
            water.Build(level);
        }

        // ------------------------------------------------------------------ light and per frame work

        static readonly int LevelLM = Shader.PropertyToID("_LevelLM");
        static readonly int LevelDir = Shader.PropertyToID("_LevelDir");
        static readonly int LevelVol = Shader.PropertyToID("_LevelVol");
        static readonly int LevelVolDir = Shader.PropertyToID("_LevelVolDir");
        static readonly int CellZone = Shader.PropertyToID("_CellZone");
        static readonly int CellCeil = Shader.PropertyToID("_CellCeil");
        static readonly int CeilGlow = Shader.PropertyToID("_CeilGlow");
        static readonly int LevelParams = Shader.PropertyToID("_LevelParams");
        static readonly int VolParams = Shader.PropertyToID("_VolParams");

        void ApplyLight()
        {
            Shader.SetGlobalTexture(LevelLM, baker.lightmap);
            Shader.SetGlobalTexture(LevelDir, baker.direction);
            Shader.SetGlobalTexture(LevelVol, baker.volume);
            Shader.SetGlobalTexture(LevelVolDir, baker.volumeDirection);
            Shader.SetGlobalTexture(CellZone, baker.cellZones);
            Shader.SetGlobalTexture(CellCeil, baker.cellCeiling);
            Shader.SetGlobalTexture(CeilGlow, baker.ceilingGlow);
            Shader.SetGlobalVector(LevelParams, new Vector4(level.cs, 1f / level.cs, 1f / level.W, 1f / level.H));
            Shader.SetGlobalVector(VolParams, baker.volumeParams);
        }

        /// <summary>Culling, streaming and lamps for this frame.</summary>
        public void Tick(Vector3 eye, float time, float delta, float range, int budget = 14)
        {
            viewRange = Mathf.Min(range, level.style.viewDistance);
            if (water != null)
            {
                nav.water = water.height;
            }
            zones.Tick(time, delta);
            if (occlusion.Update(eye, viewRange))
            {
                ApplyVisibility();
            }
            props.Tick(eye, occlusion.visible, viewRange, budget, time);
        }

        void ApplyVisibility()
        {
            bool[] visible = occlusion.visible;
            foreach (Chunk chunk in chunks)
            {
                bool show = false;
                int x1 = Mathf.Min(level.W, (chunk.x + 1) * LevelGeometry.ChunkCells);
                int z1 = Mathf.Min(level.H, (chunk.z + 1) * LevelGeometry.ChunkCells);
                for (int z = chunk.z * LevelGeometry.ChunkCells; z < z1 && !show; z++)
                {
                    for (int x = chunk.x * LevelGeometry.ChunkCells; x < x1; x++)
                    {
                        if (visible[x + z * level.W])
                        {
                            show = true;
                            break;
                        }
                    }
                }
                if (show != chunk.shown)
                {
                    chunk.shown = show;
                    chunk.renderer.forceRenderingOff = !show;
                }
            }
            foreach (EntityView view in entities.Values)
            {
                view.SetVisible(view.VisibleIn(visible));
            }
            foreach ((MeshRenderer renderer, int cell) in signs)
            {
                renderer.forceRenderingOff = !visible[cell];
            }
        }

        public bool CellVisible(Vector3 position) => occlusion.visible[level.IndexOf(position)];

        public float Brightness(Vector3 position) => field == null ? 1f : field.Brightness(position, zones.values);

        public int VisibleChunks
        {
            get
            {
                int count = 0;
                foreach (Chunk chunk in chunks)
                {
                    count += chunk.shown ? 1 : 0;
                }
                return count;
            }
        }

        void OnDestroy()
        {
            Dispose();
        }

        public void Dispose()
        {
            baker?.Dispose();
            baker = null;
            look?.Dispose();
            look = null;
            foreach (UnityEngine.Object item in owned)
            {
                if (item != null)
                {
                    DestroyImmediate(item);
                }
            }
            owned.Clear();
            if (Current == this)
            {
                Current = null;
            }
        }
    }
}
