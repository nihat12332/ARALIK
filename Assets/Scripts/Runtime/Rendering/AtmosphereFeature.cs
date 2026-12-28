using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Aralik
{
    /// <summary>Half resolution ray march through the baked light volume and the torch beams.</summary>
    public sealed class AtmosphereFeature : ScriptableRendererFeature
    {
        public static bool Active;
        public static int Steps = 14;
        public static int Divider = 2;
        public static float TorchStrength = 1f;
        public Material material;

        Pass pass;

        public override void Create()
        {
            pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!Active || material == null || renderingData.cameraData.cameraType != CameraType.Game)
            {
                return;
            }
            pass.material = material;
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        sealed class Pass : ScriptableRenderPass
        {
            static readonly int AirTexture = Shader.PropertyToID("_AirTexture");
            static readonly int AirSize = Shader.PropertyToID("_AirSize");
            static readonly int AirQuality = Shader.PropertyToID("_AirQuality");

            public Material material;

            sealed class Data
            {
                public Material material;
                public TextureHandle source;
                public Vector4 size;
                public Vector4 quality;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var camera = frame.Get<UniversalCameraData>();
                if (!resources.cameraDepthTexture.IsValid())
                {
                    return;
                }
                RenderTextureDescriptor target = camera.cameraTargetDescriptor;
                int width = Mathf.Max(16, target.width / Divider);
                int height = Mathf.Max(16, target.height / Divider);
                var description = new TextureDesc(width, height)
                {
                    name = "_AirTexture",
                    format = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    clearBuffer = false,
                    msaaSamples = MSAASamples.None,
                };
                TextureHandle air = graph.CreateTexture(description);
                var size = new Vector4(width, height, 1f / width, 1f / height);
                var quality = new Vector4(Steps, Time.frameCount % 32, TorchStrength, 0f);
                using (var builder = graph.AddRasterRenderPass<Data>("Aralik air march", out Data data))
                {
                    data.material = material;
                    data.size = size;
                    data.quality = quality;
                    builder.UseTexture(resources.cameraDepthTexture);
                    builder.SetRenderAttachment(air, 0, AccessFlags.WriteAll);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (Data data, RasterGraphContext context) =>
                    {
                        context.cmd.SetGlobalVector(AirSize, data.size);
                        context.cmd.SetGlobalVector(AirQuality, data.quality);
                        context.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3, 1);
                    });
                }
                using (var builder = graph.AddRasterRenderPass<Data>("Aralik air composite", out Data data))
                {
                    data.material = material;
                    data.source = air;
                    data.size = size;
                    data.quality = quality;
                    builder.UseTexture(air);
                    builder.UseTexture(resources.cameraDepthTexture);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (Data data, RasterGraphContext context) =>
                    {
                        context.cmd.SetGlobalTexture(AirTexture, data.source);
                        context.cmd.DrawProcedural(Matrix4x4.identity, data.material, 1, MeshTopology.Triangles, 3, 1);
                    });
                }
            }
        }
    }
}
