Shader "Hidden/Silk/ViewerFrostBlur"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float4 _MainTex_TexelSize;

        float4 _ViewerFrostDownsampleTexel;

        half4 Downsample(v2f_img i) : SV_Target
        {
            // Box-filter at the output footprint, independent of the camera render scale.
            float2 d = _ViewerFrostDownsampleTexel.xy * .25;
            half4 a = saturate(tex2D(_MainTex, i.uv + float2(d.x, d.y)));
            half4 b = saturate(tex2D(_MainTex, i.uv + float2(d.x, -d.y)));
            half4 c = saturate(tex2D(_MainTex, i.uv + float2(-d.x, d.y)));
            half4 e = saturate(tex2D(_MainTex, i.uv - d));
            return (a + b + c + e) * .25h;
        }

        half4 Gaussian(float2 uv, float2 texel)
        {
            // Normalized 17-tap kernel, sigma 3.3 texels. Bilinear reads pair neighboring weights.
            return tex2D(_MainTex, uv) * .12207818h
                + (tex2D(_MainTex, uv + texel * 1.465619) + tex2D(_MainTex, uv - texel * 1.465619)) * .21819612h
                + (tex2D(_MainTex, uv + texel * 3.420336) + tex2D(_MainTex, uv - texel * 3.420336)) * .13931597h
                + (tex2D(_MainTex, uv + texel * 5.376355) + tex2D(_MainTex, uv - texel * 5.376355)) * .06211533h
                + (tex2D(_MainTex, uv + texel * 7.334321) + tex2D(_MainTex, uv - texel * 7.334321)) * .01933350h;
        }

        half4 Horizontal(v2f_img i) : SV_Target
        {
            return Gaussian(i.uv, float2(_MainTex_TexelSize.x, 0));
        }

        half4 Vertical(v2f_img i) : SV_Target
        {
            return Gaussian(i.uv, float2(0, _MainTex_TexelSize.y));
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Downsample
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Horizontal
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Vertical
            ENDCG
        }
    }
}
