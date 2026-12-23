// Studio dusk backdrop: deep plum overhead, a warm rose glow at eye level.
Shader "SilkAndShade/StageSky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.035, 0.028, 0.055, 1)
        _Middle ("Middle", Color) = (0.085, 0.06, 0.10, 1)
        _Horizon ("Horizon", Color) = (0.30, 0.19, 0.25, 1)
        _Ground ("Below horizon", Color) = (0.055, 0.04, 0.06, 1)
        _GlowColor ("Glow", Color) = (0.34, 0.22, 0.28, 1)
        _GlowHeading ("Glow heading (deg)", Float) = 0
        // The night sky of a character menu, tinted with an element.
        _Stars ("Star sky", Float) = 0
        _Element ("Element", Color) = (0.4, 0.7, 1, 1)
        _Behind ("Direction behind the character", Vector) = (0, 0, -1, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            half4 _Zenith, _Middle, _Horizon, _Ground, _GlowColor;
            float _GlowHeading, _Stars;
            half4 _Element;
            float4 _Behind;

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031, .1030, .0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            // One star per cell at most: a round dot, or a four-point glint.
            float Star(float2 p, float share, float size, float glint)
            {
                float2 cell = floor(p);
                float h = Hash(cell);
                if (h > share) return 0;
                float2 at = float2(Hash(cell + 17.3), Hash(cell + 41.7)) * .6 + .2;
                float2 d = abs(frac(p) - at);
                float twinkle = .55 + .45 * sin(_Time.y * (.6 + 1.8 * Hash(cell + 5.1)) + h * 900);
                float dot_ = saturate(1 - length(d) / size);
                float cross_ = saturate(1 - (d.x * d.y) * 1400 - (d.x + d.y) * 2.6);
                return (dot_ * dot_ + glint * cross_ * cross_) * twinkle;
            }
            half3 StarSky(float3 d)
            {
                // Flat coordinates around the point behind him; they only bend far to the sides.
                float3 z = normalize(_Behind.xyz), x = normalize(cross(float3(0, 1, 0), z));
                float2 p = float2(atan2(dot(d, x), dot(d, z)), asin(clamp(d.y, -1, 1)));
                half3 e = _Element.rgb;
                half3 deep = lerp(half3(.018, .022, .052), e * .10, .55);
                half3 color = lerp(deep, deep * .45, smoothstep(-.1, .9, p.y));
                // Two slanted veils of light, slowly drifting.
                float2 q = float2(p.x * .82 + p.y * .57, p.y * .82 - p.x * .57);
                float t = _Time.y * .012;
                float cloud = Noise(q * float2(1.6, 3.4) + t) * .6 + Noise(q * float2(3.7, 7.9) - t * 1.7) * .28 + Noise(q * float2(9, 17) + t * 2) * .12;
                float veil = exp(-pow((q.y - .10) * 3.2, 2)) + .55 * exp(-pow((q.y + .38) * 4.5, 2));
                color += e * (cloud * cloud * cloud * veil * .62);
                color += lerp(e, half3(1, 1, 1), .35) * pow(cloud, 6) * veil * .7;
                // The glow he stands in front of.
                color += e * .075 * exp(-dot(p, p) * 5.5);
                // Star chart: thin orbits with a few beads on them.
                float r = length(p - float2(0, .06)), a = atan2(p.y - .06, p.x);
                float w = max(fwidth(r), 1e-4);
                float ring = 0;
                ring += .50 * smoothstep(w * 1.3, 0, abs(r - .34));
                ring += .30 * smoothstep(w * 1.3, 0, abs(r - .47)) * step(.35, frac(a * 5.092958 + _Time.y * .02));
                ring += .38 * smoothstep(w * 1.3, 0, abs(r - .63));
                ring += .22 * smoothstep(w * 1.3, 0, abs(r - .86));
                for (int k = 0; k < 3; k++)
                {
                    float u = _Time.y * (.014 + .006 * k) + k * 2.3, o = k == 0 ? .34 : k == 1 ? .63 : .86;
                    float2 bead = p - float2(0, .06) - o * float2(cos(u), sin(u));
                    ring += 1.6 * exp(-dot(bead, bead) * 60000);
                }
                color += lerp(e, half3(1, 1, 1), .4) * ring * .30;
                // Stars, thicker inside the veils.
                half3 light = lerp(e, half3(1, 1, 1), .65);
                float s = Star(p * 34, .35, .07, 0) * .55 + Star(p * 17 + 7, .30, .055, 0) * .9 + Star(p * 6.5 + 3, .22, .03, .9) * 1.1;
                color += light * s * (.45 + veil * .8);
                return color;
            }
            struct Attributes { float4 position : POSITION; };
            struct Varyings { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.position);
                o.direction = v.position.xyz;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float y = d.y;
                float noise = frac(52.9829189 * frac(dot(i.position.xy, float2(.06711056, .00583715))));
                if (_Stars > .5) return half4(StarSky(d) + (noise - .5) / 255.0, 1);
                half3 up = lerp(_Middle.rgb, _Zenith.rgb, smoothstep(.08, .75, y));
                up = lerp(_Horizon.rgb, up, smoothstep(-.02, .22, y));
                half3 color = lerp(_Ground.rgb, up, smoothstep(-.12, .0, y));
                // A broad soft light behind the stage.
                float a = radians(_GlowHeading);
                float facing = saturate(dot(d, float3(sin(a), 0, cos(a))));
                color += _GlowColor.rgb * pow(facing, 6) * exp(-abs(y - .05) * 5);
                // Break up banding in the dark gradient.
                color += (noise - .5) / 255.0;
                return half4(color, 1);
            }
            ENDCG
        }
    }
}
