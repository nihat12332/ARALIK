Shader "Aralik/Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Base (RGB) Roughness (A)", 2D) = "grey" {}
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _Tile("Tile size (m)", Float) = 2
        _BumpScale("Normal strength", Float) = 1
        _Metallic("Metallic", Range(0, 1)) = 0
        _RoughScale("Roughness scale", Float) = 1
        _Soak("Soaks water", Range(0, 1)) = 0
        _Grime("Grime", Range(0, 2)) = 1
        [Toggle(_VOLUME)] _Volume("Volume lit", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "AralikCore.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        float _Tile;
        half _BumpScale;
        half _Metallic;
        half _RoughScale;
        half _Soak;
        half _Grime;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _VOLUME
            #pragma multi_compile_fragment _ _ARALIK_LOW
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);

            struct Attributes
            {
                float3 position : POSITION;
                half4 normal : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 zones : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 color : COLOR;
            #if !defined(_VOLUME)
                float2 uv : TEXCOORD2;
                nointerpolation half3 zoneA : TEXCOORD3;
                nointerpolation half3 zoneB : TEXCOORD4;
                nointerpolation half3 zoneC : TEXCOORD5;
                nointerpolation half3 zoneD : TEXCOORD6;
            #endif
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = TransformObjectToWorld(input.position);
                output.positionWS = position;
                output.positionCS = TransformWorldToHClip(Breathe(position));
                output.normal = mul((float3x3)UNITY_MATRIX_M, input.normal.xyz);
                output.color = input.color;
            #if !defined(_VOLUME)
                output.uv = input.uv;
                ZoneSet zones = FetchZones(input.zones);
                output.zoneA = zones.a;
                output.zoneB = zones.b;
                output.zoneC = zones.c;
                output.zoneD = zones.d;
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionWS;
                half3 n = normalize(input.normal);
                half3 t;
                half3 b;
                float2 uv;
                if (abs(n.y) > 0.7)
                {
                    t = half3(1, 0, 0);
                    b = half3(0, 0, 1);
                    uv = p.xz;
                }
                else
                {
                #if defined(_VOLUME)
                    // round things are unrolled in flat strips, otherwise the pattern would swim across them
                    float strip = round(atan2(n.z, n.x) * 2.546479) / 2.546479;
                    t = half3(-sin(strip), 0, cos(strip));
                #else
                    t = normalize(half3(-n.z, 0, n.x));
                #endif
                    b = half3(0, 1, 0);
                    uv = float2(dot(p, t), p.y);
                }
                float2 suv = uv / _Tile;
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, suv);
                half4 grunge = SAMPLE_TEXTURE2D(_GrungeMap, sampler_GrungeMap, uv * 0.061 + float2(p.y, n.x) * 0.021);
                half3 albedo = base.rgb * _BaseColor.rgb;
                half roughness = saturate(base.a * _RoughScale);
                half stain = _LevelLook.y * _Grime;

            #if defined(_VOLUME)
                albedo *= input.color.rgb;
                half grime = 0;
            #else
                // dirt gathers above the skirting and under the ceiling; walls carry height in the vertex colour
                half low = input.color.r * 4.0;
                half high = input.color.g * 4.0;
                half grime = 0;
                if (abs(n.y) < 0.5)
                {
                    half band = saturate(1.0 - low / (0.25 + grunge.g * 0.9)) * 0.55
                        + saturate(1.0 - high / (0.12 + grunge.b * 0.7)) * 0.40;
                    half streak = saturate(grunge.b * 1.7 - 0.95) * 0.30;
                    grime = saturate(band + streak) * stain;
                }
                else
                {
                    grime = saturate(grunge.r * 1.5 - 0.72) * 0.42 * stain;
                }
                albedo *= lerp(half3(1, 1, 1), half3(0.44, 0.36, 0.25), grime);
                albedo *= 1.0 + (grunge.g - 0.5) * 0.28 * saturate(stain);
            #endif

                half wet = 0;
                if (n.y > 0.6 && _LevelLook.x > 0.001)
                {
                    half pool = saturate((grunge.a - 1.0 + _LevelLook.x) * 5.0);
                    wet = pool;
                    half damp = saturate((grunge.a - 0.75 + _LevelLook.x) * 2.2);
                    albedo *= lerp(1.0, 0.52, max(damp * 0.85, pool) * lerp(0.75, 1.0, _Soak));
                    roughness = lerp(roughness, lerp(0.07, 0.42, _Soak), pool);
                }

                half3 normal = n;
            #if !defined(_ARALIK_LOW)
                half3 tn = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, suv), _BumpScale * (1.0 - wet * lerp(0.92, 0.35, _Soak)));
                normal = normalize(t * tn.x + b * tn.y + n * tn.z);
            #endif

                Surface s;
                s.position = p;
                s.normal = normal;
                s.view = SafeNormalize(_WorldSpaceCameraPos - p);
                s.albedo = albedo;
                s.roughness = roughness;
                s.metallic = _Metallic;
                s.occlusion = 1;
                s.emission = 0;
                s.limit = 1000.0;
                s.screen = GetNormalizedScreenSpaceUV(input.positionCS);

                half3 irradiance;
                half3 direction;
            #if defined(_VOLUME)
                LevelLight light = SampleVolume(p + n * 0.05);
                irradiance = light.flux * Shape(normal, light.direction);
                direction = light.direction;
                s.occlusion = lerp(0.55, 1.0, light.open);
            #else
                half4 amount = DecodeLight(SAMPLE_TEXTURE2D_LOD(_LevelLM, sampler_LinearClamp, input.uv, 0));
                half4 packed = SAMPLE_TEXTURE2D_LOD(_LevelDir, sampler_LinearClamp, input.uv, 0);
                ZoneSet zones;
                zones.a = input.zoneA;
                zones.b = input.zoneB;
                zones.c = input.zoneC;
                zones.d = input.zoneD;
                irradiance = MixZones(zones, amount);
                direction = packed.xyz * 2.0 - 1.0;
                #if !defined(_ARALIK_LOW)
                irradiance *= clamp(Shape(normal, direction) / max(0.12, Shape(n, direction)), 0.35, 1.9);
                #endif
                s.occlusion = lerp(1.0, packed.a, 0.65);
            #endif
            #if defined(_SCREEN_SPACE_OCCLUSION)
                s.occlusion = min(s.occlusion, SampleAmbientOcclusion(s.screen));
            #endif
                irradiance += _LevelAmbient.rgb;
                irradiance += Caustics(p, n, irradiance);
                half3 color = Shade(s, irradiance, direction);
                color = ApplyFog(color, p, irradiance, _FogParams.z);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            float4 Vert(float3 position : POSITION, half4 normal : NORMAL) : SV_POSITION
            {
                float3 p = TransformObjectToWorld(position);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 toLight = normalize(_LightPosition - p);
            #else
                float3 toLight = _LightDirection;
            #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, normal.xyz, toLight)));
            }

            half4 Frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Vert(float3 position : POSITION) : SV_POSITION
            {
                return TransformWorldToHClip(Breathe(TransformObjectToWorld(position)));
            }

            half Frag(float4 position : SV_POSITION) : SV_Target
            {
                return position.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
            };

            Varyings Vert(float3 position : POSITION, half4 normal : NORMAL)
            {
                Varyings output;
                output.position = TransformWorldToHClip(Breathe(TransformObjectToWorld(position)));
                output.normal = normal.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(normalize(input.normal), 0);
            }
            ENDHLSL
        }
    }
}
