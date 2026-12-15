// The Model Factory's preview of "Flags in the owner's colour": the baked atlas, with the texels the flag mask names
// multiplied by a stand-in colour - the game's own rule (albedo x owner's colour, weighted by the mask's red channel)
// with a colour no empire is likely to have. Preview only: the window swaps this in for the baked material while it
// draws; nothing of it is saved with the model.
Shader "Hidden/HAF/FlagPreview"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _TintMask ("Flag mask (red)", 2D) = "black" {}
        _FlagColor ("Stand-in for the owner's colour", Color) = (1, 0.2, 0.6, 1)
        _Glossiness ("Smoothness", Range(0, 1)) = 0.5
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0
        _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal scale", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #pragma shader_feature_local _ALPHATEST_ON
        #pragma shader_feature_local _NORMALMAP
        sampler2D _MainTex;
        sampler2D _TintMask;
        fixed4 _Color;
        fixed4 _FlagColor;
        half _Glossiness;
        half _Metallic;
        half _Cutoff;
        sampler2D _BumpMap;
        half _BumpScale;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            #if defined(_ALPHATEST_ON)
                clip(c.a - _Cutoff);
            #endif
            fixed flag = tex2D(_TintMask, IN.uv_MainTex).r;
            o.Albedo = c.rgb * lerp(fixed3(1, 1, 1), _FlagColor.rgb, flag);
            #if defined(_NORMALMAP)
                o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            #endif
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack Off
}
