// Full-screen retro effect: draws CRT-style scanlines over the whole game.
// It runs on the finished camera image, so it affects everything (3D world, sprites, enemies).
// Screen-space UI like the health bar is drawn afterwards, so it stays sharp.
//
// Change the look on the RetroScreen material (Assets/Rendering/RetroScreen.mat).
Shader "TallaghtKnights/RetroScreen"
{
    Properties
    {
        [Header(Scanlines)]
        _ScanlineStrength ("Scanline Darkness", Range(0, 1)) = 0.35
        _ScanlineSpacing ("Scanline Spacing (screen pixels)", Range(1, 16)) = 3
        _ScanlineScroll ("Scanline Scroll Speed", Range(0, 10)) = 0

        [Header(Finish)]
        _Brightness ("Brightness (makes up for the dark lines)", Range(0.5, 2)) = 1.15
        _Vignette ("Dark Corners", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "RetroScreen"

            HLSLPROGRAM
            #pragma vertex Vert      // Vert comes from Blit.hlsl: draws one triangle over the whole screen
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _ScanlineStrength;
            float _ScanlineSpacing;
            float _ScanlineScroll;
            float _Brightness;
            float _Vignette;

            half4 Frag (Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.texcoord;          // 0..1 across the screen
                float2 screenSize = _ScreenParams.xy; // screen size in pixels

                // ---- 1. Read the game image ----
                half3 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;

                // ---- 2. Scanlines ----
                // A sine wave down the screen gives soft dark horizontal stripes.
                float screenY = uv.y * screenSize.y + _Time.y * _ScanlineScroll * 10.0;
                float wave = sin(screenY * PI / _ScanlineSpacing) * 0.5 + 0.5; // 0 = dark line, 1 = bright
                color *= lerp(1.0, wave, _ScanlineStrength);

                // ---- 3. Finish ----
                color *= _Brightness;

                // Darken the corners a little, like an old TV.
                float2 fromCentre = uv - 0.5;
                float vignette = 1.0 - dot(fromCentre, fromCentre) * _Vignette * 2.5;
                color *= saturate(vignette);

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
