#ifndef SILK_STOCKING_INCLUDED
#define SILK_STOCKING_INCLUDED
TEXTURE2D(_KnitDamage);
SAMPLER(sampler_KnitDamage);
TEXTURE2D(_KnitPrevious);
SAMPLER(sampler_KnitPrevious);
float4 _KnitBreak; // elapsed seconds, opening height, previous damage present
float4 _KnitAnchor;
float3 _KnitTravel;
float4 _KnitPull; // radius, lift, tension, moving layer
float _KnitEnabled;
float _KnitRelease;
TEXTURE2D(_KnitTransfer);
SAMPLER(sampler_KnitTransfer);
float4 _KnitTransferRect; // source chart U centre, min height, inverse width and height
float _KnitTransferActive;
float4 _Hose, _HoseDye, _HoseTrim;
float _HoseTop;
float _HoseDesign; // ThighHighDesign; does not change coverage or tear behaviour
float2 _HoseHemOffset; // signed bind-space metres on the negative-W and positive-W legs
float4 _HoseHemGrip; // chart U, signed leg, local height difference in metres, elastic tension
float2 _HosePressure; // centre lift in metres, contact strength
TEXTURE2D(_FiberTile);
SAMPLER(sampler_FiberTile);
TEXTURE2D(_HosePattern);
SAMPLER(sampler_HosePattern);

float HoseHemOffset(float side)
{
    return side < 0 ? _HoseHemOffset.x : _HoseHemOffset.y;
}

float2 HoseChart(float4 rest)
{
    float2 radial = rest.xz - float2(sign(rest.w) * (.031 + .047 * rest.y), -.013 + .05 * rest.y);
    return float2(atan2(radial.x,radial.y)*.159154943+.5, rest.y);
}

// The free part of the elastic stays against the leg while a rounded sector
// follows the fingers. Use the same wrapped chart distance as the picker.
float HoseHemArc(float u, float side)
{
    if (side * _HoseHemGrip.y <= 0) return 0;
    float distanceU = abs(frac(u - _HoseHemGrip.x + .5) - .5);
    return 1 - smoothstep(0,.34,distanceU);
}

float HoseHemDepth(float4 rest, float arc)
{
    return _HoseTop + HoseHemOffset(rest.w) + _HoseHemGrip.z * arc - rest.y;
}

float HoseHemBell(float x, float width)
{
    return 1 - smoothstep(0, width, abs(x));
}

// The material below the first fold stays against the leg. Above it, extra
// courses pack progressively more densely towards the moving top edge.
float HoseFoldWidth(float travel)
{
    return .028 + .026 * smoothstep(0, .16, travel) + .020 * smoothstep(.12, .45, travel);
}

float HoseMaterialFoldWidth(float travel)
{
    return lerp(.120, HoseFoldWidth(travel), smoothstep(0, .22, travel));
}

float HoseMaterialHeight(float y, float top, float hem)
{
    if (hem < 0 || hem == top) return y;
    if (y >= hem) return top + (y - hem);
    float travel = top - hem;
    float baseY = min(top, hem) - HoseMaterialFoldWidth(max(0, travel));
    if (y <= baseY) return y;
    float q = (y - baseY) / (hem - baseY);
    return travel > 0 ? y + travel*q*q : baseY + (top-baseY)*q;
}

float HoseWornHeight(float materialY, float top, float hem)
{
    if (hem < 0 || hem == top) return materialY;
    if (materialY >= top) return hem + (materialY - top);
    float travel = top - hem;
    float baseY = min(top, hem) - HoseMaterialFoldWidth(max(0, travel));
    if (materialY <= baseY) return materialY;
    float span = hem - baseY, d = materialY - baseY;
    if (travel <= 0) return baseY + d*span/(top-baseY);
    return baseY + 2*d / (1 + sqrt(1 + 4*travel*d/(span*span)));
}

float HoseFoldOverlap(float y, float top, float hem)
{
    float travel = top - hem, depth = hem - y;
    if (hem < 0 || travel <= .004 || depth < 0) return 0;
    float q = depth / HoseFoldWidth(travel);
    return smoothstep(.004,.065,travel) * (1-smoothstep(.58,1,q));
}

float HoseFoldInnerHeight(float materialY, float top, float hem)
{
    float travel = max(0, top-hem);
    return max(hem-HoseFoldWidth(travel),materialY-min(.120,.65*travel));
}

float HoseRollRelief(float y, float top, float hem)
{
    float travel = top - hem, depth = hem - y;
    if (hem < 0 || travel <= .006 || depth < 0) return 0;
    float q = depth / HoseFoldWidth(travel);
    if (q >= 1) return 0;
    float mass = smoothstep(.006,.155,travel) * (1 + .65*smoothstep(.10,.45,travel));
    return mass * (.0048*HoseHemBell(q-.25,.25)
         + .0033*HoseHemBell(q-.68,.28) - .0010*HoseHemBell(q-.47,.14));
}

// Normal displacement in bind metres. A low, broad skin shoulder meets a
// shallow elastic contact; gathered fabric stays on the covered side.
float HoseHemRelief(float depth, float y, float gather, float arc)
{
    if (depth < -.068 || depth > .078) return 0;
    float taut = arc * _HoseHemGrip.w;
    float shoulder = 4 * taut * (1-arc);
    float soft = lerp(.44,1,smoothstep(.42,.59,y));
    // Spread the small skin displacement along the leg so the cuff does not
    // cut a narrow step into its silhouette. Grip adds pressure locally.
    float shoulderWidth = depth < -.018 ? .045 : .029;
    float skin = soft * ((.00110 + .00035*taut) * HoseHemBell(depth+.018,shoulderWidth)
                       - (.00155 + .00050*taut) * HoseHemBell(depth-.003,.027));
    // Keep the resting welt thin. Its gathered mass and grip lift remain
    // separate from the skin and cannot fill the contact indentation.
    float cloth = smoothstep(.001,.012,depth);
    float lip = (.00045 + .0028*gather + .0020*taut) * HoseHemBell(depth-.011,.011 + .003*gather);
    float tent = .0056 * taut * arc * HoseHemBell(depth-.012,.033);
    float folds = .0022 * (HoseHemBell(depth-.015-.022*(1-arc),.006)
                         + .55*HoseHemBell(depth-.033-.034*(1-arc),.008));
    return skin + cloth*(lip + tent) + shoulder*folds;
}

float HoseHemShell(float4 rest, float ringTop, float gather)
{
    // Most of the character is outside this narrow strip, including a removed stocking.
    if (abs(abs(rest.w)-1) > .01 || ringTop < 0 || abs(ringTop-rest.y) > .083+abs(_HoseHemGrip.z))
        return 0;
    float arc = _HoseHemGrip.y*rest.w > 0 ? HoseHemArc(HoseChart(rest).x,rest.w) : 0;
    float hem = ringTop + _HoseHemGrip.z*arc;
    return HoseHemRelief(hem-rest.y,rest.y,gather,arc) + HoseRollRelief(rest.y,_HoseTop,hem);
}

float KnitHemSupport(float4 rest, float u)
{
    if (_Hose.x != 6) return 1;
    return smoothstep(-.001,.001,HoseHemDepth(rest,HoseHemArc(u,rest.w)));
}

half HoseMotif(float4 rest)
{
    float2 chart = HoseChart(rest);
    float2 scale = _Hose.x == 5 ? float2(24,64) : float2(6,14);
    float2 dx=ddx(chart), dy=ddy(chart);
    dx.x-=round(dx.x);
    dy.x-=round(dy.x);
    return SAMPLE_TEXTURE2D_GRAD(_HosePattern,sampler_HosePattern,chart*scale,dx*scale,dy*scale).r;
}

float KnitDistance(float4 rest)
{
    return distance(rest.xyz, _KnitAnchor.xyz) / max(_KnitPull.x, 0.001)
        + step(rest.w * _KnitAnchor.w, 0.0) * 2.0;
}

// Ownership follows the solved cloth separation in the original surface chart.
// Both the fitted body and the displaced patch sample the same material point.
half KnitTransfer(float4 rest)
{
    if (_KnitTransferActive < .5 || rest.w*_KnitAnchor.w <= 0) return 0;
    float2 chart = HoseChart(rest);
    float u = frac(chart.x-_KnitTransferRect.x+.5)-.5;
    float2 uv = float2(u*_KnitTransferRect.z+.5,(chart.y-_KnitTransferRect.y)*_KnitTransferRect.w);
    if (any(uv < 0) || any(uv > 1)) return 0;
    return saturate(SAMPLE_TEXTURE2D_LOD(_KnitTransfer,sampler_KnitTransfer,uv,0).r);
}

void ClipKnitTransfer(half missing, half transfer)
{
    clip(min(.56-missing,transfer-.001));
}

half4 KnitSampleDamage(float4 rest, float2 chart, float2 dx, float2 dy)
{
    float u = chart.x;
    float2 uv = float2(u, (chart.y + step(0.0, rest.w)) * .5);
    dx.y *= .5;
    dy.y *= .5;
    half4 damage = SAMPLE_TEXTURE2D_GRAD(_KnitDamage, sampler_KnitDamage, uv, dx, dy);
    // The first split starts at the pinch. Dropped stitches run farther up and
    // down the leg, with neighbouring courses failing at slightly different times.
    UNITY_BRANCH
    if (_KnitBreak.x < 0.49)
    {
        half4 previous = SAMPLE_TEXTURE2D_GRAD(_KnitPrevious, sampler_KnitPrevious, uv, dx, dy) * _KnitBreak.z;
        float anchorY = _KnitAnchor.y;
        if (_Hose.x == 6)
        {
            float anchorArc = HoseHemArc(HoseChart(_KnitAnchor).x,_KnitAnchor.w);
            float anchorTop = _HoseTop + HoseHemOffset(_KnitAnchor.w) + _HoseHemGrip.z*anchorArc;
            anchorY = HoseMaterialHeight(anchorY,_HoseTop,anchorTop);
        }
        float dyMetres = chart.y - anchorY;
        float along = abs(dyMetres) / max(.001, _KnitBreak.y);
        float across = length(rest.xz - _KnitAnchor.xz);
        float course = floor(chart.y * 360.0);
        float stagger = frac(course * 0.618034 + floor(u * 170.0) * 0.137);
        float arrival = .015 + .135 * min(1.0, along) + .055 * saturate(across * 27.0)
                      + .041 * stagger + .20 * saturate((along - 1.0) * .38);
        half relief = lerp(previous.a, damage.a, smoothstep(.03+.13*saturate(along),.20+.13*saturate(along),_KnitBreak.x));
        damage = lerp(previous, damage, smoothstep(arrival, arrival + .032, _KnitBreak.x));
        damage.a = relief;
    }
    return damage;
}

// foldLayers: fraction of visible cloth exposing the backing, and fraction
// containing two intact turns. Both are conditional on cloth being present.
half4 KnitDamage(float4 rest, float2 material, float2 dx, float2 dy, float hem, float overlap,
                 out half2 foldLayers)
{
    half4 damage = KnitSampleDamage(rest,material,dx,dy);
    foldLayers = half2(0,overlap);
    float innerY = HoseFoldInnerHeight(material.y,_HoseTop,hem);
    // Evaluate gradients before the per-pixel branch: the folded material can
    // flatten at the bottom of the roll, unlike the outer material coordinate.
    float2 innerDx = float2(dx.x,ddx(innerY)), innerDy = float2(dy.x,ddy(innerY));
    UNITY_BRANCH
    if (overlap > 0)
    {
        half outerHole = damage.r;
        half4 backing = KnitSampleDamage(rest,float2(material.x,innerY),innerDx,innerDy);
        half intactBacking = overlap * (1-backing.r);
        damage.r *= 1-intactBacking;
        half visibleCloth = max(.001,1-damage.r);
        foldLayers.x = outerHole * intactBacking / visibleCloth;
        foldLayers.y = (1-outerHole) * intactBacking / visibleCloth;
        // Retain the upper cut edge over the lower turn. Its loose runs are
        // tucked inside, while a hole in the backing contributes its own lip.
        damage.gb *= half2(1-.55*overlap,1-overlap);
        damage.gb += outerHole * overlap * backing.gb;
    }
    return damage * KnitHemSupport(rest,material.x);
}

void ClipLiftedKnit(float4 rest)
{
    if (_KnitPull.w > 0.5)
    {
        float2 chart = HoseChart(rest);
        float hem = _HoseTop, overlap = 0;
        if (_Hose.x == 6)
        {
            hem += HoseHemOffset(rest.w) + _HoseHemGrip.z*HoseHemArc(chart.x,rest.w);
            chart.y = HoseMaterialHeight(rest.y,_HoseTop,hem);
            overlap = HoseFoldOverlap(rest.y,_HoseTop,hem);
        }
        float2 dx = ddx(chart), dy = ddy(chart);
        dx.x -= round(dx.x);
        dy.x -= round(dy.x);
        half2 foldLayers;
        half missing = KnitDamage(rest,chart,dx,dy,hem,overlap,foldLayers).r;
        ClipKnitTransfer(missing,KnitTransfer(rest));
        clip(HoseHemDepth(rest, HoseHemArc(chart.x,rest.w)));
        if(_Hose.x==5)clip(HoseMotif(rest)-.18);
    }
}
#endif
