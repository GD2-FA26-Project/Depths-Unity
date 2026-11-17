// One background layer of the dive (see DiveBackground.cs, which sets every property each frame).
// The texture is grey shapes on white. Every pixel darker than the cutoff is solid rock in _Color; white is
// see-through, so the art needs no alpha channel. Nothing is drawn above the sea surface (_SurfaceY).
//
// Lit by the 2D lights (the sub's lamps) like any lit sprite: its color is multiplied by the light there, so with
// only the Global Light (intensity 1) it looks exactly as set. _LightAmount says how much of that lighting it
// takes: 0 = ignores every light (very far away), 1 = lit like the walls.
// Two passes: Universal2D for the 2D Renderer (lit), and UniversalForward, a plain unlit copy for any other renderer.
Shader "Depths/BackgroundLayer"
{
    Properties
    {
        _MainTex ("Texture (grey shapes on white)", 2D) = "white" {}
        _Color ("Color (the shapes' color)", Color) = (1, 1, 1, 1)
        _Cutoff ("Cutoff (greys darker than this are solid)", Range(0, 1)) = 0.96
        _Softness ("Softness (how soft the shape edges are)", Range(0.001, 0.1)) = 0.01
        _Detail ("Detail (shading inside the shapes)", Range(0, 1)) = 0.5
        _SurfaceY ("Sea surface height (world Y)", Float) = 0
        _Solid ("Solid (1 = plain color, the texture is ignored: the water)", Float) = 0
        _LightAmount ("Light Amount (0 = ignores the 2D lights, 1 = fully lit)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half4 _Color;
            half _Cutoff;
            half _Softness;
            half _Detail;
            float _SurfaceY;
            half _Solid;
            half _LightAmount;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float worldY : TEXCOORD1;
            half2 lightingUV : TEXCOORD2;   // where on screen, to read the 2D lights there
        };

        Varyings vert(Attributes input)
        {
            Varyings output;
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
            output.worldY = TransformObjectToWorld(input.positionOS.xyz).y;
            output.lightingUV = half2(ComputeScreenPos(output.positionCS / output.positionCS.w).xy);
            return output;
        }

        // The layer's color before any light: solid water, or rock shapes cut out of the texture.
        half4 BackgroundColor(Varyings input)
        {
            // Under water only.
            half belowSurface = input.worldY <= _SurfaceY ? 1.0 : 0.0;
            if (_Solid > 0.5)
            {
                return half4(_Color.rgb, _Color.a * belowSurface);
            }

            half grey = dot(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rgb, half3(0.299, 0.587, 0.114));

            // Solid inside a shape (darker than the cutoff), see-through outside, with a soft edge between.
            half shape = 1.0 - smoothstep(_Cutoff - _Softness, _Cutoff + _Softness, grey);

            // Shading inside the shape: the art's lighter parts come out a little brighter.
            half shade = 1.0 + (grey - 0.8) * _Detail;

            return half4(_Color.rgb * shade, shape * _Color.a * belowSurface);
        }
        ENDHLSL

        // The 2D Renderer: lit by the 2D lights.
        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragLit
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            half4 fragLit(Varyings input) : SV_Target
            {
                half4 color = BackgroundColor(input);

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(color.rgb, color.a, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);
                half4 lit = CombinedShapeLightShared(surfaceData, inputData);   // skips see-through pixels

                return half4(lerp(color.rgb, lit.rgb, _LightAmount), color.a);
            }
            ENDHLSL
        }

        // Any other renderer: unlit.
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnlit

            half4 fragUnlit(Varyings input) : SV_Target
            {
                return BackgroundColor(input);
            }
            ENDHLSL
        }
    }
}
