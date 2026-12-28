Shader "Hidden/Aralik/Screen"
{
    // full screen response to fear, damage, diving and unconsciousness
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "Screen"

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_ScreenSource);
            float4 _Screen0;        // unease, damage, under water, blackout
            float4 _Screen1;        // static, tint amount, pulse, camera feed
            float4 _Screen2;        // tint colour

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings output;
                output.position = GetFullScreenTriangleVertexPosition(id);
                output.uv = GetFullScreenTriangleTexCoord(id);
                return output;
            }

            float Hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 c = uv - 0.5;
                float time = _Time.y;
                float unease = _Screen0.x;
                float wet = _Screen0.z;
                float r2 = dot(c, c);
                float2 bend = float2(sin(uv.y * 9.0 + time * 0.9), cos(uv.x * 7.0 + time * 0.7)) * (0.0035 * unease * saturate(r2 * 5.0));
                bend += float2(sin(uv.y * 17.0 + time * 1.9), cos(uv.x * 13.0 + time * 1.6)) * 0.0030 * wet;
                bend -= c * (0.035 * unease * r2 * (1.0 + 0.35 * _Screen1.z));
                uv += bend;
                float split = (0.0022 * unease + 0.004 * _Screen0.y + 0.0012 * wet) * (0.3 + r2 * 4.0);
                half3 color;
                color.r = SAMPLE_TEXTURE2D_LOD(_ScreenSource, sampler_LinearClamp, uv + c * split * 2.0, 0).r;
                color.g = SAMPLE_TEXTURE2D_LOD(_ScreenSource, sampler_LinearClamp, uv, 0).g;
                color.b = SAMPLE_TEXTURE2D_LOD(_ScreenSource, sampler_LinearClamp, uv - c * split * 2.0, 0).b;
                if (wet > 0.01)
                {
                    half3 soft = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        float2 offset = float2(i & 1 ? 1 : -1, i & 2 ? 1 : -1) * 0.0022;
                        soft += SAMPLE_TEXTURE2D_LOD(_ScreenSource, sampler_LinearClamp, uv + offset, 0).rgb;
                    }
                    color = lerp(color, soft * 0.25, 0.65 * wet);
                }
                half grey = dot(color, half3(0.3, 0.59, 0.11));
                color = lerp(color, grey.xxx, saturate(unease * 0.55 + _Screen0.y * 0.3));
                float edge = saturate(r2 * 2.6);
                color *= 1.0 - edge * saturate(unease * (0.60 + 0.30 * _Screen1.z));
                color = lerp(color, half3(grey * 0.55 + 0.02, grey * 0.05, grey * 0.04), edge * _Screen0.y);
                color = lerp(color, color * _Screen2.rgb * 2.0, _Screen1.y);
                float noise = Hash(floor(input.position.xy * 0.5) + frac(time * 7.13) * 311.0);
                float line01 = Hash(float2(floor(input.position.y * 0.25), floor(time * 24.0)));
                color = lerp(color, noise.xxx * 0.35, _Screen1.x * (0.35 + 0.65 * step(0.82, line01)));
                color *= 1.0 - _Screen0.w;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
