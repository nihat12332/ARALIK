Shader "Aralik/Water"
{
    // surface of the flooded levels; absorption below the surface is part of the fog in AralikCore
    Properties
    {
        [Normal] _BumpMap("Ripples", 2D) = "bump" {}
        _Shine("Reflection", Range(0, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }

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
            float4 _BumpMap_ST;
            half _Shine;
            CBUFFER_END
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            float4 _RippleSpots[8];         // xz, birth time, strength

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float3 position : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(position);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionWS;
                float time = _Time.y;
                half3 a = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, p.xz * 0.21 + time * float2(0.011, 0.017)));
                half3 b = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, p.xz * 0.57 - time * float2(0.023, 0.009)));
                float2 slope = (a.xy + b.xy * 0.7) * _WaterLevel.w;
            #if !defined(_ARALIK_LOW)
                for (int i = 0; i < 8; i++)
                {
                    float4 spot = _RippleSpots[i];
                    float age = time - spot.z;
                    if (spot.w > 0.0 && age < 3.0)
                    {
                        float2 away = p.xz - spot.xy;
                        float radius = length(away) + 0.001;
                        float ring = radius - age * 1.35;
                        slope += away / radius * sin(ring * 21.0) * exp(-ring * ring * 9.0) * exp(-age * 1.3) * spot.w;
                    }
                }
            #endif
                half3 n = normalize(half3(slope.x, 1.0, slope.y));
                half3 view = SafeNormalize(_WorldSpaceCameraPos - p);
                bool under = view.y < 0.0;
                n = under ? -n : n;
                half nv = saturate(dot(n, view));
                LevelLight light = SampleVolume(p + float3(0, 0.12, 0));
                half3 flux = light.flux + _LevelAmbient.rgb;
                half3 color;
                half alpha;
                Surface s = (Surface)0;
                s.position = p;
                s.normal = n;
                s.view = view;
                s.roughness = 0.04;
                if (!under)
                {
                    half fresnel = 0.035 + 0.965 * pow(1.0 - nv, 5.0);
                    float3 r = reflect(-view, n);
                    r.y = max(r.y, 0.05);
                #if defined(_ARALIK_LOW)
                    half3 mirror = flux * 0.34;
                #else
                    // the light that arrives where the mirrored ray would end, good enough for tiled walls and ceilings
                    float ceiling = LOAD_TEXTURE2D_LOD(_CellCeil, int2(floor(p.xz * _LevelParams.y)), 0).r;
                    float reach = min((ceiling - p.y - 0.3) / r.y, 9.0);
                    half3 mirror = SampleVolume(p + r * max(reach, 0.3)).flux * 0.46 + CeilingReflection(s, 1.0) * 3.2;
                #endif
                    color = mirror * fresnel * _Shine + _WaterTint.rgb * flux * 0.09;
                    alpha = saturate(fresnel * 0.92 + 0.10);
                }
                else
                {
                    // outside Snell's window the surface mirrors the murk below
                    half window = smoothstep(0.62, 0.72, nv);
                    half3 deep = _WaterTint.rgb * (flux * 0.45 + _CameraLight.rgb * 0.5);
                    color = lerp(deep, flux * 0.10, window);
                    alpha = lerp(0.94, 0.10, window);
                }
            #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint index = 0u; index < count; ++index)
                {
                    Light lamp = GetAdditionalLight(index, p);
                    color += lamp.color * lamp.distanceAttenuation * Glint(n, view, lamp.direction, 0.17) * 0.05;
                }
            #endif
                float distance = length(p - _WorldSpaceCameraPos);
                half haze = exp(-max(0.0, distance - _FogParams.z) * _FogParams.x);
                return half4(color * haze, alpha * haze);
            }
            ENDHLSL
        }
    }
}
