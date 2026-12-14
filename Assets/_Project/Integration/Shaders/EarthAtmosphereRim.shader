Shader "StarInspector/EarthAtmosphereRim"
{
    Properties
    {
        _RimColor ("Rayleigh Atmosphere Color", Color) = (0.24, 0.62, 1.0, 1.0)
        _SunsetColor ("Terminator Sunset Scatter", Color) = (1.0, 0.46, 0.16, 1.0)
        _RimPower ("Limb Tightness", Range(1, 8)) = 3.2
        _RimIntensity ("Atmosphere Intensity", Range(0, 2)) = 0.92
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Name "AtmosphereRim"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                half4 _SunsetColor;
                half _RimPower;
                half _RimIntensity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half3 normalWS = SafeNormalize(IN.normalWS);
                half3 viewDirWS = SafeNormalize(IN.viewDirWS);
                half3 orbitalSunWS = (half3)normalize(float3(0.88, 0.34, 0.02));

                half ndv = saturate(dot(normalWS, viewDirWS));
                half ndl = dot(normalWS, orbitalSunWS);

                // Smooth bell-shaped Rayleigh limb curve (zero hard blue shell ring, zero lavender/magenta shift!)
                half outerSoftFade = (half)smoothstep(0.0, 0.30, (float)ndv);
                half innerHalo = pow(max(1.0h - ndv, 1e-4h), _RimPower);
                half horizonPeak = innerHalo * outerSoftFade * 2.15h;

                half dayLit = (half)smoothstep(-0.22, 0.36, (float)ndl);
                half darkTwilight = (half)(exp(-pow(((float)ndl + 0.04) / 0.14, 2.0)) * (1.0 - dayLit));

                half3 pureRayleigh = lerp(_RimColor.rgb, half3(0.68h, 0.92h, 1.0h), saturate(horizonPeak * 0.60h));
                half3 scatterCol = lerp(pureRayleigh, _SunsetColor.rgb, darkTwilight * 0.28h);
                half alpha = saturate(horizonPeak * _RimIntensity * (0.10h + 0.92h * dayLit));

                return half4(scatterCol, alpha);
            }
            ENDHLSL
        }
    }
}
