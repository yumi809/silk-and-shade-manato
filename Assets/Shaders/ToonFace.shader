Shader "Silk/ToonFace"
{
    Properties
    {
        [Foldout]_Textures ("Textures", float) = 0
        [SingleLine]_MainTex ("MainTex", 2D) = "white" { }
        [SingleLine]_LightMapTex ("_LightMapTex", 2D) = "white" { }
        _MainTexAlphaCutoff ("Main Tex Alpha Cutoff", Range(0, 1)) = 0.5
        [FoldoutEnd]_MainTexAlphaUse ("Main Tex Alpha Use(0,1,2,3)", Float) = 2

        // Lifts the face to the tone of the body when the face maps are neutral stand-ins.
        [HideInInspector] _SkinGain ("Face skin gain", Vector) = (1,1,1,1)
        [HideInInspector] _EyeAtlas ("Face sheet with drawn irises", Float) = 0
        [HideInInspector] _HeadForward ("Head forward (w = use rig)", Vector) = (0,0,0,0)
        [Foldout()]_FACE_PARAMS ("Face Shadow", float) = 0
        [SingleLine]_FaceMapTex ("Face Map Tex", 2D) = "white" { }
        _FaceMapSoftness ("Face Map Softness", Range(0.0001, 1)) = 0.5
        [FoldoutEnd]_FaceMapRotateOffset ("Face Map Rotate Offset", Range(-0.5, 0.5)) = 0.0

        [Foldout]_Common ("Common", float) = 0
        [Toggle]_UseCoolShadowColorOrTex ("Use Cool Shadow Color Or Tex", Float) = 1
        [Toggle]_UseLightMapColorAO ("Use Light Map Color AO", Float) = 1
        [Toggle]_UseShadowTransition ("Use Shadow Transition", Float) = 0
        [Toggle]_UseVertexColorAO ("Use Vertex Color AO", Float) = 1
        _UseSaturation ("Use Saturation", Float) = 0
        _LightArea ("Light Area", Range(0, 1)) = 0.55
        _LightIntensity ("Light Intensity", Float) = 0.75
        _SpecularColor ("Specular Color", Color) = (1, 1, 1)
        _EmissionColor_MHY ("Emission Color MHY", Color) = (1, 1, 1)
        _EmissionScaler ("Emission Scaler", Float) = 1
        _EmissionStrengthLerp ("Emission Strength Lerp", Range(0, 1)) = 0
        _FaceBlushColor ("Face Blush Color", Color) = (1, 0.60383, 0.44799)
        [FoldoutEnd]_FaceBlushStrength ("Face Blush Strength", Range(0, 1)) = 0


        [Foldout]_Material1 ("Material1", float) = 0
        _Color ("Color", Color) = (1, 1, 1, 1)
        _SpecMulti ("Spec Multi", Range(0, 1)) = 0.3
        _Shininess ("Shininess", Float) = 10
        _FirstShadowMultColor ("First Shadow Mult Color", Color) =(1, 1, 1, 1)
        _CoolShadowMultColor ("Cool Shadow Mult Color", Color) = (1, 1, 1, 1)
        _ShadowTransitionRange ("Shadow Transition Range", Range(0, 1)) = 0.5
        _ShadowTransitionSoftness ("Shadow Transition Softness", Range(0, 1)) = 0.5
        [FoldoutEnd]_EmissionScaler1 ("Emission Scaler 1", Float) = 1

        [Foldout]_Material2 ("Material2", float) = 0
        [Toggle]_UseMaterial2 ("Use Material 2", Float) = 1
        _Color2 ("Color2", Color) = (1, 1, 1)
        _SpecMulti2 ("Spec Multi 2", Range(0, 1)) = 0.2
        _Shininess2 ("Shininess 2", Float) = 10
        _FirstShadowMultColor2 ("First Shadow Mult Color 2", Color) = (1, 1, 1, 1)
        _CoolShadowMultColor2 ("Cool Shadow Mult Color 2", Color) = (1, 1, 1, 1)
        _ShadowTransitionRange2 ("Shadow Transition Range 2", Range(0, 1)) = 0.5
        _ShadowTransitionSoftness2 ("Shadow Transition Softness 2", Range(0, 1)) = 0.5
        [FoldoutEnd]_EmissionScaler2 ("Emission Scaler 2", Float) = 1

        [Foldout]_Material3 ("Material3", float) = 0
        [Toggle]_UseMaterial3 ("Use Material 3", Float) = 1
        _Color3 ("Color3", Color) = (1, 1, 1)
        _Shininess3 ("Shininess 3", Float) = 10
        _SpecMulti3 ("Spec Multi 3", Range(0, 1)) = 0.1
        _FirstShadowMultColor3 ("First Shadow Mult Color 3", Color) = (1, 1, 1, 1)
        _CoolShadowMultColor3 ("Cool Shadow Mult Color 3", Color) = (1, 1, 1, 1)
        _ShadowTransitionRange3 ("Shadow Transition Range 3", Range(0, 1)) = 0.5
        _ShadowTransitionSoftness3 ("Shadow Transition Softness 3", Range(0, 1)) = 0.5
        [FoldoutEnd]_EmissionScaler3 ("Emission Scaler 3", Float) = 1

        [Foldout]_Material4 ("Material4", float) = 0
        [Toggle]_UseMaterial4 ("Use Material 4", Float) = 1
        _Color4 ("Color4", Color) = (1, 1, 1)
        _Shininess4 ("Shininess 4", Float) = 10
        _SpecMulti4 ("Spec Multi 4", Range(0, 1)) = 0.1
        _FirstShadowMultColor4 ("First Shadow Mult Color 4", Color) = (1, 1, 1, 1)
        _CoolShadowMultColor4 ("Cool Shadow Mult Color 4", Color) = (1, 1, 1, 1)
        _ShadowTransitionRange4 ("Shadow Transition Range 4", Range(0, 1)) = 0.5
        _ShadowTransitionSoftness4 ("Shadow Transition Softness 4", Range(0, 1)) = 0.5
        [FoldoutEnd]_EmissionScaler4 ("Emission Scaler 4", Float) = 1

        [Foldout]_Material5 ("Material5", float) = 0
        [Toggle]_UseMaterial5 ("Use Material 5", Float) = 1
        _Color5 ("Color5", Color) = (1, 1, 1)
        _Shininess5 ("Shininess 5", Float) = 10
        _SpecMulti5 ("Spec Multi 5", Range(0, 1)) = 0.1
        _FirstShadowMultColor5 ("First Shadow Mult Color 5", Color) = (1, 1, 1, 1)
        _CoolShadowMultColor5 ("Cool Shadow Mult Color 5", Color) = (1, 1, 1, 1)
        _ShadowTransitionRange5 ("Shadow Transition Range 5", Range(0, 1)) = 0.5
        _ShadowTransitionSoftness5 ("Shadow Transition Softness 5", Range(0, 1)) = 0.5
        [FoldoutEnd]_EmissionScaler5 ("Emission Scaler 5", Float) = 1


        //用Fresnel效果模拟被击中的效果?
        [Foldout()]_HitEffect ("Hit Effect", float) = 0
        _HitColor ("Hit Color", Color) = (0, 0, 0, 0)
        _ElementRimColor ("Element Rim Color", Color) = (0, 0, 0, 0)
        _HitColorFresnelPower ("Hit Color Fresnel Power", Float) = 1.5
        [FoldoutEnd]_HitColorScaler ("Hit Color Scaler", Float) = 6

        //Outline
        [Foldout]_TOON_OUT_LINE ("Outline", float) = 1
        _OutlineType ("Outline Type", Float) = 2
        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 0)
        _OutlineColor2 ("Outline Color2", Color) = (0.31342, 0.08105, 0.08105)
        _OutlineColor3 ("Outline Color3", Color) = (0.27258, 0.08602, 0.08602)
        _OutlineColor4 ("Outline Color4", Color) = (0.4253, 0.13803, 0.13803)
        _OutlineColor5 ("Outline Color5", Color) = (0.03749, 0.05204, 0.11131)
        _OutlineWidth ("Outline Width", Range(0, 1)) = 0.1
        _OutlineCorrectionWidth ("Outline Correction Width", Range(0, 5)) = 1.3
        _OutlineWidthAdjustScales ("Outline Width Adjust Scales", Vector) = (0.105, 0.245, 0.6)
        _OutlineWidthAdjustZs ("Outline Width Adjust Zs", Vector) = (0.01, 2, 6)
        _MaxOutlineZOffset ("Max Outline Z Offset", Range(0, 10)) = 1
        _Scale ("Scale", Float) = 0.01
        [FoldoutEnd]_OffsetFactor ("Offset Factor", Range(-10, 10)) = 0
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        ENDHLSL

        Pass
        {
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile _ _RIM_LIGHT
            #pragma shader_feature _ _BACK_FACE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Shaders/Libs/Node.hlsl"
            #include "Assets/Shaders/Libs/ToonCore.hlsl"


            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                float4 color : COLOR;
                float4 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float4 uv : TEXCOORD0;
                float4 normalWS : TEXCOORD1;
                float4 data : TEXCOORD2;
                float3 viewDirWS : TEXCOORD3;
                float3 positionWS : TEXCOORD4;
                float3 faceShadowUV : TEXCOORD5;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _HitColor;
                float4 _ElementRimColor;
                float4 _FirstShadowMultColor;
                float4 _CoolShadowMultColor;
                float4 _FirstShadowMultColor2;
                float4 _CoolShadowMultColor2;
                float4 _FirstShadowMultColor3;
                float4 _CoolShadowMultColor3;
                float4 _FirstShadowMultColor4;
                float4 _CoolShadowMultColor4;
                float4 _FirstShadowMultColor5;
                float4 _CoolShadowMultColor5;

                float3 _FaceBlushColor;
                float _FaceBlushStrength;
                float3 _Color2;
                float _UseMaterial2;
                float3 _Color3;
                float _UseMaterial3;
                float3 _Color4;
                float _UseMaterial4;
                float3 _Color5;
                float _UseMaterial5;
                float3 _SpecularColor;
                float _DitherAlpha;
                float3 _EmissionColor_MHY;
                float _EmissionStrengthLerp;

                float _EmissionScaler;
                float _EmissionScaler1;
                float _EmissionScaler2;
                float _EmissionScaler3;
                float _EmissionScaler4;
                float _EmissionScaler5;
                float _HitColorFresnelPower;
                float _HitColorScaler;
                float _LightArea;
                float _MainTexAlphaCutoff;
                float _MainTexAlphaUse;
                float _Shininess;
                float _Shininess2;
                float _Shininess3;
                float _Shininess4;
                float _Shininess5;
                float _SpecMulti;
                float _SpecMulti2;
                float _SpecMulti3;
                float _SpecMulti4;
                float _SpecMulti5;
                float _UseCoolShadowColorOrTex;
                float _UseLightMapColorAO;
                float _UseSaturation;
                float _UseShadowTransition;
                float _UseVertexColorAO;
                float _LightIntensity;
                //Face Params
                float4 _SkinGain;
                float4 _HeadForward;
                float _EyeAtlas;
                float _FaceMapSoftness;
                float _FaceMapRotateOffset;
                float _ShadowTransitionRange;
                float _ShadowTransitionSoftness;
                float _ShadowTransitionRange2;
                float _ShadowTransitionSoftness2;
                float _ShadowTransitionRange3;
                float _ShadowTransitionSoftness3;
                float _ShadowTransitionRange4;
                float _ShadowTransitionSoftness4;
                float _ShadowTransitionRange5;
                float _ShadowTransitionSoftness5;
            CBUFFER_END

            float4 mhy_AvatarLightDir;
            float4 mhy_CharacterOverrideLightDir;
            float4 mhy_CharacterOverrideLightDirInShadow;
            float4 mhy_CharacterPointLightColor;

            float3 _ES_CharacterAmbientLightColor;
            float _ES_CharacterAmbientBrightness;
            float3 _ES_CharacterMainLightColor;
            float _ES_CharacterAmbientLightOn;
            float _ES_CharacterAmbientLightRatio;
            float _ES_CharacterColorTone;
            float _ES_CharacterMainLightBrightness;
            float _ES_CharacterMainLightRatio;
            float _ES_CharacterPointLightWholeIntensity;

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_LightMapTex);
            SAMPLER(sampler_LightMapTex);

            float3 GetAvatarLightDir(float2 overrideLight)
            {
                // 是否覆盖光照方向
                // float3 lightDir = overrideLight.y != 0.0 ? mhy_CharacterOverrideLightDirInShadow.xyz : mhy_CharacterOverrideLightDir.xyz;
                // lightDir = mhy_CharacterOverrideLightDir.w > 0.5 ? lightDir : mhy_AvatarLightDir.xyz;
                // return lightDir;
                Light light = GetMainLight();
                return light.direction;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.uv.xy = input.uv;
                output.uv.zw = input.uv2;
                output.color = input.color;

                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS.xyz);
                float3 normalWS = normalize(normalInputs.normalWS);
                output.normalWS.xyz = normalInputs.normalWS;
                output.viewDirWS = GetWorldSpaceViewDir(positionInputs.positionWS);

                output.color.w = 1;

                // Light light = GetMainLight();
                float3 lightDir = GetAvatarLightDir(0);

                float NdotL = dot(normalWS, lightDir);
                output.normalWS.w = (NdotL * 0.4975) + 0.5;

                output.faceShadowUV = CalculateFaceShadowUV(lightDir, input.uv);
                if (_HeadForward.w > 0.5)
                {
                    // The imported head bone has different axes than the mesh. Rotate
                    // the horizontal light into the calibrated head frame instead.
                    float2 f = _HeadForward.xz * rsqrt(max(dot(_HeadForward.xz,_HeadForward.xz),1e-5));
                    float2 l = lightDir.xz * rsqrt(max(dot(lightDir.xz,lightDir.xz),.015));
                    float side = dot(l,float2(f.y,-f.x));
                    output.faceShadowUV.x = side > 0 ? 1-input.uv.x : input.uv.x;
                    output.faceShadowUV.z = .5-.5*dot(f,l);
                }
                return output;
            }

            // HoYoverse face atlases keep the upper-eyelid shadow (a dark blue
            // crescent, top right of the atlas) for a translucent overlay
            // mesh over the eye white. Drawn opaque it covers half the eye in
            // flat blue, so from a distance the eyes read black. Skip it.
            bool IsEyeShadowOverlay(float2 uv)
            {
                if (uv.x < .78 || uv.y < .86) return false;
                float3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                return c.b > c.r + .06 && max(c.r, max(c.g, c.b)) < .6;
            }

            // The irises (bottom corners of the atlas) are painted dark with a
            // wide black ring. A few pixels tall they average to a black dot,
            // so the smaller they get on screen the more their own red shows.
            float3 ReadableIris(float2 uv, float3 painted)
            {
                float2 p = float2(min(uv.x, 1.002 - uv.x), uv.y);
                float inside = 1 - smoothstep(.92, 1.06, length((p - float2(.082, .0996)) / float2(.081, .099)));
                float texels = max(length(ddx(uv)), length(ddy(uv))) * 2048;
                if (inside <= 0) return painted;
                float3 c = SAMPLE_TEXTURE2D_BIAS(_MainTex, sampler_MainTex, uv, -1).rgb;
                float small = saturate((texels - 2) / 7);
                float3 lifted = c * 1.45 + float3(.30, .045, .03);
                return lerp(painted, lerp(c, lifted, .2 + .8 * small), inside);
            }

            // Ramp level有5个，分别对应5个材质, 分冷暖色调,共10个Level
            half4 frag(Varyings input, half facing : VFACE) : SV_Target
            {
                float4 overrideLight = float4(0, 0, 0, 0);
                // float3 lightDir = GetAvatarLightDir(0);

                float2 uv = input.uv.xy;
                if (_EyeAtlas > .5 && IsEyeShadowOverlay(uv)) discard;
                float3 N = input.normalWS.xyz;
                float avatarDiffuse = input.normalWS.w;
                float4 vertexColor = input.color;
                float3 normalizeNormal = normalize(N);
                float3 normalVS = TransformWorldToViewDir(N, false);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS.xyz);
                Light light = GetMainLight(shadowCoord);
                float atten = light.shadowAttenuation;

                float3 L = light.direction;
                float3 V = SafeNormalize(input.viewDirWS);
                float3 H = normalize(V + L);
                float NdotH = dot(N, H);
                float NdotV = dot(N, V);

                float specularFactor = max(NdotH, 0.001);
                //_MainTex=======================================
                half4 albedoTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                if (_EyeAtlas > .5 && uv.y < .22) albedoTex.rgb = ReadableIris(uv, albedoTex.rgb);

                bool useFaceBlush = (_MainTexAlphaUse == 3.0);
                bool useAlphaCutoff = (_MainTexAlphaUse == 1.0);
                bool isEmission = (_MainTexAlphaUse == 2.0);

                float faceBlushStrength = albedoTex.w * _FaceBlushStrength;
                float3 faceBlushColor = lerp(albedoTex.xyz, _FaceBlushColor.xyz, faceBlushStrength);
                float3 mainTexColor = useFaceBlush ? faceBlushColor : albedoTex.xyz;

                float alphaCutoff = albedoTex.w - _MainTexAlphaCutoff;
                if (useAlphaCutoff && alphaCutoff < 0.0)
                {
                    discard;
                }
                //=======================================Material ID=======================================
                float4 lightMap = SAMPLE_TEXTURE2D(_LightMapTex, sampler_LightMapTex, uv);

                float materialIndex = _UseMaterial2 != 0 && lightMap.w >= 0.8 ? 2.0 : 1.0;
                materialIndex = _UseMaterial3 != 0 && lightMap.w >= 0.4 && lightMap.w < 0.6 ? 3.0 : materialIndex;
                materialIndex = _UseMaterial4 != 0 && lightMap.w >= 0.2 && lightMap.w < 0.4 ? 4.0 : materialIndex;
                materialIndex = _UseMaterial5 != 0 && lightMap.w >= 0.6 && lightMap.w < 0.8 ? 5.0 : materialIndex;

                bool4 isMaterial = materialIndex == float4(2.0, 3.0, 4.0, 5.0);
                float3 materialColor = isMaterial.x ? _Color2.xyz : _Color.xyz;
                materialColor = isMaterial.y ? _Color3.xyz : materialColor;
                materialColor = isMaterial.z ? _Color4.xyz : materialColor;
                materialColor = isMaterial.w ? _Color5.xyz : materialColor;

                //=======================================Material ID=======================================
                mainTexColor *= materialColor;
                bool useEmission = (albedoTex.w > 0.01) && isEmission;
                float alphaValue = useEmission ? albedoTex.w : 0.0;

                // Face Shadow-----------------------
                if (_HeadForward.w > .5)
                {
                    // Evaluate signed distance directly so frontal light never
                    // collapses both ends of the transition to zero.
                    float4 sdf = SAMPLE_TEXTURE2D(_FaceMapTex, sampler_FaceMapTex, input.faceShadowUV.xy);
                    float distanceToLight = sdf.a - (input.faceShadowUV.z + _FaceMapRotateOffset);
                    float edge = max(_FaceMapSoftness, clamp(.65*fwidth(distanceToLight), .0001, .055));
                    float faceShadow = smoothstep(-edge, edge, distanceToLight);
                    // The shared face atlas reserves black texels for the eyes and
                    // mouth. Keep their painted contrast even in profile.
                    float3 tint = lerp(_CoolShadowMultColor.rgb,_FirstShadowMultColor.rgb,saturate(_ES_CharacterColorTone));
                    float3 skin = mainTexColor * lerp(lerp(1,tint,.69),1,faceShadow);
                    float key = saturate(1-input.faceShadowUV.z);
                    float form = smoothstep(.06,.94,saturate(dot(normalizeNormal,V)));
                    skin *= lerp(float3(.97,.91,.90),float3(1,.97,.95),form);
                    float3 makeup = mainTexColor * lerp(.89,1.01,key);
                    float3 color = lerp(makeup,skin,_SkinGain.w > 1 ? 1 : smoothstep(.12,.85,lightMap.r));
                    float3 fill = lerp(1,_ES_CharacterAmbientLightColor,saturate(_ES_CharacterAmbientLightOn)*.23);
                    float3 sun = lerp(1,_ES_CharacterMainLightColor,.40);
                    float ambient = lerp(1,_ES_CharacterAmbientBrightness,saturate(_ES_CharacterAmbientLightOn));
                    color *= lerp(fill*ambient, sun*_ES_CharacterMainLightBrightness,.28+.54*key);
                    color *= lerp(.91,1,atten);
                    // Eye whites, highlights and teeth are painted near white:
                    // the makeup/ambient terms above tint them grey-blue, which
                    // from a few metres away reads as dark, empty eyes. Keep
                    // them clean and bright, following only the light's colour.
                    float paintedLow = min(mainTexColor.r, min(mainTexColor.g, mainTexColor.b));
                    float paintedHigh = max(mainTexColor.r, max(mainTexColor.g, mainTexColor.b));
                    float white = smoothstep(.70, .86, paintedLow) * saturate(1 - (paintedHigh - paintedLow) * 6);
                    float3 clean = mainTexColor * lerp(1, sun, .35) * lerp(.95, 1, atten) * .97;
                    color *= _SkinGain.rgb;
                    color = lerp(color, clean, white);
                    return half4(color,1);
                }
                float faceShadow = GetFaceShadow(input.faceShadowUV, _FaceMapRotateOffset, _FaceMapSoftness);

                //------------------------------------------
                float lightMapOffset = lightMap.y - 0.5;
                float lightMapValue = _UseLightMapColorAO != 0.0 ? lightMapOffset : 0.0;
                lightMapValue = dot(lightMapValue.xx, abs(lightMapValue.xx)) + 0.5;
                lightMapValue *= vertexColor.x;
                lightMapValue = _UseVertexColorAO != 0.0 ? lightMapValue : lightMapOffset;

                bool isLightMapValueLow = (lightMapValue < 0.05);
                bool isLightMapValueHigh = (lightMapValue > 0.95);
                float adjustedLightMapValue = (lightMapValue + avatarDiffuse) * 0.5;
                lightMapValue = isLightMapValueHigh ? 1.0 : adjustedLightMapValue;
                lightMapValue = isLightMapValueLow ? 0.0 : lightMapValue;
                bool isWithinLightArea = (lightMapValue < _LightArea);

                float3 finalLightColorMain;
                float3 finalSpecular;
                float shadow;
                float lightArea;
                if (isWithinLightArea)
                {
                    float shadowTransitionRange = isMaterial.x ? _ShadowTransitionRange2 : _ShadowTransitionRange;
                    float shadowTransitionSoftness = isMaterial.x ? _ShadowTransitionSoftness2 : _ShadowTransitionSoftness;
                    float2 shadowTransitionParams = isMaterial.y ? float2(_ShadowTransitionRange3, _ShadowTransitionSoftness3) : float2(shadowTransitionRange, shadowTransitionSoftness);
                    shadowTransitionParams = isMaterial.z ? float2(_ShadowTransitionRange4, _ShadowTransitionSoftness4) : shadowTransitionParams;
                    shadowTransitionParams = isMaterial.w ? float2(_ShadowTransitionRange5, _ShadowTransitionSoftness5) : shadowTransitionParams;
                    bool temp = lightMapValue >= 1.0;
                    lightMapValue = _LightArea - lightMapValue;
                    lightMapValue /= shadowTransitionParams.x;

                    shadow = min(pow(lightMapValue + 0.01, shadowTransitionParams.y), 1.0);
                    shadow = temp ? 1.0 : shadow;
                    shadow = _UseShadowTransition != 0.0 ? shadow : 1.0;
                    lightArea = 0.0;
                }
                else
                {
                    shadow = 0.0;
                    lightArea = 1.0;
                }

                bool isLightMapHigh = (lightMap.x > 0.5);
                float minLightMapValue = min(faceShadow, lightArea);
                lightMapValue = isLightMapHigh ? minLightMapValue : lightMapValue;
                lightMapValue = 1.0 - lightMapValue;

                float lightIntensity = mhy_AvatarLightDir.w > 0.5 ? min(_LightIntensity * 2.0, 1.0) : 1.0;

                // 计算Shadow Color
                float3 shadowColor;
                bool useCoolShadowColor = (_UseCoolShadowColorOrTex != 0);
                if (materialIndex == 1.0)
                {
                    float3 coolShadowColor = lerp(_CoolShadowMultColor, _FirstShadowMultColor, _ES_CharacterColorTone);
                    shadowColor = useCoolShadowColor ? coolShadowColor : _FirstShadowMultColor;
                }
                else
                {
                    if (isMaterial.x)
                    {
                        float3 coolShadowColor = lerp(_CoolShadowMultColor2, _FirstShadowMultColor2, _ES_CharacterColorTone);
                        shadowColor = useCoolShadowColor ? coolShadowColor : _FirstShadowMultColor2;
                    }
                    else
                    {
                        float3 coolShadowColor = lerp(_CoolShadowMultColor3, _FirstShadowMultColor3, _ES_CharacterColorTone);
                        float3 shadowColor3 = useCoolShadowColor ? coolShadowColor : _FirstShadowMultColor3;

                        coolShadowColor = lerp(_CoolShadowMultColor4, _FirstShadowMultColor4, _ES_CharacterColorTone);
                        float3 shadowColor4 = useCoolShadowColor ? coolShadowColor : _FirstShadowMultColor4;

                        coolShadowColor = lerp(_CoolShadowMultColor5, _FirstShadowMultColor5, _ES_CharacterColorTone);
                        float3 shadowColor5 = useCoolShadowColor ? coolShadowColor : _FirstShadowMultColor5;

                        shadowColor4 = isMaterial.z ? shadowColor4 : shadowColor5;
                        shadowColor = isMaterial.y ? shadowColor3 : shadowColor4;
                    }
                }
                float3 shadowColor2 = lightIntensity < 1.0 ? shadowColor : float3(0.0, 0.0, 0.0);

                int shadowTransitionFlag = _UseShadowTransition != 0 ? ~int(overrideLight.y) : 0;

                shadowColor = shadowTransitionFlag != 0 ? lerp(1, shadowColor, shadow) : shadowColor;
                shadowColor = shadowTransitionFlag != 0 ? shadowColor : lerp(1, shadowColor, 1 - faceShadow);

                // 计算阴影颜色
                float3 mainLightColor = mainTexColor * _ES_CharacterMainLightBrightness;
                mainLightColor = (lightMapValue.x != 0.0) || overrideLight.x > HALF_MIN ? mainTexColor * shadowColor : mainLightColor;
                // 调整饱和度
                float luminance = dot(mainLightColor, float3(0.299, 0.587, 0.114));
                float3 saturationAdjusted = lerp(mainLightColor, luminance, _UseSaturation);

                // 计算第二阴影颜色
                float3 combineColor = mainTexColor * shadowColor2;
                float3 finalShadowColor = saturationAdjusted - mainTexColor * combineColor;
                finalShadowColor = (lightIntensity * finalShadowColor + combineColor);
                finalLightColorMain = lightIntensity < 1.0 ? finalShadowColor : saturationAdjusted;

                // 高光
                float shininess = (isMaterial.z) ? _Shininess4 : _Shininess5;
                float specMulti = (isMaterial.z) ? _SpecMulti4 : _SpecMulti5;
                shininess = (isMaterial.y) ? _Shininess3 : shininess;
                specMulti = (isMaterial.y) ? _SpecMulti3 : specMulti;
                shininess = (isMaterial.x) ? _Shininess2 : shininess;
                specMulti = (isMaterial.x) ? _SpecMulti2 : specMulti;
                float2 shininessSpecMulti = materialIndex == 1.0 ? float2(_Shininess, _SpecMulti) : float2(shininess, specMulti);

                // 计算高光
                float specular = pow(specularFactor, shininessSpecMulti.x);
                bool isSpecular = (1.0 - lightMap.z) < specular;
                // 调整高光颜色
                float3 specularColor = specular * shininessSpecMulti.yyy * _SpecularColor.xyz;
                specularColor *= lightMap.xxx;
                specularColor *= _ES_CharacterMainLightBrightness;
                // 根据高光混合颜色
                finalSpecular = lerp(0.0, specularColor, float3(isSpecular, isSpecular, isSpecular));

                // ========================自发光计算========================
                mainTexColor = mainTexColor * _EmissionColor_MHY.xyz;
                mainTexColor *= _EmissionScaler;
                float3 emissionColor1 = mainTexColor * _EmissionScaler1;
                float3 emissionColor2 = mainTexColor * _EmissionScaler2;
                float3 emissionColor3 = mainTexColor * _EmissionScaler3;
                float3 emissionColor4 = mainTexColor * _EmissionScaler4;
                float3 emissionColor5 = mainTexColor * _EmissionScaler5;
                mainTexColor = (isMaterial.w) ? emissionColor5 : mainTexColor;
                mainTexColor = (isMaterial.z) ? emissionColor4 : mainTexColor;
                mainTexColor = (isMaterial.y) ? emissionColor3 : mainTexColor;
                mainTexColor = (isMaterial.x) ? emissionColor2 : mainTexColor;
                mainTexColor = materialIndex == 1.0 ? emissionColor1 : mainTexColor;

                finalSpecular = lightIntensity < 1.0 ? lightIntensity * finalSpecular : finalSpecular;
                //
                //混合自发光
                finalLightColorMain = ShapeDaylightDiffuse(finalLightColorMain, albedoTex.rgb, avatarDiffuse, _ES_CharacterColorTone);
                float3 finalLightColor = finalLightColorMain + finalSpecular;
                mainTexColor = lerp(finalLightColor, mainTexColor, alphaValue);
                mainTexColor = useEmission ? mainTexColor : finalLightColor;


                // 受击效果
                float hitColorFactor = pow(max(dot(V, normalizeNormal), 0.0001), _HitColorFresnelPower);
                float3 hitColor = max(_ElementRimColor.xyz, _HitColor.xyz) * hitColorFactor * _HitColorScaler + mainTexColor;

                // 自发光强度
                float emissionStrength = lerp(alphaValue, 1.0, _EmissionStrengthLerp);

                // 环境光和点光
                float3 ambientLight = hitColor * _ES_CharacterAmbientBrightness;
                float3 pointLight = _ES_CharacterPointLightWholeIntensity * mhy_CharacterPointLightColor.xyz;
                float3 mainLight = clamp(_ES_CharacterMainLightColor.xyz, 0.0, 1.0);
                float pointLightFactor = 1.0 - mhy_CharacterPointLightColor.w;
                pointLight = (mainLight * pointLightFactor + pointLight) * _ES_CharacterMainLightRatio + 1.0;
                ambientLight *= pointLight;

                // 环境光颜色
                float3 ambientLightColor = _ES_CharacterAmbientLightColor.xyz * _ES_CharacterAmbientLightRatio;
                float3 finalAmbientLight = clamp(ambientLight * 10.0, 0.0, 1.0);
                ambientLight = ambientLightColor * finalAmbientLight + ambientLight;
                ambientLight = _ES_CharacterAmbientLightOn != 0.0 ? ambientLight : hitColor;

                // 最终光照颜色
                finalLightColor = lerp(ambientLight, hitColor, emissionStrength);
                mainTexColor = emissionStrength > 0.01 ? finalLightColor : ambientLight;

                //FastTonemap?
                float maxColor = Max3(mainTexColor.r, mainTexColor.g, mainTexColor.b);
                float4 finalColor = float4(mainTexColor / maxColor, maxColor);
                finalColor = (maxColor > 1.0) ? finalColor : float4(mainTexColor, 1);

                float emissionValue = lerp(min(finalColor.w, 1.1), finalColor.w, emissionStrength);
                emissionValue = sqrt(clamp(emissionValue * 0.05, 0.0, 1.0));

                // A cast shadow (the coat over the legs, an arm over the chest) only
                // softens the colour toward a light lilac shade, as in the
                // game's toon look; multiplying to black read as dirty patches.
                float3 attenColor = finalColor.xyz * lerp(float3(.84, .81, .90), 1, atten);

                emissionValue = emissionValue * emissionValue * 20.0;
                finalColor.xyz = attenColor * emissionValue;

                //=====================边缘光============================
                float2 screenUV = input.positionCS.xy / _ScaledScreenParams.xy;
                float3 rimColor = ApplyRimLight(attenColor, screenUV, V, N, NdotV, input.positionCS.z, atten);
                finalColor.xyz += rimColor;
                return float4(finalColor.xyz, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags
            {
                "LightMode" = "ToonOutlineLit"
            }
            Offset [_OffsetFactor], 0

            Cull Front
            ZTest Less

            HLSLPROGRAM
            #pragma shader_feature _TOON_HAIR
            #pragma shader_feature _TOON_HORN
            #pragma shader_feature _USE_MATERIAL_VALUES_LUT
            #define _FACE_OUTLINE

            CBUFFER_START(UnityPerMaterial)
                float4 _OutlineColor;
                float4 _OutlineColor2;
                float4 _OutlineColor3;
                float4 _OutlineColor4;
                float4 _OutlineColor5;
                float4 _Color;
                float3 _Color2;
                float _UseMaterial2;
                float3 _Color3;
                float _UseMaterial3;
                float3 _Color4;
                float _UseMaterial4;
                float3 _Color5;
                float _UseMaterial5;
                float3 _OutlineWidthAdjustZs;
                float _OutlineCorrectionWidth;
                float3 _OutlineWidthAdjustScales;
                float _OutlineType;
                float _OutlineWidth;
                float _MaxOutlineZOffset;
                float _Scale;
                float _EyeAtlas;
                float _MainTexAlphaUse;
                float _MainTexAlphaCutoff;
            CBUFFER_END

            float _ES_CharacterAmbientLightOn;
            float _ES_CharacterAmbientBrightness;
            float3 _ES_CharacterMainLightColor;
            float3 _ES_CharacterAmbientLightColor;
            float _ES_CharacterMainLightRatio;
            float _ES_CharacterAmbientLightRatio;
            float _ES_CharacterPointLightWholeIntensity;
            float4 mhy_CharacterPointLightColor;

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_LightMapTex);
            SAMPLER(sampler_LightMapTex);
            TEXTURE2D(_FaceMapTex);
            SAMPLER(sampler_FaceMapTex);

            #pragma vertex ToonOutlineVertex
            #pragma fragment ToonOutlineFragment

            #include "Assets/Shaders/Libs/ToonOutlineCore.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing

            // -------------------------------------
            // Universal Pipeline keywords

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE

            // This is used during shadow map generation to differentiate between directional and punctual light shadows, as they use different formulas to apply Normal Bias
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }



        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        // This pass is used when drawing to a _CameraNormalsTexture texture
        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE


            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "SilkShaderEditor.SilkShaderGUI"
}
