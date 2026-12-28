Shader "StarInspector/NeoGrip"
{
    Properties
    {
        _MainTex ("Controller",2D)="white"{}
        [HideInInspector] _EmissionMap ("Battery",2D)="black"{}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            Output vert(Input input)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(input.vertex.xyz);
                o.uv=input.uv;
                return o;
            }
            half4 frag(Output input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 c=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,input.uv);
                clip(c.a-.1h);
                return c;
            }
            ENDHLSL
        }
    }
}
