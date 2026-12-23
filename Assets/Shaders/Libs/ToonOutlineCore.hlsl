#ifndef TOON_OUTLINE_INCLUDED
#define TOON_OUTLINE_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Assets/Shaders/Libs/Node.hlsl"


struct Attributes
{
    float4 positionOS : POSITION;
    float2 uv : TEXCOORD0;
    float4 color : COLOR;
    float3 normalOS : NORMAL;
    float3 tangentOS : TANGENT;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float4 color : COLOR;
    float3 normalWS : TEXCOORD1;
};

// #pragma enable_d3d11_debug_symbols
Varyings ToonOutlineVertex(Attributes input)
{
    Varyings output;
    if (_OutlineType == 0.0)
    {
        output.positionCS = float4(0.0, 0.0, 0.0, 0.0);
        output.color = float4(0.0, 0.0, 0.0, 0.0);
        output.uv = float2(0.0, 0.0);
        output.normalWS = float3(0.0, 0.0, 0.0);
    }
    // else if (_OutlineType == 1.0)
    // {
    //     float width = input.color.w * _OutlineWidth * 0.1;
    //     input.positionOS.xyz += normalize(input.tangentOS) * width;
    //     output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
    //     output.uv = input.uv;
    //     output.normalWS = mul((float3x3)unity_ObjectToWorld, input.tangentOS);
    //     output.color = float4(_OutlineColor.rgb, 1);
    // }
    else
    {
        float4 positionOS = input.positionOS;
        //z = offset, w = width
        float4 vertexColor = input.color;

        float3 modelPosition = GetModelPivotPos();
        float3 worldSpaceCameraPos = modelPosition - _WorldSpaceCameraPos.xyz;

        float4 positionWS = float4(
            dot(float4(UNITY_MATRIX_M[0].xyz, worldSpaceCameraPos.x), positionOS),
            dot(float4(UNITY_MATRIX_M[1].xyz, worldSpaceCameraPos.y), positionOS),
            dot(float4(UNITY_MATRIX_M[2].xyz, worldSpaceCameraPos.z), positionOS),
            dot(UNITY_MATRIX_M[3], positionOS)
        );
        float3 positionVS = mul((float3x3)UNITY_MATRIX_V, positionWS.xyz);

        // 选择法线或切线
        float3 normal = (_OutlineType == 1.0) ? input.normalOS.xyz : input.tangentOS.xyz;
        float3 normalWS = mul((float3x3)unity_ObjectToWorld, normal);
        float3 normalVS = mul((float3x3)unity_MatrixV, normalWS);
        normalVS.z = 0.01;
        normalVS = normalize(normalVS);

        // cot( 0.5*45° ) = 2.414
        // unity_CameraProjection[1].y = cot( 0.5 * FOV )
        // FOV 越小，cot( 0.5 * FOV ) 越大，2.414 / unity_CameraProjection[1].y; 越小
        // FOV 越小，人物越大，描边在3D空间上变小，最终屏幕上粗度相应保持不变
        float fov45AdaptScale = 2.414 / unity_CameraProjection[1].y;
        float viewSpaceZ = -positionVS.z * fov45AdaptScale;

        // 调整描边宽度
        bool adjustOutlineWidth = viewSpaceZ < _OutlineWidthAdjustZs.y;
        float2 outlineWidthAdjustZs = adjustOutlineWidth ? _OutlineWidthAdjustZs.xy : _OutlineWidthAdjustZs.yz;
        float2 outlineWidthAdjustScales = adjustOutlineWidth ? _OutlineWidthAdjustScales.xy : _OutlineWidthAdjustScales.yz;

        // 计算并重映射描边宽度
        float outlineWidth = RemapClamp01(viewSpaceZ, outlineWidthAdjustZs, outlineWidthAdjustScales);
        outlineWidth = outlineWidth * _OutlineWidth * _OutlineCorrectionWidth * 100.0 * _Scale * 0.4142502 * vertexColor.w;

        #ifdef _FACE_OUTLINE
        float faceOutlineFactor = SAMPLE_TEXTURE2D_LOD(_FaceMapTex, sampler_FaceMapTex, input.uv, 0).z;
        outlineWidth *= faceOutlineFactor;
        #endif

        // 描边偏移
        float3 normalizePosVS = normalize(positionVS);
        float3 maxOutlineOffset = normalizePosVS * _MaxOutlineZOffset * _Scale * (vertexColor.z - 0.5) + positionVS;
        maxOutlineOffset.xy += normalVS.xy * outlineWidth;

        output.uv = input.uv;
        output.normalWS = normalWS;
        output.color = float4(_OutlineColor.rgb, 1);
        output.positionCS = mul(UNITY_MATRIX_P, float4(maxOutlineOffset, dot(UNITY_MATRIX_V[3], positionWS)));
    }
    return output;
}

half4 ToonOutlineFragment(Varyings input) : SV_Target
{
    float2 uv = input.uv;
    float4 color = input.color;

    // 透明度处理
    #ifdef _FACE_OUTLINE
    // No outline around the face atlas's eye-shadow overlay (see ToonFace).
    if (_EyeAtlas > .5 && uv.x >= .78 && uv.y >= .86)
    {
        float3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
        if (c.b > c.r + .06 && max(c.r, max(c.g, c.b)) < .6) discard;
    }
    // Nor around the eyes, lashes and mouth parts: ink lines keep their width
    // with distance and would fill the small eyes with black.
    float2 half_ = float2(min(uv.x, 1 - uv.x), uv.y);
    if (_EyeAtlas > .5 && half_.y < .2 && half_.x < .32) discard;
    if (_EyeAtlas > .5 && abs(half_.x - .347) < .08 && abs(half_.y - .61) < .06) discard;
    #endif
    float mainTexAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a;
    bool mainTexAlphaCondition = (_MainTexAlphaUse == 1.0) && (mainTexAlpha < _MainTexAlphaCutoff);
    if (mainTexAlphaCondition)
    {
        discard;
    }

    // 材质颜色
    float3 finalColor = color.rgb;
    if (_UseMaterial2 != 0.0 || _UseMaterial3 != 0.0 || _UseMaterial4 != 0.0 || _UseMaterial5 != 0.0)
    {
        float lightMapAlpha = SAMPLE_TEXTURE2D(_LightMapTex, sampler_LightMapTex, uv).a;
        float3 color2 = _Color2 * _OutlineColor2;
        float3 color3 = _Color3 * _OutlineColor3;
        float3 color4 = _Color4 * _OutlineColor4;
        float3 color5 = _Color5 * _OutlineColor5;
        float3 defaultColor = _Color * _OutlineColor;

        float materialIndex = _UseMaterial2 != 0 && lightMapAlpha >= 0.8 ? 2.0 : 1.0;
        materialIndex = _UseMaterial3 != 0 && lightMapAlpha >= 0.4 && lightMapAlpha < 0.6 ? 3.0 : materialIndex;
        materialIndex = _UseMaterial4 != 0 && lightMapAlpha >= 0.2 && lightMapAlpha < 0.4 ? 4.0 : materialIndex;
        materialIndex = _UseMaterial5 != 0 && lightMapAlpha >= 0.6 && lightMapAlpha < 0.8 ? 5.0 : materialIndex;

        bool4 isMaterial = materialIndex == float4(2.0, 3.0, 4.0, 5.0);
        finalColor = isMaterial.x ? color2 : defaultColor;
        finalColor = isMaterial.y ? color3 : finalColor;
        finalColor = isMaterial.z ? color4 : finalColor;
        finalColor = isMaterial.w ? color5 : finalColor;
    }

    // 环境光处理
    float3 ambientColor = finalColor * _ES_CharacterAmbientBrightness;
    float3 pointLightColor = _ES_CharacterPointLightWholeIntensity * mhy_CharacterPointLightColor.rgb;
    float3 mainLightColor = saturate(_ES_CharacterMainLightColor);
    float pointLightIntensity = 1.0 - mhy_CharacterPointLightColor.a;
    pointLightColor = lerp(1, saturate(mainLightColor * pointLightIntensity + pointLightColor), _ES_CharacterMainLightRatio);

    ambientColor *= pointLightColor;
    float3 ambientLightColor = _ES_CharacterAmbientLightColor * _ES_CharacterAmbientLightRatio;

    float3 finalAmbientColor = saturate(ambientColor * 10.0) * ambientLightColor + ambientColor;

    finalColor = _ES_CharacterAmbientLightOn != 0.0 ? finalAmbientColor : finalColor;
    return half4(finalColor, 1);
}
#endif
