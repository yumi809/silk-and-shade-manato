#ifndef SILK_GENSHIN_WARDROBE_FABRIC
#define SILK_GENSHIN_WARDROBE_FABRIC
// Material-level hosiery on an authored rig. Geometry, source outfit and shoes
// are preserved. Coordinates follow the rest-space skin chart.
float3 GenshinWardrobeFabric(float3 original, float4 chart, float4 lightMap,
    float3 normalWS,float3 viewWS,float4 settings,float4 dye,float4 trim,
    float top,float start,float4 hems,float4 grip,out float opacity)
{
    opacity=0;
    if(settings.x<.5 || abs(chart.w)<.01)return original;
    float side=chart.w<0?-1:1;
    float offset=side<0?hems.x:hems.y;
    top+=offset;
    float h=chart.y;
    float region=saturate(abs(chart.w))*smoothstep(start-.018,start,h)*
        (1-smoothstep(top-.009,top+.004,h));
    // Body source band 2 and a broad warm-albedo gate protect painted
    // shoes, gold ornaments and costume details on the shared atlas.
    float skin=smoothstep(.76,.83,lightMap.a) *
        smoothstep(.22,.48,original.r) *
        smoothstep(.002,.035,original.r-original.b) *
        (1-smoothstep(.86,.94,lightMap.r));
    float2 delta=float2(frac(chart.x-grip.x+.5)-.5,h-grip.y);
    float influence=exp(-dot(delta*float2(6,13),delta*float2(6,13)))*saturate(side*hems.z);
    float2 woven=chart.xz-grip.zw*influence;
    woven.y-=offset*smoothstep(start,max(start+.01,top),h);
    float2 p=woven*float2(36,48);
    float aa=max(.015,min(.19,max(fwidth(p.x),fwidth(p.y))*.5));
    float a=1-smoothstep(.10-aa,.10+aa,abs(frac(p.x)-.5));
    float b=1-smoothstep(.10-aa,.10+aa,abs(frac(p.y)-.5));
    float d=1-smoothstep(.075-aa,.075+aa,abs(frac(p.x+p.y)-.5));
    float e=1-smoothstep(.075-aa,.075+aa,abs(frac(p.x-p.y)-.5));
    float net=saturate(d+e),pattern=settings.y;
    float weave=.88;
    if(pattern<.5)weave=lerp(.8,1,a*b);
    else if(pattern<1.5)weave=.96;
    else if(pattern<2.5)weave=lerp(1,.28,smoothstep(start,top,h));
    else if(pattern<3.5)weave=lerp(.4,1,net);
    else if(pattern<4.5)weave=lerp(.55,1,net);
    else if(pattern<5.5)weave=lerp(.12,1,net);
    else weave=lerp(.72,1,smoothstep(top-.045,top-.013,h));
    opacity=saturate(region*skin*lerp(.23,.97,settings.z)*weave);
    float3 yarn=lerp(max(dye.rgb,.018),dye.rgb*(dot(original,float3(.2126,.7152,.0722))+.12),.28);
    float edge=1-smoothstep(.009,.022,abs(h-top+.014));
    yarn=lerp(yarn,max(trim.rgb,.018),edge*(pattern>=5.5?.65:.15));
    float stretch=length(grip.zw)*8*influence;
    float wrinkle=sin(dot(delta,normalize(grip.zw+float2(.00001,.00001)))*150);
    yarn*=1+.11*stretch*wrinkle;
    return lerp(original,yarn,opacity);
}
#endif
