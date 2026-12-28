using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Aralik
{
    /// <summary>Full screen feedback for sanity, damage, diving and blackouts. Skipped while everything is calm.</summary>
    public sealed class ScreenFeature : ScriptableRendererFeature
    {
        public static float Unease, Damage, Underwater, Blackout, Static, TintAmount, Pulse;
        public static Color Tint = Color.white;
        public Material material;

        Pass pass;

        public static bool Needed => Unease > 0.01f || Damage > 0.01f || Underwater > 0.01f || Blackout > 0.003f
            || Static > 0.01f || TintAmount > 0.01f;

        public static void Clear()
        {
            Unease = Damage = Underwater = Blackout = Static = TintAmount = Pulse = 0f;
        }

        public override void Create()
        {
            pass = new Pass { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (material == null || !Needed || renderingData.cameraData.cameraType != CameraType.Game)
            {
                return;
            }
            pass.material = material;
            renderer.EnqueuePass(pass);
        }

        sealed class Pass : ScriptableRenderPass
        {
            static readonly int Source = Shader.PropertyToID("_ScreenSource");
            static readonly int Screen0 = Shader.PropertyToID("_Screen0");
            static readonly int Screen1 = Shader.PropertyToID("_Screen1");
            static readonly int Screen2 = Shader.PropertyToID("_Screen2");

            public Material material;

            sealed class Data
            {
                public Material material;
                public TextureHandle source;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer)
                {
                    return;
                }
                TextureHandle color = resources.activeColorTexture;
                TextureDesc description = graph.GetTextureDesc(color);
                description.name = "_ScreenSource";
                description.clearBuffer = false;
                description.msaaSamples = MSAASamples.None;
                TextureHandle copy = graph.CreateTexture(description);
                graph.AddBlitPass(color, copy, Vector2.one, Vector2.zero, passName: "Aralik copy colour");
                using (var builder = graph.AddRasterRenderPass<Data>("Aralik screen", out Data data))
                {
                    data.material = material;
                    data.source = copy;
                    builder.UseTexture(copy);
                    builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                    builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (Data data, RasterGraphContext context) =>
                    {
                        context.cmd.SetGlobalTexture(Source, data.source);
                        context.cmd.SetGlobalVector(Screen0, new Vector4(Unease, Damage, Underwater, Blackout));
                        context.cmd.SetGlobalVector(Screen1, new Vector4(Static, TintAmount, Pulse, 0f));
                        context.cmd.SetGlobalVector(Screen2, Tint);
                        context.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3, 1);
                    });
                }
            }
        }
    }
}
