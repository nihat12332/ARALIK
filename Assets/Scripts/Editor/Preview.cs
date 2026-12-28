using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Aralik.EditorTools
{
    /// <summary>Renders generated levels to image files without entering play mode.</summary>
    public static class Preview
    {
        static LevelRuntime runtime;
        static Camera camera;
        static Light torch;

        static void Prepare(int preset, bool torchOn)
        {
            if (Loc.Language != "tr" || !Loc.Has("menu.back"))
            {
                Loc.Set("tr");
            }
            Quality.Fill(Settings.Data, preset);
            QualitySettings.SetQualityLevel(preset, true);
            QualitySettings.lodBias = Settings.Data.lodBias;
            if (preset == 0)
            {
                Shader.EnableKeyword("_ARALIK_LOW");
            }
            else
            {
                Shader.DisableKeyword("_ARALIK_LOW");
            }
            AtmosphereFeature.Active = preset > 0;
            AtmosphereFeature.Divider = Settings.Data.air >= 2 ? 2 : 3;
            AtmosphereFeature.Steps = Settings.Data.air >= 2 ? 22 : 12;
            ScreenFeature.Clear();
            if (camera == null)
            {
                var go = new GameObject("Preview camera") { hideFlags = HideFlags.DontSave };
                camera = go.AddComponent<Camera>();
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 120f;
                camera.fieldOfView = 68f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.allowHDR = true;
                camera.allowMSAA = false;
                camera.enabled = false;
                UniversalAdditionalCameraData extra = camera.GetUniversalAdditionalCameraData();
                extra.renderPostProcessing = true;
                extra.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
            if (torch == null)
            {
                torch = LocalPlayer.MakeTorch(camera.transform, true);
                torch.transform.localPosition = new Vector3(0.17f, -0.2f, 0.1f);
            }
            torch.enabled = torchOn;
            torch.shadows = preset >= 2 ? LightShadows.Hard : LightShadows.None;
            Shader.SetGlobalInt("_TorchCount", torchOn ? 1 : 0);
        }

        static void SyncTorch()
        {
            Transform t = torch.transform;
            Color c = torch.color * (torch.intensity * 0.022f * 0.5f);
            var pos = new Vector4[8];
            var dir = new Vector4[8];
            var color = new Vector4[8];
            pos[0] = new Vector4(t.position.x, t.position.y, t.position.z, torch.range);
            dir[0] = new Vector4(t.forward.x, t.forward.y, t.forward.z, Mathf.Cos(torch.spotAngle * 0.5f * Mathf.Deg2Rad));
            color[0] = new Vector4(c.r, c.g, c.b, Mathf.Cos(torch.innerSpotAngle * 0.5f * Mathf.Deg2Rad));
            Shader.SetGlobalVectorArray("_TorchPos", pos);
            Shader.SetGlobalVectorArray("_TorchDir", dir);
            Shader.SetGlobalVectorArray("_TorchColor", color);
        }

        static int hardness = 1;

        /// <summary>Difficulty used by Build, NavMap and NavPath from now on.</summary>
        public static string Difficulty(int value)
        {
            hardness = value;
            return "difficulty " + value;
        }

        /// <summary>Lists furniture and entities of the loaded level around a point.</summary>
        public static string Near(float x, float z, float radius)
        {
            var log = new StringBuilder();
            var center = new Vector3(x, 0f, z);
            Physics.SyncTransforms();
            foreach (PropDef prop in runtime.level.props)
            {
                if (Creature.Flat(prop.pos, center) < radius)
                {
                    log.AppendLine($"prop {PropTable.Get(prop.key).key} at {prop.pos} yaw {prop.yaw:F0} scale {prop.scale:F2}");
                }
            }
            foreach (EntityDef entity in runtime.level.entities)
            {
                if (Creature.Flat(entity.pos, center) < radius)
                {
                    log.AppendLine($"entity {entity.id} {entity.kind} {entity.prop} {entity.text} at {entity.pos} yaw {entity.yaw:F0} a {entity.a} b {entity.b}");
                }
            }
            foreach (Collider hit in Physics.OverlapSphere(center + Vector3.up, radius, ~0, QueryTriggerInteraction.Collide))
            {
                log.AppendLine($"collider {hit.name}/{(hit.transform.parent != null ? hit.transform.parent.name : "")} bounds {hit.bounds.min} - {hit.bounds.max} trigger {hit.isTrigger} layer {hit.gameObject.layer}");
            }
            return log.ToString();
        }

        public static string Build(int biome, int seed, int preset)
        {
            Clear();
            Prepare(preset, false);
            runtime = LevelRuntime.Create();
            runtime.BuildNow((Biome)biome, (ulong)seed, hardness, 1, false, preset == 0 ? 40 : 72, 3f);
            if (!runtime.ready)
            {
                return "FAILED " + runtime.failure;
            }
            runtime.look.ApplySettings(Settings.Data);
            foreach (int circuit in new[] { 1, 2, 3, 4, 5, 6 })
            {
                runtime.zones.SetCircuit(circuit, true);
            }
            for (int i = 0; i < 40; i++)
            {
                runtime.zones.Tick(100f + i * 0.1f, 0.1f);
            }
            return runtime.buildReport;
        }

        public static void Clear()
        {
            if (runtime != null)
            {
                Object.DestroyImmediate(runtime.gameObject);
                runtime = null;
            }
            foreach (LevelRuntime old in Object.FindObjectsByType<LevelRuntime>())
            {
                Object.DestroyImmediate(old.gameObject);
            }
        }

        /// <summary>One picture. Position in metres, angles in degrees.</summary>
        public static string Shot(string path, float x, float y, float z, float yaw, float pitch, int width, int height, int torchOn)
        {
            torch.enabled = torchOn != 0;
            LevelLook.Dress(camera);
            Shader.SetGlobalInt("_TorchCount", torchOn);
            camera.transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(pitch, yaw, 0f));
            Physics.SyncTransforms();
            float ahead = Physics.Raycast(camera.transform.position, camera.transform.forward, out RaycastHit wall, 7f, LocalPlayer.Solid) ? wall.distance : 7f;
            torch.intensity = LocalPlayer.TorchPower(ahead);
            SyncTorch();
            for (int i = 0; i < 6; i++)
            {
                runtime.Tick(camera.transform.position, 104f, 0.02f, Settings.Data.viewDistance, 400);
            }
            for (int i = 0; i < 60; i++)
            {
                runtime.look.Tick(runtime, camera.transform.position, 0.1f);
            }
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            camera.targetTexture = target;
            camera.aspect = width / (float)height;
            camera.Render();
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, path.EndsWith(".png") ? image.EncodeToPNG() : image.EncodeToJPG(92));
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            return $"chunks {runtime.VisibleChunks} cells {runtime.occlusion.VisibleCells} props {runtime.props.ActiveCount} light {runtime.Brightness(camera.transform.position):F2}";
        }

        /// <summary>Heights of the horizontal faces of models: where things can be put down.</summary>
        public static string Levels(string keys)
        {
            var log = new StringBuilder();
            foreach (string key in keys.Split('+'))
            {
                GameObject prefab = Bank.Prop(key);
                MeshFilter filter = prefab.GetComponentInChildren<MeshFilter>();
                Matrix4x4 m = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Vector3[] v = filter.sharedMesh.vertices;
                int[] t = filter.sharedMesh.triangles;
                var area = new SortedDictionary<int, float>();
                var low = new Dictionary<int, Vector2>();
                var high = new Dictionary<int, Vector2>();
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(v[t[i]]);
                    Vector3 b = m.MultiplyPoint3x4(v[t[i + 1]]);
                    Vector3 c = m.MultiplyPoint3x4(v[t[i + 2]]);
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    if (n.y < 0.9f * n.magnitude || n.magnitude < 1e-7f)
                    {
                        continue;
                    }
                    int slot = Mathf.RoundToInt((a.y + b.y + c.y) / 3f * 50f);
                    area.TryGetValue(slot, out float sum);
                    area[slot] = sum + n.magnitude * 0.5f;
                    foreach (Vector3 p in new[] { a, b, c })
                    {
                        var q = new Vector2(p.x, p.z);
                        low[slot] = low.TryGetValue(slot, out Vector2 l) ? Vector2.Min(l, q) : q;
                        high[slot] = high.TryGetValue(slot, out Vector2 h) ? Vector2.Max(h, q) : q;
                    }
                }
                log.Append(key).Append(": ");
                foreach (KeyValuePair<int, float> item in area)
                {
                    if (item.Value > 0.04f)
                    {
                        log.Append($"{item.Key / 50f:F2}={item.Value:F2}m2[{low[item.Key].x:F2},{low[item.Key].y:F2}..{high[item.Key].x:F2},{high[item.Key].y:F2}] ");
                    }
                }
                log.AppendLine();
            }
            return log.ToString();
        }

        /// <summary>First person hands with the torch and the listed items ("Crowbar+Battery", or "all").</summary>
        public static string Hands(string folder, string items, float yaw, int torchOn, int width, int height)
        {
            var list = new List<Item>();
            for (int i = 2; i < ItemTable.Count; i++)
            {
                var item = (Item)i;
                if (items == "all" || ("+" + items + "+").Contains("+" + item + "+"))
                {
                    list.Add(item);
                }
            }
            float before = camera.fieldOfView;
            camera.fieldOfView = 74f;
            foreach (Item item in list)
            {
                var hands = new GameObject("Hands").transform;
                hands.SetParent(camera.transform, false);
                var right = new GameObject("Torch hand").transform;
                right.SetParent(hands, false);
                right.localPosition = ViewModel.TorchPlace;
                right.localRotation = ViewModel.TorchTurn;
                HandRig.Torch(right);
                var left = new GameObject("Item hand").transform;
                left.SetParent(hands, false);
                left.localPosition = ViewModel.ItemPlace(item);
                HandRig.Thing(left, item);
                Vector3 eye = runtime.level.start + Vector3.up * 1.62f;
                Shot(Path.Combine(folder, "hands_" + item + ".jpg"), eye.x, eye.y, eye.z, yaw, 6f, width, height, torchOn);
                Object.DestroyImmediate(hands.gameObject);
            }
            camera.fieldOfView = before;
            return list.Count + " items";
        }

        /// <summary>Pictures from random places looking along the longest free direction.</summary>
        public static string Tour(string folder, string name, int count, int seed, int torchOn, int width, int height)
        {
            var random = new System.Random(seed);
            var log = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                Vector3 place = runtime.level.start;
                if (i > 0 && !runtime.nav.RandomPoint(random, runtime.level.start, 4f, 70f, out place))
                {
                    continue;
                }
                float yaw = Longest(place);
                log.AppendLine($"{i}: {place} yaw {yaw} " + Shot($"{folder}/{name}_{i:00}.jpg", place.x, place.y + 1.62f, place.z, yaw, random.Next(-3, 6), width, height, torchOn));
            }
            return log.ToString();
        }

        static float Longest(Vector3 from)
        {
            float best = 0f;
            float yaw = 0f;
            Physics.SyncTransforms();
            for (int i = 0; i < 24; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                float reach = Physics.Raycast(from + Vector3.up * 1.5f, d, out RaycastHit hit, 40f, LocalPlayer.Solid) ? hit.distance : 40f;
                if (reach > best)
                {
                    best = reach;
                    yaw = i * 15f;
                }
            }
            return yaw;
        }

        /// <summary>In front of an entity, looking at it.</summary>
        public static string At(string path, string kind, int index, float distance, float side, int width, int height, int torchOn)
        {
            var found = new List<EntityDef>();
            foreach (EntityDef entity in runtime.level.entities)
            {
                if (entity.kind.ToString() == kind)
                {
                    found.Add(entity);
                }
            }
            if (found.Count == 0)
            {
                return "no " + kind;
            }
            EntityDef e = found[index % found.Count];
            Quaternion facing = Quaternion.Euler(0f, e.yaw, 0f);
            Vector3 eye = e.pos + facing * new Vector3(side, 0f, distance);
            eye.y = runtime.level.FloorAt(eye) + 1.62f;
            Vector3 aim = e.pos + Vector3.up * (e.pos.y > runtime.level.FloorAt(e.pos) + 0.5f ? 0.2f : 0.8f) - eye;
            float yaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg;
            return $"{e.kind} {e.id} {e.pos} yaw {e.yaw} " + Shot(path, eye.x, eye.y, eye.z, yaw, pitch, width, height, torchOn);
        }

        /// <summary>Inventory pictures rendered from the models of all items.</summary>
        public static string Icons()
        {
            PropTable.EnsureLoaded();
            Prepare(3, false);
            Clear();
            ScreenFeature.Clear();
            AtmosphereFeature.Active = false;
            Shader.SetGlobalVector("_LevelAmbient", new Vector4(0.62f, 0.60f, 0.56f, 1f));
            Shader.SetGlobalVector("_FogColor", Vector4.zero);
            Shader.SetGlobalVector("_FogParams", new Vector4(0f, 0f, 1000f, 1f));
            Shader.SetGlobalVector("_WaterLevel", Vector4.zero);
            Shader.SetGlobalVector("_LevelLook", Vector4.zero);
            Shader.SetGlobalVector("_VolParams", new Vector4(0f, 1f, 1f, 0f));
            Shader.SetGlobalVector("_LevelParams", new Vector4(1f, 1f, 1f, 1f));
            var black = new Texture3D(1, 1, 1, TextureFormat.RGBA32, false);
            black.SetPixel(0, 0, 0, new Color(0f, 0f, 0f, 1f));
            black.Apply();
            Shader.SetGlobalTexture("_LevelVol", black);
            Shader.SetGlobalTexture("_LevelVolDir", black);
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Point;
            key.range = 20f;
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 20f;
            fill.color = new Color(0.6f, 0.75f, 1f);
            Directory.CreateDirectory("Assets/Resources/UI/Icons");
            const int size = 256;
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            int made = 0;
            bool post = camera.GetUniversalAdditionalCameraData().renderPostProcessing;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            for (int i = 1; i < ItemTable.Count; i++)
            {
                string prop = ItemTable.Of((Item)i).prop;
                GameObject prefab = Bank.Prop(prop);
                if (prefab == null)
                {
                    continue;
                }
                var go = Object.Instantiate(prefab, new Vector3(0f, 500f, 0f), Quaternion.Euler(0f, 205f, 0f));
                Bounds b = go.GetComponent<BoxCollider>().bounds;
                Physics.SyncTransforms();
                b = new Bounds(go.transform.position + Vector3.up * PropTable.Get(prop).size.y * 0.5f, PropTable.Get(prop).size);
                float radius = b.extents.magnitude;
                bool flat = PropTable.Get(prop).size.y < 0.06f;
                camera.fieldOfView = 24f;
                float distance = radius / Mathf.Sin(12f * Mathf.Deg2Rad) * 1.02f;
                Quaternion look = Quaternion.Euler(flat ? 58f : 20f, 0f, 0f);
                camera.transform.SetPositionAndRotation(b.center - look * Vector3.forward * distance, look);
                camera.nearClipPlane = distance * 0.1f;
                key.transform.position = b.center + new Vector3(-1.2f, 1.6f, -1.6f) * distance * 0.7f;
                key.intensity = 2.6f * distance * distance;
                fill.transform.position = b.center + new Vector3(1.6f, 0.4f, -1.0f) * distance * 0.7f;
                fill.intensity = 0.9f * distance * distance;
                foreach (Color back in new[] { Color.black, Color.white })
                {
                    camera.backgroundColor = back;
                    camera.targetTexture = target;
                    camera.aspect = 1f;
                    RenderTexture.active = null;
                    camera.Render();
                    camera.Render();
                    RenderTexture.active = target;
                    var shot = new Texture2D(size, size, TextureFormat.RGB24, false);
                    shot.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    shot.Apply();
                    if (i == 3)
                    {
                        File.WriteAllBytes(Application.dataPath + "/../Logs/icon_" + (back == Color.black ? "dark" : "light") + ".png", shot.EncodeToPNG());
                    }
                    if (back == Color.black)
                    {
                        dark = shot;
                        continue;
                    }
                    // difference between the two backgrounds gives the transparency
                    Color[] a = dark.GetPixels();
                    Color[] c = shot.GetPixels();
                    var result = new Color[a.Length];
                    for (int p = 0; p < a.Length; p++)
                    {
                        float alpha = Mathf.Clamp01(1f - (c[p].g - a[p].g));
                        result[p] = alpha > 0.01f ? new Color(a[p].r / alpha, a[p].g / alpha, a[p].b / alpha, alpha) : Color.clear;
                    }
                    var icon = new Texture2D(size, size, TextureFormat.RGBA32, false);
                    icon.SetPixels(result);
                    icon.Apply();
                    File.WriteAllBytes($"Assets/Resources/UI/Icons/{prop}.png", icon.EncodeToPNG());
                    Object.DestroyImmediate(icon);
                    Object.DestroyImmediate(shot);
                    Object.DestroyImmediate(dark);
                }
                RenderTexture.active = null;
                camera.targetTexture = null;
                Object.DestroyImmediate(go);
                made++;
            }
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = post;
            camera.backgroundColor = Color.black;
            camera.fieldOfView = 68f;
            camera.nearClipPlane = 0.05f;
            Object.DestroyImmediate(key.gameObject);
            Object.DestroyImmediate(fill.gameObject);
            Object.DestroyImmediate(target);
            AssetDatabase.Refresh();
            return "icons " + made;
        }

        static Texture2D dark;

        /// <summary>Mean colour of an empty picture under different conditions, to track down black frames.</summary>
        public static string Probe()
        {
            var log = new StringBuilder();
            foreach (int preset in new[] { 0, 2, 3 })
            {
                foreach (bool air in new[] { false, true })
                {
                    foreach (bool post in new[] { false, true })
                    {
                        Prepare(preset, false);
                        AtmosphereFeature.Active = air;
                        camera.GetUniversalAdditionalCameraData().renderPostProcessing = post;
                        camera.backgroundColor = new Color(0.5f, 0.6f, 0.7f, 1f);
                        camera.transform.position = new Vector3(0f, 300f, 0f);
                        var target = new RenderTexture(64, 64, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                        camera.targetTexture = target;
                        camera.Render();
                        RenderTexture.active = target;
                        var shot = new Texture2D(64, 64, TextureFormat.RGB24, false);
                        shot.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                        shot.Apply();
                        RenderTexture.active = null;
                        camera.targetTexture = null;
                        log.AppendLine($"preset {preset} air {air} post {post}: {shot.GetPixel(32, 32)}");
                        Object.DestroyImmediate(shot);
                        Object.DestroyImmediate(target);
                    }
                }
            }
            return log.ToString();
        }

        /// <summary>Why attempts are refused, counted over many seeds.</summary>
        public static string Reasons(int biome, int from, int count, int difficulty, int players, int endless)
        {
            PropTable.EnsureLoaded();
            Generator.Journal = new List<string>();
            for (int seed = from; seed < from + count; seed++)
            {
                try
                {
                    Generator.Create((Biome)biome, (ulong)seed, difficulty, players, endless == 1);
                }
                catch (System.InvalidOperationException)
                {
                    Generator.Journal.Add("GIVEN UP");
                }
            }
            var counts = new SortedDictionary<string, int>();
            foreach (string line in Generator.Journal)
            {
                string key = System.Text.RegularExpressions.Regex.Replace(line, "[0-9.,()-]+", "#");
                counts.TryGetValue(key, out int before);
                counts[key] = before + 1;
            }
            Generator.Journal = null;
            var log = new StringBuilder();
            foreach (KeyValuePair<string, int> item in counts)
            {
                log.AppendLine($"{item.Value} x {item.Key}");
            }
            return log.ToString();
        }

        /// <summary>Tries to walk between two points of an unchecked level.</summary>
        public static string NavPath(int biome, int seed, int endless, float ax, float az, float bx, float bz)
        {
            PropTable.EnsureLoaded();
            Generator.Lenient = true;
            LevelBlueprint level = Generator.Create((Biome)biome, (ulong)seed, hardness, 1, endless == 1);
            Generator.Lenient = false;
            var nav = new NavGrid(level);
            for (int z = 0; z < level.H; z++)
            {
                for (int x = 0; x < level.W; x++)
                {
                    for (int dir = 0; dir < 2; dir++)
                    {
                        if (level.Kind(x, z, dir) == EdgeKind.Shift)
                        {
                            nav.SetEdge(x, z, dir, 2);
                        }
                    }
                }
            }
            var path = new List<Vector3>();
            Vector3 a = ax < 0f ? level.start : new Vector3(ax, 0f, az);
            bool found = nav.FindPath(a, new Vector3(bx, 0f, bz), path, NavUse.OpenDoors | NavUse.Crawl | NavUse.Swim | NavUse.Climb);
            var log = new StringBuilder($"from {a} to ({bx}, {bz}): {found}");
            foreach (Vector3 p in path)
            {
                log.Append($" ({p.x:F1},{p.z:F1})");
            }
            return log.ToString();
        }

        /// <summary>Walk grid around a point as text: # blocked, . free, S start. The level is not checked.</summary>
        public static string NavMap(int biome, int seed, int endless, float x, float z, int reach)
        {
            PropTable.EnsureLoaded();
            Generator.Lenient = true;
            LevelBlueprint level = Generator.Create((Biome)biome, (ulong)seed, hardness, 1, endless == 1);
            Generator.Lenient = false;
            var nav = new NavGrid(level);
            var log = new StringBuilder();
            log.AppendLine(LevelValidator.Passable(level) ?? "passable");
            for (float pz = z + reach; pz >= z - reach; pz -= NavGrid.Step)
            {
                for (float px = x - reach; px <= x + reach; px += NavGrid.Step)
                {
                    var p = new Vector3(px, 0f, pz);
                    log.Append(px < 0f || pz < 0f || px > level.W * level.cs || pz > level.H * level.cs ? ' ' : nav.Walkable(p, NavUse.Crawl) ? '.' : '#');
                }
                log.AppendLine($"  z {pz:F1}");
            }
            return log.ToString();
        }

        /// <summary>Generates many levels and reports failures and timing.</summary>
        public static string Seeds(int biome, int from, int count, int difficulty, int players)
        {
            PropTable.EnsureLoaded();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int attempts = 0;
            int worst = 0;
            int failed = 0;
            var log = new StringBuilder();
            for (int seed = from; seed < from + count; seed++)
            {
                try
                {
                    LevelBlueprint level = Generator.Create((Biome)biome, (ulong)seed, difficulty, players, seed % 4 == 3);
                    attempts += level.vars["attempts"];
                    worst = Mathf.Max(worst, level.vars["attempts"]);
                }
                catch (System.Exception e)
                {
                    failed++;
                    if (failed < 6)
                    {
                        log.AppendLine($"seed {seed}: {e.GetBaseException().Message}\n{e.StackTrace}");
                    }
                }
            }
            log.AppendLine($"{(Biome)biome}: {count} seeds, {failed} failed, attempts average {attempts / (float)Mathf.Max(1, count - failed):F2} worst {worst}, {watch.ElapsedMilliseconds / (float)count:F0} ms each");
            return log.ToString();
        }

        /// <summary>Switches the power circuits of the loaded level: "1+3" turns these on and all others off, "none" everything off.</summary>
        public static string Circuits(string on)
        {
            for (int circuit = 1; circuit <= 6; circuit++)
            {
                runtime.zones.SetCircuit(circuit, ("+" + on + "+").Contains("+" + circuit + "+"));
            }
            for (int i = 0; i < 40; i++)
            {
                runtime.zones.Tick(100f + i * 0.1f, 0.1f);
            }
            return "circuits " + on;
        }

        /// <summary>Puts the metro train at a place along the track (0 = its normal stop) with its doors open or shut.</summary>
        public static string Train(float shift, int state, float open)
        {
            TrainRuntime train = runtime.GetComponentInChildren<TrainRuntime>();
            if (train == null)
            {
                return "no train";
            }
            train.Pose(runtime.level.vars["trackStop"] * 0.01f + shift, state, open);
            return $"train at {train.transform.position} yaw {train.transform.eulerAngles.y}";
        }

        /// <summary>Rooms of the loaded level, one line for each type and place.</summary>
        public static string Rooms()
        {
            var log = new StringBuilder();
            LevelBlueprint level = runtime.level;
            foreach (Room room in level.rooms)
            {
                if (room.cells.Count > 0 && (room.rect.width * room.rect.height > 1 || level.rooms.Count < 40))
                {
                    log.Append($"{room.type} x {room.rect.xMin * level.cs:F0}-{room.rect.xMax * level.cs:F0} z {room.rect.yMin * level.cs:F0}-{room.rect.yMax * level.cs:F0} | ");
                }
            }
            return log.ToString();
        }

        /// <summary>Entities of the loaded level: number, kind, text, position.</summary>
        public static string Things(string kinds)
        {
            var log = new StringBuilder();
            foreach (EntityDef e in runtime.level.entities)
            {
                if (kinds == "all" || ("+" + kinds + "+").Contains("+" + e.kind + "+"))
                {
                    log.AppendLine($"{e.id} {e.kind} {e.prop} {e.text} {e.item} ({e.pos.x:F1}, {e.pos.y:F2}, {e.pos.z:F1}) yaw {e.yaw:F0} a {e.a} b {e.b} c {e.c} init {e.init}");
                }
            }
            return log.ToString();
        }

        /// <summary>Compiles all project shaders and lists their messages.</summary>
        public static string Shaders()
        {
            var log = new StringBuilder();
            foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/Shaders" }))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (var message in ShaderUtil.GetShaderMessages(shader))
                {
                    log.AppendLine($"{shader.name}: {message.severity} {message.message} ({message.file}:{message.line}) {message.messageDetails}");
                }
            }
            return log.Length == 0 ? "no messages" : log.ToString();
        }
    }
}
