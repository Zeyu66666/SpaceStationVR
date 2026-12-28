Shader "StarInspector/MuseumTriplanarPBR"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (0.8, 0.82, 0.84, 1)
        [MainTexture] _BaseMap ("Base Map (Optional UV)", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 0.85

        [Header(Triplanar Micro Detail PBR)]
        _DetailAlbedoMap ("Detail Albedo Variation", 2D) = "white" {}
        [Normal] _DetailBumpMap ("Detail Normal Map", 2D) = "bump" {}
        _DetailMaskMap ("Detail Mask (R=Met G=AO B=Smooth A=Wear)", 2D) = "white" {}
        _TriplanarScale ("Triplanar Tiles Per Meter", Float) = 1.5
        _TriplanarSharpness ("Triplanar Blend Sharpness", Range(1, 16)) = 6.0
        _BumpScale ("Normal Strength", Range(0, 2.5)) = 1.0
        _AlbedoVarStrength ("Albedo Micro Variation", Range(0, 1)) = 0.35
        _SmoothnessVarStrength ("Smoothness Micro Variation", Range(0, 1)) = 0.35
        _MetallicVarStrength ("Metallic Micro Variation", Range(0, 1)) = 0.15
        _WearHighlight ("Edge/Crevice Micro Contrast", Range(0, 1)) = 0.18
        _UseWorldSpace ("Use World Space (0=Object Metric, 1=World)", Range(0, 1)) = 0.0

        [Header(Emission)]
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 0)

        [HideInInspector] _Surface ("__surface", Float) = 0.0
        [HideInInspector] _Cull ("__cull", Float) = 2.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "UniversalMaterialType" = "Lit"
        }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            // Universal Pipeline Keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _FORWARD_PLUS

            // Unity Keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float2 staticLightmapUV : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 triPos : TEXCOORD2;
                float3 triNormal : TEXCOORD3;
                float2 uv : TEXCOORD4;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 5);
                half4 fogFactorAndVertexLight : TEXCOORD6;
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord : TEXCOORD7;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);         SAMPLER(sampler_BaseMap);
            TEXTURE2D(_DetailAlbedoMap); SAMPLER(sampler_DetailAlbedoMap);
            TEXTURE2D(_DetailBumpMap);   SAMPLER(sampler_DetailBumpMap);
            TEXTURE2D(_DetailMaskMap);   SAMPLER(sampler_DetailMaskMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _EmissionColor;
                half _Metallic;
                half _Smoothness;
                half _OcclusionStrength;
                float _TriplanarScale;
                float _TriplanarSharpness;
                half _BumpScale;
                half _AlbedoVarStrength;
                half _SmoothnessVarStrength;
                half _MetallicVarStrength;
                half _WearHighlight;
                float _UseWorldSpace;
                float _Surface;
                float _Cull;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);

                // Compute metric-scaled object-space coordinates so moving props/doors never swim
                // and UV-less meshes maintain exact real-world texel density (meters).
                float3 objScale = float3(
                    length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x)),
                    length(float3(UNITY_MATRIX_M[0].y, UNITY_MATRIX_M[1].y, UNITY_MATRIX_M[2].y)),
                    length(float3(UNITY_MATRIX_M[0].z, UNITY_MATRIX_M[1].z, UNITY_MATRIX_M[2].z))
                );
                float3 metricOS = IN.positionOS.xyz * max(objScale, 1e-4);
                OUT.triPos = lerp(metricOS, posInputs.positionWS, _UseWorldSpace);
                OUT.triNormal = lerp(normalize(IN.normalOS), normalize(normInputs.normalWS), _UseWorldSpace);

                OUTPUT_LIGHTMAP_UV(IN.staticLightmapUV, unity_LightmapST, OUT.staticLightmapUV);
                OUTPUT_SH(OUT.normalWS, OUT.vertexSH);

                half3 vertexLight = VertexLighting(posInputs.positionWS, normInputs.normalWS);
                half fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                OUT.fogFactorAndVertexLight = half4(fogFactor, vertexLight);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                OUT.shadowCoord = GetShadowCoord(posInputs);
                #endif

                return OUT;
            }

            half3 BlendTriplanarNormals(float3 baseNormal, float3 weights, half3 nx, half3 ny, half3 nz)
            {
                // Whiteout / UDN-style triplanar normal perturbation in the chosen space
                float3 signN = float3(
                    baseNormal.x >= 0.0 ? 1.0 : -1.0,
                    baseNormal.y >= 0.0 ? 1.0 : -1.0,
                    baseNormal.z >= 0.0 ? 1.0 : -1.0
                );

                // Swizzle each tangent-space normal into the 3D coordinate space
                float3 tnormalX = float3(nx.xy + baseNormal.zy, abs(baseNormal.x));
                float3 tnormalY = float3(ny.xy + baseNormal.xz, abs(baseNormal.y));
                float3 tnormalZ = float3(nz.xy + baseNormal.xy, abs(baseNormal.z));

                float3 nX = float3(tnormalX.z * signN.x, tnormalX.y, tnormalX.x);
                float3 nY = float3(tnormalY.x, tnormalY.z * signN.y, tnormalY.y);
                float3 nZ = float3(tnormalZ.x, tnormalZ.y, tnormalZ.z * signN.z);

                return (half3)SafeNormalize(nX * weights.x + nY * weights.y + nZ * weights.z);
            }

            half4 frag(Varyings IN, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                #if defined(SHADER_API_MOBILE)
                // Single projection on the dominant panel axis. Preserve the
                // original decals, emissive controls and cabin light changes.
                half3 axis=abs(IN.triNormal);
                float2 detail=axis.x>max(axis.y,axis.z)?IN.triPos.zy:(axis.y>axis.z?IN.triPos.xz:IN.triPos.xy);
                half3 pattern=SAMPLE_TEXTURE2D(_DetailAlbedoMap,sampler_DetailAlbedoMap,detail*_TriplanarScale).rgb;
                half3 baseRGB=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,IN.uv).rgb*_BaseColor.rgb;
                baseRGB*=lerp(1.h,pattern*1.15h,_AlbedoVarStrength);
                half3 n=normalize(IN.normalWS);
                n=IS_FRONT_VFACE(facing,n,-n);
                Light key=GetMainLight();
                half3 ambient=max(half3(.055h,.063h,.08h),SampleSH(n));
                half3 lit=ambient+IN.fogFactorAndVertexLight.yzw+key.color*saturate(dot(n,key.direction));
                half rim=1.h-saturate(dot(n,GetWorldSpaceNormalizeViewDir(IN.positionWS)));
                return half4(baseRGB*lit+rim*rim*_Metallic*.12h+_EmissionColor.rgb,1.h);
                #else
                float3 triN = SafeNormalize(IN.triNormal);
                float3 blend = pow(abs(triN), max(_TriplanarSharpness, 1.0));
                blend /= max(blend.x + blend.y + blend.z, 1e-5);

                float3 p = IN.triPos * max(_TriplanarScale, 0.01);
                float2 uvX = p.zy;
                float2 uvY = p.xz;
                float2 uvZ = p.xy;

                // Sample detail albedo variation (centered around 1.0 via white-balanced modulation)
                half3 albX = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, uvX).rgb;
                half3 albY = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, uvY).rgb;
                half3 albZ = SAMPLE_TEXTURE2D(_DetailAlbedoMap, sampler_DetailAlbedoMap, uvZ).rgb;
                half3 detailAlb = albX * blend.x + albY * blend.y + albZ * blend.z;

                // Sample detail mask (R=Metallic offset, G=AO, B=Smoothness factor, A=Wear/Height)
                half4 maskX = SAMPLE_TEXTURE2D(_DetailMaskMap, sampler_DetailMaskMap, uvX);
                half4 maskY = SAMPLE_TEXTURE2D(_DetailMaskMap, sampler_DetailMaskMap, uvY);
                half4 maskZ = SAMPLE_TEXTURE2D(_DetailMaskMap, sampler_DetailMaskMap, uvZ);
                half4 detailMask = maskX * blend.x + maskY * blend.y + maskZ * blend.z;

                // Sample triplanar normals
                half3 bumpX = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailBumpMap, sampler_DetailBumpMap, uvX), _BumpScale);
                half3 bumpY = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailBumpMap, sampler_DetailBumpMap, uvY), _BumpScale);
                half3 bumpZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailBumpMap, sampler_DetailBumpMap, uvZ), _BumpScale);
                half3 perturbedTriN = BlendTriplanarNormals(triN, blend, bumpX, bumpY, bumpZ);

                // Transform perturbed object-space normal to world space (or keep if already world space)
                half3 normalFromOS = SafeNormalize(TransformObjectToWorldNormal(perturbedTriN));
                half3 normalWS = SafeNormalize(lerp(normalFromOS, perturbedTriN, (half)_UseWorldSpace));
                normalWS = IS_FRONT_VFACE(facing, normalWS, -normalWS);

                // Subtle albedo micro-variation preserving authentic base palette without highlight blowout
                half3 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb;
                half3 varFactor = lerp(half3(1.0h, 1.0h, 1.0h), detailAlb * 1.15h, _AlbedoVarStrength);
                half wearLift = (detailMask.a - 0.5h) * _WearHighlight;
                half3 finalAlbedo = saturate(_BaseColor.rgb * baseTex * varFactor + wearLift * 0.05h);

                // Micro-variation for smoothness, metallic, and crevice AO
                half smoothDelta = (detailMask.b - 0.5h) * 2.0h * _SmoothnessVarStrength;
                half finalSmoothness = saturate(_Smoothness + smoothDelta);

                half metDelta = (detailMask.r - 0.5h) * 2.0h * _MetallicVarStrength;
                half finalMetallic = saturate(_Metallic + metDelta * saturate(_Metallic * 2.5h + 0.15h));

                half finalOcclusion = lerp(1.0h, saturate(detailMask.g), _OcclusionStrength);

                // Populate URP SurfaceData & InputData
                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = finalAlbedo;
                surfaceData.metallic = finalMetallic;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.smoothness = finalSmoothness;
                surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
                surfaceData.emission = _EmissionColor.rgb;
                surfaceData.occlusion = finalOcclusion;
                surfaceData.alpha = 1.0h;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    inputData.shadowCoord = IN.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                #else
                    inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif
                inputData.fogCoord = InitializeInputDataFog(float4(IN.positionWS, 1.0), IN.fogFactorAndVertexLight.x);
                inputData.vertexLighting = IN.fogFactorAndVertexLight.yzw;
                inputData.bakedGI = SAMPLE_GI(IN.staticLightmapUV, IN.vertexSH, normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = SAMPLE_SHADOWMASK(IN.staticLightmapUV);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif

                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthNormalsVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            half4 DepthNormalsFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                #if defined(_GBUFFER_NORMALS_OCT)
                float3 normalWS = normalize(input.normalWS);
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                return half4(packedNormalWS, 0.0);
                #else
                float3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                return half4(normalWS, 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
