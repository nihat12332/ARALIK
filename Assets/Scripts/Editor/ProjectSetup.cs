using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Aralik.EditorTools
{
    /// <summary>Pipeline assets, quality levels, layers, scenes and player settings.</summary>
    public static class ProjectSetup
    {
        const string Folder = "Assets/Settings";

        struct Preset
        {
            public string name;
            public bool features, depth, hdr, shadows, soft, cookies, ssao;
            public int shadowMap, msaa, lights;
            public float scale, shadowDistance, lod;
            public int mips;
        }

        static readonly Preset[] Presets =
        {
            new Preset { name = "Patates", hdr = true, lights = 2, scale = 0.72f, lod = 0.55f, mips = 1, msaa = 1 },
            new Preset { name = "Dusuk", hdr = true, depth = true, features = true, lights = 3, scale = 0.85f, lod = 0.8f, mips = 1, msaa = 1 },
            new Preset { name = "Orta", hdr = true, depth = true, features = true, shadows = true, cookies = true, shadowMap = 1024, lights = 4, scale = 1f, shadowDistance = 16f, lod = 1.1f, msaa = 1 },
            new Preset { name = "Yuksek", hdr = true, depth = true, features = true, shadows = true, soft = true, cookies = true, ssao = true, shadowMap = 2048, lights = 6, scale = 1f, shadowDistance = 24f, lod = 1.6f, msaa = 1 },
            new Preset { name = "Ultra", hdr = true, depth = true, features = true, shadows = true, soft = true, cookies = true, ssao = true, shadowMap = 4096, lights = 8, scale = 1f, shadowDistance = 34f, lod = 2.4f, msaa = 1 },
        };

        public static string Run()
        {
            Directory.CreateDirectory(Folder);
            var log = new StringBuilder();
            log.AppendLine(Pipelines());
            log.AppendLine(Layers());
            log.AppendLine(Player());
            log.AppendLine(Interface());
            log.AppendLine(Scenes());
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static T Make<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        static UniversalRendererData MakeRenderer(Preset preset)
        {
            string path = $"{Folder}/Renderer_{preset.name}.asset";
            AssetDatabase.DeleteAsset(path);
            var data = Make<UniversalRendererData>(path);
            data.renderingMode = RenderingMode.Forward;
            data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            data.depthPrimingMode = DepthPrimingMode.Disabled;
            data.shadowTransparentReceive = false;
            var added = new List<ScriptableRendererFeature>();
            if (preset.features)
            {
                var air = ScriptableObject.CreateInstance<AtmosphereFeature>();
                air.name = "Atmosphere";
                air.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Surfaces/air.mat");
                added.Add(air);
            }
            var screen = ScriptableObject.CreateInstance<ScreenFeature>();
            screen.name = "Screen";
            screen.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Surfaces/screen.mat");
            added.Add(screen);
            if (preset.ssao)
            {
                Type type = typeof(UniversalRendererData).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
                var occlusion = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
                occlusion.name = "SSAO";
                added.Add(occlusion);
            }
            foreach (ScriptableRendererFeature feature in added)
            {
                AssetDatabase.AddObjectToAsset(feature, data);
                data.rendererFeatures.Add(feature);
            }
            var serialized = new SerializedObject(data);
            SerializedProperty map = serialized.FindProperty("m_RendererFeatureMap");
            if (map != null)
            {
                map.arraySize = added.Count;
                for (int i = 0; i < added.Count; i++)
                {
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(added[i], out string _, out long id);
                    map.GetArrayElementAtIndex(i).longValue = id;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (ScriptableRendererFeature feature in added)
            {
                if (feature.name != "SSAO")
                {
                    continue;
                }
                var options = new SerializedObject(feature);
                Set(options, "m_Settings.Intensity", 1.6f);
                Set(options, "m_Settings.Radius", 0.32f);
                Set(options, "m_Settings.DirectLightingStrength", 0f);
                Set(options, "m_Settings.Downsample", preset.name != "Ultra");
                Set(options, "m_Settings.AfterOpaque", false);
                Set(options, "m_Settings.Falloff", 26f);
                options.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(data);
            return data;
        }

        static void Set(SerializedObject target, string property, object value)
        {
            SerializedProperty p = target.FindProperty(property);
            if (p == null)
            {
                Debug.LogWarning("property missing " + property);
                return;
            }
            switch (value)
            {
                case bool b: p.boolValue = b; break;
                case int i: p.intValue = i; break;
                case float f: p.floatValue = f; break;
            }
        }

        public static string Pipelines()
        {
            var assets = new List<UniversalRenderPipelineAsset>();
            foreach (Preset preset in Presets)
            {
                UniversalRendererData renderer = MakeRenderer(preset);
                string path = $"{Folder}/URP_{preset.name}.asset";
                AssetDatabase.DeleteAsset(path);
                UniversalRenderPipelineAsset asset = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(asset, path);
                var s = new SerializedObject(asset);
                Set(s, "m_RequireDepthTexture", preset.depth);
                Set(s, "m_RequireOpaqueTexture", false);
                Set(s, "m_SupportsHDR", preset.hdr);
                Set(s, "m_MSAA", preset.msaa);
                Set(s, "m_RenderScale", preset.scale);
                Set(s, "m_MainLightRenderingMode", 0);
                Set(s, "m_MainLightShadowsSupported", false);
                Set(s, "m_AdditionalLightsRenderingMode", 1);
                Set(s, "m_AdditionalLightsPerObjectLimit", preset.lights);
                Set(s, "m_AdditionalLightShadowsSupported", preset.shadows);
                Set(s, "m_AdditionalLightsShadowmapResolution", Mathf.Max(256, preset.shadowMap));
                Set(s, "m_AdditionalLightsShadowResolutionTierLow", Mathf.Max(128, preset.shadowMap / 4));
                Set(s, "m_AdditionalLightsShadowResolutionTierMedium", Mathf.Max(128, preset.shadowMap / 2));
                Set(s, "m_AdditionalLightsShadowResolutionTierHigh", Mathf.Max(256, preset.shadowMap));
                Set(s, "m_ShadowDistance", preset.shadowDistance);
                Set(s, "m_ShadowDepthBias", 0.6f);
                Set(s, "m_ShadowNormalBias", 0.6f);
                Set(s, "m_SoftShadowsSupported", preset.soft);
                Set(s, "m_UseSRPBatcher", true);
                Set(s, "m_SupportsDynamicBatching", false);
                Set(s, "m_SupportsLightCookies", preset.cookies);
                Set(s, "m_SupportsLightLayers", false);
                Set(s, "m_ReflectionProbeBlending", false);
                Set(s, "m_ReflectionProbeBoxProjection", false);
                Set(s, "m_ColorGradingLutSize", preset.features ? 32 : 24);
                Set(s, "m_EnableLODCrossFade", false);
                s.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                assets.Add(asset);
            }
            GraphicsSettings.defaultRenderPipeline = assets[2];
            var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            SerializedProperty levels = quality.FindProperty("m_QualitySettings");
            levels.arraySize = Presets.Length;
            for (int i = 0; i < Presets.Length; i++)
            {
                SerializedProperty level = levels.GetArrayElementAtIndex(i);
                level.FindPropertyRelative("name").stringValue = Presets[i].name;
                level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = assets[i];
                level.FindPropertyRelative("vSyncCount").intValue = 0;
                level.FindPropertyRelative("lodBias").floatValue = Presets[i].lod;
                level.FindPropertyRelative("anisotropicTextures").intValue = i == 0 ? 0 : 1;
                SerializedProperty mip = level.FindPropertyRelative("globalTextureMipmapLimit") ?? level.FindPropertyRelative("textureQuality");
                if (mip != null)
                {
                    mip.intValue = Presets[i].mips;
                }
                SerializedProperty skin = level.FindPropertyRelative("skinWeights");
                if (skin != null)
                {
                    skin.intValue = i == 0 ? 2 : 4;
                }
                SerializedProperty streaming = level.FindPropertyRelative("streamingMipmapsActive");
                if (streaming != null)
                {
                    streaming.boolValue = true;
                    level.FindPropertyRelative("streamingMipmapsMemoryBudget").floatValue = i == 0 ? 384f : i == 1 ? 640f : 1536f;
                }
            }
            quality.FindProperty("m_CurrentQuality").intValue = 2;
            quality.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return "pipelines " + string.Join(", ", assets.Select(a => a.name));
        }

        static string Layers()
        {
            var manager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = manager.FindProperty("layers");
            string[] names = { "Level", "Prop", "Interact", "Player", "Creature", "Loose", "View" };
            for (int i = 0; i < names.Length; i++)
            {
                layers.GetArrayElementAtIndex(8 + i).stringValue = names[i];
            }
            manager.ApplyModifiedPropertiesWithoutUndo();
            // players and creatures pass through each other, loose objects only touch the level
            Physics.IgnoreLayerCollision(11, 11, true);
            Physics.IgnoreLayerCollision(12, 12, true);
            Physics.IgnoreLayerCollision(11, 12, true);
            Physics.IgnoreLayerCollision(13, 11, true);
            Physics.IgnoreLayerCollision(13, 12, true);
            Physics.IgnoreLayerCollision(14, 8, true);
            return "layers ok";
        }

        static string Player()
        {
            PlayerSettings.companyName = "Esik Enstitusu";
            PlayerSettings.productName = "NO RETURN";
            PlayerSettings.bundleVersion = "0.11.2";
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.gcIncremental = true;
            PlayerSettings.graphicsJobs = true;
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Standalone, ManagedStrippingLevel.Disabled);
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            SerializedProperty input = settings.FindProperty("activeInputHandler");
            if (input != null)
            {
                input.intValue = 1;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            var audio = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset")[0]);
            audio.FindProperty("m_VirtualVoiceCount").intValue = 256;
            audio.FindProperty("m_RealVoiceCount").intValue = 40;
            audio.FindProperty("Doppler Factor").floatValue = 0f;
            audio.ApplyModifiedPropertiesWithoutUndo();
            var time = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset")[0]);
            time.FindProperty("Maximum Allowed Timestep").floatValue = 0.1f;
            time.ApplyModifiedPropertiesWithoutUndo();
            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            SerializedProperty included = graphics.FindProperty("m_AlwaysIncludedShaders");
            foreach (string name in new[] { "Aralik/Surface", "Aralik/Prop", "Aralik/Glow", "Aralik/Stain", "Aralik/Glass", "Aralik/Water", "Aralik/Particle", "Aralik/Sky", "Hidden/Aralik/Atmosphere", "Hidden/Aralik/Screen" })
            {
                Shader shader = Shader.Find(name);
                bool present = false;
                for (int i = 0; i < included.arraySize; i++)
                {
                    present |= included.GetArrayElementAtIndex(i).objectReferenceValue == shader;
                }
                if (!present && shader != null)
                {
                    included.InsertArrayElementAtIndex(included.arraySize);
                    included.GetArrayElementAtIndex(included.arraySize - 1).objectReferenceValue = shader;
                }
            }
            graphics.ApplyModifiedPropertiesWithoutUndo();
            return "player settings ok";
        }

        static string Interface()
        {
            Directory.CreateDirectory("Assets/Resources/UI");
            const string theme = "Assets/Resources/UI/Theme.tss";
            if (!File.Exists(theme))
            {
                File.WriteAllText(theme, "@import url(\"unity-theme://default\");\n");
                AssetDatabase.ImportAsset(theme);
            }
            var panel = Make<PanelSettings>("Assets/Resources/UI/Panel.asset");
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(theme);
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 1f;
            panel.sortingOrder = 10;
            EditorUtility.SetDirty(panel);
            return "interface ok";
        }

        static string Scenes()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Scene boot = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Game");
            Type game = typeof(Biome).Assembly.GetType("Aralik.Game");
            if (game != null)
            {
                root.AddComponent(game);
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            EditorSceneManager.SaveScene(boot, "Assets/Scenes/Boot.unity");
            Scene level = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.skybox = null;
            EditorSceneManager.SaveScene(level, "Assets/Scenes/Level.unity");
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Scenes/Boot.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/Level.unity", true),
            };
            return "scenes ok";
        }
    }
}
