// Floor that catches the character's shadow and a soft pool of light,
// then fades out into the backdrop instead of ending at a hard rim.
Shader "SilkAndShade/StageFloor"
{
    Properties
    {
        _Center ("Center", Color) = (0.24, 0.17, 0.22, 1)
        _Edge ("Edge", Color) = (0.075, 0.055, 0.08, 1)
        _ShadowTint ("Shadow", Color) = (0.05, 0.03, 0.045, 1)
        _Fade ("Fade start/end (0..1 of radius)", Vector) = (0.30, 1, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-10" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Center, _Edge, _ShadowTint;
                float4 _Fade;
            CBUFFER_END
            struct Attributes { float4 position : POSITION; };
            struct Varyings { float4 position : SV_POSITION; float3 world : TEXCOORD0; float2 local : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.position = TransformWorldToHClip(o.world);
                o.local = v.position.xz * 2; // Unity cylinder: radius .5
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r = length(i.local);
                half3 color = lerp(_Center.rgb, _Edge.rgb, smoothstep(0, .7, r));
                Light light = GetMainLight(TransformWorldToShadowCoord(i.world));
                color = lerp(_ShadowTint.rgb, color, lerp(.35, 1, light.shadowAttenuation));
                half alpha = 1 - smoothstep(_Fade.x, _Fade.y, r);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
