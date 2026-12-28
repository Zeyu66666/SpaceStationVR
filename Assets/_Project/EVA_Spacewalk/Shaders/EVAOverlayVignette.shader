Shader "StarInspector/EVAOverlayVignette"
{
    Properties
    {
        _FadeColor ("Fade Color", Color) = (0, 0, 0, 1)
        _FadeAlpha ("Fade Alpha", Range(0, 1)) = 0
        _VignetteStrength ("Vignette Strength", Range(0, 1)) = 0
        _VignetteRadius ("Vignette Inner Radius", Range(0.15, 0.85)) = 0.48
        _HelmetVisor ("Helmet Visor Rim", Range(0, 1)) = 0
        _GoldTint ("Gold Sun Visor", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Overlay+100"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "EVAOverlay"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _FadeColor;
                half _FadeAlpha;
                half _VignetteStrength;
                half _VignetteRadius;
                half _HelmetVisor;
                half _GoldTint;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 centered = IN.uv * 2.0 - 1.0;
                float dist = length(centered);
                float vig = smoothstep(_VignetteRadius, 0.98, dist) * _VignetteStrength;
                half alpha = saturate(max(_FadeAlpha, (half)vig));
                return half4(_FadeColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
