Shader "Silk/PinchGlove"
{
    Properties
    {
        [PerRendererData] _MainTex ("Hover", 2D) = "white" {}
        _NextTex ("Gesture", 2D) = "white" {}
        _Mix ("Gesture blend", Range(0,1)) = 0
        _Opacity ("Opacity", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex, _NextTex;
            half _Mix, _Opacity;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
            };

            Varyings vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, float2 next : TEXCOORD1)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(vertex);
                o.uv = float4(uv,next);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 a = tex2D(_MainTex,i.uv.xy);
                half4 b = tex2D(_NextTex,i.uv.zw);
                a.rgb *= a.a;
                b.rgb *= b.a;
                return lerp(a,b,_Mix)*_Opacity;
            }
            ENDCG
        }
    }
}
