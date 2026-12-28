Shader "Aralik/Glass"
{
    Properties
    {
        _Tint("Tint", Color) = (0.55, 0.62, 0.58, 1)
        _Dirt("Dirt", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _ARALIK_LOW
            #include "AralikCore.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _Dirt;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                half4 normal : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normal : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = TransformObjectToWorld(input.position);
                output.positionWS = position;
                output.positionCS = TransformWorldToHClip(Breathe(position));
                output.normal = TransformObjectToWorldNormal(input.normal.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionWS;
                half3 view = SafeNormalize(_WorldSpaceCameraPos - p);
                half3 n = normalize(input.normal);
                n = dot(n, view) < 0.0 ? -n : n;
                float2 uv = abs(n.y) > 0.7 ? p.xz : float2(p.x + p.z, p.y);
                half4 grunge = SAMPLE_TEXTURE2D(_GrungeMap, sampler_GrungeMap, uv * 0.31);
                half dirt = saturate(grunge.r * 0.55 + grunge.b * 0.65 - 0.25) * _Dirt;
                half fresnel = 0.05 + 0.95 * Pow4(1.0 - saturate(dot(n, view)));
                LevelLight light = SampleVolume(p + n * 0.1);
                half3 flux = light.flux + _LevelAmbient.rgb;
                half3 color = flux * (_Tint.rgb * dirt * 0.30 + fresnel * 0.24);
            #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint index = 0u; index < count; ++index)
                {
                    Light lamp = GetAdditionalLight(index, p);
                    half3 radiance = lamp.color * lamp.distanceAttenuation;
                    color += radiance * (Glint(n, view, lamp.direction, 0.16) * 0.05 + dirt * 0.10);
                }
            #endif
                half alpha = saturate(dirt * 0.45 + fresnel * 0.35 + 0.05);
                float distance = length(p - _WorldSpaceCameraPos);
                half haze = exp(-max(0.0, distance - _FogParams.z) * _FogParams.x);
                return half4(color * haze, alpha * haze);
            }
            ENDHLSL
        }
    }
}
