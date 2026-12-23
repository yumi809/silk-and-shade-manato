Shader "Silk/ViewerGlass"
{
    Properties
    {
        [PerRendererData] _MainTex ("Thumbnail", 2D) = "white" {}
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            sampler2D _MainTex, _ViewerFrostBackdrop;
            float4 _ClipRect;
            struct Vertex
            {
                float4 position : POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
                float4 local : TEXCOORD1;
                float4 shape : TEXCOORD2;
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 tint : COLOR;
                float4 uv : TEXCOORD0;
                float4 local : TEXCOORD1;
                float4 shape : TEXCOORD2;
                float4 screen : TEXCOORD3;
            };
            Varyings Vert(Vertex v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.position);
                o.screen = ComputeScreenPos(o.position);
                o.uv = float4(v.uv, v.position.xy);
                o.tint = v.tint;
                o.local = v.local;
                o.shape = v.shape;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float radius = i.shape.x;
                float2 q = abs(i.local.xy) - i.local.zw + radius;
                float distance = length(max(q,0)) + min(max(q.x,q.y),0) - radius;
                float aa = max(.0001, .60*length(float2(ddx(distance),ddy(distance))));
                float coverage = 1 - smoothstep(-aa,aa,distance);
                half alpha = i.tint.a;
                half3 rgb = i.tint.rgb;
                if (i.shape.z > 1.5)
                {
                    half4 sampleColor = tex2D(_MainTex, i.uv.xy);
                    rgb *= sampleColor.rgb;
                    alpha *= sampleColor.a;
                }
                else if (i.shape.y > 0)
                {
                    // Keep fine strokes readable when the entire UI scales down.
                    float width = max(i.shape.y,1.42*aa);
                    coverage -= 1 - smoothstep(-aa,aa,distance+width);
                }
                else
                {
                    half selected = step(1.5,i.shape.w);
                    half over = saturate(i.shape.w - 2*selected);
                    half light = saturate(.5 + .5*i.local.y/i.local.w);
                    if (i.shape.z > .5)
                    {
                        half3 scene = tex2D(_ViewerFrostBackdrop, i.screen.xy / i.screen.w).rgb;
                        rgb = rgb * (.80h+.35h*light) + min(scene, half3(.30,.22,.24))*.09h;
                    }
                    // A fine rosewood-to-champagne edge marks the selection.
                    rgb *= .85h + .24h*light;
                    rgb = lerp(rgb, half3(.42,.22,.24), over*.45h);
                    half3 rim = lerp(half3(.80,.44,.42),half3(1,.86,.70),light);
                    float width = max(1.25,1.8*aa);
                    half edge = smoothstep(-width-aa,-width+aa,distance);
                    rgb = lerp(rgb,rim,edge*saturate(selected*.84h+over*.46h));
                }
                alpha *= saturate(coverage);
                #ifdef UNITY_UI_CLIP_RECT
                    alpha *= UnityGet2DClipping(i.uv.zw, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(alpha-.001h);
                #endif
                return half4(rgb*alpha,alpha);
            }
            ENDCG
        }
    }
}
