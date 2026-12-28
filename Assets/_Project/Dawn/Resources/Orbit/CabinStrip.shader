Shader "StarInspector/CabinStrip"
{
    Properties { _Emitter ("Original light",Color)=(1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Emitter;
            CBUFFER_END
            float _CabinWave;
            struct Input { float3 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 p:SV_POSITION; float z:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input v)
            {
                Output o=(Output)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world=TransformObjectToWorld(v.p);
                o.p=TransformWorldToHClip(world);
                o.z=world.z;
                return o;
            }
            half4 frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Banks of 48 cm diffusers energise in sequence away from P-01.
                float d=floor(abs(i.z-.35)*2.08333)*.48;
                float arrival=i.z>2.25 ? 1.16 + (d-1.44)*.077 :
                              i.z<-5.1 ? .66 + (d-5.28)*.15 : .12 + d*.093;
                half power=smoothstep(arrival,arrival+.105,_CabinWave);
                return half4(_Emitter.rgb*lerp(half3(.024,.021,.018),half3(1,1,1),power),1);
            }
            ENDHLSL
        }
    }
}
