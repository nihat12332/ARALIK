#ifndef ARALIK_CORE_INCLUDED
#define ARALIK_CORE_INCLUDED

// Fixed choices instead of keywords: every keyword doubles the number of variants to compile and to load.
#define _ADDITIONAL_LIGHTS 1
#if !defined(_ARALIK_LOW)
    #define _SHADOWS_SOFT 1
    #define _LIGHT_COOKIES 1
#endif

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// ---------------------------------------------------------------- level wide data, set once per level or frame
float4 _ZoneLight[256];         // colour x level x flicker of every lamp circuit
float4 _LevelParams;            // cell size, 1 / cell size, 1 / width, 1 / height
float4 _VolParams;              // bottom, 1 / height, layers
float4 _FogColor;               // rgb, floor of the scattered light in a
float4 _FogParams;              // density, noise, start distance, march distance
float4 _CameraLight;            // light around the camera
float4 _LevelAmbient;
float4 _LevelLook;              // wetness, stain, caustics, time
float4 _WaterLevel;             // height, active, murk, ripple
float4 _WaterTint;
float4 _Unease;                 // sanity loss 0..1, breathing, pulse, -

TEXTURE2D(_LevelLM);
TEXTURE2D(_LevelDir);
TEXTURE3D(_LevelVol);
TEXTURE3D(_LevelVolDir);
TEXTURE2D(_CellZone);
TEXTURE2D(_CellCeil);
TEXTURE2D(_CeilGlow);
TEXTURE2D(_GrungeMap);
TEXTURE2D(_CausticMap);
SAMPLER(sampler_CeilGlow);
SAMPLER(sampler_GrungeMap);

struct ZoneSet
{
    half3 a, b, c, d;
};

ZoneSet FetchZones(float4 packed)
{
    uint4 id = uint4(packed * 255.0 + 0.5);
    ZoneSet zones;
    zones.a = _ZoneLight[id.x].rgb;
    zones.b = _ZoneLight[id.y].rgb;
    zones.c = _ZoneLight[id.z].rgb;
    zones.d = _ZoneLight[id.w].rgb;
    return zones;
}

half3 MixZones(ZoneSet zones, half4 amount)
{
    return zones.a * amount.x + zones.b * amount.y + zones.c * amount.z + zones.d * amount.w;
}

half4 DecodeLight(half4 encoded)
{
    return encoded * encoded * 5.0;
}

// ---------------------------------------------------------------- light volume

struct LevelLight
{
    half3 flux;         // light arriving from all sides
    half3 direction;    // average direction, length is how directional the light is
    half open;
};

LevelLight SampleVolume(float3 position)
{
    float2 grid = position.xz * _LevelParams.y;
    float2 size = 1.0 / _LevelParams.zw;
    grid = clamp(grid, 0.001, size - 0.001);
    float2 cell = floor(grid);
    float2 local = grid - cell;
    float2 uv = (cell * 3.0 + 0.5 + local * 2.0) * _LevelParams.zw / 3.0;
    float y = saturate((position.y - _VolParams.x) * _VolParams.y);
    float w = (y * (_VolParams.z - 1.0) + 0.5) / _VolParams.z;
    half4 amount = DecodeLight(SAMPLE_TEXTURE3D_LOD(_LevelVol, sampler_LinearClamp, float3(uv, w), 0));
    half4 packed = SAMPLE_TEXTURE3D_LOD(_LevelVolDir, sampler_LinearClamp, float3(uv, w), 0);
    ZoneSet zones = FetchZones(LOAD_TEXTURE2D_LOD(_CellZone, int2(cell), 0));
    LevelLight light;
    // lamps outside do not shine up into the sky for ever
    float above = max(0.0, position.y - _VolParams.x - 1.0 / _VolParams.y);
    light.flux = MixZones(zones, amount) / (1.0 + above * above * 0.4);
    light.direction = packed.xyz * 2.0 - 1.0;
    light.open = packed.a;
    return light;
}

half Shape(half3 normal, half3 direction)
{
    half directional = saturate(length(direction));
    return (1.0 - directional) * (0.78 + 0.22 * normal.y) + max(0.0, dot(normal, direction));
}

// ---------------------------------------------------------------- surface response

struct Surface
{
    float3 position;
    half3 normal;
    half3 view;
    half3 albedo;
    half roughness;
    half metallic;
    half occlusion;
    half3 emission;
    float2 screen;
    half limit;             // most light a single lamp may add
};

half Glint(half3 normal, half3 view, half3 light, half roughness)
{
    float r2 = max(roughness * roughness, 0.0064);
    float3 h = SafeNormalize(float3(light) + float3(view));
    float nh = saturate(dot(normal, h));
    float lh = saturate(dot(light, h));
    float d = nh * nh * (r2 * r2 - 1.0) + 1.00001;
    return min(half(r2 * r2 / (d * d * max(0.1, lh * lh) * (r2 * 4.0 + 2.0))), 24.0);
}

float _ReflectionGain;      // graphics setting, 0 = off

// Mirror image of the lamps in the ceiling. Gives wet and polished floors a believable reflection for one texture read.
half3 CeilingReflection(Surface s, half fresnel)
{
#if defined(_ARALIK_LOW)
    return 0;
#else
    float3 r = reflect(-s.view, s.normal);
    if (r.y < 0.04 || s.roughness > 0.72 || _ReflectionGain <= 0.0)
    {
        return 0;
    }
    float2 cell = floor(s.position.xz * _LevelParams.y);
    float ceiling = LOAD_TEXTURE2D_LOD(_CellCeil, int2(cell), 0).r;
    float t = (ceiling - s.position.y) / r.y;
    if (t < 0.0 || t > 22.0)
    {
        return 0;
    }
    float2 hit = s.position.xz + r.xz * t;
    float2 uv = hit * _LevelParams.y * _LevelParams.zw;
    if (any(uv < 0.0) || any(uv > 1.0))
    {
        return 0;
    }
    float lod = saturate(s.roughness * 1.35) * 5.0 + log2(1.0 + t * 0.12);
    half4 glow = SAMPLE_TEXTURE2D_LOD(_CeilGlow, sampler_CeilGlow, uv, lod) * 5.67;
    ZoneSet zones = FetchZones(LOAD_TEXTURE2D_LOD(_CellZone, int2(floor(hit * _LevelParams.y)), 0));
    half fade = saturate(1.0 - t / 22.0);
    return MixZones(zones, glow) * (fresnel * fade * fade * saturate(1.25 - s.roughness * 1.4) * _ReflectionGain);
#endif
}

half3 Shade(Surface s, half3 irradiance, half3 direction)
{
    half3 f0 = lerp(half3(0.04, 0.04, 0.04), s.albedo, s.metallic);
    half3 diffuse = s.albedo * (1.0 - s.metallic * 0.85);
    half3 result = diffuse * irradiance * s.occlusion;
    half nv = saturate(dot(s.normal, s.view));
#if !defined(_ARALIK_LOW)
    half directional = saturate(length(direction));
    half3 l = SafeNormalize(direction + s.normal * 0.15);
    result += f0 * irradiance * (Glint(s.normal, s.view, l, s.roughness) * directional * s.occlusion);
    half fresnel = Pow4(1.0 - nv);
    half gloss = 1.0 - s.roughness;
    half3 grazing = f0 + (max(gloss.xxx, f0) - f0) * fresnel;
    result += irradiance * grazing * (0.35 * gloss * s.occlusion);
    if (s.normal.y > 0.5)
    {
        result += CeilingReflection(s, grazing.g + 0.02) * s.occlusion;
    }
#endif
#if defined(_ADDITIONAL_LIGHTS)
    uint lightsCount = GetAdditionalLightsCount();
    for (uint index = 0u; index < lightsCount; ++index)
    {
        Light light = GetAdditionalLight(index, s.position, half4(1, 1, 1, 1), true);
        half nl = saturate(dot(s.normal, light.direction));
        half3 radiance = min(light.color * (light.distanceAttenuation * light.shadowAttenuation * nl), s.limit);
        result += diffuse * radiance;
    #if !defined(_ARALIK_LOW)
        result += f0 * radiance * Glint(s.normal, s.view, light.direction, s.roughness);
    #endif
    }
#endif
    return result + s.emission;
}

// ---------------------------------------------------------------- water and fog

half3 Caustics(float3 position, half3 normal, half3 flux)
{
#if defined(_ARALIK_LOW)
    return 0;
#else
    if (_LevelLook.z < 0.01)
    {
        return 0;
    }
    float time = _Time.y;
    float2 uv = position.xz * 0.23 + position.y * 0.11;
    half a = SAMPLE_TEXTURE2D(_CausticMap, sampler_LinearRepeat, uv + float2(time * 0.021, time * 0.013)).r;
    half b = SAMPLE_TEXTURE2D(_CausticMap, sampler_LinearRepeat, uv * 1.31 - float2(time * 0.017, -time * 0.023)).r;
    half caustic = min(a, b) * 2.6;
    half under = _WaterLevel.y > 0.5 ? saturate((_WaterLevel.x - position.y) * 3.0) : 0.0;
    half above = _WaterLevel.y > 0.5 ? saturate(1.0 - (position.y - _WaterLevel.x) / 3.5) * 0.42 : 0.0;
    return flux * caustic * _LevelLook.z * max(under, above);
#endif
}

half3 ApplyFog(half3 color, float3 position, half3 local, float start)
{
    float distance = length(position - _WorldSpaceCameraPos);
    float amount = 1.0 - exp(-max(0.0, distance - start) * _FogParams.x);
    half3 light = local * 0.5 + _CameraLight.rgb * 0.5 + _FogColor.a;
    color = lerp(color, _FogColor.rgb * light, saturate(amount));
    if (_WaterLevel.y > 0.5)
    {
        // light absorbed along the part of the ray that runs under water
        float cameraDepth = _WaterLevel.x - _WorldSpaceCameraPos.y;
        float pointDepth = _WaterLevel.x - position.y;
        float wet = cameraDepth > 0.0 && pointDepth > 0.0 ? 1.0
            : cameraDepth > 0.0 ? cameraDepth / max(0.001, cameraDepth - pointDepth)
            : pointDepth > 0.0 ? pointDepth / max(0.001, pointDepth - cameraDepth) : 0.0;
        float path = distance * wet;
        half3 absorb = exp(-path * _WaterLevel.z * half3(1.0, 0.42, 0.34));
        color = lerp(_WaterTint.rgb * (local * 0.35 + _CameraLight.rgb * 0.65 + 0.01), color, absorb);
    }
    return color;
}

half Interleaved(float2 pixel)
{
    return frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
}

float3 Breathe(float3 position)
{
    if (_Unease.y < 0.001)
    {
        return position;
    }
    float3 q = position * 0.55 + _Time.y * float3(0.21, 0.17, 0.19);
    float3 offset = float3(sin(q.y * 2.1 + q.z * 1.3), sin(q.x * 1.7 - q.z * 0.9) * 0.4, sin(q.x * 1.1 + q.y * 2.3));
    float distance = length(position - _WorldSpaceCameraPos);
    return position + offset * (_Unease.y * 0.09 * saturate((distance - 2.5) * 0.25));
}

#endif
