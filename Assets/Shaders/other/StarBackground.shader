Shader "Silk/StarBackground"
{
    Properties
    {
        _MHYZBias ("MHY ZBias", Float) = 0.0
        _GradientOffset ("Gradient Offset", float) = -5.68
        _GradientRange ("Gradient Range", float) = 8.00
        [Foldout]_Cloud1Params ("Cloud", float) = 0
        _CloudTex ("Cloud Tex", 2D) = "white" { }
        _CloudColor ("Cloud Color", Vector) = (0.76815, 0.12477, 1.00, 0.00)
        _CloudMultiplyer ("Cloud Multiplier", float) = 1.00
        _CloudOffset ("Cloud Offset", float) = -0.06
        [FoldoutEnd]_CloudSpeed ("Cloud Speed", float) = -0.004

        [Foldout]_Cloud2Params ("Cloud", float) = 0
        _Cloud02Tex ("Cloud 02 Tex", 2D) = "white" { }
        _Cloud02Color ("Cloud 02 Color", Vector) = (0.01764, 0.17144, 0.90466, 0.00)
        _CloudTex02UV2Coord ("Cloud Tex 02 UV2 Coord", Vector) = (2.00, 2.00, 0, 0)
        _CloudTexUV2Coord ("Cloud Tex UV2 Coord", Vector) = (0.70, 0.70, 0, 0)
        _Cloud02Multipler ("Cloud 02 Multiplier", float) = 1.50
        _Cloud02Offset ("Cloud 02 Offset", float) = 0.00
        [FoldoutEnd]_Cloud02Speed ("Cloud 02 Speed", float) = 0.005

        [Foldout]_NoiseParams ("Noise", float) = 0
        _NoiseTex ("Noise Tex", 2D) = "white" { }
        _NoiseTexUV2Coord ("Noise Tex UV2 Coord", Vector) = (1.00, 1.00, 0, 0)
        _NoiseBrightness ("Noise Brightness", float) = 2.00
        _NoiseOffset ("Noise Offset", float) = 0.00
        [FoldoutEnd]_NoiseSpeed ("Noise Speed", float) = -0.002

        [Foldout]_PaletteParams ("Palette", float) = 0
        _ColorPalette ("Color Palette", 2D) = "white" { }
        _Desaturate ("Desaturate", float) = 0.00
        [FoldoutEnd]_ColorPalletteSpeed ("Color Palette Speed", float) = -0.20

        [Foldout]_StarParams ("Star", float) = 0
        _StarTex ("Star Tex", 2D) = "white" { }
        _StarBrightness ("Star Brightness", float) = 15.00
        _StarDepth ("Star Depth", float) = 3.00
        _StarTexUV2Coord ("Star Tex UV2 Coord", Vector) = (6.00, 6.00, 0, 0)
        [FoldoutEnd]_StarUVSpeed ("Star UV Speed", float) = 0.015

        [Foldout]_AlphaParams ("Alpha", float) = 0
        _FadeAlpha ("Fade Alpha", Range(0, 1)) = 0.935
        _HorizonFade ("Horizon Fade", float) = 5.00
        _HorizonHeight ("Horizon Height", float) = -2.34
        _Power ("Power", Range(0.1, 100)) = 20.60
        [FoldoutEnd]_Scale ("Scale", Range(0, 5)) = 1.65
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _MHYZBias;
            float4 _Cloud02Color;
            float _Cloud02Multipler;
            float _Cloud02Offset;
            float _Cloud02Speed;
            float4 _Cloud02Tex_ST;
            float4 _CloudColor;
            float _CloudMultiplyer;
            float _CloudOffset;
            float _CloudSpeed;
            float2 _CloudTex02UV2Coord;
            float2 _CloudTexUV2Coord;
            float4 _CloudTex_ST;
            float4 _ColorPalette_ST;
            float _ColorPalletteSpeed;
            float _Desaturate;
            float _FadeAlpha;
            float _GradientOffset;
            float _GradientRange;
            float _HorizonFade;
            float _HorizonHeight;
            float _NoiseBrightness;
            float _NoiseOffset;
            float _NoiseSpeed;
            float2 _NoiseTexUV2Coord;
            float4 _NoiseTex_ST;
            float _Power;
            float _Scale;
            float _StarBrightness;
            float _StarDepth;
            float2 _StarTexUV2Coord;
            float4 _StarTex_ST;
            float _StarUVSpeed;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float2 uv2 : TEXCOORD2;
                float4 color : COLOR;
                float4 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float4 uv0 : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                float3 bitangentWS : TEXCOORD3;
            };

            TEXTURE2D(_CloudTex);
            SAMPLER(sampler_CloudTex);
            TEXTURE2D(_Cloud02Tex);
            SAMPLER(sampler_Cloud02Tex);
            TEXTURE2D(_ColorPalette);
            SAMPLER(sampler_ColorPalette);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_StarTex);
            SAMPLER(sampler_StarTex);


            Varyings vert(Attributes input)
            {
                Varyings output;

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.positionCS.z = (_MHYZBias * output.positionCS.w) + output.positionCS.z;
                output.uv0.xy = input.uv0;
                output.uv0.zw = input.uv1;
                output.color = input.color;
                output.viewDir = GetWorldSpaceViewDir(positionInputs.positionWS);

                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS.xyz, input.tangentOS);
                output.normalWS = normalInputs.normalWS;
                output.bitangentWS = normalInputs.bitangentWS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv0 = input.uv0.xy;
                float2 uv1 = input.uv0.zw;

                float4 result;
                float cloudTime = _Time.y * _Cloud02Speed;
                float2 cloudUV = uv1 * _CloudTex02UV2Coord + cloudTime.xx;
                float cloudSample1 = SAMPLE_TEXTURE2D(_Cloud02Tex, sampler_Cloud02Tex, cloudUV).x;

                float2 cloudUV2 = uv0 * _Cloud02Tex_ST.xy + _Cloud02Tex_ST.zw + _Time.yy * _Cloud02Speed;
                float cloudSample2 = SAMPLE_TEXTURE2D(_Cloud02Tex, sampler_Cloud02Tex, cloudUV2).x;

                float cloudDiff = cloudSample1 - cloudSample2;
                float gradient = _GradientRange + _GradientOffset;
                float gradient1 = saturate(-uv0.y * _GradientRange + gradient);
                float gradient2 = saturate(uv0.y * _GradientRange + _GradientOffset);

                float gradientMix = gradient1 * (gradient1 - gradient2) + gradient2;
                float cloudMix = gradientMix * cloudDiff + cloudSample2;

                float cloudFinal = saturate((cloudMix + _Cloud02Offset) * _Cloud02Multipler);
                float3 cloudColor = cloudFinal * _Cloud02Color.xyz;
                //---------------
                float cloudSample3 = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv1 * _CloudTexUV2Coord + _Time.y * _CloudSpeed).x;

                float2 cloudUV4 = uv0 * _CloudTex_ST.xy + _CloudTex_ST.zw + _Time.yy * _CloudSpeed;
                float cloudSample4 = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, cloudUV4).x;
                float cloudMix2 = lerp(cloudSample4, cloudSample3, gradientMix);

                float3 cloudColor2 = saturate((cloudMix2 + _CloudOffset) * _CloudMultiplyer) * _CloudColor.xyz;

                float2 paletteUV = uv0 * _ColorPalette_ST.xy + _ColorPalette_ST.zw + _Time.y * _ColorPalletteSpeed;
                float3 paletteColor = SAMPLE_TEXTURE2D(_ColorPalette, sampler_ColorPalette, paletteUV).xyz;
                paletteColor = lerp(paletteColor, 1, gradientMix);

                float3 desaturatedColor = lerp(paletteColor, dot(paletteColor, float3(0.299, 0.587, 0.114)), _Desaturate);

                float3 finalColor = cloudColor * desaturatedColor - cloudColor2;

                float2 noiseUV = uv1 * _NoiseTexUV2Coord + _Time.y * _NoiseSpeed;
                float noiseSample1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV).x;

                float2 noiseUV2 = uv0 * _NoiseTex_ST.xy + _NoiseTex_ST.zw + _Time.y * _NoiseSpeed;
                float noiseSample2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV2).x;

                float noiseMix = lerp(noiseSample2, noiseSample1, gradientMix);

                float noiseFinal = saturate((noiseMix + _NoiseOffset) * _NoiseBrightness);

                finalColor = finalColor * noiseFinal + cloudColor2;

                float3 starDir = normalize(input.bitangentWS);
                float starDepth = _StarDepth - 1.0;

                float4 starCoord = float4(uv1 * _StarTexUV2Coord, starDir.xy * starDepth * - 0.1);
                float2 u_xlat6 = starCoord.xy + float2(_Time.y * (_StarUVSpeed - 0.01) + starCoord.x, 0);
                float2 starUV = u_xlat6 + float2(1, starCoord.w);

                float starSample1 = SAMPLE_TEXTURE2D(_StarTex, sampler_StarTex, starUV).x;
                // return float4(starSample1.xxx, 1);

                float2 starUV2 = uv0 * _StarTex_ST.xy + _StarTex_ST.zw;
                float starSpeed = _Time.y * _StarUVSpeed;
                starUV2 = float2(starUV2.x + starSpeed.x + starCoord.z, starUV2.y + starCoord.w);

                float starSample2 = SAMPLE_TEXTURE2D(_StarTex, sampler_StarTex, starUV2).x;
                float starMix = lerp(starSample2, starSample1, gradientMix);


                float3 starColor = starMix * desaturatedColor * _StarBrightness;
                float cloudMixCombine = cloudMix * cloudMix2;
                result.rgb = starColor * cloudMixCombine + finalColor;


                //透明度计算
                float3 normal = normalize(input.normalWS);
                float3 viewDir = normalize(input.viewDir);
                float NdotV = dot(normal, viewDir);
                float alpha = pow(max(NdotV, 0.0001), _Power) * _Scale;

                // 计算地平线渐变
                float horizonFade = uv0.y * _HorizonFade + _HorizonHeight;
                horizonFade = saturate(horizonFade);

                alpha *= horizonFade;
                alpha = saturate(alpha);
                result.a = saturate(alpha * _FadeAlpha);
                return result;
            }
            ENDHLSL
        }
    }
    CustomEditor "SilkShaderEditor.SilkShaderGUI"
}
