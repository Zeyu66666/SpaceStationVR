Shader "StarInspector/PV Laminate"
{
    Properties
    {
        _Surface ("Surface imperfections",2D)="gray"{}
        _Sun ("Direction to Sun",Vector)=(.52,.455,-.714,0)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Surface); SAMPLER(sampler_Surface);
            CBUFFER_START(UnityPerMaterial)
                float4 _Sun;
            CBUFFER_END
            struct Attr
            {
                float3 p:POSITION; float2 uv:TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Data
            {
                float4 clip:SV_POSITION; float2 uv:TEXCOORD0;
                float3 world:TEXCOORD1; float3 normal:TEXCOORD2;
                float3 right:TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Data vert(Attr v)
            {
                Data o=(Data)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(v.p);
                o.clip=TransformWorldToHClip(o.world);
                o.uv=v.uv;
                o.normal=TransformObjectToWorldDir(float3(0,0,1));
                o.right=TransformObjectToWorldDir(float3(1,0,0));
                return o;
            }
            half trace(float dist,float width,float footprint)
            {
                float f=max(.0001,footprint);
                return saturate((width-dist)/f+.5)*saturate(2*width/f);
            }
            half4 frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 grid=i.uv*float2(6,11);
                float2 cell=frac(grid);
                float2 d=abs(cell-.5);
                float2 span=fwidth(grid);
                float seed=frac(52.982*frac(dot(floor(grid),float2(.06711056,.00583715))));
                half3 normal=normalize(i.normal);
                half3 r=normalize(i.right), up=cross(normal,r);
                half3 V=GetWorldSpaceNormalizeViewDir(i.world);
                float3 micro=SAMPLE_TEXTURE2D(_Surface,sampler_Surface,i.uv*float2(3,6)).rgb-.5;
                normal=normalize(normal+r*((seed-.5)*.016+micro.x*.024)+up*(micro.y*.022+.006*sin(i.uv.y*48.)));
                half3 reflected=reflect(-V,normal);
                half3 L=_Sun.xyz;
                float glint=pow(saturate(dot(reflected,L)),400);
                half fresnel=pow(1-saturate(abs(dot(V,normal))),4);
                half sun=max(.11,dot(normal,L));
                half3 sky=lerp(half3(.098,.202,.47),half3(.003,.005,.012),smoothstep(-.09,.43,reflected.y));
                half3 wafer=lerp(half3(.017,.022,.076),half3(.011,.044,.112),seed);
                wafer*=.6+sun;
                wafer+=sky*(.25+fresnel)+glint*half3(.82,.78,.7);
                float filaments=trace(abs(frac(grid.x*32)-.5),.056,span.x*32);
                float bus=trace(min(abs(d.y-.276),d.y),.007,span.y);
                float rim=max(max(trace(.5-d.x,.018,span.x),trace(.5-d.y,.018,span.y)),trace(.921-d.x-d.y,.004,span.x+span.y));
                float gap=max(trace(.5-d.x,.009,span.x),trace(.5-d.y,.009,span.y));
                half3 bonded=half3(.5,.34,.157)*(.29+sun*.65);
                half3 cellColor=lerp(wafer+filaments*.037,bonded,max(bus,rim));
                return half4(lerp(cellColor,half3(.004,.006,.011),gap),1);
            }
            ENDHLSL
        }
    }
}