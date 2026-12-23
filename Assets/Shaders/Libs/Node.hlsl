// 2022.4.5
// 封装的一些功能节点
#ifndef NODE_INCLUDED
#define NODE_INCLUDED

inline half SmoothValue(half threshold, half smoothness,half value)
{
    half minValue = saturate(threshold - smoothness);
    half maxValue = saturate(threshold + smoothness);
    return smoothstep(minValue, maxValue, value);
}

float RemapClamp01(float In, float2 InMinMax, float2 OutMinMax)
{
    return OutMinMax.x + saturate((In - InMinMax.x) / max(InMinMax.y - InMinMax.x, 0.001)) * (OutMinMax.y - OutMinMax.x);
}

inline float3 GetModelPivotPos()
{
    return float3(UNITY_MATRIX_M[0][3], UNITY_MATRIX_M[1][3], UNITY_MATRIX_M[2][3]);
}

inline float3 GetModelRightDir()
{
    return float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x);
}

inline float3 GetModelForwardDir()
{
    return float3(UNITY_MATRIX_M[0].z, UNITY_MATRIX_M[1].z, UNITY_MATRIX_M[2].z);
}

#endif
