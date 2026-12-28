using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Aralik
{
    /// <summary>Atmosphere of a level: fog, exposure, grading and the shader globals that depend on the style.</summary>
    public sealed class LevelLook
    {
        static readonly int FogColor = Shader.PropertyToID("_FogColor");
        static readonly int FogParams = Shader.PropertyToID("_FogParams");
        static readonly int LevelAmbient = Shader.PropertyToID("_LevelAmbient");
        static readonly int LevelLookId = Shader.PropertyToID("_LevelLook");
        static readonly int CameraLight = Shader.PropertyToID("_CameraLight");
        static readonly int Unease = Shader.PropertyToID("_Unease");
        static readonly int WaterLevel = Shader.PropertyToID("_WaterLevel");

        readonly LevelBlueprint level;
        readonly GameObject volumeObject;
        readonly VolumeProfile profile;
        public readonly ColorAdjustments color;
        public readonly Bloom bloom;
        public readonly Vignette vignette;
        public readonly FilmGrain grain;
        public readonly ChromaticAberration aberration;
        public readonly Tonemapping tonemapping;
        public readonly ShadowsMidtonesHighlights tones;
        public readonly MotionBlur motion;
        public float fogBoost = 1f;
        Vector3 cameraLight;

        public LevelLook(LevelBlueprint level, Transform parent)
        {
            this.level = level;
            LevelStyle style = level.style;
            volumeObject = new GameObject("Look");
            volumeObject.transform.SetParent(parent, false);
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);
            color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(Mathf.Log(Mathf.Max(0.05f, style.exposure), 2f) + 0.55f);
            color.contrast.Override(style.contrast);
            color.saturation.Override(style.saturation);
            color.colorFilter.Override(Color.white);
            tones = profile.Add<ShadowsMidtonesHighlights>(true);
            tones.shadows.Override(Balance(style.shadowsTint));
            tones.highlights.Override(Balance(style.highlightsTint));
            bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.62f);
            bloom.tint.Override(new Color(1f, 0.97f, 0.90f));
            vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.26f);
            vignette.smoothness.Override(0.42f);
            grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Medium3);
            grain.intensity.Override(0.32f);
            grain.response.Override(0.75f);
            aberration = profile.Add<ChromaticAberration>(true);
            aberration.intensity.Override(0.06f);
            openSky = false;
            foreach (Cell cell in level.cells)
            {
                openSky |= cell.Has(CellFlags.Outdoor);
            }
            if (openSky)
            {
                Material sky = Bank.Surface("sky");
                Color fog = style.fogColor;
                level.vars.TryGetValue("moonYaw", out int moon);
                sky.SetColor("_Low", new Color(fog.r * 0.060f, fog.g * 0.060f, fog.b * 0.064f));
                sky.SetColor("_High", new Color(0.0052f, 0.0068f, 0.0115f));
                sky.SetColor("_Moon", new Color(0.13f, 0.155f, 0.20f));
                sky.SetVector("_MoonDirection", Quaternion.Euler(-30f, moon, 0f) * Vector3.forward);
                RenderSettings.skybox = sky;
            }
            motion = profile.Add<MotionBlur>(true);
            motion.active = false;
            Shader.SetGlobalTexture("_GrungeMap", Bank.Texture("Global/grunge"));
            Shader.SetGlobalTexture("_CausticMap", Bank.Texture("Global/caustics"));
            Shader.SetGlobalVector(WaterLevel, Vector4.zero);
            Shader.SetGlobalVector(Unease, Vector4.zero);
            Apply();
        }

        static bool openSky;

        /// <summary>Prepares a camera for this level: outside there is a sky, everywhere else there is nothing behind the walls.</summary>
        public static void Dress(Camera camera)
        {
            camera.clearFlags = openSky ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
        }

        /// <summary>Player preferences on top of the look of the level.</summary>
        public void ApplySettings(SettingsData d)
        {
            color.postExposure.Override(Mathf.Log(Mathf.Max(0.05f, level.style.exposure), 2f) + 0.55f + d.brightness);
            bloom.active = d.bloom;
            grain.active = d.grain > 0.01f;
            grain.intensity.Override(0.5f * d.grain);
            aberration.active = d.cameraEffects > 0.01f;
            aberration.intensity.Override(0.06f * d.cameraEffects);
            vignette.intensity.Override(0.14f + 0.12f * d.cameraEffects);
            motion.active = d.motionBlur;
            motion.intensity.Override(0.35f);
        }

        static Vector4 Balance(Color c)
        {
            float mean = (c.r + c.g + c.b) / 3f;
            return new Vector4(c.r / mean, c.g / mean, c.b / mean, 0f);
        }

        public void Apply()
        {
            LevelStyle style = level.style;
            Color fog = style.fogColor;
            bool march = AtmosphereFeature.Active;
            const float reach = 26f;
            Shader.SetGlobalVector(FogColor, new Vector4(fog.r, fog.g, fog.b, 0.012f));
            Shader.SetGlobalVector(FogParams, new Vector4(style.fogDensity * fogBoost, 0.55f, march ? reach : 0.5f, reach));
            Shader.SetGlobalVector(LevelAmbient, style.ambient);
            Shader.SetGlobalVector(LevelLookId, new Vector4(style.wetness, style.stain, style.caustics, 0f));
        }

        /// <summary>Follows the light around the camera, which tints the haze far away.</summary>
        public void Tick(LevelRuntime runtime, Vector3 eye, float delta)
        {
            Vector3 target = runtime.field != null ? runtime.field.Sample(eye, runtime.zones.values) : Vector3.zero;
            cameraLight = Vector3.Lerp(cameraLight, target, 1f - Mathf.Exp(-delta * 2.5f));
            Shader.SetGlobalVector(CameraLight, cameraLight);
        }

        public void SetUnease(float loss, float breathing, float pulse)
        {
            Shader.SetGlobalVector(Unease, new Vector4(loss, breathing, pulse, 0f));
        }

        public void Dispose()
        {
            if (profile != null)
            {
                Object.DestroyImmediate(profile);
            }
            if (volumeObject != null)
            {
                Object.DestroyImmediate(volumeObject);
            }
        }
    }
}
