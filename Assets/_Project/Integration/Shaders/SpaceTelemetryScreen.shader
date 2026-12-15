Shader "StarInspector/SpaceTelemetryScreen"
{
    Properties
    {
        _BaseColor ("Panel Glass Tint", Color) = (0.015, 0.04, 0.075, 1)
        _NominalColor ("Nominal Telemetry Color", Color) = (0.14, 0.92, 0.64, 1)
        _AccentColor ("Secondary Accent Color", Color) = (0.12, 0.72, 1.0, 1)
        _AlertColor ("Fault Alert Color", Color) = (1.0, 0.28, 0.10, 1)
        _ScreenMode ("Mode (0=Main 1=Power 2=Life 3=Bio)", Range(0, 3)) = 0
        _HealthState ("Health (0=Fault, 1=Nominal)", Range(0, 1)) = 1.0
        _EmissionGain ("Display Brightness", Range(0.5, 4.0)) = 1.75
        _SubStates ("SubSystem States (X=Pow Y=Life Z=Bio W=All)", Vector) = (0, 0, 0, 0)
        _ScreenCenterWS ("Screen World Bounds Center", Vector) = (0, 0, 0, 0)
        _ScreenSizeWS ("Screen World Bounds Size", Vector) = (0.5, 0.35, 0.5, 0)
        _UseWorldBounds ("Use Exact World Normal + Bounds Mapping", Range(0, 1)) = 0.0
        _IsCircularDial ("Circular Gauge Mode (0=Screen, 1=Dial)", Range(0, 1)) = 0.0
        _PlanarScale ("Fallback Planar Scale", Float) = 1.2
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
            Name "TelemetryScreenForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS : TEXCOORD3;
                float2 uv : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _NominalColor;
                half4 _AccentColor;
                half4 _AlertColor;
                float _ScreenMode;
                half _EmissionGain;
                float _PlanarScale;
            CBUFFER_END

            // Per-renderer MaterialPropertyBlock uniforms kept OUTSIDE UnityPerMaterial
            // so URP SRP Batcher never shadows them with shared .mat default values!
            float _HealthState;
            float4 _SubStates;
            float4 _ScreenCenterWS;
            float4 _ScreenSizeWS;
            float _UseWorldBounds;
            float _IsCircularDial;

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
                OUT.positionOS = IN.positionOS.xyz;
                OUT.normalOS = IN.normalOS;
                OUT.uv = IN.uv;
                return OUT;
            }

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float2 ComputeScreenUV(Varyings IN, out float3 flatN, out float insideMask, out float screenAspect)
            {
                // Compute true flat geometric face normal via screen-space derivatives so smooth-shaded
                // beveled console screens (BioLab / Airlock) never suffer polar-fan normal bending!
                float3 smoothN = SafeNormalize(IN.normalWS);
                float3 dpdx = ddx(IN.positionWS);
                float3 dpdy = ddy(IN.positionWS);
                float3 geoCross = cross(dpdy, dpdx);
                float geoLenSq = dot(geoCross, geoCross);
                flatN = geoLenSq > 1e-12 ? geoCross * rsqrt(geoLenSq) : smoothN;
                if (dot(flatN, smoothN) < 0.0) flatN = -flatN;

                // Take derivatives before the projection path diverges.
                float2 duv = abs(ddx(IN.uv)) + abs(ddy(IN.uv));
                insideMask = 1.0;
                screenAspect = 1.6;

                float2 screenUV = frac(IN.uv);
                if (_UseWorldBounds > 0.5)
                {
                    float3 rel = IN.positionWS - _ScreenCenterWS.xyz;
                    float3 sz = max(_ScreenSizeWS.xyz, 1e-4);

                    float3 Udir;
                    float3 Vdir;
                    float W;
                    float H;

                    if (abs(flatN.y) > 0.992)
                    {
                        // Nearly horizontal flat console screen (<7 deg from horizontal)
                        Udir = float3(-1.0, 0.0, 0.0);
                        Vdir = float3(0.0, 0.0, -1.0);
                        W = sz.x;
                        H = sz.z;
                    }
                    else
                    {
                        // Unity left-handed coords: viewer faces -flatN, so viewer's RIGHT is cross(flatN, +Y)
                        // and screen UP is cross(Udir, flatN) (Vdir.y >= 0).
                        Udir = normalize(cross(flatN, float3(0.0, 1.0, 0.0)));
                        Vdir = normalize(cross(Udir, flatN));
                        if (Vdir.y < 0.0) { Vdir = -Vdir; Udir = -Udir; }

                        H = sz.y / max(abs(Vdir.y), 0.12);
                        // For pure-pitch shallowly-tilted desk screens (e.g. BioLab 18 deg), horizontal depth is thickness-free
                        if (abs(Udir.z) < 0.05 && abs(Vdir.z) > 0.25)
                        {
                            H = min(H, sz.z / abs(Vdir.z));
                        }
                        else if (abs(Udir.x) < 0.05 && abs(Vdir.x) > 0.25)
                        {
                            H = min(H, sz.x / abs(Vdir.x));
                        }
                        if (abs(Udir.x) >= abs(Udir.z))
                        {
                            float wx = sz.x - H * abs(Vdir.x);
                            W = (wx > 0.02 ? wx : sz.x) / max(abs(Udir.x), 0.25);
                        }
                        else
                        {
                            float wz = sz.z - H * abs(Vdir.z);
                            W = (wz > 0.02 ? wz : sz.z) / max(abs(Udir.z), 0.25);
                        }
                    }

                    if (_IsCircularDial > 0.5)
                    {
                        float d = max(min(W, H), 0.02);
                        W = d;
                        H = d;
                    }

                    screenAspect = clamp(W / max(H, 0.02), 0.5, 3.0);
                    float uRaw = dot(rel, Udir) / max(W, 0.02) + 0.5;
                    float vRaw = dot(rel, Vdir) / max(H, 0.02) + 0.5;
                    // Side bevels or slightly out-of-face pixels stay sleek dark glass instead of glowing solid slabs
                    insideMask = step(-0.005, uRaw) * step(uRaw, 1.005) * step(-0.005, vRaw) * step(vRaw, 1.005);
                    screenUV = saturate(float2(uRaw, vRaw));
                }
                else if (duv.x + duv.y <= 1e-6)
                {
                    float3 an = abs(flatN);
                    float3 p = IN.positionWS * _PlanarScale;
                    float2 planar = (an.z >= an.x && an.z >= an.y) ? p.xy : ((an.x >= an.y) ? p.zy : p.xz);
                    screenUV = frac(planar + 0.5);
                }
                return screenUV;
            }

            half DrawGrid(float2 uv, float cols, float rows)
            {
                float2 g = abs(frac(uv * float2(cols, rows) - 0.5) - 0.5) / max(fwidth(uv * float2(cols, rows)), 1e-4);
                float lineDist = min(g.x, g.y);
                return (half)(1.0 - smoothstep(0.0, 1.35, lineDist));
            }

            half3 RenderCircularDial(float2 uv, float t, float health, half3 primaryCol, half3 accentCol)
            {
                float2 p = (uv - 0.5) * 2.0;
                float r = length(p);
                float ang = atan2(p.y, p.x); // -pi .. pi
                float normAng = frac((ang + 3.14159265) / 6.2831853 + 0.25);

                half3 col = _BaseColor.rgb * 0.65h + accentCol * 0.07h;

                // Crisp outer precision tick bezel ring
                float outerRing = smoothstep(0.95, 0.90, r) * smoothstep(0.76, 0.81, r);
                float ticks = step(0.35, sin(normAng * 6.2831853 * 24.0));
                col += accentCol * (half)(outerRing * (0.32 + 0.68 * ticks));

                // Luminous radial progress arc
                float arcRing = smoothstep(0.71, 0.66, r) * smoothstep(0.46, 0.51, r);
                float fillVal = lerp(0.32 + 0.08 * sin(t * 5.0), 0.85 + 0.03 * sin(t * 1.6), health);
                float arcFill = step(normAng, fillVal);
                col += primaryCol * (half)(arcRing * (0.18 + 1.10 * arcFill));

                // Bright aerospace instrument needle
                float needleAng = lerp(-2.2, 1.85, fillVal);
                float2 ndir = float2(cos(needleAng), sin(needleAng));
                float proj = dot(p, ndir);
                float perp = abs(dot(p, float2(-ndir.y, ndir.x)));
                float needle = smoothstep(0.065, 0.020, perp) * step(-0.08, proj) * step(proj, 0.70);
                col += half3(1.0h, 0.97h, 0.88h) * (half)needle * 1.45h;

                // Glowing center hub
                float hub = smoothstep(0.18, 0.09, r);
                col += primaryCol * (half)hub * 1.15h;
                return col;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 N;
                float insideMask;
                float screenAspect;
                float2 uv = ComputeScreenUV(IN, N, insideMask, screenAspect);
                float t = _Time.y;
                float health = saturate(_HealthState);
                int mode = (int)round(_ScreenMode);

                float alertBlink = 0.68 + 0.32 * sin(t * 7.0);
                half3 alertCol = _AlertColor.rgb * (half)alertBlink;
                half3 primaryCol = lerp(alertCol, _NominalColor.rgb, (half)health);
                half3 accentCol = lerp(_AlertColor.rgb * 1.10h, _AccentColor.rgb, (half)health);

                half3 screenCol;
                if (_IsCircularDial > 0.5)
                {
                    screenCol = RenderCircularDial(uv, t, health, primaryCol, accentCol);
                }
                else
                {
                    screenCol = _BaseColor.rgb * 0.50h;
                    half grid = DrawGrid(uv, 12.0, 8.0);
                    screenCol += accentCol * grid * 0.12h;

                    // Crisp thin aerospace HUD bezel frame (strictly outer 1.8% of front face)
                    float edgeX = min(uv.x, 1.0 - uv.x);
                    float edgeY = min(uv.y, 1.0 - uv.y);
                    float bezel = (1.0 - smoothstep(0.008, 0.020, min(edgeX, edgeY))) * insideMask;
                    screenCol += primaryCol * (half)bezel * 0.48h;

                    // Header telemetry status bar
                    if (uv.y > 0.86 && uv.y < 0.94 && uv.x > 0.05 && uv.x < 0.95)
                    {
                        float seg = floor(uv.x * 20.0);
                        float segX = frac(uv.x * 20.0);
                        float activeSeg = step(0.22, segX) * step(segX, 0.84);
                        float pulse = 0.55 + 0.45 * sin(t * 2.8 - seg * 0.4);
                        screenCol += primaryCol * (half)(activeSeg * pulse * 0.55);
                    }

                    if (mode == 0)
                    {
                        // MAIN ORBITAL GROUND-TRACK CONSOLE
                        if (uv.y > 0.28 && uv.y < 0.81 && uv.x > 0.06 && uv.x < 0.94)
                        {
                            float ox = (uv.x - 0.06) / 0.88;
                            float oy = (uv.y - 0.28) / 0.53;
                            float trackY1 = 0.5 + 0.34 * sin(ox * 6.2831853 + t * 0.42);
                            float trackY2 = 0.5 + 0.34 * sin(ox * 6.2831853 + t * 0.42 + 0.95);

                            half orbit1 = (half)exp(-abs(oy - trackY1) * 48.0);
                            half orbit2 = (half)exp(-abs(oy - trackY2) * 64.0) * 0.45h;

                            float satX = frac(t * 0.075);
                            float satY = 0.5 + 0.34 * sin(satX * 6.2831853 + t * 0.42);
                            float distSat = length(float2((ox - satX) * 1.5, oy - satY));
                            half satDot = (half)smoothstep(0.055, 0.014, distSat);
                            half satRing = (half)(smoothstep(0.105, 0.088, distSat) * smoothstep(0.064, 0.082, distSat));

                            screenCol += accentCol * (orbit1 + orbit2);
                            screenCol += half3(1.0h, 0.96h, 0.82h) * satDot * 1.40h + primaryCol * satRing * 0.90h;
                        }

                        // Bottom 3 subsystem health bars
                        if (uv.y > 0.07 && uv.y < 0.22 && uv.x > 0.07 && uv.x < 0.93)
                        {
                            float bx = (uv.x - 0.07) / 0.86;
                            int idx = (int)floor(bx * 3.0);
                            float localX = frac(bx * 3.0);
                            if (localX > 0.07 && localX < 0.93)
                            {
                                float st = (idx == 0) ? _SubStates.x : ((idx == 1) ? _SubStates.y : _SubStates.z);
                                float fill = lerp(0.32 + 0.14 * sin(t * 5.5 + idx), 0.90, st);
                                half3 barCol = lerp(_AlertColor.rgb * (half)alertBlink, _NominalColor.rgb, (half)st);
                                float filled = step(localX, 0.07 + 0.86 * fill);
                                screenCol += barCol * (half)(0.16 + 0.70 * filled);
                            }
                        }
                    }
                    else if (mode == 1)
                    {
                        // POWER BUS ECG VOLTAGE WAVEFORM + CELL CHARGE BANK
                        float px = (uv.x - 0.06) / 0.88;
                        float py = (uv.y - 0.30) / 0.50;
                        if (px > 0.0 && px < 1.0 && py > 0.0 && py < 1.0)
                        {
                            float sx = px * 10.0 - t * 2.6;
                            float nominalWave = 0.5 + 0.26 * sin(sx * 2.0) * (0.72 + 0.28 * sin(sx * 0.5));
                            float faultSpike = 0.5 + 0.36 * sin(sx * 7.2) * (Hash11(floor(sx * 4.0 + t * 5.0)) - 0.35);
                            float waveY = lerp(faultSpike, nominalWave, health);
                            float distW = abs(py - waveY);
                            half trace = (half)exp(-distW * 44.0);
                            half glow = (half)exp(-distW * 12.0) * 0.34h;
                            screenCol += primaryCol * (trace * 1.40h + glow);
                        }

                        if (uv.y > 0.07 && uv.y < 0.24 && uv.x > 0.08 && uv.x < 0.92)
                        {
                            float colIdx = floor(uv.x * 16.0);
                            float cellX = frac(uv.x * 16.0);
                            float cellH = lerp(0.24 + 0.42 * Hash11(colIdx + floor(t * 4.0)), 0.76 + 0.18 * sin(t * 1.6 + colIdx * 0.5), health);
                            float localY = (uv.y - 0.07) / 0.17;
                            if (cellX > 0.18 && cellX < 0.82 && localY < cellH)
                            {
                                screenCol += lerp(primaryCol, accentCol, (half)localY) * 0.82h;
                            }
                        }
                    }
                    else if (mode == 2)
                    {
                        // ECLSS O2/CO2 PRESSURE WAVEFORMS (LEFT) + ASPECT-CORRECTED CIRCULAR PRESSURE DIAL (RIGHT)
                        float gx = (uv.x - 0.06) / 0.50;
                        float gy = (uv.y - 0.14) / 0.66;
                        if (gx > 0.0 && gx < 1.0 && gy > 0.0 && gy < 1.0)
                        {
                            float sx = gx * 7.5 - t * 1.5;
                            float o2 = lerp(0.32 + 0.11 * sin(sx * 3.8), 0.68 + 0.06 * sin(sx * 1.5), health);
                            float co2 = lerp(0.72 + 0.09 * cos(sx * 4.2), 0.28 + 0.04 * cos(sx * 1.3), health);
                            half o2Line = (half)exp(-abs(gy - o2) * 46.0);
                            half co2Line = (half)exp(-abs(gy - co2) * 46.0);
                            screenCol += accentCol * o2Line * 1.30h + primaryCol * co2Line * 1.10h;
                        }

                        float2 dialP = (uv - float2(0.78, 0.47)) * float2(screenAspect, 1.0);
                        float r = length(dialP);
                        float ang = frac(atan2(dialP.y, dialP.x) / 6.2831853 + 0.75);
                        float outerTicks = smoothstep(0.275, 0.258, r) * smoothstep(0.222, 0.238, r);
                        float tickMarks = step(0.35, sin(ang * 6.2831853 * 16.0));
                        float ring = smoothstep(0.205, 0.190, r) * smoothstep(0.125, 0.140, r);
                        float fillArc = step(ang, lerp(0.34, 0.88, health));
                        screenCol += accentCol * (half)(outerTicks * (0.28 + 0.62 * tickMarks));
                        screenCol += primaryCol * (half)(ring * (0.24 + 0.90 * fillArc));
                        float innerDot = smoothstep(0.072, 0.036, r);
                        screenCol += accentCol * (half)(innerDot * (0.55 + 0.40 * sin(t * 3.0)));
                    }
                    else
                    {
                        // BIOLAB PAR SPECTRAL ANALYZER (crisp dark glass + balanced emerald/violet bars)
                        if (uv.y > 0.10 && uv.y < 0.78 && uv.x > 0.07 && uv.x < 0.93)
                        {
                            float bx = (uv.x - 0.07) / 0.86;
                            float by = (uv.y - 0.10) / 0.68;
                            float barId = floor(bx * 12.0);
                            float inBar = frac(bx * 12.0);
                            float targetH = lerp(0.20 + 0.12 * sin(t * 4.5 + barId), 0.38 + 0.46 * sin(barId * 0.52 + 0.6) * (0.85 + 0.15 * sin(t * 1.8 + barId)), health);
                            if (inBar > 0.20 && inBar < 0.80 && by < targetH)
                            {
                                half gradT = (half)saturate((by - 0.10) * 1.35);
                                half3 bioTint = lerp(primaryCol * 0.56h, half3(0.56h, 0.15h, 0.95h), gradT);
                                screenCol += bioTint * 0.78h;
                            }
                            half thresh = (half)exp(-abs(by - 0.68) * 58.0);
                            screenCol += accentCol * thresh * 0.50h;
                        }
                    }

                    // Subtle OLED scanline sheen
                    float scan = 0.92 + 0.08 * sin(uv.y * 180.0 + t * 1.8);
                    screenCol = lerp(_BaseColor.rgb * 0.35h, screenCol * (half)scan, (half)insideMask);
                }

                half3 V = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                half ndv = saturate(dot((half3)N, V));
                half fresnel = pow(max(1.0h - ndv, 1e-4h), 4.0h);
                half3 envSpec = GlossyEnvironmentReflection(
                    reflect(-V, (half3)N), IN.positionWS, 0.08h, 1.0h, GetNormalizedScreenSpaceUV(IN.positionCS));

                half3 finalColor = screenCol * _EmissionGain + envSpec * (0.06h + 0.26h * fresnel);
                return half4(finalColor, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vertDN
            #pragma fragment fragDN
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

            Varyings vertDN(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                return o;
            }

            half4 fragDN(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                #if defined(_GBUFFER_NORMALS_OCT)
                float3 n = normalize(input.normalWS);
                float2 oct = saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5);
                return half4(PackFloat2To888(oct), 0.0);
                #else
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Unlit"
}
