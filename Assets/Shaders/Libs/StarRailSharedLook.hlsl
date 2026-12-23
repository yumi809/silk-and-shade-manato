#ifndef SILK_STARRAIL_SHARED_LOOK_INCLUDED
#define SILK_STARRAIL_SHARED_LOOK_INCLUDED

// Star Rail-only adaptation to the existing viewer lighting contract.
// The Genshin CharacterLight component already publishes these uniforms.
// Reading them does not change its state, scene lighting or post processing.
float3 _ES_CharacterMainLightColor;
float _ES_CharacterMainLightBrightness;
float3 _ES_CharacterAmbientLightColor;
float _ES_CharacterAmbientBrightness;
float _ES_CharacterAmbientLightOn;

float SRLookBlend()
{
    return saturate(_SRLook.x);
}

float SRSceneKey(float ndl)
{
    return smoothstep(-0.45, 0.72, ndl);
}

// Narrow the main terminator while keeping subpixel strands stable.
// The outline and translucent textile retain their continuous light response.
float SRBodyKey(float ndl, float fabric)
{
    float width = clamp(0.65 * fwidth(ndl), 0.105, 0.22);
    float band = smoothstep(0.135 - width, 0.135 + width, ndl);
    return lerp(band, SRSceneKey(ndl), lerp(0.16, 1.0, saturate(fabric)));
}

float3 SRSceneLight(float3 engineLight, float key)
{
    // Normalize the captured game exposure to the shared viewer's light rig.
    // Keep the source albedo hue while following warm/cool scene presets.
    float brightness = clamp(_ES_CharacterMainLightBrightness, 0.2, 2.0);
    float3 keyTint = lerp(1.0, saturate(_ES_CharacterMainLightColor), 0.30);
    float ambient = lerp(1.0, clamp(_ES_CharacterAmbientBrightness, 0.25, 1.5),
                         saturate(_ES_CharacterAmbientLightOn));
    float3 ambientTint = lerp(1.0, saturate(_ES_CharacterAmbientLightColor),
                             0.16 * saturate(_ES_CharacterAmbientLightOn));
    // Lower the neutral fill rather than dimming the whole scene.
    return engineLight * lerp(ambientTint * ambient * 0.79,
                              keyTint * brightness, 0.32 + 0.68 * key);
}

float3 SRDiffuseShape(float key, float ndv, float ao, float skin, float hair, float fabric)
{
    float viewFill = smoothstep(0.02, 0.95, saturate(ndv));
    float cavity = lerp(0.84, 1.0, saturate(ao * 2.4));
    float3 clothShade = lerp(float3(0.59,0.62,0.76), float3(1.0,0.99,1.0), key);
    float3 skinShade = lerp(float3(0.85,0.68,0.64), float3(1.0,0.98,0.96), key);
    skinShade += float3(0.065,0.014,0.006) * (1.0 - abs(key * 2.0 - 1.0));
    float3 hairShade = lerp(float3(0.46,0.53,0.69), float3(0.98,0.99,1.0), key);
    float3 shape = lerp(lerp(clothShade, skinShade, skin), hairShade, hair);
    shape += (0.019 + 0.028 * skin) * viewFill * (1.0 - key);
    // A restrained normal-facing fill gives curved surfaces volume even
    // when the shared key is almost frontal. Keep the toon ramp boundary.
    float3 clothForm = lerp(float3(0.78,0.80,0.90),1.0,viewFill);
    float3 skinForm = lerp(float3(0.85,0.75,0.69),1.0,viewFill);
    float3 hairForm = lerp(float3(0.58,0.65,0.83),1.0,viewFill);
    float3 form = lerp(lerp(clothForm,skinForm,skin),hairForm,hair);
    shape *= lerp(1.0, form, lerp(0.40, 1.0, fabric));
    shape *= lerp(cavity, 1.0, skin * 0.65);
    return lerp(1.0, shape, saturate(_SRLookDetail.x) * SRLookBlend());
}

float3 SRHairSheen(float3 albedo, float3 n, float3 h, float3 strandAxis,
                  float ndv, float key)
{
    // The imported tangent stores a smoothed outline normal, not a real strand
    // tangent. Project the character's up direction onto the tangent plane.
    float3 strand = strandAxis - n * dot(strandAxis,n);
    float strandLen = dot(strand,strand);
    strand = strandLen > 0.0001 ? strand * rsqrt(max(strandLen,0.0001)) :
             SafeNormalize(cross(n,float3(0.0,0.0,1.0)));
    float th = dot(strand,h);
    float lobe = pow(saturate(1.0 - th * th), 15.0);
    float band = lerp(lobe, smoothstep(0.47, 0.70, lobe), 0.62);
    float shifted = th + 0.19;
    float secondary = pow(saturate(1.0 - shifted * shifted), 36.0);
    float3 tint = lerp(float3(0.39,0.46,0.66), sqrt(saturate(albedo)), 0.62);
    float front = smoothstep(0.03,0.5,saturate(ndv));
    float normalHalf = smoothstep(0.12,0.94,saturate(dot(n,h)));
    // Primary broad satin lobe and a tighter reflected-light lobe.
    return tint * (band * 0.105 + secondary * 0.063) *
           front * (0.18 + 0.82 * normalHalf) *
           (0.26 + 0.74 * key) * max(0,_SRLookDetail.w) * SRLookBlend();
}

float SRSkinColorMask(float3 albedo)
{
    // Source skin band 0 is confirmed by the body light maps. Within that
    // band retain only warm skin-like albedo, excluding neutral white cloth,
    // eyes, dark makeup and metal. Use continuous weights across texel edges.
    float warm = smoothstep(0.005,0.065,albedo.r-albedo.b) *
                 smoothstep(-0.005,0.035,albedo.r-albedo.g);
    return warm * smoothstep(0.20,0.55,albedo.r);
}

float3 SRLookFinish(float3 color, float skin, float key)
{
    // Grade only the Star Rail material output, in linear light.
    // Restore chroma to darker clothing without a scene-wide tint.
    float3 c = max(color, 0.0) * max(_SRLook.y, 0.01);
    float luma = dot(c,float3(0.2126,0.7152,0.0722));
    // Preserve embroidery in navy fabric without raising true black.
    c += float3(.009,.012,.020)*smoothstep(.0,.08,luma)*(1-smoothstep(.09,.42,luma));
    float darkDensity = lerp(.96,1.0,smoothstep(0.05,0.55,luma));
    float3 dense = max(0.0,lerp(luma.xxx,c,1.085)) * darkDensity;

    // Warm peach skin, not a pink or yellow overlay. Multiplicative color
    // correction preserves the source facial texture, SDF and painted detail.
    float3 skinTint = lerp(float3(1.0,0.76,0.72),float3(1.0,0.84,0.80),key);
    float3 skinColor = c * skinTint;
    c = lerp(dense,skinColor,saturate(skin));

    // Hue-preserving shoulder prevents pale materials from flattening into
    // clipped white. It does not lift black levels or wash out saturation.
    float peak = max(c.r,max(c.g,c.b));
    float excess = max(peak - 0.61,0.0);
    float shoulder = min(peak,0.61) + excess / (1.0 + 1.95 * excess);
    float3 graded = c * (shoulder / max(peak,0.0001));
    return lerp(color, graded, SRLookBlend());
}

float3 SROutlineTint(float3 source, float3 baseColor, float ndl)
{
    // A tinted ink rather than pure black, retaining material boundaries.
    // The source maps are linear here; limit bright outlines on white hair.
    float3 ink = clamp(baseColor * 0.15 + float3(0.016,0.020,0.035),
                       float3(0.022,0.026,0.039), float3(0.24,0.25,0.30));
    float3 authored = clamp(source, 0.0, 0.35);
    float3 color = lerp(authored, ink, saturate(_SRLookDetail.z));
    return max(color, float3(0.018,0.022,0.032)) *
           lerp(0.86,1.09,SRSceneKey(ndl));
}

#endif
