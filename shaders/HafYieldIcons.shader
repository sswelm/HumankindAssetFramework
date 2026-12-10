// HAF's shader for the map's tile yield icons. The programs are in HafYieldIcons.hlsl; the state below is the
// game's own (its "Amplitude/ParticleRenderFeedback Implementation": always on top, no depth write, both faces,
// colours already multiplied by alpha). Built into Patches/Resources/haf_yield_icons.bundle by
// tools/yield_shader_build.sh; docs/Yield-Icons.md has the rest.
Shader "HAF/YieldIcons"
{
    Properties
    {
        _MainTex ("Sheet", 2D) = "white" {}
        _IconSize ("Icon window (exact variant)", Float) = 0.1
        _IconAltitude ("Icon shift along the map", Float) = 0
        _HafStand ("Stand up (0 flat, 1 facing the camera)", Float) = 0
        _HafNumber ("Number: centre x, y, digit height, digit step over height", Vector) = (0.5, 0.22, 0.4, 0.56)
        _HafDigitBox ("A digit's picture, width over height", Float) = 0.7529
        _HafMark ("Amounts from here on are cluster cells", Float) = 900
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+2" "RenderType" = "Transparent" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex HafVertex
            #pragma fragment HafFragment
            #pragma target 4.5
            #pragma only_renderers d3d11
            // the game's own two keywords, so that a material keeps the one it was given while this shader is on it
            #pragma multi_compile BACKGROUND ICON
            #pragma multi_compile __ HAF_EXACT
            #include "HafYieldIcons.hlsl"
            ENDHLSL
        }
    }
}
