#ifndef ARALIK_DEPTH_INCLUDED
#define ARALIK_DEPTH_INCLUDED

// depth only and depth normal passes shared by simple opaque shaders
struct DepthAttributes
{
    float3 position : POSITION;
    half4 normal : NORMAL;
};

struct DepthVaryings
{
    float4 position : SV_POSITION;
    half3 normal : TEXCOORD0;
};

DepthVaryings DepthVert(DepthAttributes input)
{
    DepthVaryings output;
    output.position = TransformWorldToHClip(Breathe(TransformObjectToWorld(input.position)));
    output.normal = TransformObjectToWorldNormal(input.normal.xyz);
    return output;
}

half DepthFrag(DepthVaryings input) : SV_Target
{
    return input.position.z;
}

half4 NormalFrag(DepthVaryings input) : SV_Target
{
    return half4(normalize(input.normal), 0);
}

#endif
