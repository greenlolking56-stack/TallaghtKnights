// Sprite shader for a 3D (2.5D) scene:
//  - draws the sprite with its normal colours (like Unity's default sprite shader)
//  - CASTS a shadow on the ground from the main directional light
//  - gets darker when it stands in another object's shadow (a building, for example)
//
// Transparent pixels are cut out (alpha clip) so the shadow has the sprite's exact shape.
// Used by Assets/Rendering/SpriteShadow.mat on the Player and EliteSoldier prefabs.
Shader "TallaghtKnights/SpriteShadow"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0.01, 1)) = 0.5
        _ShadowDarkness ("Darkness When In Shadow", Range(0, 1)) = 0.5

        // Unity's sprite system expects these to exist.
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" }
        Cull Off    // sprites get flipped, so draw both sides

        // Code shared by both passes below.
        HLSLINCLUDE
        // Core2D gives us Unity's sprite helpers (sprite flipping, sprite colour).
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Cutoff;
            half _ShadowDarkness;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float2 uv         : TEXCOORD0;
            half4  color      : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Applies SpriteRenderer.flipX / flipY the same way Unity's own sprite shader does.
        float3 FlippedPosition(Attributes input)
        {
            SetUpSpriteInstanceProperties();
            return UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
        }
        ENDHLSL

        // ---------------------------------------------------------------
        // Pass 1: draw the sprite
        // ---------------------------------------------------------------
        Pass
        {
            Name "SpriteForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            // Let the sprite receive shadows from the main light.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half4  color      : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 positionOS = FlippedPosition(input);
                o.positionWS = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = input.uv;
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
                clip(color.a - _Cutoff);    // throw away see-through pixels

                // How much is this pixel in shadow? 1 = fully lit, 0 = fully shadowed.
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                half lit = MainLightRealtimeShadow(shadowCoord);

                // Darken by up to _ShadowDarkness when in shadow.
                color.rgb *= lerp(1.0 - _ShadowDarkness, 1.0, lit);
                return half4(color.rgb, 1.0);
            }
            ENDHLSL
        }

        // ---------------------------------------------------------------
        // Pass 2: draw the sprite's shape into the shadow map (this makes the shadow)
        // ---------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;     // set by URP while it renders shadows

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half   alpha      : TEXCOORD1;
            };

            ShadowVaryings ShadowVert(Attributes input)
            {
                ShadowVaryings o;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 positionWS = TransformObjectToWorld(FlippedPosition(input));
                float3 normalWS = TransformObjectToWorldNormal(float3(0, 0, -1)); // sprites face the camera

                // Push the shadow slightly away from the surface to avoid speckles ("shadow acne").
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                o.positionCS = ApplyShadowClamping(positionCS);
                o.uv = input.uv;
                o.alpha = input.color.a * _Color.a * unity_SpriteColor.a;
                return o;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                // Only the visible pixels of the sprite cast a shadow.
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a * input.alpha;
                clip(a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
