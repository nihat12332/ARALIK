using System;
using System.IO;
using UnityEngine;

namespace Aralik
{
    [Serializable]
    public sealed class SettingsData
    {
        public int version = Settings.Latest;
        public string language = "";
        public string playerName = "";
        public string playerId = "";

        // graphics
        public int preset = -1;             // 0 potato, 1 low, 2 medium, 3 high, 4 ultra, 5 custom, -1 not chosen yet
        public float renderScale = 1f;
        public float lodBias = 1.1f;
        public float viewDistance = 48f;
        public int textureDrop;             // mip levels skipped
        public int shadows = 1;             // 0 off, 1 near torch, 2 all torches
        public int air = 1;                 // volumetric air: 0 off, 1 half quality, 2 full
        public bool occlusion;              // screen space
        public bool bloom = true;
        public bool motionBlur;
        public float grain = 0.6f;
        public float cameraEffects = 1f;    // aberration, vignette, lens wobble
        public float brightness;            // stops
        public int width, height;
        public int windowMode;              // 0 borderless, 1 exclusive, 2 window
        public bool vsync;
        public int fpsLimit = 60;           // 0 unlimited
        public int menuLimit = 60;          // the menu never needs more
        public float shadowDistance = 16f;
        public int models;                  // detail levels skipped: 0 full, 1 medium, 2 low
        public int reflections = 2;         // 0 off, 1 lamps only, 2 full
        public int smoothing = 1;           // 0 off, 1 fast, 2 fine
        public float particles = 1f;
        public int lighting = 2;            // 0 simple, 1 medium, 2 full
        public bool showPing = true;
        public bool showPerformance;
        public float fov = 74f;
        public bool showFps;

        // audio
        public float master = 0.9f;
        public float effects = 1f;
        public float ambience = 0.9f;
        public float music = 0.75f;
        public float voices = 1f;
        public float interfaceVolume = 0.8f;
        public bool voiceChat = true;
        public bool openMic;
        public string microphone = "";
        public float micGain = 1f;
        public bool creaturesHearMe = true;
        public bool subtitles = true;
        public bool relay = true;           // host over Unity Relay as well
        public bool routerMapping;          // ask the router to open the port, off by default
        public string lastRoom = "";        // for coming back after a restart

        // controls and comfort
        public float sensitivity = 1f;
        public bool invertY;
        public bool toggleCrouch = true;
        public bool toggleSprint;
        public float headBob = 1f;
        public bool reduceFlashes;
        public float scares = 1f;           // strength of sudden frights
        public float cameraShake = 1f;
        public string bindings = "";
    }

    public static class Settings
    {
        public static SettingsData Data { get; private set; } = new SettingsData();
        public static event Action Changed;

        public const int Latest = 2;

        static string FilePath => Path.Combine(Application.persistentDataPath, "settings.json");

        /// <summary>Older files know less. Whatever is new gets a sensible value for the preset that was chosen.</summary>
        static void Upgrade(SettingsData d)
        {
            if (d.version >= Latest)
            {
                return;
            }
            // without a limit the graphics card runs at full power for frames that no screen can show
            d.fpsLimit = d.fpsLimit == 0 ? 60 : d.fpsLimit;
            if (d.preset >= 0 && d.preset <= 4)
            {
                Quality.Fill(d, d.preset);
            }
            d.version = Latest;
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var read = new SettingsData { version = 1 };
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(FilePath), read);
                    Data = read;
                    Upgrade(Data);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("settings could not be read: " + e.Message);
                Data = new SettingsData();
            }
            if (string.IsNullOrEmpty(Data.language))
            {
                Data.language = Application.systemLanguage == SystemLanguage.Turkish ? "tr" : "en";
            }
            if (string.IsNullOrEmpty(Data.playerId))
            {
                Data.playerId = Guid.NewGuid().ToString("N");
            }
            if (string.IsNullOrEmpty(Data.playerName))
            {
                Data.playerName = Environment.UserName.Length > 0 ? Environment.UserName : "Ekip 9";
            }
            if (Data.preset < 0)
            {
                Data.preset = Quality.Recommend();
                Quality.Fill(Data, Data.preset);
            }
        }

        public static void Save()
        {
            if (Aralik.Save.ReadOnly) return;
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning("settings could not be written: " + e.Message);
            }
        }

        public static void Apply()
        {
            Quality.Apply(Data);
            AudioListener.volume = Launch.Testing ? 0f : Data.master;      // automatic tests stay silent
            if (Loc.Language != Data.language)
            {
                Loc.Set(Data.language);
            }
            Changed?.Invoke();
        }
    }

    /// <summary>Turns the settings into pipeline state.</summary>
    public static class Quality
    {
        static UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset clone;
        static int appliedLevel = -1;

        /// <summary>First guess from the hardware. The player can change it at any time.</summary>
        public static int Recommend()
        {
            string gpu = SystemInfo.graphicsDeviceName.ToLowerInvariant();
            bool integrated = gpu.Contains("intel") && !gpu.Contains("arc")
                || gpu.Contains("radeon(tm) graphics") || gpu.Contains("radeon graphics") || gpu.Contains("vega");
            if (integrated || SystemInfo.graphicsMemorySize < 1500)
            {
                return 0;
            }
            if (SystemInfo.graphicsMemorySize < 3000)
            {
                return 1;
            }
            return SystemInfo.graphicsMemorySize < 7000 ? 2 : 3;
        }

        public static void Fill(SettingsData d, int preset)
        {
            d.preset = preset;
            switch (preset)
            {
                case 0:
                    Set(d, 0.72f, 0.55f, 26f, 1, 0, 0, false, false, 0f, 0.4f);
                    Detail(d, 8f, 1, 0, 1, 0.35f, 0);
                    break;
                case 1:
                    Set(d, 0.85f, 0.8f, 36f, 1, 0, 1, false, true, 0.4f, 0.8f);
                    Detail(d, 12f, 0, 1, 1, 0.6f, 1);
                    break;
                case 2:
                    Set(d, 1f, 1.1f, 48f, 0, 1, 1, false, true, 0.6f, 1f);
                    Detail(d, 16f, 0, 2, 1, 1f, 2);
                    break;
                case 3:
                    Set(d, 1f, 1.6f, 60f, 0, 2, 2, true, true, 0.6f, 1f);
                    Detail(d, 24f, 0, 2, 2, 1f, 2);
                    break;
                case 4:
                    Set(d, 1f, 2.4f, 80f, 0, 2, 2, true, true, 0.6f, 1f);
                    Detail(d, 34f, 0, 2, 2, 1.25f, 2);
                    break;
            }
        }

        static void Detail(SettingsData d, float shadowDistance, int models, int reflections, int smoothing, float particles, int lighting)
        {
            d.shadowDistance = shadowDistance;
            d.models = models;
            d.reflections = reflections;
            d.smoothing = smoothing;
            d.particles = particles;
            d.lighting = lighting;
        }

        static void Set(SettingsData d, float scale, float lod, float view, int drop, int shadows, int air, bool occlusion, bool bloom,
            float grain, float effects)
        {
            d.renderScale = scale;
            d.lodBias = lod;
            d.viewDistance = view;
            d.textureDrop = drop;
            d.shadows = shadows;
            d.air = air;
            d.occlusion = occlusion;
            d.bloom = bloom;
            d.grain = grain;
            d.cameraEffects = effects;
        }

        /// <summary>Simple shading: one light sample per surface, no wet highlights.</summary>
        public static bool Low => Settings.Data.lighting == 0;
        public static bool TorchShadows(int rank) => Settings.Data.shadows == 2 || (Settings.Data.shadows == 1 && rank == 0);

        /// <summary>Rays per point when the light of a level is baked while it loads.</summary>
        public static int LightRays => Settings.Data.lighting == 0 ? 40 : Settings.Data.lighting == 1 ? 56 : 72;

        /// <summary>The renderer that can do everything the settings ask for.</summary>
        static int LevelFor(SettingsData d)
        {
            if (d.preset >= 0 && d.preset <= 4)
            {
                return d.preset;
            }
            if (d.occlusion)
            {
                return 3;
            }
            return d.shadows > 0 ? 2 : d.air > 0 || d.bloom ? 1 : 0;
        }

        static readonly int ReflectionGain = Shader.PropertyToID("_ReflectionGain");

        /// <summary>The camera of the player and the camera of the menu use the same edge smoothing.</summary>
        public static void Smooth(Camera camera)
        {
            if (camera == null)
            {
                return;
            }
            var extra = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(camera);
            extra.antialiasing = Settings.Data.smoothing == 0 ? UnityEngine.Rendering.Universal.AntialiasingMode.None
                : Settings.Data.smoothing == 1 ? UnityEngine.Rendering.Universal.AntialiasingMode.FastApproximateAntialiasing
                : UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            extra.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
        }

        static bool unfocused;

        public static void Focus(bool on)
        {
            unfocused = !on;
            LimitFrames();
        }

        /// <summary>
        /// Frames that nobody can see only heat the machine: the menu has its own limit, and a window in the background slows down.
        /// </summary>
        public static void LimitFrames()
        {
            SettingsData d = Settings.Data;
            bool menu = Game.I == null || Game.I.phase == Game.Phase.Menu || Game.I.phase == Game.Phase.Ended;
            int limit = d.fpsLimit;
            if (menu)
            {
                limit = limit > 0 ? Mathf.Min(limit, d.menuLimit) : d.menuLimit;
            }
            if (Game.I != null && Game.I.phase == Game.Phase.Loading)
            {
                limit = 0;          // loading runs in slices per frame, a limit would only make it longer
            }
            if (unfocused && !Launch.Testing)
            {
                limit = limit > 0 ? Mathf.Min(limit, 30) : 30;
            }
            if (Launch.Has("fpscap"))
            {
                limit = Launch.Int("fpscap", 0);
            }
            bool sync = d.vsync && !menu && !(unfocused && !Launch.Testing);
            QualitySettings.vSyncCount = sync ? 1 : 0;
            Application.targetFrameRate = limit > 0 ? limit : -1;
        }

        public static void Apply(SettingsData d)
        {
            int level = LevelFor(d);
            if (level != appliedLevel || clone == null)
            {
                QualitySettings.renderPipeline = null;
                QualitySettings.SetQualityLevel(level, true);
                var source = QualitySettings.GetRenderPipelineAssetAt(level) as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                if (source != null)
                {
                    if (clone != null)
                    {
                        UnityEngine.Object.Destroy(clone);
                    }
                    clone = UnityEngine.Object.Instantiate(source);
                    clone.name = source.name + " (active)";
                    QualitySettings.renderPipeline = clone;
                }
                appliedLevel = level;
            }
            if (clone != null)
            {
                clone.renderScale = Mathf.Clamp(d.renderScale, 0.4f, 1.5f);
                clone.upscalingFilter = d.renderScale < 0.99f
                    ? UnityEngine.Rendering.Universal.UpscalingFilterSelection.FSR
                    : UnityEngine.Rendering.Universal.UpscalingFilterSelection.Auto;
            }
            QualitySettings.lodBias = d.lodBias;
            QualitySettings.globalTextureMipmapLimit = d.textureDrop;
            QualitySettings.maximumLODLevel = Mathf.Clamp(d.models, 0, 2);
            if (clone != null)
            {
                clone.shadowDistance = d.shadows > 0 ? Mathf.Clamp(d.shadowDistance, 4f, 50f) : 0f;
                foreach (UnityEngine.Rendering.Universal.ScriptableRendererData renderer in clone.rendererDataList)
                {
                    foreach (UnityEngine.Rendering.Universal.ScriptableRendererFeature feature in renderer.rendererFeatures)
                    {
                        if (feature != null && feature.name == "SSAO")
                        {
                            feature.SetActive(d.occlusion);
                        }
                    }
                }
            }
            Shader.SetGlobalFloat(ReflectionGain, d.reflections == 0 ? 0f : d.reflections == 1 ? 0.55f : 1f);
            LimitFrames();
            Smooth(LocalPlayer.I != null ? LocalPlayer.I.view : null);
            Smooth(Game.I != null ? Game.I.MenuCamera : null);
            Fx.Density(d.particles);
            bool potato = d.lighting == 0;
            if (potato)
            {
                Shader.EnableKeyword("_ARALIK_LOW");
            }
            else
            {
                Shader.DisableKeyword("_ARALIK_LOW");
            }
            AtmosphereFeature.Active = d.air > 0 && !potato;
            AtmosphereFeature.Divider = d.air >= 2 ? 2 : 3;
            AtmosphereFeature.Steps = d.air >= 2 ? 22 : 12;
            if (LevelRuntime.Current != null && LevelRuntime.Current.look != null)
            {
                LevelRuntime.Current.look.Apply();
                LevelRuntime.Current.look.ApplySettings(d);
            }
        }

        public static void ApplyWindow(SettingsData d)
        {
            if (Application.isBatchMode)
            {
                return;
            }
            int width = d.width > 0 ? d.width : Display.main.systemWidth;
            int height = d.height > 0 ? d.height : Display.main.systemHeight;
            FullScreenMode mode = d.windowMode == 1 ? FullScreenMode.ExclusiveFullScreen
                : d.windowMode == 2 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            Screen.SetResolution(width, height, mode);
        }
    }
}
