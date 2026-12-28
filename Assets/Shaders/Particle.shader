Shader "Aralik/Particle"
{
    Properties
    {
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        [HDR] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _Lit("Lit by the level", Range(0, 1)) = 1
        _Soft("Soft distance", Float) = 0.6
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Destination", Float) = 10
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ARALIK_LOW
            #include "AralikCore.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Lit;
            float _Soft;
            float _DstBlend;
            CBUFFER_END
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float3 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float3 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 p = TransformObjectToWorld(input.position);
                output.positionCS = TransformWorldToHClip(p);
                output.uv = float3(input.uv, output.positionCS.w);
                half3 light = SampleVolume(p).flux * 0.75 + _LevelAmbient.rgb;
            #if defined(_ADDITIONAL_LIGHTS)
                uint count = min(GetAdditionalLightsCount(), 4u);
                for (uint index = 0u; index < count; ++index)
                {
                    Light lamp = GetAdditionalLight(index, p);
                    light += lamp.color * (lamp.distanceAttenuation * 0.30);
                }
            #endif
                output.color = input.color * _BaseColor;
                output.color.rgb *= lerp(half3(1, 1, 1), light, _Lit);
                float distance = length(p - _WorldSpaceCameraPos);
                output.color.a *= saturate(distance * 1.4 - 0.25) * exp(-max(0.0, distance - 4.0) * _FogParams.x * 0.6);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv.xy) * input.color;
            #if !defined(_ARALIK_LOW)
                if (_Soft > 0.001)
                {
                    float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
                    float scene = LinearEyeDepth(SampleSceneDepth(screen), _ZBufferParams);
                    color.a *= saturate((scene - input.uv.z) / _Soft);
                }
            #endif
                color.rgb *= color.a;
                return color;
            }
            ENDHLSL
        }
    }
}
