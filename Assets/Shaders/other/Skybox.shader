Shader "Silk/Skybox"
{
    Properties
    {
        _LightColor ("Light Color", Color) = (0.01892, 0.00618, 0.06686, 0.00)
        _DarkColor ("Dark Color", Color) = (0.4452, 0.19807, 0.65837, 0.00)
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Power ("Power", Range(0.1, 100)) = 33
        _Scale ("Scale", Range(0.1, 2)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Background"
             "Queue" = "Background"
        }
        Cull Off ZWrite Off

        CGINCLUDE
        #include "UnityCG.cginc"

        struct Attributes
        {
            float4 positionOS : POSITION;
            float4 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        float4 _LightColor;
        float4 _DarkColor;
        float _Opacity;
        float _Power;
        float _Scale;
        #pragma enable_d3d11_debug_symbols
        Varyings vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionCS = UnityObjectToClipPos(input.positionOS);
            output.positionWS = mul(unity_ObjectToWorld, input.positionOS);
            output.normalWS = UnityObjectToWorldNormal(input.normalOS);
            return output;
        }


        half4 frag(Varyings input) : SV_Target
        {
            float3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);

            float3 normalWS = normalize(input.normalWS);
            float NdotV = dot(normalWS, viewDir);

            NdotV = max(NdotV, 0.0001);
            float lerpValue = pow(NdotV, _Power) * _Scale;

            float3 color = lerp(_DarkColor.rgb, _LightColor.rgb, lerpValue);
            return float4(color, 1);
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            ENDCG
        }
    }
}
