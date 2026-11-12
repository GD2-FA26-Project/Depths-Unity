// One background layer of the dive (see DiveBackground.cs, which sets every property each frame).
// The texture is grey shapes on white. Every pixel darker than the cutoff is solid rock in _Color; white is
// see-through, so the art needs no alpha channel. Nothing is drawn above the sea surface (_SurfaceY).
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
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                output.worldY = TransformObjectToWorld(input.positionOS.xyz).y;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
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
        }
    }
}
