Shader "Aralik/Glow"
{
    // lens of the recessed ceiling lamps; follows the flicker of its circuit
    Properties
    {
        _Boost("Brightness", Float) = 3.4
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "AralikCore.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float _Boost;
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
            #pragma multi_compile_fragment _ _ARALIK_LOW

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
                float4 zones : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                nointerpolation half3 light : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = TransformObjectToWorld(input.position);
                output.positionWS = position;
                output.positionCS = TransformWorldToHClip(Breathe(position));
                output.uv = input.uv;
                output.light = _ZoneLight[uint(input.zones.x * 255.0 + 0.5)].rgb;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 p = input.positionWS.xz;
                float2 rim = min(uv, 1.0 - uv);
                half edge = smoothstep(0.0, 0.05, min(rim.x, rim.y));
                half a = (uv.x - 0.29) / 0.105;
                half b = (uv.x - 0.71) / 0.105;
                half tubes = (exp(-a * a) + exp(-b * b)) * smoothstep(0.0, 0.10, rim.y);
                float2 cell = p * 70.0;
                float2 local = abs(frac(cell) - 0.5);
                half lens = lerp(1.16 - max(local.x, local.y) * 0.62, 1.0, saturate(max(fwidth(cell.x), fwidth(cell.y)) * 1.6));
                half4 grunge = SAMPLE_TEXTURE2D(_GrungeMap, sampler_GrungeMap, p * 0.23 + input.positionWS.y);
                half dust = 1.0 - saturate(grunge.r * 1.7 - 0.72) * 0.5 - saturate(0.10 - rim.y) * grunge.g * 3.0;
                half3 color = input.light * ((0.50 + 0.62 * tubes) * (0.35 + 0.65 * edge) * lens * dust * _Boost);
                LevelLight light = SampleVolume(input.positionWS - float3(0, 0.12, 0));
                color += (light.flux + _LevelAmbient.rgb) * (0.30 * lens * dust * (0.6 + 0.4 * edge));
                color = ApplyFog(color, input.positionWS, light.flux, _FogParams.z);
                return half4(color, 1);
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
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #include "AralikDepth.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment NormalFrag
            #include "AralikDepth.hlsl"
            ENDHLSL
        }

    }
}
