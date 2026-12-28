Shader "StarInspector/FlightFinish"
{
    Properties
    {
        [MainTexture] _BaseMap ("Engraved plates", 2D) = "white" {}
        _Grain ("Packed finish", 2D) = "gray" {}
        [HideInInspector] _LampSupply("Cabin supply", Float) = 1
        [HideInInspector] _Fabric("Woven outer shell", Float) = 0
        [HideInInspector] _CabinEnamel("Upper cabinet finish", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _BaseColor("Base", Color) = (1,1,1,1)
        [HideInInspector] _Cutoff("Cutoff", Range(0,1)) = .5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "FlightFinish"
            Tags { "LightMode" = "UniversalForwardOnly" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half _Fabric, _LampSupply, _CabinEnamel;
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_Grain); SAMPLER(sampler_Grain);

            struct Input
            {
                float4 vertex: POSITION;
                float3 normal: NORMAL;
                half4 paint: COLOR;
                float2 plate: TEXCOORD0;
                float2 finish: TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos: SV_POSITION;
                float3 world: TEXCOORD0;
                half3 normal: TEXCOORD1;
                float4 uv: TEXCOORD2;
                half4 paint: TEXCOORD3;
                half2 finish: TEXCOORD4;
                half4 lit: TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings SurfaceVertex(Input v)
            {
                Varyings o=(Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p=GetVertexPositionInputs(v.vertex.xyz);
                o.pos=p.positionCS;
                o.world=p.positionWS;
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.uv=float4(v.plate, (v.vertex.xy + v.vertex.z * float2(.682, .816))*1.85);
                o.finish=v.finish;
                o.paint=half4(SRGBToLinear(v.paint.rgb),v.paint.a);
                o.lit=half4(VertexLighting(o.world,o.normal), ComputeFogFactor(o.pos.z));
                return o;
            }
            half4 SurfaceFragment(Varyings i): SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half plate=step(0,i.uv.x);
                half3 print=SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy).rgb;
                half3 micro=SAMPLE_TEXTURE2D(_Grain,sampler_Grain,i.uv.zw).rgb-.5h;
                half metal=i.finish.x;
                half rough=lerp(micro.b,micro.g,metal);
                half grain=micro.r+.36h*rough;
                half3 albedo=lerp(i.paint.rgb,print,plate)*(1+grain*.23h);
                half occlusion=saturate(i.paint.a);
                half3 n=NormalizeNormalPerPixel(i.normal);
                #if defined(SHADER_API_MOBILE)
                Light sun=GetMainLight();
                half3 hemi=max(half3(.09h,.105h,.13h),SampleSH(n));
                half3 diffuse=hemi+i.lit.xyz+sun.color*saturate(dot(n,sun.direction));
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                half spec=saturate(dot(n,SafeNormalize(sun.direction+view)));
                spec*=spec;
                spec*=spec;
                spec*=spec;
                half3 mobileColor=albedo*(diffuse+_Fabric*.13h)*lerp(.38h,1.h,occlusion);
                mobileColor+=spec*spec*(.025h+.21h*metal)*sun.color;
                mobileColor+=albedo*max(0.h,i.finish.y-1.h)*(2.9h*_LampSupply);
                return half4(mobileColor,1.h);
                #else
                half3 jitter=half3(micro.b,rough,micro.g)*(.041h+.045h*metal)*(1-plate);
                n=normalize(n+jitter);
                InputData light=(InputData)0;
                light.positionWS=i.world;
                light.normalWS=n;
                light.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.world);
                light.shadowCoord=TransformWorldToShadowCoord(i.world);
                light.bakedGI=SampleSH(n);
                light.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.pos);
                light.shadowMask=half4(1,1,1,1);
                light.vertexLighting=i.lit.xyz;
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=albedo*lerp(.32h,1.h,occlusion);
                surface.metallic=metal;
                surface.smoothness=i.finish.y>1?.46h:saturate(i.finish.y+.24h*rough+.16h*micro.r);
                surface.normalTS=half3(0,0,1);
                surface.occlusion=occlusion;
                surface.alpha=1;
                surface.emission=albedo*max(0.h,i.finish.y-1.h)*(2.9h*_LampSupply);
                half4 color=UniversalFragmentPBR(light,surface);
                if (_Fabric>.5h)
                {
                    // Preserve the fabric weave across a dark rack and sunlit airlock.
                    half grazing=1-saturate(dot(n,light.viewDirectionWS));
                    half3 bounce=surface.albedo*(.155h+.14h*saturate(n.y+.36h)+grazing*grazing*.14h);
                    // Interlaced warp and weft, filtered by pixel footprint to avoid
                    // high-frequency shimmer on angled arms in a headset.
                    float2 weave=i.uv.zw*float2(257.0,281.0);
                    float resolve=1.0-smoothstep(.16,.62,max(fwidth(weave.x),fwidth(weave.y)));
                    half2 strand=sin(weave*6.2831853);
                    half threads=1+resolve*(strand.x*strand.y*.088h+strand.y*.038h);
                    half3 cloth=(color.rgb*.77h+bounce+half3(.006h,.010h,.015h)*occlusion)
                        *lerp(.51h,1.h,occlusion)*lerp(threads,1.h,metal);
                    half peak=max(cloth.r,max(cloth.g,cloth.b));
                    half shoulder=max(0.h,peak-.45h);
                    color.rgb=cloth*((.45h+shoulder/(1.h+2.03h*shoulder))/max(.45h,peak));
                }
                // Compress only reflected peaks on the upper enamel panels.
                // Preserve the lamp ramp, illuminated strips and metal fittings.
                if (_CabinEnamel>.5h && i.finish.y<=1.h && metal<.5h)
                {
                    half peak=max(color.r,max(color.g,color.b));
                    half over=max(0.h,peak-.43h);
                    half limited=.43h+over/(1.h+2.25h*over);
                    color.rgb*=lerp(1.h,limited/max(.43h,peak),smoothstep(.38h,.68h,i.world.y));
                }
                color.rgb=MixFog(color.rgb,i.lit.w);
                return color;
                #endif
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
