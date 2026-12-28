Shader "Aralik/Stain"
{
    // multiplicative marks: water rings, mould, footprints, arrows
    Properties
    {
        [MainTexture] _BaseMap("Atlas", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero, Zero One
            ZWrite Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "AralikCore.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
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
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = TransformObjectToWorld(input.position);
                output.positionWS = position;
                output.positionCS = TransformWorldToHClip(Breathe(position));
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 mark = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                mark = PositivePow(max(mark, 0.004), input.color.rgb * 1.5);
                float distance = length(input.positionWS - _WorldSpaceCameraPos);
                half haze = 1.0 - exp(-max(0.0, distance - _FogParams.z) * _FogParams.x);
                mark = lerp(half3(1, 1, 1), mark, input.color.a * (1.0 - haze));
                return half4(mark, 1);
            }
            ENDHLSL
        }
    }
}
