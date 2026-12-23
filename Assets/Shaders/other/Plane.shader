Shader "Silk/Plane"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" { }
        _LightMapTex ("Light Map Tex", 2D) = "white" { }
        _Color ("Color", Color) = (1, 1, 1, 1)
        _LightMapIntensity ("Light Map Intensity", Range(0, 5)) = 0.5
        _MinAlpha ("Min Alpha", Range(0, 1)) = 0.5
        _FresnelParams ("Fresnel Params", Vector) = (0.8, 0, 0, 0)
        _ReflectionEmissionAdjust ("Reflection Emission Adjust", Range(0, 1)) = 0.39
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline"
        }
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float4 _LightMapTex_ST;
            float4 _Color;
            float4 _FresnelParams;
            float _MinAlpha;
            float _LightMapIntensity;
            float _ReflectionEmissionAdjust;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float4 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float3 normalWS : NORMAL;
                float3 positionWS : TEXCOORD2;
                float3 mirrorClip : TEXCOORD3;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_LightMapTex);
            SAMPLER(sampler_LightMapTex);
            TEXTURE2D(_PlanarReflectionTexture);
            SAMPLER(sampler_PlanarReflectionTexture);

            float4x4 _FloorReflectionVP;

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color;
                output.positionWS = positionInputs.positionWS;
                output.mirrorClip = mul(_FloorReflectionVP, float4(positionInputs.positionWS, 1)).xyw;
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS.xyz);
                output.normalWS = normalInputs.normalWS;
                return output;
            }

            float4 _FloorReflection;

            half3 Mirror(float2 uv, float3 world)
            {
                // A rough floor keeps contact sharp. The blur grows with the
                // distance between the floor sample and the actor's feet.
                float travel = length(world.xz);
                float radius = _FloorReflection.z * lerp(.10, 1.0, smoothstep(.05, .76, travel));

                float lod = clamp(log2(max(1.0, radius * .88)), 0, _FloorReflection.w);
                float2 d = _FloorReflection.xy * max(.42, radius * .68) * float2(.85,1.15);
                half3 sum = 4 * SAMPLE_TEXTURE2D_LOD(_PlanarReflectionTexture, sampler_PlanarReflectionTexture, uv, lod).rgb;
                sum += SAMPLE_TEXTURE2D_LOD(_PlanarReflectionTexture, sampler_PlanarReflectionTexture, uv+d, lod).rgb;
                sum += SAMPLE_TEXTURE2D_LOD(_PlanarReflectionTexture, sampler_PlanarReflectionTexture, uv-d, lod).rgb;
                sum += SAMPLE_TEXTURE2D_LOD(_PlanarReflectionTexture, sampler_PlanarReflectionTexture, uv+float2(d.x,-d.y), lod).rgb;
                sum += SAMPLE_TEXTURE2D_LOD(_PlanarReflectionTexture, sampler_PlanarReflectionTexture, uv+float2(-d.x,d.y), lod).rgb;
                return sum * .125;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));

                // Fresnel
                float NdotV = dot(viewDir, normalize(input.normalWS));
                NdotV = clamp(1.0 - NdotV, 0.001, 1);
                NdotV = pow(NdotV, _FresnelParams.x) * _FresnelParams.y;
                NdotV = saturate(NdotV + _FresnelParams.z);
                NdotV = 1.0 - NdotV;

                float mainTexAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                float alpha = lerp(mainTexAlpha, min(mainTexAlpha, _MinAlpha), NdotV);
                alpha = saturate(alpha);

                float4 lightMapColor = SAMPLE_TEXTURE2D(_LightMapTex, sampler_LightMapTex, input.uv);
                lightMapColor.rgb = (lightMapColor.rgb * 2 * lightMapColor.a + 1) - lightMapColor.a;
                lightMapColor.rgb = lightMapColor.rgb * _Color.rgb;
                float3 finalLightColor = lightMapColor.rgb * _LightMapIntensity;

                // 反射
                float2 screenUV = input.mirrorClip.xy / max(input.mirrorClip.z, 1e-5) * .5 + .5;
                float3 reflectionColor = Mirror(screenUV, input.positionWS);
                float3 finalColor = finalLightColor * reflectionColor * _ReflectionEmissionAdjust;
                // return float4(alpha.xxx, alpha);

                return float4(finalColor, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma prefer_hlslcc gles
            #pragma only_renderers gles gles3 glcore d3d11

            // Material Keywords
            #pragma shader_feature _ALPHATEST_ON
            #pragma shader_feature _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
    }
    CustomEditor "SilkShaderEditor.SilkShaderGUI"
}
