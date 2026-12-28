Shader "Aralik/Sky"
{
    Properties
    {
        _Low("Horizon", Color) = (0.12, 0.13, 0.15, 1)
        _High("Zenith", Color) = (0.02, 0.025, 0.04, 1)
        _Moon("Moon glow", Color) = (0.5, 0.55, 0.65, 1)
        _MoonDirection("Moon direction", Vector) = (0.3, 0.5, 0.6, 0)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "AralikCore.hlsl"

            half4 _Low;
            half4 _High;
            half4 _Moon;
            float4 _MoonDirection;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float3 position : POSITION)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position);
                output.direction = position;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                float up = saturate(d.y);
                half3 color = lerp(_Low.rgb, _High.rgb, pow(up, 0.45));
                float2 uv = d.xz / (up + 0.18) * 0.09 + _Time.y * 0.0009;
                half cloud = SAMPLE_TEXTURE2D_LOD(_GrungeMap, sampler_GrungeMap, uv, 1).g;
                color *= 0.65 + cloud * 0.75 * saturate(up * 4.0);
                float m = saturate(dot(d, normalize(_MoonDirection.xyz)));
                color += _Moon.rgb * (pow(m, 26.0) * 0.30 + pow(m, 5.0) * 0.07) * (0.5 + cloud);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
