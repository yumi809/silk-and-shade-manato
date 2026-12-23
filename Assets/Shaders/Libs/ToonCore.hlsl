#ifndef TOON_CORE_INCLUDED
#define TOON_CORE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Assets/Shaders/Libs/Node.hlsl"

float _RimIntensity;
float _RimThreshold;
float _RimSoftness;
float _ES_AvatarRimWidth;
float3 _ES_AvatarBackRimColor;
float _ES_AvatarBackRimIntensity;
float3 _ES_AvatarFrontRimColor;
float _ES_AvatarFrontRimIntensity;
float _ES_AvatarRimWidthScale;

TEXTURE2D(_FaceMapTex);
SAMPLER(sampler_FaceMapTex);


// Keep pale diffuse surfaces below the bloom threshold while preserving
// the painted shadow ramp and the separate specular and emission layers.
half3 ShapeDaylightDiffuse(half3 diffuse, half3 albedo, half wrappedNdotL, half daylight)
{
    half pale = smoothstep(0.38h, 0.86h, min(albedo.r, albedo.g));
    half facing = saturate(wrappedNdotL);
    half3 tint = lerp(half3(0.74h, 0.53h, 0.56h), half3(0.94h, 0.76h, 0.72h), facing);
    return diffuse * lerp(1.0h, tint, pale * saturate(daylight));
}

float miHoYoCalculateDepthRimLight(float2 screenPos, float rimWidth, float depth)
{
    float depthSelf = Linear01Depth(depth, _ZBufferParams);

    float rimFactor = depthSelf * _ProjectionParams.z + 3.0;

    float2 offsetCoord = screenPos + float2(rimWidth / rimFactor, 0.0);
    float offsetDepth = SAMPLE_TEXTURE2D_LOD(_CameraDepthTexture, sampler_CameraDepthTexture, offsetCoord, 0).r;
    offsetDepth = Linear01Depth(offsetDepth, _ZBufferParams);

    float depthDiff = offsetDepth - depthSelf;
    depthDiff = pow(max(depthDiff, 0.000001), 0.015);
    // depthDiff = smoothstep(0.0, 1.0, (depthDiff - 0.82) * 12.5);
    depthDiff = SmoothValue(_RimThreshold, _RimSoftness, (depthDiff - 0.82) * 12.5);
    return depthDiff;
}

float3 ApplyRimLight(float3 color, float2 screenUV, float3 V, float3 N, float NdotV, float depth, float atten)
{
    #ifdef _RIM_LIGHT
    {
        float y = cross(V, N).y;
        float signNV = y > 0 ? -1.0 : 1.0;
        float rimWidth = _ES_AvatarRimWidth * _ES_AvatarRimWidthScale * signNV * 0.0044;
        float depthRim = miHoYoCalculateDepthRimLight(screenUV, rimWidth, depth);
        // 计算前后边缘光颜色
        float frontRimFactor = saturate(NdotV);
        float backRimFactor = saturate(-NdotV);
        float3 frontRimColor = _ES_AvatarFrontRimColor * _ES_AvatarFrontRimIntensity;
        float3 backRimColor = _ES_AvatarBackRimColor * _ES_AvatarBackRimIntensity;
        float3 rimColor = frontRimColor * frontRimFactor + backRimColor * backRimFactor;

        float3 baseColor = saturate(color * 5.0 + 0.3);
        rimColor = baseColor * rimColor * depthRim;

        rimColor = atten < 0.5 ? rimColor * 0.5 : rimColor;
        return rimColor * _RimIntensity;
    }
    #else
    return 0;
    #endif
}


float3 CalculateFaceShadowUV(float3 L, float2 uv)
{
    float3 faceShadowUV;
    float3 forward = GetModelForwardDir();
    float3 left = -GetModelRightDir();
    //L.xz:光源方向在水平面上的投影
    float lightAtten = 1 - (dot(L.xz, forward.xz) * 0.5 + 0.5);
    float filpU = sign(dot(L.xz, left.xz));
    faceShadowUV.xy = uv * float2(filpU, 1);
    faceShadowUV.z = lightAtten;
    return faceShadowUV;
}

float GetFaceShadow(float3 faceShadowUV, float offset, float softness)
{
    float faceShadowAlpha = SAMPLE_TEXTURE2D(_FaceMapTex, sampler_FaceMapTex, faceShadowUV).a;
    float faceShadow = SmoothValue(faceShadowUV.z + offset, softness, faceShadowAlpha);
    // faceShadow = faceShadow * shadowAtten;
    return faceShadow;
}


#endif
