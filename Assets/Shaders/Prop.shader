Shader "Aralik/Prop"
{
    Properties
    {
        [MainTexture] _BaseMap("Base", 2D) = "white" {}
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _MaskMap("AO, roughness, metallic", 2D) = "white" {}
        _EmissionMap("Emission", 2D) = "black" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission tint", Color) = (1, 1, 1, 1)
        _Tint("Masked tint", Color) = (1, 1, 1, 0)
        _Cutoff("Alpha cutoff", Range(0, 1)) = 0.5
        _Rim("Rim", Range(0, 2)) = 0
        _Sway("Sway", Range(0, 1)) = 0
        _Dissolve("Dissolve", Range(0, 1)) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha clip", Float) = 0
        [Toggle(_EMISSION)] _Emissive("Emissive", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "AralikCore.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        half4 _EmissionColor;
        half4 _Tint;
        half _Cutoff;
        half _Rim;
        half _Sway;
        half _Dissolve;
        half _Cull;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        float3 Place(float3 position)
        {
            float3 p = TransformObjectToWorld(position);
            if (_Sway > 0.001)
            {
                float k = saturate(position.y * 0.4) * _Sway;
                p.x += sin(_Time.y * 0.9 + p.z * 0.7 + p.y * 0.6) * 0.05 * k;
                p.z += sin(_Time.y * 0.7 + p.x * 0.8) * 0.04 * k;
            }
            return p;
        }

        void Clip(float2 uv, float2 pixel)
        {
        #if defined(_ALPHATEST_ON)
            clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a - _Cutoff);
        #endif
            if (_Dissolve > 0.001)
            {
                clip(Interleaved(pixel) - _Dissolve);
            }
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma multi_compile _ _ARALIK_LOW
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            TEXTURE2D(_BumpMap);
            TEXTURE2D(_MaskMap);
            TEXTURE2D(_EmissionMap);

            struct Attributes
            {
                float3 position : POSITION;
                half3 normal : NORMAL;
                half4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tangent : TEXCOORD2;
                float2 uv : TEXCOORD3;
                nointerpolation half4 user : TEXCOORD4;     // zone colour, highlight
            #if defined(_ARALIK_LOW)
                half3 flux : TEXCOORD5;
                half4 direction : TEXCOORD6;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 p = Place(input.position);
                output.positionWS = p;
                output.positionCS = TransformWorldToHClip(p);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.tangent = half4(TransformObjectToWorldDir(input.tangent.xyz), input.tangent.w * GetOddNegativeScale());
                output.uv = input.uv;
                uint user = unity_RendererUserValue;
                uint zone = user & 255u;
                output.user.rgb = zone == 0u ? half3(1, 1, 1) : _ZoneLight[zone].rgb;
                output.user.a = (user & 65536u) != 0u ? -1.0 : ((user >> 8) & 255u) / 255.0;
            #if defined(_ARALIK_LOW)
                LevelLight light = SampleVolume(p + output.normal * 0.06);
                output.flux = light.flux;
                output.direction = half4(light.direction, light.open);
            #endif
                return output;
            }

            half4 Frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Clip(input.uv, input.positionCS.xy);
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, input.uv).rgb;
                half3 n = normalize(input.normal) * (front ? 1.0 : -1.0);
                half3 normal = n;
            #if !defined(_ARALIK_LOW)
                half3 tn = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, input.uv));
                half3 t = normalize(input.tangent.xyz);
                half3 b = cross(n, t) * input.tangent.w;
                normal = normalize(t * tn.x + b * tn.y + n * tn.z);
            #endif
                Surface s;
                s.position = input.positionWS;
                s.normal = normal;
                s.view = SafeNormalize(_WorldSpaceCameraPos - input.positionWS);
                s.albedo = base.rgb * _BaseColor.rgb;
            #if !defined(_ALPHATEST_ON)
                s.albedo = lerp(s.albedo, base.rgb * _Tint.rgb * 1.35, (1.0 - base.a) * _Tint.a);
            #endif
                s.roughness = max(0.05, mask.g);
                s.metallic = mask.b;
                s.occlusion = mask.r;
                s.emission = 0;
                s.limit = input.user.a < 0.0 ? 0.16 : 1000.0;
                s.screen = GetNormalizedScreenSpaceUV(input.positionCS);
            #if defined(_EMISSION)
                s.emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_BaseMap, input.uv).rgb * _EmissionColor.rgb * input.user.rgb;
            #endif
                LevelLight light;
            #if defined(_ARALIK_LOW)
                light.flux = input.flux;
                light.direction = input.direction.xyz;
                light.open = input.direction.w;
            #else
                light = SampleVolume(input.positionWS + n * 0.06);
            #endif
                half3 irradiance = light.flux * Shape(normal, light.direction) + _LevelAmbient.rgb;
                irradiance += Caustics(input.positionWS, n, irradiance);
                s.occlusion *= lerp(0.6, 1.0, light.open);
            #if defined(_SCREEN_SPACE_OCCLUSION)
                s.occlusion = min(s.occlusion, SampleAmbientOcclusion(s.screen));
            #endif
                half3 color = Shade(s, irradiance, light.direction);
                half edge = 1.0 - saturate(dot(n, s.view));
                color *= 1.0 - _Rim * edge * edge * 0.8;
                color += half3(0.55, 0.62, 0.70) * (max(input.user.a, 0.0) * (0.05 + 0.55 * edge * edge * edge));
                color = ApplyFog(color, input.positionWS, irradiance, _FogParams.z);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float3 position : POSITION;
                half3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 p = Place(input.position);
                float3 n = TransformObjectToWorldNormal(input.normal);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 toLight = normalize(_LightPosition - p);
            #else
                float3 toLight = _LightDirection;
            #endif
                output.position = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, n, toLight)));
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Clip(input.uv, input.position.xy);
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
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ALPHATEST_ON

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.position = TransformWorldToHClip(Place(input.position));
                output.uv = input.uv;
                return output;
            }

            half Frag(Varyings input) : SV_Target
            {
                Clip(input.uv, input.position.xy);
                return input.position.z;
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
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ALPHATEST_ON

            struct Attributes
            {
                float3 position : POSITION;
                half3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half3 normal : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.position = TransformWorldToHClip(Place(input.position));
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Clip(input.uv, input.position.xy);
                return half4(normalize(input.normal), 0);
            }
            ENDHLSL
        }
    }
}
