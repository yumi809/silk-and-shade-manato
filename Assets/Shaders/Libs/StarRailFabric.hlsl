#ifndef SILK_STARRAIL_FABRIC_INCLUDED
#define SILK_STARRAIL_FABRIC_INCLUDED

// Stable rest-space textile chart, independent of the preview skeleton.
half3 StarRailFabric(half3 original, float4 chart, half3 normalWS, half3 viewWS,
                     half4 settings, half4 dye, half4 trim, float top, float4 hems, float4 grip, out float fabricOpacity)
{
    fabricOpacity = 0.0;
    if (settings.x < .5 || abs(chart.w) < .01) return original;
    float side = chart.w < 0 ? -1 : 1;
    float offset = side < 0 ? hems.x : hems.y;
    top += offset;
    float height = chart.y;
    float coverage = abs(chart.w) * smoothstep(.13, .16, height)
        * (1.0 - smoothstep(top - .012, top + .003, height));
    float2 delta = float2(frac(chart.x - grip.x + .5) - .5, height - grip.y);
    float2 local = delta * float2(5.2, 11.5);
    float2 pull = grip.zw * float2(5.2, 11.5);
    float amount = saturate(length(grip.zw) * 12);
    float2 direction = pull * rsqrt(max(dot(pull,pull), 1e-6));
    float along = dot(local, direction);
    float lateral = dot(local, float2(-direction.y, direction.x));
    // Carry neighbouring courses forward as tension rises. Keep a smooth
    // shoulder at the contact and wrap across the back seam.
    float2 relative = local - .24 * pull;
    float influence = exp2(-1.55 * dot(relative,relative)) * saturate(side * hems.z);
    float2 woven = chart.xz - grip.zw * (.76 * influence);
    woven.y -= offset * smoothstep(.16, max(.17, top), height);
    float2 p = woven * float2(36, 48);
    float stripe = 1.0 - smoothstep(.12, .22, abs(frac(p.x) - .5));
    float crossline = 1.0 - smoothstep(.09, .20, abs(frac(p.y) - .5));
    float diagonal = 1.0 - smoothstep(.07, .18, abs(frac(p.x + p.y) - .5));
    float opposite = 1.0 - smoothstep(.07, .18, abs(frac(p.x - p.y) - .5));
    float diamond = saturate(diagonal + opposite);
    float pattern = settings.y;
    float weave = .86;
    if (pattern < .5) weave = lerp(.78, 1.0, stripe * crossline);
    else if (pattern < 1.5) weave = .94;
    else if (pattern < 2.5) weave = lerp(1.0, .28, smoothstep(.16, top, height));
    else if (pattern < 3.5) weave = lerp(.40, 1.0, diamond);
    else if (pattern < 4.5) weave = lerp(.58, 1.0, diamond);
    else if (pattern < 5.5) weave = lerp(.12, 1.0, diamond);
    else weave = lerp(.75, 1.0, smoothstep(top - .05, top - .02, height));
    float opacity = coverage * lerp(.18, .94, settings.z) * weave;
    // Keep the source outfit and its texture details intact.
    half3 tinted = original * lerp(half3(1,1,1), max(dye.rgb, .045), .86);
    half rim = pow(1.0 - saturate(abs(dot(normalize(normalWS), normalize(viewWS)))), 3.0);
    tinted += rim * settings.w * .12 * lerp(dye.rgb, trim.rgb, .5);
    float shoulder = 4 * influence * (1 - influence);
    float stretch = amount * influence * saturate(.68 - .58 * along);
    float slack = amount * shoulder * smoothstep(-.8, .8, along);
    float phase = lateral * 12 / (.75 + abs(along)) + 1.5 * along;
    float crease = .7 * sin(phase) + .3 * sin(1.65 * phase + .9);
    opacity *= 1 - .34 * stretch + .065 * slack;
    tinted *= 1 + .18 * slack * crease;
    tinted += trim.rgb * (.026 * settings.w * slack * saturate(crease));
    fabricOpacity = saturate(opacity);
    return lerp(original, tinted, fabricOpacity);
}
#endif
