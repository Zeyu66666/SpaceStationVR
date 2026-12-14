Shader "StarInspector/EarthOrbitalSphere"
{
    Properties
    {
        _BaseMap ("Earth Albedo (RGB) + LandMask (A)", 2D) = "white" {}
        _NightMap ("Real Night Lights (RGB)", 2D) = "black" {}
        _CloudMap ("Real Cloud Deck (R)", 2D) = "black" {}
        _NightStrength ("Night Map Strength", Range(0, 3)) = 1.0
        _CloudMapStrength ("Real Cloud Strength", Range(0, 1.5)) = 1.0
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _PoleAxis ("Local Pole Axis", Vector) = (0, 0, 1, 0)
        _LonOffset ("Longitude Offset", Range(0, 1)) = 0.30
        _RimColor ("Orbital Rim Color", Color) = (0.24, 0.62, 1.0, 1.0)
        _RimStrength ("Orbital Rim Strength", Range(0, 1.5)) = 0.58
        _CloudCoverage ("Cloud Coverage", Range(0, 1)) = 0.48
        _CloudSpeed ("Cloud Drift Speed", Range(0, 0.1)) = 0.014
        _OceanSpecStrength ("Ocean Sun Glint Strength", Range(0, 2.0)) = 0.72
        _CityLightStrength ("Night City Lights Strength", Range(0, 3.0)) = 1.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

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
                float3 normalOS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NightMap);
            SAMPLER(sampler_NightMap);
            TEXTURE2D(_CloudMap);
            SAMPLER(sampler_CloudMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _NightMap_ST;
                float4 _CloudMap_ST;
                half _NightStrength;
                half _CloudMapStrength;
                half4 _BaseColor;
                float4 _PoleAxis;
                float _LonOffset;
                half4 _RimColor;
                half _RimStrength;
                float _CloudCoverage;
                float _CloudSpeed;
                half _OceanSpecStrength;
                half _CityLightStrength;
            CBUFFER_END

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise3D(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            float Fbm4(float3 p)
            {
                float sum = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 4; k++)
                {
                    sum += Noise3D(p) * amp;
                    p = p * 2.07 + float3(1.7, -2.3, 0.9);
                    amp *= 0.5;
                }
                return sum;
            }

            float Fbm5(float3 p)
            {
                float sum = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 5; k++)
                {
                    sum += Noise3D(p) * amp;
                    p = p * 2.06 + float3(-1.3, 2.1, 1.5);
                    amp *= 0.5;
                }
                return sum;
            }

            float3 RotateAroundAxis(float3 v, float3 axis, float angle)
            {
                float s, c;
                sincos(angle, s, c);
                return v * c + cross(axis, v) * s + axis * dot(axis, v) * (1.0 - c);
            }

            float SampleClouds(float3 nSphere, float3 pole, float timeSec)
            {
                // Layer 1: swirling trade-wind cyclones with curl domain warp
                float3 p1 = RotateAroundAxis(nSphere, pole, timeSec * _CloudSpeed);
                float3 warp = float3(
                    Fbm4(p1 * 3.6 + float3(4.2, -1.5, 2.7)) - 0.5,
                    Fbm4(p1 * 3.6 + float3(-2.8, 5.1, -1.9)) - 0.5,
                    Fbm4(p1 * 3.6 + float3(1.4, -3.6, 6.2)) - 0.5);
                float c1 = Fbm5(p1 * 5.8 + warp * 1.45 + float3(11.3, 4.7, -8.2));

                // Layer 2: crisp mid-scale cumulus billows + fine 4K wispy filaments
                float3 p2 = RotateAroundAxis(nSphere, pole, timeSec * _CloudSpeed * 1.42);
                float c2 = Fbm4(p2 * 18.0 + warp * 2.1 + float3(-7.1, 3.3, 9.4));
                float c3 = Noise3D(p2 * 56.0 + warp * 3.2);

                float combined = c1 * 0.62 + c2 * 0.26 + c3 * 0.12;
                float thresh = lerp(0.68, 0.44, saturate(_CloudCoverage));
                float alpha = smoothstep(thresh, thresh + 0.17, combined);
                // Crisp internal cloud billow texture
                alpha *= saturate(0.62 + 0.58 * c2 + 0.20 * (c3 - 0.5));
                return saturate(alpha);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.normalOS = IN.normalOS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceViewDir(positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 pole = _PoleAxis.xyz;
                float poleLenSq = dot(pole, pole);
                pole = (poleLenSq > 1e-5) ? pole * rsqrt(poleLenSq) : float3(0.0, 1.0, 0.0);

                float3 refAxis = (abs(pole.y) < 0.9) ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                float3 tAxis = normalize(cross(refAxis, pole));
                float3 bAxis = cross(pole, tAxis);

                float3 nOS = normalize(IN.normalOS);
                float latSin = clamp(dot(nOS, pole), -1.0, 1.0);
                float x = dot(nOS, tAxis);
                float z = dot(nOS, bAxis);
                float phi = atan2(z, x);

                // Seamless equirectangular sampling with zero seam derivative glitch
                float u = frac(phi / 6.28318530718 + 0.5 + _LonOffset);
                float v = asin(latSin) / 3.14159265359 + 0.5;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(u, v));
                float cloudU = frac(u + _Time.y * _CloudSpeed * 0.010);
                half cloudTex = SAMPLE_TEXTURE2D(_CloudMap, sampler_CloudMap, float2(cloudU, v)).r;
                half cloudTexShadow = SAMPLE_TEXTURE2D(_CloudMap, sampler_CloudMap, float2(frac(cloudU + 0.006), v)).r;
                half3 nightSample = SAMPLE_TEXTURE2D(_NightMap, sampler_NightMap, float2(u, v)).rgb;

                // Infinite-resolution GPU 4K fractal micro-detail for razor-sharp coastlines, mountain chains & ocean texture
                float coastFbm = Fbm5(nOS * 26.0 + float3(2.1, -4.3, 1.7));
                float fineDetail = Fbm4(nOS * 88.0 - float3(5.2, 1.9, -3.4));
                float ultraFine = Noise3D(nOS * 210.0 + float3(1.3, 4.7, -2.9));
                float polarMask = smoothstep(0.76, 0.89, abs(latSin));
                float nonPolar = 1.0 - polarMask;

                // The 4K Blue Marble source already carries real coastline detail; only a gentle
                // sub-pixel shoreline break-up is added so it does not look like a clean vector edge.
                float coastBand = smoothstep(0.03, 0.35, baseSample.a) * smoothstep(0.97, 0.65, baseSample.a);
                float sharpLand = smoothstep(0.42, 0.58, baseSample.a + (coastFbm - 0.5) * 0.10 * coastBand);
                float landMask = lerp(sharpLand, baseSample.a, polarMask);

                // Crisp coastal turquoise reef shelf right along ocean side of sharpened shoreline
                float shallowShelf = saturate((1.0 - landMask) * smoothstep(0.14, 0.48, baseSample.a + (coastFbm - 0.5) * 0.10));
                float ridgeRaw = 1.0 - abs(Fbm4(nOS * 34.0 + float3(6.1, -2.7, 3.3)) * 2.0 - 1.0);
                float mountainRidge = ridgeRaw * ridgeRaw * nonPolar;

                half3 oceanDetailCol = lerp(baseSample.rgb, half3(0.06h, 0.44h, 0.66h), (half)(shallowShelf * 0.52));
                oceanDetailCol *= (half)(0.96 + 0.045 * coastFbm + 0.025 * fineDetail);

                half3 landDetailCol = baseSample.rgb * half3(
                    (half)(0.96 + 0.065 * coastFbm + 0.035 * (fineDetail - 0.5)),
                    (half)(0.96 + 0.060 * fineDetail + 0.030 * (coastFbm - 0.5)),
                    (half)(0.95 + 0.055 * coastFbm + 0.025 * (ultraFine - 0.5)));
                // Subtle snow/granite highlights on mountain chains (suppressed on smooth polar ice).
                landDetailCol = lerp(landDetailCol, half3(0.76h, 0.79h, 0.84h), (half)(smoothstep(0.62, 0.92, mountainRidge) * 0.24));

                half3 surfaceAlbedo = lerp(oceanDetailCol, landDetailCol, (half)landMask) * _BaseColor.rgb;
                surfaceAlbedo = lerp(surfaceAlbedo, baseSample.rgb * (half)(0.96 + 0.08 * fineDetail), (half)polarMask);

                // Raking mountain micro-normal shading on non-polar continents ONLY (smooth snow on poles — zero stucco!)
                float eps = 0.003;
                float h0 = Fbm4(nOS * 42.0);
                float hx = Fbm4(normalize(nOS + tAxis * eps) * 42.0);
                float hy = Fbm4(normalize(nOS + bAxis * eps) * 42.0);
                float bumpStrength = 0.42 * landMask * nonPolar * (0.45 + 0.55 * mountainRidge);
                float3 bumpOS = normalize(nOS - (tAxis * (hx - h0) + bAxis * (hy - h0)) * bumpStrength);
                half3 geomNormalWS = SafeNormalize(IN.normalWS);
                half3 litNormalWS = SafeNormalize(TransformObjectToWorldNormal(bumpOS));
                half3 viewDirWS = SafeNormalize(IN.viewDirWS);

                // Dramatic oblique grazing orbital sun so Cupola displays sunlit continents + diagonal sunset terminator + golden night city lights
                float3 orbitalSunWS = normalize(float3(0.88, 0.34, 0.02));
                half3 lightDirWS = (half3)orbitalSunWS;
                // Real Blue Marble cloud deck (4K, slowly advected) with a restrained procedural
                // high-frequency veil so close-up cloud edges keep moving without losing the real fronts.
                float realCloud = smoothstep(0.025, 0.58, cloudTex * _CloudMapStrength);
                float veil = Fbm4(nOS * 74.0 + float3(4.1, -1.7, 2.9));
                float cloudAlpha = saturate(realCloud * (0.84 + 0.28 * veil));
                float cloudShadowSample = smoothstep(0.025, 0.62, cloudTexShadow * _CloudMapStrength);
                float cloudShadow = 1.0 - cloudShadowSample * 0.38;

                // Physical orbital illumination + crisp twilight sunset terminator band
                half ndlRaw = dot(geomNormalWS, lightDirWS);
                half ndlRelief = saturate(dot(litNormalWS, lightDirWS));
                half dayFactor = (half)smoothstep(-0.12, 0.22, (float)ndlRaw);
                half twilight = (half)exp(-pow(((float)ndlRaw - 0.01) / 0.12, 2.0));
                half nightFactor = (half)smoothstep(0.05, -0.22, (float)ndlRaw);

                // Ocean sun-glint specular reflection (masked strictly to open sunlit oceans)
                half3 halfVec = SafeNormalize(lightDirWS + viewDirWS);
                half ndh = saturate(dot(geomNormalWS, halfVec));
                half broadGlint = pow(max(ndh, 1e-4h), 38.0h) * 0.34h;
                half sharpGlint = pow(max(ndh, 1e-4h), 190.0h) * 0.92h;
                half oceanMask = (half)((1.0 - landMask) * (1.0 - polarMask) * (1.0 - cloudAlpha * 0.85));
                half3 sunGlint = half3(1.0h, 0.96h, 0.88h) * (broadGlint + sharpGlint) * oceanMask * dayFactor * _OceanSpecStrength;

                // Lit surface color (with cloud shadow + soft twilight warmth)
                half3 sunCol = lerp(half3(1.0h, 0.56h, 0.24h), half3(1.0h, 0.98h, 0.95h), dayFactor);
                half surfaceDiff = (0.04h + 0.98h * pow(max(ndlRelief, 1e-4h), 0.78h)) * dayFactor * (half)cloudShadow;
                half3 litSurface = surfaceAlbedo * (sunCol * surfaceDiff + half3(0.018h, 0.032h, 0.068h) * (1.0h - dayFactor)) + sunGlint;

                // Real night-lights map, gated hard so the dark landmasses in the texture
                // do not lift the night side into a muddy grey.
                half nightLum = max(nightSample.r, max(nightSample.g, nightSample.b));
                half cityMask = smoothstep(0.012h, 0.26h, nightLum);
                half3 cityGlow = nightSample * cityMask * (half)nightFactor * _CityLightStrength * _NightStrength * 1.55h * (1.0h - (half)cloudAlpha * 0.55h);

                // Lit swirling cloud tops (pure luminous white on day side, warm amber on twilight edge)
                half cloudDiff = (0.07h + 0.96h * pow(max(saturate(ndlRaw), 1e-4h), 0.72h)) * dayFactor;
                half3 cloudTint = lerp(half3(0.95h, 0.64h, 0.40h), half3(0.98h, 0.99h, 1.0h), saturate(dayFactor * 1.18h));
                half3 litClouds = cloudTint * (cloudDiff + twilight * 0.14h);

                half3 earthCol = lerp(litSurface + cityGlow, litClouds, (half)(cloudAlpha * 0.93));

                // Pure NASA Rayleigh blue aerial-perspective limb haze (zero magenta shift!)
                half ndv = saturate(dot(geomNormalWS, viewDirWS));
                half limb = pow(max(1.0h - ndv, 1e-4h), 3.2h);
                earthCol += _RimColor.rgb * limb * _RimStrength * (0.12h + 0.88h * dayFactor);

                return half4(earthCol, 1.0h);
            }
            ENDHLSL
        }
    }
}
