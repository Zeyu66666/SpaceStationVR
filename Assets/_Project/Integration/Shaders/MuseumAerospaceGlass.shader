Shader "StarInspector/MuseumAerospaceGlass"
{
    Properties
    {
        [MainColor] _BaseColor ("Glass Tint & Opacity", Color) = (0.76, 0.92, 1.0, 0.22)
        _CoatingColor ("Optical Coating Sheen", Color) = (0.35, 0.78, 1.0, 1.0)
        _CoatingStrength ("Optical Coating Strength", Range(0, 2)) = 0.65
        _Metallic ("Metallic Tint", Range(0, 1)) = 0.08
        _Smoothness ("Optical Smoothness", Range(0.5, 1.0)) = 0.96
        _FresnelPower ("Fresnel Power", Range(1, 8)) = 3.8
        _FresnelBias ("Fresnel Base Reflectance", Range(0, 0.5)) = 0.06
        _RefractionStrength ("Refraction Offset", Range(0, 0.08)) = 0.012
        _ReflectionIntensity ("Environment Reflection Intensity", Range(0, 2.5)) = 1.25
        _DirectSpecIntensity ("Direct Point/Sun Specular Intensity", Range(0, 2.0)) = 1.0
        _Cull ("Cull Mode (0=Off, 2=Back)", Float) = 2.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "AerospaceGlassForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _CoatingColor;
                half _CoatingStrength;
                half _Metallic;
                half _Smoothness;
                half _FresnelPower;
                half _FresnelBias;
                float _RefractionStrength;
                half _ReflectionIntensity;
                half _DirectSpecIntensity;
                float _Cull;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                return OUT;
            }

            half SpecularHighlight(half3 N, half3 V, half3 L, half smoothness)
            {
                half3 H = SafeNormalize(L + V);
                half ndh = saturate(dot(N, H));
                half expPow = exp2(lerp(5.0h, 11.0h, smoothness));
                return pow(max(ndh, 1e-4h), expPow) * (0.25h + smoothness * 1.5h);
            }

            half4 frag(Varyings IN, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                half3 N = SafeNormalize(IN.normalWS) * IS_FRONT_VFACE(facing, 1.0h, -1.0h);
                half3 V = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                half ndv = saturate(dot(N, V));

                // Physical Schlick Fresnel
                half fresnel = saturate(_FresnelBias + (1.0h - _FresnelBias) * pow(max(1.0h - ndv, 1e-4h), _FresnelPower));

                // Screen-space refraction through _CameraOpaqueTexture (stereo-safe)
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                float3 normalVS = TransformWorldToViewDir(N, true);
                float2 refractOffset = normalVS.xy * _RefractionStrength * (1.0 - ndv * 0.4);
                float2 refractedUV = saturate(screenUV + refractOffset);
                half3 sceneCol = SampleSceneColor(refractedUV);

                // Subtle chromatic optical tint on refracted background
                half3 transmitted = sceneCol * lerp(half3(1.0h, 1.0h, 1.0h), _BaseColor.rgb, _BaseColor.a * 0.85h);

                // Box-projected environment reflection probe sampling (Forward+ cluster-aware)
                float2 normalizedScreenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                half3 R = reflect(-V, N);
                half perceptualRoughness = 1.0h - _Smoothness;
                half3 envReflect = GlossyEnvironmentReflection(R, IN.positionWS, perceptualRoughness, 1.0h, normalizedScreenUV) * _ReflectionIntensity;

                // Crisp direct specular from main sun + nearby cabin lights (Forward & Forward+)
                Light mainLight = GetMainLight();
                half3 specTotal = mainLight.color * SpecularHighlight(N, V, mainLight.direction, _Smoothness);

                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalizedScreenSpaceUV = normalizedScreenUV;
                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_FORWARD_PLUS
                for (uint fpDirIdx = 0u; fpDirIdx < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++fpDirIdx)
                {
                    Light addL = GetAdditionalLight(fpDirIdx, IN.positionWS);
                    specTotal += addL.color * addL.distanceAttenuation * SpecularHighlight(N, V, addL.direction, _Smoothness) * 0.65h;
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light addL = GetAdditionalLight(lightIndex, IN.positionWS);
                    specTotal += addL.color * addL.distanceAttenuation * SpecularHighlight(N, V, addL.direction, _Smoothness) * 0.65h;
                LIGHT_LOOP_END
                #endif
                specTotal *= _DirectSpecIntensity;

                // Optical anti-reflective coating / gold film sheen at grazing angles
                half3 coatingTint = lerp(half3(1.0h, 1.0h, 1.0h), _CoatingColor.rgb, _CoatingStrength * (0.35h + 0.65h * fresnel));

                // Blend refraction and reflection cleanly:
                // - When _RefractionStrength > 0 (curved optical glass), blend softly using Fresnel + base tint
                //   so transparent particles inside tubes remain vivid and crisp.
                // - When _RefractionStrength == 0 (reflective metallic gold visor), render pure mirror-coated reflection.
                half3 reflectionCol = lerp(envReflect, envReflect * _BaseColor.rgb, _Metallic) * coatingTint + specTotal * coatingTint;
                half reflFactor = saturate(fresnel * 0.88h + _Metallic * 0.55h);
                half3 finalRGB;
                half outputAlpha;
                if (_RefractionStrength > 0.0005)
                {
                    finalRGB = lerp(transmitted, reflectionCol, reflFactor) + specTotal * 0.45h;
                    outputAlpha = saturate(_BaseColor.a + fresnel * 0.72h + dot(specTotal, half3(0.25h, 0.25h, 0.25h)));
                }
                else
                {
                    half3 baseMirror = _BaseColor.rgb * (0.28h + 0.55h * saturate(dot(N, mainLight.direction)));
                    finalRGB = lerp(baseMirror, reflectionCol, saturate(0.45h + reflFactor * 0.55h)) + specTotal * 0.50h;
                    outputAlpha = saturate(_BaseColor.a + fresnel * 0.45h);
                }
                return half4(finalRGB, outputAlpha);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
