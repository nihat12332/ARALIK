Shader "Hidden/Aralik/Atmosphere"
{
    // light scattered in the air: the baked volume plus the torch beams
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "AralikCore.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        TEXTURE2D(_AirTexture);
        float4 _AirSize;                // width, height, 1 / width, 1 / height of the low resolution target
        float4 _AirQuality;             // steps, frame, torch strength, noise
        int _TorchCount;
        float4 _TorchPos[8];            // position, range
        float4 _TorchDir[8];            // direction, cosine of the outer angle
        float4 _TorchColor[8];          // colour, cosine of the inner angle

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

        float3 WorldPosition(float2 uv, float depth)
        {
            return ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
        }
        ENDHLSL

        Pass
        {
            Name "March"

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                float depth = SampleSceneDepth(input.uv);
            #if UNITY_REVERSED_Z
                depth = max(depth, 0.00001);
            #else
                depth = min(depth, 0.99999);
            #endif
                float3 target = WorldPosition(input.uv, depth);
                float3 origin = _WorldSpaceCameraPos;
                float3 ray = target - origin;
                float full = length(ray);
                ray /= full;
                float reach = min(full, _FogParams.w);
                int steps = (int)_AirQuality.x;
                float jitter = Interleaved(input.position.xy + _AirQuality.y * 5.588238);
                float3 sum = 0;
                float transmittance = 1;
                float previous = 0;
                for (int i = 0; i < steps; i++)
                {
                    // denser samples near the camera
                    float k = (i + jitter) / steps;
                    float next = reach * k * k * 0.6 + reach * k * 0.4;
                    float width = next - previous;
                    float3 p = origin + ray * (previous + width * 0.5);
                    previous = next;
                    LevelLight light = SampleVolume(p);
                    half cloud = SAMPLE_TEXTURE2D_LOD(_GrungeMap, sampler_GrungeMap, p.xz * 0.043 + float2(_Time.y * 0.004, p.y * 0.05), 2).g;
                    float density = _FogParams.x * lerp(1.0, saturate(cloud * 2.2 - 0.35) * 1.6, _FogParams.y);
                    half3 scatter = light.flux * 0.5 + _FogColor.a;
                    for (int t = 0; t < _TorchCount; t++)
                    {
                        float3 away = p - _TorchPos[t].xyz;
                        float range = length(away);
                        float3 to = away / max(range, 0.001);
                        float cone = saturate((dot(to, _TorchDir[t].xyz) - _TorchDir[t].w) / max(0.001, _TorchColor[t].w - _TorchDir[t].w));
                        float fall = saturate(1.0 - range / _TorchPos[t].w);
                        float phase = 0.35 + 0.65 * pow(saturate(dot(to, -ray) * 0.5 + 0.5), 3.0) + 0.5 * pow(saturate(dot(to, ray) * 0.5 + 0.5), 6.0);
                        scatter += _TorchColor[t].rgb * (cone * cone * fall * fall / (0.6 + range * range * 0.10) * phase * _AirQuality.z);
                    }
                    float step = exp(-density * width);
                    sum += _FogColor.rgb * scatter * (transmittance * (1.0 - step));
                    transmittance *= step;
                }
                return half4(sum, transmittance);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One SrcAlpha, Zero One

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                // depth aware upsample of the half resolution march
                float center = LinearEyeDepth(SampleSceneDepth(input.uv), _ZBufferParams);
                float2 pixel = input.uv * _AirSize.xy - 0.5;
                float2 base = floor(pixel);
                float2 f = pixel - base;
                half4 sum = 0;
                float total = 0;
                for (int y = 0; y <= 1; y++)
                {
                    for (int x = 0; x <= 1; x++)
                    {
                        float2 uv = (base + float2(x, y) + 0.5) * _AirSize.zw;
                        float other = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                        float weight = (x ? f.x : 1.0 - f.x) * (y ? f.y : 1.0 - f.y);
                        weight = (weight + 0.02) / (0.06 + abs(other - center) * 2.0 / max(0.5, center * 0.25));
                        sum += SAMPLE_TEXTURE2D_LOD(_AirTexture, sampler_LinearClamp, uv, 0) * weight;
                        total += weight;
                    }
                }
                return sum / total;
            }
            ENDHLSL
        }
    }
}
