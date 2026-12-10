Shader "StarInspector/EarthOrbitalSphere"
{
    Properties
    {
        _BaseMap ("Earth Albedo Map", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _PoleAxis ("Local Pole Axis", Vector) = (0, 0, 1, 0)
        _LonOffset ("Longitude Offset", Range(0, 1)) = 0.25
        _RimColor ("Orbital Rim Color", Color) = (0.20, 0.56, 1.0, 1.0)
        _RimStrength ("Orbital Rim Strength", Range(0, 1.5)) = 0.45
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
            #pragma vertex vert
            #pragma fragment frag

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

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _PoleAxis;
                float _LonOffset;
                half4 _RimColor;
                half _RimStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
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
                float3 t = normalize(cross(refAxis, pole));
                float3 b = cross(pole, t);

                float3 n = normalize(IN.normalOS);
                float y = clamp(dot(n, pole), -1.0, 1.0);
                float x = dot(n, t);
                float z = dot(n, b);
                float phi = atan2(z, x);

                float u = frac(phi / 6.28318530718 + 0.5 + _LonOffset);
                float v = asin(y) / 3.14159265359 + 0.5;

                half3 albedo = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, float2(u, v), 0).rgb * _BaseColor.rgb;

                half3 normalWS = SafeNormalize(IN.normalWS);
                half3 viewDirWS = SafeNormalize(IN.viewDirWS);
                Light mainLight = GetMainLight();

                half ndl = saturate(dot(normalWS, (half3)mainLight.direction));
                half lit = 0.18h + 0.86h * pow(max(ndl, 1e-4h), 0.85h);
                half ndv = saturate(dot(normalWS, viewDirWS));
                half rim = pow(max(1.0h - ndv, 1e-4h), 3.2h) * (0.25h + 0.75h * ndl);

                half3 finalCol = albedo * lit + _RimColor.rgb * rim * _RimStrength;
                return half4(finalCol, 1.0h);
            }
            ENDHLSL
        }
    }
}
