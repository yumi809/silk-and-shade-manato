Shader "Silk/TornYarn"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Shaders/Libs/Stocking.hlsl"

            float4x4 _YarnBones[16];
            TEXTURE2D(_YarnOffset);
            SAMPLER(sampler_YarnOffset);
            TEXTURE2D(_YarnLegChart);
            SAMPLER(sampler_YarnLegChart);
            float4 _YarnChartDimensions; // bottom, rows/metre, rows per leg, inverse atlas height
            float _TearAge;
            half4 _YarnDye;
            half _YarnDensity;
            float4 _YarnHemTop; // negative/positive leg tops, original top, has elastic welt
            float _ES_CharacterColorTone, _ES_CharacterMainLightBrightness;
            struct Input
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float4 recoil : TEXCOORD0;
                float2 offsetUV : TEXCOORD1;
                float4 joints : TEXCOORD2;
                float4 weights : TEXCOORD3;
                half4 color : COLOR;
            };
            struct Output
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float hem : TEXCOORD0;
            };
            float2 ChartAddress(float u, float y, float side)
            {
                float row = clamp((y-_YarnChartDimensions.x)*_YarnChartDimensions.y,0,_YarnChartDimensions.z-1);
                row += side > 0 ? _YarnChartDimensions.z : 0;
                return float2(u,(row+.5)*_YarnChartDimensions.w);
            }

            // Bilinearly interpolate fixed palette slots. Bone IDs themselves
            // cannot be interpolated through the thigh/knee transition.
            float4x4 ChartSkin(float2 uv)
            {
                float4x4 result = 0;
                float total = 0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    uv.y += .2;
                    float4 weights = SAMPLE_TEXTURE2D_LOD(_YarnLegChart,sampler_YarnLegChart,uv,0);
                    if (dot(weights,1) > 0)
                    {
                        result += weights.x*_YarnBones[4*k] + weights.y*_YarnBones[4*k+1]
                                + weights.z*_YarnBones[4*k+2] + weights.w*_YarnBones[4*k+3];
                        total += dot(weights,1);
                    }
                }
                return result / max(total,.0001);
            }

            float ChartRadius(float4 sampleValue)
            {
                return dot(sampleValue.rg,float2(.65280,.00255)) / max(sampleValue.a,.0001);
            }

            Output Vert(Input i)
            {
                // Stagger the release along the run. A short overshoot gives
                // each severed end a visible snap before it settles.
                float localTime = _TearAge - (.025 + .28 * i.color.g);
                float show = lerp(1.0, smoothstep(-.08,-.035,localTime),i.color.b);
                float snap = 1.0 - smoothstep(0,.075,localTime)
                           - .19 * smoothstep(.045,.085,localTime) * (1.0-smoothstep(.085,.17,localTime))
                           + .045 * smoothstep(.12,.18,localTime) * (1.0-smoothstep(.18,.25,localTime));
                float3 travel = i.recoil.xyz * (snap * i.color.b);
                int4 j = int4(i.joints);
                float4x4 skin = _YarnBones[j.x]*i.weights.x + _YarnBones[j.y]*i.weights.y
                              + _YarnBones[j.z]*i.weights.z + _YarnBones[j.w]*i.weights.w;
                float3 offset = SAMPLE_TEXTURE2D_LOD(_YarnOffset,sampler_YarnOffset,i.offsetUV,0).xyz;
                float4 rest = float4(i.position,i.tangent.w);
                float top = i.tangent.w < 0 ? _YarnHemTop.x : _YarnHemTop.y;
                float hemShell = 0, arc = 0, y = rest.y, edge = top;
                float3 bindPosition = i.position;
                float3 tangentOS = i.tangent.xyz;
                if (_YarnHemTop.w > .5 && top > 0)
                {
                    float u = HoseChart(rest).x;
                    arc = HoseHemArc(u,rest.w);
                    edge += _HoseHemGrip.z*arc;
                    float original = _YarnHemTop.z;
                    y = HoseWornHeight(rest.y,original,edge);
                    float overlap = HoseFoldOverlap(y,original,edge);
                    show *= 1-overlap;
                    hemShell = HoseHemRelief(edge-y,y,smoothstep(0,.24,original-top),arc)
                             + HoseRollRelief(y,original,edge);
                    float shift = abs(y-rest.y);
                    if (shift > .00001 && _YarnChartDimensions.w > 0)
                    {
                        float2 srcUV = ChartAddress(u,rest.y,rest.w);
                        float2 dstUV = ChartAddress(u,y,rest.w);
                        float4 src = SAMPLE_TEXTURE2D_LOD(_YarnLegChart,sampler_YarnLegChart,srcUV,0);
                        float4 dst = SAMPLE_TEXTURE2D_LOD(_YarnLegChart,sampler_YarnLegChart,dstUV,0);
                        if (min(src.a,dst.a) > .5)
                        {
                            float2 sourceAxis = float2(sign(rest.w)*(.031+.047*rest.y),-.013+.05*rest.y);
                            float2 radial = i.position.xz - sourceAxis;
                            float radius = max(.0001,length(radial));
                            float clearance = radius-ChartRadius(src);
                            float2 targetAxis = float2(sign(rest.w)*(.031+.047*y),-.013+.05*y);
                            float2 xz = targetAxis + radial/radius * (ChartRadius(dst) + clearance*(1-overlap));
                            // The original exact barycentric weights are best when at rest.
                            float blend = smoothstep(0,.007,shift);
                            bindPosition.xz = lerp(i.position.xz,xz,blend);
                            bindPosition.y = y;
                            skin = lerp(skin,ChartSkin(dstUV),blend);
                            float stretch = max(.001,(HoseWornHeight(rest.y+.001,original,edge)-y)*1000);
                            tangentOS.y *= stretch;
                            travel *= 1-overlap;
                            offset *= 1-overlap;
                        }
                        else show *= 1-smoothstep(.001,.008,shift);
                    }
                }
                float3 p = mul(skin,float4(bindPosition + i.normal*hemShell,1)).xyz + travel + offset;
                float3 world = TransformObjectToWorld(p);
                float3 n = TransformObjectToWorldNormal(mul((float3x3)skin,i.normal));
                float3 v = SafeNormalize(GetWorldSpaceViewDir(world));
                float3 l = GetMainLight().direction;
                Output o;
                o.hem = edge - y;
                if (i.recoil.w <= 0)
                {
                    float3 tangentLight = l - n * dot(l,n);
                    world += tangentLight * i.recoil.w * 0.72;
                    o.position = TransformWorldToHClip(world);
                    o.color = half4(.085,.036,.065,show * (.38+.55*_YarnDensity) * i.color.a * saturate(.55 + .45 * dot(n,l)));
                    return o;
                }
                // Keep subpixel yarn visible without making distant threads look like rope.
                float pixel = abs(TransformWorldToView(world).z) * 2.0 / (_ScaledScreenParams.y * abs(UNITY_MATRIX_P._m11));
                float radius = max(i.recoil.w + .52 * pixel, 1.18 * pixel);
                float3 tangent = TransformObjectToWorldDir(mul((float3x3)skin,tangentOS));
                world += SafeNormalize(cross(v,tangent)) * ((2*i.color.a-1)*radius);
                half light = saturate(dot(n,l) * 0.5h + 0.5h);
                half glint = saturate(dot(n,SafeNormalize(v+l)));
                glint *= glint;
                glint *= glint;
                half3 dye = lerp(half3(.054,.030,.058), half3(.24,.142,.162),light);
                dye = dye * .55 + _YarnDye.rgb * (.34 + .52 * light);
                dye += half3(.08,.055,.07)*glint*glint;
                dye *= lerp(half3(.55,.62,.95),1.0h,_ES_CharacterColorTone);
                o.position = TransformWorldToHClip(world);
                o.color = half4(dye*i.color.r*_ES_CharacterMainLightBrightness,show*(1-abs(2*i.color.a-1))*saturate((.86+.83*_YarnDensity)*i.recoil.w/radius));
                return o;
            }
            half4 Frag(Output i) : SV_Target { clip(min(i.hem, i.color.a - .002)); return i.color; }
            ENDHLSL
        }
    }
}
