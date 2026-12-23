Shader "Silk/Lining"
{
    Properties
    {
        _BriefColor ("Fabric", Color) = (.24,.15,.38,1)
        _TrimColor ("Trim", Color) = (.78,.64,.93,1)
        _MeshDye ("Net dye", Color) = (0,0,0,0)
        _ShadowDye ("Shaded silk", Color) = (0,0,0,1)
        _BriefStyle ("Style", Float) = 0
        [NoScaleOffset] _LaceBorder ("Embroidered lace", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Cull Back
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            // Draw after the body. The shared skirt lining returns alpha one.
            Blend SrcAlpha OneMinusSrcAlpha, One Zero
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BriefColor, _TrimColor, _MeshDye, _ShadowDye;
                half _BriefStyle;
            CBUFFER_END
            TEXTURE2D(_LaceBorder);
            SAMPLER(sampler_LaceBorder);
            float _ES_CharacterColorTone;
            struct V
            {
                float4 pos : SV_POSITION;
                half light : TEXCOORD0;
                float3 uv : TEXCOORD1;
                half2 sheen : TEXCOORD2;
                float2 lace : TEXCOORD3;
            };
            V Vert(float4 p:POSITION, float3 normal:NORMAL, float2 uv:TEXCOORD0, float2 panel:TEXCOORD1)
            {
                V o;
                float3 world = TransformObjectToWorld(p.xyz);
                float3 n = TransformObjectToWorldNormal(normal);
                float3 l = GetMainLight().direction;
                o.pos = TransformWorldToHClip(world);
                o.light = saturate(dot(n,l)*.5+.5);
                float3 v = SafeNormalize(GetWorldSpaceViewDir(world));
                float3 h = SafeNormalize(l+v);
                float3 course = SafeNormalize(cross(float3(0,1,0),n));
                float across = dot(h,course);
                o.sheen = half2(saturate(dot(n,h)-.34*across*across),1-saturate(dot(n,v)));
                o.uv = float3(uv,panel.x);
                o.lace = 0;
                if (_BriefStyle == 1)
                {
                    // Mirror a symmetric repeat at front/back. Angle keeps the
                    // embroidery from stretching flat over the sides of the hips.
                    float2 hip = float2(abs(uv.x)/.132,(panel.y-.04)/.085);
                    o.lace.x = atan2(hip.x,hip.y+1e-7)*(10.0/PI);
                    o.lace.y = smoothstep(.31,.72,length(hip))*(1-smoothstep(.087,.115,panel.x));
                }
                return o;
            }
            float Band(float distance, float width)
            {
                float aa = max(.00012, fwidth(distance)*.6);
                return 1-smoothstep(width-aa,width+aa,abs(distance));
            }
            half4 Frag(V i):SV_Target
            {
                if (i.uv.x < -1)
                    return half4(lerp(half3(.016,.009,.037),half3(.056,.031,.11),i.light),1);

                float x = i.uv.x, edge = min(i.uv.y,i.uv.z);
                half trim = .26*Band(edge-.0014,.00043);
                half shine = .15;
                half laceAlpha = .86h;
                half net = 0, stitch = 0, weave = 0;
                if (_BriefStyle == 1)
                {
                    half4 lace = SAMPLE_TEXTURE2D(_LaceBorder,sampler_LaceBorder,float2(i.lace.x,edge/.024));
                    half amount = i.lace.y;
                    trim = lerp(trim,lace.r,amount);
                    stitch = lace.g*amount;
                    weave = lace.b*amount;
                    net = amount*saturate((.81-lace.a)*1.73 + .78*lace.b + .42*lace.g);
                    laceAlpha = lerp(.86h,lace.a,amount);
                    shine = .105h + .24h*stitch + .045h*lace.b;
                }
                else if (_BriefStyle == 2)
                {
                    trim = max(trim,.85*Band(edge-.005,.0012)+.45*Band(edge-.009,.00055));
                    shine = .25;
                }
                else if (_BriefStyle == 3)
                {
                    float2 p = float2(x,i.uv.z)*float2(42,54);
                    float2 d = abs(frac(float2(p.x+p.y,p.x-p.y)+.5)-.5);
                    float fade = saturate(1-2*max(fwidth(p.x),fwidth(p.y)));
                    trim = max(trim,.34*fade*(1-smoothstep(.025,.095,min(d.x,d.y))));
                }
                half3 cloth;
                // Broad dyed silk reflection and a narrow, slightly gathered hem.
                float seam = exp2(-edge*165);
                float ripple = sin(128*x + 190*edge + 1.4*sin(52*x))*exp2(-edge*85);
                half rim = i.sheen.y*i.sheen.y;
                half silk = pow(saturate(i.sheen.x + .018*ripple),6);
                half3 nightTint = half3(.48,.55,.83);
                if (_MeshDye.a > .5h)
                {
                    // Shade the backing independently of the embroidery. A fine
                    // dark foundation keeps light stitches visible over pale hosiery.
                    half deep = 1-smoothstep(.04h,.28h,_BriefColor.g);
                    half facing = 1-rim;
                    half night = 1-saturate(_ES_CharacterColorTone);
                    nightTint = half3(.68,.72,.89);
                    half light = smoothstep(.14h,.99h,i.light)*(.70h+.30h*facing);
                    light = lerp(light,.55h,.47h*night);
                    half3 baseDye = lerp(_ShadowDye.rgb,_BriefColor.rgb,light);
                    half3 ground = lerp(baseDye,_MeshDye.rgb,net);
                    ground *= 1-.50h*weave;
                    // A broad grazing reflection follows the curved backing.
                    half grazing = i.sheen.y;
                    half satin = saturate(1-10*(grazing-.33h)*(grazing-.33h));
                    ground += _TrimColor.rgb*(.055h*satin*satin*(1-net)*(.4h+.6h*i.light));
                    half threadMask = saturate(trim*.79h+stitch*.30h);
                    half3 thread = lerp(_TrimColor.rgb,_BriefColor.rgb,.13h);
                    thread = lerp(thread,thread.bbb,.17h*deep);
                    half threadLight = .73h+.22h*i.light+night*(.12h+.38h*deep);
                    cloth = lerp(ground,thread*threadLight,threadMask);
                    half shelter = .82h+.18h*smoothstep(0,.056,i.uv.z);
                    cloth *= shelter*(1-.23h*seam+.06h*ripple);
                    half glint = silk*(.25h+.75h*i.light);
                    cloth += thread*((shine+.045h)*glint+.047h*rim+.045h*Band(edge-.001,.00045));
                    // Dark silk needs more coverage over a bright stocking.
                    laceAlpha = lerp(laceAlpha,.96h,.21h*net+.30h*deep+.14h*deep*night);
                }
                else
                {
                    cloth = lerp(_BriefColor.rgb,_TrimColor.rgb,saturate(trim));
                    half3 warm = half3(.58,.26,.19);
                    cloth = lerp(cloth,warm,.042*(1-seam)*(1-rim));
                    cloth *= (.36+.66*i.light)*(.78+.22*smoothstep(0,.076,i.uv.z));
                    cloth *= 1-.17*seam+.045*ripple;
                    half3 thread = lerp(_BriefColor.rgb,_TrimColor.rgb,.44)+.055;
                    cloth += thread*(shine*silk*(.38+.62*i.light)+.12*rim
                                     +.048*Band(edge-.001,.00045));
                }
                cloth *= lerp(nightTint,1,_ES_CharacterColorTone);
                half dense = saturate(max(seam,trim) + .65*rim);
                half opacity = lerp(laceAlpha,.99h,dense);
                return half4(cloth,opacity);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
